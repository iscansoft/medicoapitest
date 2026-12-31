using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using medico_backend.Model;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace medico_backend.Services
{
    /// <summary>
    /// Acquires and caches ABDM Gateway V3 access tokens for the active environment (Sandbox or Production).
    /// </summary>
    public class AbdmTokenService
    {
        public const string GatewayClientName = "AbdmGateway";
        public const string AbhaClientName = "AbdmAbha";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IOptionsMonitor<AbdmSettings> _settingsMonitor;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _cache;
        private readonly ILogger<AbdmTokenService> _logger;
        private readonly SemaphoreSlim _tokenLock = new(1, 1);

        public AbdmTokenService(
            IOptionsMonitor<AbdmSettings> settingsMonitor,
            IHttpClientFactory httpClientFactory,
            IMemoryCache cache,
            ILogger<AbdmTokenService> logger)
        {
            _settingsMonitor = settingsMonitor;
            _httpClientFactory = httpClientFactory;
            _cache = cache;
            _logger = logger;
        }

        public static string CreateRequestId() => Guid.NewGuid().ToString();

        public static string CreateUtcTimestamp() =>
            DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        public async Task<AbdmTokenResult> GetAccessTokenAsync(
            bool forceRefresh = false,
            CancellationToken cancellationToken = default)
        {
            var settings = _settingsMonitor.CurrentValue;
            var envName = settings.ResolvedEnvironmentName;
            var profile = settings.GetActiveProfile();

            var validationError = ValidateProfile(settings, profile);
            if (validationError != null)
            {
                return new AbdmTokenResult
                {
                    Success = false,
                    Environment = envName,
                    ErrorMessage = validationError
                };
            }

            var cacheKey = $"ABDM:Token:{envName}:{profile.ClientId}";
            if (!forceRefresh && _cache.TryGetValue(cacheKey, out CachedAbdmToken? cached) && cached != null)
            {
                return new AbdmTokenResult
                {
                    Success = true,
                    Environment = envName,
                    AccessToken = cached.AccessToken,
                    TokenType = cached.TokenType,
                    ExpiresIn = Math.Max(0, (int)(cached.ExpiresAtUtc - DateTimeOffset.UtcNow).TotalSeconds),
                    FromCache = true,
                    RequestId = cached.RequestId,
                    Timestamp = cached.Timestamp,
                    StatusCode = 200
                };
            }

            await _tokenLock.WaitAsync(cancellationToken);
            try
            {
                if (!forceRefresh && _cache.TryGetValue(cacheKey, out cached) && cached != null)
                {
                    return new AbdmTokenResult
                    {
                        Success = true,
                        Environment = envName,
                        AccessToken = cached.AccessToken,
                        TokenType = cached.TokenType,
                        ExpiresIn = Math.Max(0, (int)(cached.ExpiresAtUtc - DateTimeOffset.UtcNow).TotalSeconds),
                        FromCache = true,
                        RequestId = cached.RequestId,
                        Timestamp = cached.Timestamp,
                        StatusCode = 200
                    };
                }

                return await RequestNewTokenAsync(settings, profile, envName, cacheKey, cancellationToken);
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        private async Task<AbdmTokenResult> RequestNewTokenAsync(
            AbdmSettings settings,
            AbdmEnvironmentSettings profile,
            string envName,
            string cacheKey,
            CancellationToken cancellationToken)
        {
            var requestId = CreateRequestId();
            var timestamp = CreateUtcTimestamp();
            var sessionUri = BuildTargetUri(profile.GatewayBaseUrl, profile.SessionPath);

            var payload = new AbdmSessionRequest
            {
                ClientId = profile.ClientId.Trim(),
                ClientSecret = profile.ClientSecret.Trim(),
                GrantType = string.IsNullOrWhiteSpace(profile.GrantType)
                    ? "client_credentials"
                    : profile.GrantType.Trim()
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, sessionUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("REQUEST-ID", requestId);
            request.Headers.Add("TIMESTAMP", timestamp);
            request.Headers.Add("X-CM-ID", profile.XCmId);
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json");

            try
            {
                var client = _httpClientFactory.CreateClient(GatewayClientName);
                client.Timeout = TimeSpan.FromSeconds(Math.Max(5, settings.TimeoutSeconds));

                using var response = await client.SendAsync(request, cancellationToken);
                var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "ABDM session request failed ({Env}) with status {StatusCode}. RequestId: {RequestId}",
                        envName, (int)response.StatusCode, requestId);

                    return new AbdmTokenResult
                    {
                        Success = false,
                        Environment = envName,
                        StatusCode = (int)response.StatusCode,
                        RequestId = requestId,
                        Timestamp = timestamp,
                        ErrorMessage = $"ABDM Gateway returned HTTP {(int)response.StatusCode}.",
                        RawResponse = rawBody
                    };
                }

                var session = JsonSerializer.Deserialize<AbdmSessionResponse>(rawBody, JsonOptions);
                if (session == null || string.IsNullOrWhiteSpace(session.AccessToken))
                {
                    return new AbdmTokenResult
                    {
                        Success = false,
                        Environment = envName,
                        StatusCode = (int)response.StatusCode,
                        RequestId = requestId,
                        Timestamp = timestamp,
                        ErrorMessage = "ABDM Gateway returned success but accessToken was missing.",
                        RawResponse = rawBody
                    };
                }

                var buffer = Math.Clamp(settings.TokenExpiryBufferSeconds, 0, 300);
                var ttlSeconds = Math.Max(30, session.ExpiresIn - buffer);
                var expiresAt = DateTimeOffset.UtcNow.AddSeconds(ttlSeconds);

                _cache.Set(
                    cacheKey,
                    new CachedAbdmToken(
                        session.AccessToken,
                        session.TokenType ?? "bearer",
                        expiresAt,
                        requestId,
                        timestamp),
                    expiresAt);

                return new AbdmTokenResult
                {
                    Success = true,
                    Environment = envName,
                    AccessToken = session.AccessToken,
                    TokenType = session.TokenType ?? "bearer",
                    ExpiresIn = session.ExpiresIn,
                    FromCache = false,
                    RequestId = requestId,
                    Timestamp = timestamp,
                    StatusCode = (int)response.StatusCode
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ABDM session request exception ({Env}). RequestId: {RequestId}", envName, requestId);
                return new AbdmTokenResult
                {
                    Success = false,
                    Environment = envName,
                    RequestId = requestId,
                    Timestamp = timestamp,
                    ErrorMessage = ex.Message
                };
            }
        }

        private static string? ValidateProfile(AbdmSettings settings, AbdmEnvironmentSettings profile)
        {
            if (!settings.Enabled)
                return "ABDM integration is disabled in AbdmSettings:Enabled.";
            if (string.IsNullOrWhiteSpace(profile.GatewayBaseUrl))
                return $"GatewayBaseUrl is missing for AbdmSettings:{settings.ResolvedEnvironmentName}.";
            if (string.IsNullOrWhiteSpace(profile.ClientId))
                return $"ClientId is missing for AbdmSettings:{settings.ResolvedEnvironmentName}.";
            if (string.IsNullOrWhiteSpace(profile.ClientSecret))
                return $"ClientSecret is missing for AbdmSettings:{settings.ResolvedEnvironmentName}.";
            if (string.IsNullOrWhiteSpace(profile.XCmId))
                return $"XCmId is missing for AbdmSettings:{settings.ResolvedEnvironmentName}.";
            return null;
        }

        internal static Uri BuildTargetUri(string baseUrl, string path)
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
                return absolute;

            var normalizedBase = baseUrl.TrimEnd('/') + "/";
            var normalizedPath = path.TrimStart('/');
            return new Uri(new Uri(normalizedBase, UriKind.Absolute), normalizedPath);
        }

        private sealed record CachedAbdmToken(
            string AccessToken,
            string TokenType,
            DateTimeOffset ExpiresAtUtc,
            string RequestId,
            string Timestamp);
    }
}
