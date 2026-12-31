using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Dapper;
using medico_backend.Model;
using medico_backend.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Npgsql;

namespace medico_backend.Class
{
    /// <summary>
    /// Handles ABDM Gateway &amp; ABHA V3 API calls, RSA payload encryption, DB patient linking, and callbacks.
    /// </summary>
    public class AbdmClass
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private static readonly object CallbackLock = new();
        private const string RecentCallbacksCacheKey = "ABDM:RecentCallbacks";

        private readonly IOptionsMonitor<AbdmSettings> _settingsMonitor;
        private readonly AbdmTokenService _tokenService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _cache;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AbdmClass> _logger;

        public AbdmClass(
            IOptionsMonitor<AbdmSettings> settingsMonitor,
            AbdmTokenService tokenService,
            IHttpClientFactory httpClientFactory,
            IMemoryCache cache,
            IConfiguration configuration,
            ILogger<AbdmClass> logger)
        {
            _settingsMonitor = settingsMonitor;
            _tokenService = tokenService;
            _httpClientFactory = httpClientFactory;
            _cache = cache;
            _configuration = configuration;
            _logger = logger;
        }

        public AbdmConfigStatusResponse GetStatus()
        {
            var settings = _settingsMonitor.CurrentValue;
            var profile = settings.GetActiveProfile();

            return new AbdmConfigStatusResponse
            {
                Enabled = settings.Enabled,
                ActiveEnvironment = settings.ResolvedEnvironmentName,
                XCmId = profile.XCmId,
                GatewayBaseUrl = profile.GatewayBaseUrl,
                AbhaBaseUrl = profile.AbhaBaseUrl,
                SessionPath = profile.SessionPath,
                BridgeUrlPath = profile.BridgeUrlPath,
                HasClientId = !string.IsNullOrWhiteSpace(profile.ClientId),
                HasClientSecret = !string.IsNullOrWhiteSpace(profile.ClientSecret),
                MaskedClientId = MaskValue(profile.ClientId),
                BridgeId = profile.BridgeId,
                FacilityId = profile.FacilityId,
                CallbackBaseUrl = profile.CallbackBaseUrl
            };
        }

        public async Task<AbdmTokenResult> TestTokenAsync(
            bool forceRefresh = false,
            CancellationToken cancellationToken = default)
        {
            var result = await _tokenService.GetAccessTokenAsync(forceRefresh, cancellationToken);

            // Return a masked preview on the diagnostic endpoint instead of the raw bearer token.
            if (result.Success && !string.IsNullOrEmpty(result.AccessToken))
            {
                result.AccessToken = MaskValue(result.AccessToken, visiblePrefix: 12, visibleSuffix: 6);
            }

            return result;
        }

        public async Task<AbdmApiCallResult> RegisterBridgeUrlAsync(
            string? callbackUrlOverride,
            CancellationToken cancellationToken = default)
        {
            var settings = _settingsMonitor.CurrentValue;
            var profile = settings.GetActiveProfile();
            var targetCallbackUrl = string.IsNullOrWhiteSpace(callbackUrlOverride)
                ? profile.CallbackBaseUrl
                : callbackUrlOverride.Trim();

            if (string.IsNullOrWhiteSpace(targetCallbackUrl))
            {
                return ValidationError("Callback URL is required. Pass 'url' in the request or configure CallbackBaseUrl in AbdmSettings.");
            }

            return await SendGatewayRequestAsync(
                HttpMethod.Patch,
                profile.BridgeUrlPath,
                new { url = targetCallbackUrl },
                cancellationToken: cancellationToken);
        }

        // ── Milestone 1 (ABHA V3) ──────────────────────────────────────────────

        public async Task<AbdmApiCallResult> GetPublicCertificateAsync(
            bool forceRefresh = false,
            CancellationToken cancellationToken = default)
        {
            var envName = _settingsMonitor.CurrentValue.ResolvedEnvironmentName;
            var cacheKey = $"ABDM:PublicCert:{envName}";

            if (!forceRefresh && _cache.TryGetValue(cacheKey, out AbdmApiCallResult? cached) && cached != null)
            {
                return cached;
            }

            var result = await SendAbhaRequestAsync(
                HttpMethod.Get,
                "/abha/api/v3/profile/public/certificate",
                cancellationToken: cancellationToken);

            if (result.Success && result.Data.HasValue)
            {
                _cache.Set(cacheKey, result, TimeSpan.FromHours(6));
            }

            return result;
        }

        public async Task<AbdmApiCallResult> EnrollSendOtpAsync(
            AbdmEnrollSendOtpRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Aadhaar))
                return ValidationError("Aadhaar number is required.");

            var (encryptedAadhaar, keyErr) = await EncryptSensitiveAsync(req.Aadhaar.Trim(), cancellationToken);
            if (keyErr != null) return keyErr;

            var payload = new
            {
                txnId = req.TxnId ?? string.Empty,
                scope = new[] { "abha-enrol" },
                loginHint = "aadhaar",
                loginId = encryptedAadhaar,
                otpSystem = "aadhaar"
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/enrollment/request/otp",
                payload,
                cancellationToken: cancellationToken);
        }

        public async Task<AbdmApiCallResult> EnrollVerifyOtpAsync(
            AbdmEnrollVerifyOtpRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.TxnId) || string.IsNullOrWhiteSpace(req.Otp))
                return ValidationError("TxnId and Otp are required.");

            var (encryptedOtp, keyErr) = await EncryptSensitiveAsync(req.Otp.Trim(), cancellationToken);
            if (keyErr != null) return keyErr;

            var otpBlock = new Dictionary<string, object?>
            {
                ["txnId"] = req.TxnId.Trim(),
                ["otpValue"] = encryptedOtp
            };

            if (!string.IsNullOrWhiteSpace(req.Mobile))
                otpBlock["mobile"] = req.Mobile.Trim();

            var payload = new
            {
                txnId = req.TxnId.Trim(),
                scope = new[] { "abha-enrol" },
                authData = new
                {
                    authMethods = new[] { "otp" },
                    otp = otpBlock
                },
                consent = new
                {
                    code = "abha-enrollment",
                    version = string.IsNullOrWhiteSpace(req.ConsentVersion) ? "1.4" : req.ConsentVersion.Trim()
                }
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/enrollment/enrol/byAadhaar",
                payload,
                cancellationToken: cancellationToken);
        }

        public async Task<AbdmApiCallResult> LoginSendOtpAsync(
            AbdmLoginSendOtpRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.LoginId))
                return ValidationError("LoginId is required.");

            var loginHint = string.IsNullOrWhiteSpace(req.LoginHint)
                ? "mobile"
                : req.LoginHint.Trim().ToLowerInvariant();

            var otpSystem = string.IsNullOrWhiteSpace(req.OtpSystem)
                ? (loginHint == "aadhaar" ? "aadhaar" : "abdm")
                : req.OtpSystem.Trim().ToLowerInvariant();

            var scope = req.Scope is { Length: > 0 }
                ? req.Scope
                : (otpSystem == "aadhaar"
                    ? new[] { "abha-login", "aadhaar-verify" }
                    : new[] { "abha-login", "mobile-verify" });

            var (encryptedLoginId, keyErr) = await EncryptSensitiveAsync(req.LoginId.Trim(), cancellationToken);
            if (keyErr != null) return keyErr;

            var payload = new
            {
                scope,
                loginHint,
                loginId = encryptedLoginId,
                otpSystem
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/profile/login/request/otp",
                payload,
                cancellationToken: cancellationToken);
        }

        public async Task<AbdmApiCallResult> LoginVerifyOtpAsync(
            AbdmLoginVerifyOtpRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.TxnId) || string.IsNullOrWhiteSpace(req.Otp))
                return ValidationError("TxnId and Otp are required.");

            var (encryptedOtp, keyErr) = await EncryptSensitiveAsync(req.Otp.Trim(), cancellationToken);
            if (keyErr != null) return keyErr;

            var scope = req.Scope is { Length: > 0 }
                ? req.Scope
                : new[] { "abha-login", "mobile-verify" };

            var payload = new
            {
                txnId = req.TxnId.Trim(),
                scope,
                authData = new
                {
                    authMethods = new[] { "otp" },
                    otp = new
                    {
                        txnId = req.TxnId.Trim(),
                        otpValue = encryptedOtp
                    }
                }
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/profile/login/verify",
                payload,
                cancellationToken: cancellationToken);
        }

        public async Task<AbdmApiCallResult> LoginSelectUserAsync(
            AbdmLoginSelectUserRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null ||
                string.IsNullOrWhiteSpace(req.AbhaNumber) ||
                string.IsNullOrWhiteSpace(req.TxnId) ||
                string.IsNullOrWhiteSpace(req.TToken))
            {
                return ValidationError("AbhaNumber, TxnId, and TToken are required.");
            }

            var headers = new Dictionary<string, string>
            {
                ["T-token"] = FormatBearerHeader(req.TToken)
            };

            var payload = new
            {
                ABHANumber = req.AbhaNumber.Trim(),
                txnId = req.TxnId.Trim()
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/profile/login/verify/user",
                payload,
                headers,
                cancellationToken);
        }

        public Task<AbdmApiCallResult> GetAbhaProfileAsync(
            string xToken,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(xToken))
                return Task.FromResult(ValidationError("X-token is required."));

            var headers = new Dictionary<string, string>
            {
                ["X-token"] = FormatBearerHeader(xToken)
            };

            return SendAbhaRequestAsync(
                HttpMethod.Get,
                "/abha/api/v3/profile/account",
                extraHeaders: headers,
                cancellationToken: cancellationToken);
        }

        public async Task<AbdmApiCallResult> SearchByMobileAsync(
            string mobile,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return ValidationError("Mobile number is required.");

            var (encryptedMobile, keyErr) = await EncryptSensitiveAsync(mobile.Trim(), cancellationToken);
            if (keyErr != null) return keyErr;

            var payload = new
            {
                scope = new[] { "search-abha" },
                mobile = encryptedMobile
            };

            return await SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/profile/account/abha/search",
                payload,
                cancellationToken: cancellationToken);
        }

        public Task<AbdmApiCallResult> SearchByAddressAsync(
            string abhaAddress,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(abhaAddress))
                return Task.FromResult(ValidationError("AbhaAddress is required (e.g. name@sbx)."));

            return SendAbhaRequestAsync(
                HttpMethod.Post,
                "/abha/api/v3/phr/web/login/abha/search",
                new { abhaAddress = abhaAddress.Trim() },
                cancellationToken: cancellationToken);
        }

        // ── Patient Master + patient_abha_links (PostgreSQL cust_conn) ─────────

        public async Task<(bool success, int statusCode, string message, object? data)> LinkPatientAbhaAsync(
            PatientAbhaLinkRequest req,
            string tenantCode,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
                return (false, 400, "tenant_code header is required.", null);
            if (req == null || req.CustId <= 0)
                return (false, 400, "Valid CustId is required.", null);
            if (string.IsNullOrWhiteSpace(req.AbhaNumber) && string.IsNullOrWhiteSpace(req.AbhaAddress))
                return (false, 400, "At least one of AbhaNumber or AbhaAddress is required.", null);

            var custConn = _configuration.GetConnectionString("cust_conn");
            if (string.IsNullOrWhiteSpace(custConn))
                return (false, 500, "ConnectionStrings:cust_conn is not configured.", null);

            var envName = _settingsMonitor.CurrentValue.ResolvedEnvironmentName;
            var abhaDigits = ExtractDigits(req.AbhaNumber);
            if (!string.IsNullOrEmpty(abhaDigits) && abhaDigits.Length != 14)
                return (false, 400, "AbhaNumber must contain 14 digits.", null);

            try
            {
                await using var db = new NpgsqlConnection(custConn);
                await db.OpenAsync(cancellationToken);

                const string checkPatientSql = @"
                    SELECT custcode
                    FROM customer_master
                    WHERE custid = @custid
                      AND tenant_code = @tenantCode
                      AND deleted = false
                    LIMIT 1;";

                var custCodeFromDb = await db.QueryFirstOrDefaultAsync<string?>(
                    checkPatientSql, new { custid = req.CustId, tenantCode });

                if (custCodeFromDb == null)
                {
                    var existsCount = await db.ExecuteScalarAsync<int>(
                        @"SELECT COUNT(1) FROM customer_master
                          WHERE custid = @custid AND tenant_code = @tenantCode AND deleted = false;",
                        new { custid = req.CustId, tenantCode });
                    if (existsCount == 0)
                        return (false, 404, $"Patient with custid {req.CustId} not found for tenant '{tenantCode}'.", null);
                }

                const string upsertSql = @"
                    INSERT INTO public.patient_abha_links (
                        tenant_code, custid, custcode, abdm_environment,
                        abha_number, abha_number_digits, abha_address, abha_status,
                        full_name, first_name, middle_name, last_name,
                        gender, date_of_birth, day_of_birth, month_of_birth, year_of_birth,
                        mobile, email, address,
                        state_code, state_name, district_code, district_name,
                        sub_district_name, town_name, village_name, ward_name,
                        pincode, profile_photo,
                        kyc_verified, verification_status, verification_type,
                        auth_methods, raw_profile_json, last_txn_id,
                        created_by, updated_by, linked_at, created_at, updated_at
                    )
                    VALUES (
                        @tenantCode, @custid, @custcode, @envName,
                        @abhaNumber, @abhaDigits, @abhaAddress, COALESCE(@abhaStatus, 'ACTIVE'),
                        @fullName, @firstName, @middleName, @lastName,
                        @gender, @dob, @dayOfBirth, @monthOfBirth, @yearOfBirth,
                        @mobile, @email, @address,
                        @stateCode, @stateName, @districtCode, @districtName,
                        @subDistrictName, @townName, @villageName, @wardName,
                        @pincode, @profilePhoto,
                        @kycVerified, @verificationStatus, @verificationType,
                        CAST(@authMethodsJson AS jsonb), CAST(@rawProfileJson AS jsonb), @lastTxnId,
                        @createdBy, @createdBy, now(), now(), now()
                    )
                    ON CONFLICT (tenant_code, custid, abdm_environment)
                    WHERE isdeleted = false
                    DO UPDATE SET
                        custcode            = COALESCE(EXCLUDED.custcode, patient_abha_links.custcode),
                        abha_number         = COALESCE(EXCLUDED.abha_number, patient_abha_links.abha_number),
                        abha_number_digits  = COALESCE(EXCLUDED.abha_number_digits, patient_abha_links.abha_number_digits),
                        abha_address        = COALESCE(EXCLUDED.abha_address, patient_abha_links.abha_address),
                        abha_status         = COALESCE(EXCLUDED.abha_status, patient_abha_links.abha_status),
                        full_name           = COALESCE(EXCLUDED.full_name, patient_abha_links.full_name),
                        first_name          = COALESCE(EXCLUDED.first_name, patient_abha_links.first_name),
                        middle_name         = COALESCE(EXCLUDED.middle_name, patient_abha_links.middle_name),
                        last_name           = COALESCE(EXCLUDED.last_name, patient_abha_links.last_name),
                        gender              = COALESCE(EXCLUDED.gender, patient_abha_links.gender),
                        date_of_birth       = COALESCE(EXCLUDED.date_of_birth, patient_abha_links.date_of_birth),
                        day_of_birth        = COALESCE(EXCLUDED.day_of_birth, patient_abha_links.day_of_birth),
                        month_of_birth      = COALESCE(EXCLUDED.month_of_birth, patient_abha_links.month_of_birth),
                        year_of_birth       = COALESCE(EXCLUDED.year_of_birth, patient_abha_links.year_of_birth),
                        mobile              = COALESCE(EXCLUDED.mobile, patient_abha_links.mobile),
                        email               = COALESCE(EXCLUDED.email, patient_abha_links.email),
                        address             = COALESCE(EXCLUDED.address, patient_abha_links.address),
                        state_code          = COALESCE(EXCLUDED.state_code, patient_abha_links.state_code),
                        state_name          = COALESCE(EXCLUDED.state_name, patient_abha_links.state_name),
                        district_code       = COALESCE(EXCLUDED.district_code, patient_abha_links.district_code),
                        district_name       = COALESCE(EXCLUDED.district_name, patient_abha_links.district_name),
                        sub_district_name   = COALESCE(EXCLUDED.sub_district_name, patient_abha_links.sub_district_name),
                        town_name           = COALESCE(EXCLUDED.town_name, patient_abha_links.town_name),
                        village_name        = COALESCE(EXCLUDED.village_name, patient_abha_links.village_name),
                        ward_name           = COALESCE(EXCLUDED.ward_name, patient_abha_links.ward_name),
                        pincode             = COALESCE(EXCLUDED.pincode, patient_abha_links.pincode),
                        profile_photo       = COALESCE(EXCLUDED.profile_photo, patient_abha_links.profile_photo),
                        kyc_verified        = EXCLUDED.kyc_verified,
                        verification_status = COALESCE(EXCLUDED.verification_status, patient_abha_links.verification_status),
                        verification_type   = COALESCE(EXCLUDED.verification_type, patient_abha_links.verification_type),
                        auth_methods        = COALESCE(EXCLUDED.auth_methods, patient_abha_links.auth_methods),
                        raw_profile_json    = COALESCE(EXCLUDED.raw_profile_json, patient_abha_links.raw_profile_json),
                        last_txn_id         = COALESCE(EXCLUDED.last_txn_id, patient_abha_links.last_txn_id),
                        updated_by          = EXCLUDED.updated_by,
                        linked_at           = now(),
                        updated_at          = now()
                    RETURNING id, custid, abha_number, abha_address, abdm_environment, kyc_verified, linked_at;";

                var saved = await db.QueryFirstAsync<dynamic>(upsertSql, new
                {
                    tenantCode = tenantCode.Trim(),
                    custid = req.CustId,
                    custcode = string.IsNullOrWhiteSpace(req.CustCode) ? custCodeFromDb : req.CustCode.Trim(),
                    envName,
                    abhaNumber = NullIfEmpty(req.AbhaNumber),
                    abhaDigits = string.IsNullOrEmpty(abhaDigits) ? null : abhaDigits,
                    abhaAddress = NullIfEmpty(req.AbhaAddress),
                    abhaStatus = NullIfEmpty(req.AbhaStatus),
                    fullName = NullIfEmpty(req.FullName),
                    firstName = NullIfEmpty(req.FirstName),
                    middleName = NullIfEmpty(req.MiddleName),
                    lastName = NullIfEmpty(req.LastName),
                    gender = NullIfEmpty(req.Gender),
                    dob = req.DateOfBirth?.Date,
                    dayOfBirth = NullIfEmpty(req.DayOfBirth),
                    monthOfBirth = NullIfEmpty(req.MonthOfBirth),
                    yearOfBirth = NullIfEmpty(req.YearOfBirth),
                    mobile = NullIfEmpty(req.Mobile),
                    email = NullIfEmpty(req.Email),
                    address = NullIfEmpty(req.Address),
                    stateCode = NullIfEmpty(req.StateCode),
                    stateName = NullIfEmpty(req.StateName),
                    districtCode = NullIfEmpty(req.DistrictCode),
                    districtName = NullIfEmpty(req.DistrictName),
                    subDistrictName = NullIfEmpty(req.SubDistrictName),
                    townName = NullIfEmpty(req.TownName),
                    villageName = NullIfEmpty(req.VillageName),
                    wardName = NullIfEmpty(req.WardName),
                    pincode = NullIfEmpty(req.Pincode),
                    profilePhoto = NullIfEmpty(req.ProfilePhoto),
                    kycVerified = req.KycVerified,
                    verificationStatus = NullIfEmpty(req.VerificationStatus),
                    verificationType = NullIfEmpty(req.VerificationType),
                    authMethodsJson = req.AuthMethods is { Length: > 0 } ? JsonSerializer.Serialize(req.AuthMethods) : null,
                    rawProfileJson = req.RawProfileJson.HasValue ? req.RawProfileJson.Value.GetRawText() : null,
                    lastTxnId = NullIfEmpty(req.LastTxnId),
                    createdBy = req.CreatedBy
                });

                return (true, 200, "Patient ABHA link saved successfully.", saved);
            }
            catch (PostgresException pgEx) when (pgEx.SqlState == "42P01")
            {
                return (false, 500, "Table 'public.patient_abha_links' does not exist in cust_conn. Run the CREATE TABLE script first.", null);
            }
            catch (PostgresException pgEx) when (pgEx.SqlState == "23505")
            {
                return (false, 409, "This ABHA Number is already linked to another patient in this tenant.", null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error linking patient ABHA for custid {CustId}", req.CustId);
                return (false, 500, ex.Message, null);
            }
        }

        public async Task<(bool success, int statusCode, string message, List<PatientWithAbhaSearchResult> data)> SearchPatientsWithAbhaAsync(
            string tenantCode,
            decimal? custid,
            string? mobile,
            string? name,
            string? abhaNumber,
            string? abhaAddress,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
                return (false, 400, "tenant_code header is required.", new());

            if (!custid.HasValue &&
                string.IsNullOrWhiteSpace(mobile) &&
                string.IsNullOrWhiteSpace(name) &&
                string.IsNullOrWhiteSpace(abhaNumber) &&
                string.IsNullOrWhiteSpace(abhaAddress))
            {
                return (false, 400, "Provide at least one filter: custid, mobile, name, abhaNumber, or abhaAddress.", new());
            }

            var custConn = _configuration.GetConnectionString("cust_conn");
            if (string.IsNullOrWhiteSpace(custConn))
                return (false, 500, "ConnectionStrings:cust_conn is not configured.", new());

            var envName = _settingsMonitor.CurrentValue.ResolvedEnvironmentName;
            var abhaDigits = ExtractDigits(abhaNumber);

            try
            {
                await using var db = new NpgsqlConnection(custConn);
                await db.OpenAsync(cancellationToken);

                const string sql = @"
                    SELECT
                        cm.custid,
                        cm.custcode,
                        cm.name AS patient_name,
                        cm.mobile,
                        cm.gender,
                        cm.dateofbirth,
                        cm.email,
                        cm.tenant_code,
                        pal.id AS abha_link_id,
                        pal.abha_number,
                        pal.abha_address,
                        pal.abha_status,
                        pal.kyc_verified,
                        pal.verification_type,
                        pal.hip_linked,
                        pal.linked_at
                    FROM customer_master cm
                    LEFT JOIN public.patient_abha_links pal
                        ON pal.custid = cm.custid
                       AND pal.tenant_code = cm.tenant_code
                       AND pal.abdm_environment = @envName
                       AND pal.isdeleted = false
                    WHERE cm.deleted = false
                      AND cm.tenant_code = @tenantCode
                      AND (@custid IS NULL OR cm.custid = @custid)
                      AND (@mobile IS NULL OR cm.mobile = @mobile OR pal.mobile = @mobile)
                      AND (@namePattern IS NULL OR LOWER(cm.name) LIKE LOWER(@namePattern))
                      AND (@abhaDigits IS NULL OR pal.abha_number_digits = @abhaDigits)
                      AND (@abhaAddress IS NULL OR LOWER(pal.abha_address) = LOWER(@abhaAddress))
                    ORDER BY cm.custid DESC
                    LIMIT 50;";

                var rows = await db.QueryAsync<PatientWithAbhaSearchResult>(sql, new
                {
                    envName,
                    tenantCode = tenantCode.Trim(),
                    custid,
                    mobile = NullIfEmpty(mobile),
                    namePattern = string.IsNullOrWhiteSpace(name) ? null : $"%{name.Trim()}%",
                    abhaDigits = string.IsNullOrEmpty(abhaDigits) ? null : abhaDigits,
                    abhaAddress = NullIfEmpty(abhaAddress)
                });

                return (true, 200, "Success", rows.ToList());
            }
            catch (PostgresException pgEx) when (pgEx.SqlState == "42P01")
            {
                return (false, 500, "Table 'public.patient_abha_links' does not exist in cust_conn. Run the CREATE TABLE script first.", new());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error searching patients with ABHA for tenant {Tenant}", tenantCode);
                return (false, 500, ex.Message, new());
            }
        }

        // ── Milestone 1: Scan & Share (OPD Counter QR Flow) ────────────────────

        public object GetScanShareQrData(string? counterId)
        {
            var settings = _settingsMonitor.CurrentValue;
            var profile = settings.GetActiveProfile();
            var resolvedCounter = string.IsNullOrWhiteSpace(counterId) ? "1" : counterId.Trim();

            var qrPayload = new
            {
                hipId = profile.FacilityId,
                code = resolvedCounter
            };

            return new
            {
                environment = settings.ResolvedEnvironmentName,
                hipIdConfigured = !string.IsNullOrWhiteSpace(profile.FacilityId),
                qrJson = JsonSerializer.Serialize(qrPayload),
                qrPayload,
                note = string.IsNullOrWhiteSpace(profile.FacilityId)
                    ? "Set AbdmSettings:Sandbox:FacilityId (HFR Facility ID) in appsettings.json before using in ABDM Scan & Share."
                    : "Encode qrJson into a QR code at the OPD counter."
            };
        }

        public async Task<AbdmApiCallResult> SendScanShareOnShareAsync(
            AbdmScanShareOnShareRequest req,
            CancellationToken cancellationToken = default)
        {
            if (req == null ||
                string.IsNullOrWhiteSpace(req.RequestId) ||
                string.IsNullOrWhiteSpace(req.AbhaAddress) ||
                string.IsNullOrWhiteSpace(req.TokenNumber))
            {
                return ValidationError("RequestId, AbhaAddress, and TokenNumber are required.");
            }

            var profile = _settingsMonitor.CurrentValue.GetActiveProfile();
            var headers = new Dictionary<string, string>();
            if (!string.IsNullOrWhiteSpace(profile.FacilityId))
                headers["X-HIP-ID"] = profile.FacilityId.Trim();

            var status = string.IsNullOrWhiteSpace(req.Status) ? "SUCCESS" : req.Status.Trim().ToUpperInvariant();
            object payload = string.IsNullOrWhiteSpace(req.ErrorCode)
                ? new
                {
                    acknowledgement = new
                    {
                        status,
                        abhaAddress = req.AbhaAddress.Trim(),
                        profile = new
                        {
                            context = string.IsNullOrWhiteSpace(req.Context) ? "1" : req.Context.Trim(),
                            tokenNumber = req.TokenNumber.Trim(),
                            expiry = req.ExpirySeconds > 0 ? req.ExpirySeconds : 180
                        }
                    },
                    response = new
                    {
                        requestId = req.RequestId.Trim()
                    }
                }
                : new
                {
                    acknowledgement = new
                    {
                        status,
                        abhaAddress = req.AbhaAddress.Trim(),
                        profile = new
                        {
                            context = string.IsNullOrWhiteSpace(req.Context) ? "1" : req.Context.Trim(),
                            tokenNumber = req.TokenNumber.Trim(),
                            expiry = req.ExpirySeconds > 0 ? req.ExpirySeconds : 180
                        }
                    },
                    error = new
                    {
                        code = req.ErrorCode.Trim(),
                        message = req.ErrorMessage ?? "Error processing scan and share request."
                    },
                    response = new
                    {
                        requestId = req.RequestId.Trim()
                    }
                };

            return await SendGatewayRequestAsync(
                HttpMethod.Post,
                "/api/hiecm/patient-share/v3/on-share",
                payload,
                headers,
                cancellationToken);
        }

        public List<AbdmCallbackLogEntry> GetRecentCallbacks()
        {
            lock (CallbackLock)
            {
                return _cache.TryGetValue(RecentCallbacksCacheKey, out List<AbdmCallbackLogEntry>? list) && list != null
                    ? list.ToList()
                    : new List<AbdmCallbackLogEntry>();
            }
        }

        // ── Shared Gateway / ABHA HTTP Helpers ─────────────────────────────────

        public Task<AbdmApiCallResult> SendGatewayRequestAsync(
            HttpMethod method,
            string path,
            object? payload = null,
            Dictionary<string, string>? extraHeaders = null,
            CancellationToken cancellationToken = default)
        {
            var profile = _settingsMonitor.CurrentValue.GetActiveProfile();
            return SendAuthenticatedRequestAsync(
                AbdmTokenService.GatewayClientName,
                profile.GatewayBaseUrl,
                method,
                path,
                payload,
                extraHeaders,
                cancellationToken);
        }

        public Task<AbdmApiCallResult> SendAbhaRequestAsync(
            HttpMethod method,
            string path,
            object? payload = null,
            Dictionary<string, string>? extraHeaders = null,
            CancellationToken cancellationToken = default)
        {
            var profile = _settingsMonitor.CurrentValue.GetActiveProfile();
            return SendAuthenticatedRequestAsync(
                AbdmTokenService.AbhaClientName,
                profile.AbhaBaseUrl,
                method,
                path,
                payload,
                extraHeaders,
                cancellationToken);
        }

        public void LogCallback(string callbackPath, string? requestId, string? cmId, string? hipId, string rawBody)
        {
            _logger.LogInformation(
                "ABDM Callback received | Path: {Path} | RequestId: {RequestId} | X-CM-ID: {CmId} | X-HIP-ID: {HipId} | Payload: {Payload}",
                callbackPath,
                requestId ?? "-",
                cmId ?? "-",
                hipId ?? "-",
                rawBody);

            lock (CallbackLock)
            {
                var list = _cache.TryGetValue(RecentCallbacksCacheKey, out List<AbdmCallbackLogEntry>? existing) && existing != null
                    ? existing
                    : new List<AbdmCallbackLogEntry>();

                list.Insert(0, new AbdmCallbackLogEntry
                {
                    ReceivedAtUtc = DateTime.UtcNow,
                    Path = callbackPath,
                    RequestId = requestId,
                    CmId = cmId,
                    HipId = hipId,
                    RawBody = rawBody
                });

                if (list.Count > 50)
                    list.RemoveRange(50, list.Count - 50);

                _cache.Set(RecentCallbacksCacheKey, list, TimeSpan.FromHours(12));
            }
        }

        private static string? NullIfEmpty(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string ExtractDigits(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return new string(value.Where(char.IsDigit).ToArray());
        }

        private async Task<(string? encrypted, AbdmApiCallResult? error)> EncryptSensitiveAsync(
            string plainText,
            CancellationToken cancellationToken)
        {
            var certResult = await GetPublicCertificateAsync(false, cancellationToken);
            if (!certResult.Success || !certResult.Data.HasValue)
                return (null, certResult);

            var cert = JsonSerializer.Deserialize<AbdmPublicCertificateResponse>(
                certResult.Data.Value.GetRawText(), JsonOptions);

            if (cert == null || string.IsNullOrWhiteSpace(cert.PublicKey))
            {
                return (null, new AbdmApiCallResult
                {
                    Success = false,
                    StatusCode = 502,
                    Environment = _settingsMonitor.CurrentValue.ResolvedEnvironmentName,
                    RequestId = certResult.RequestId,
                    Timestamp = certResult.Timestamp,
                    ErrorMessage = "ABDM public certificate response did not include 'publicKey'."
                });
            }

            try
            {
                return (EncryptWithRsaOaepSha1(plainText, cert.PublicKey), null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to encrypt ABDM payload using public certificate.");
                return (null, new AbdmApiCallResult
                {
                    Success = false,
                    StatusCode = 500,
                    Environment = _settingsMonitor.CurrentValue.ResolvedEnvironmentName,
                    ErrorMessage = $"RSA encryption failed: {ex.Message}"
                });
            }
        }

        private static string EncryptWithRsaOaepSha1(string plainText, string publicKeyContent)
        {
            var cleaned = publicKeyContent
                .Replace("-----BEGIN PUBLIC KEY-----", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("-----END PUBLIC KEY-----", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("-----BEGIN CERTIFICATE-----", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("-----END CERTIFICATE-----", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("\r", string.Empty)
                .Replace("\n", string.Empty)
                .Trim();

            var keyBytes = Convert.FromBase64String(cleaned);
            var plainBytes = Encoding.UTF8.GetBytes(plainText);

            using var rsa = RSA.Create();
            try
            {
                rsa.ImportSubjectPublicKeyInfo(keyBytes, out _);
                return Convert.ToBase64String(rsa.Encrypt(plainBytes, RSAEncryptionPadding.OaepSHA1));
            }
            catch (CryptographicException)
            {
                using var cert = X509CertificateLoader.LoadCertificate(keyBytes);
                using var certRsa = cert.GetRSAPublicKey()
                    ?? throw new InvalidOperationException("Certificate does not contain an RSA public key.");
                return Convert.ToBase64String(certRsa.Encrypt(plainBytes, RSAEncryptionPadding.OaepSHA1));
            }
        }

        private async Task<AbdmApiCallResult> SendAuthenticatedRequestAsync(
            string clientName,
            string baseUrl,
            HttpMethod method,
            string path,
            object? payload,
            Dictionary<string, string>? extraHeaders,
            CancellationToken cancellationToken)
        {
            var settings = _settingsMonitor.CurrentValue;
            var profile = settings.GetActiveProfile();
            var envName = settings.ResolvedEnvironmentName;

            var tokenResult = await _tokenService.GetAccessTokenAsync(false, cancellationToken);
            if (!tokenResult.Success || string.IsNullOrWhiteSpace(tokenResult.AccessToken))
            {
                return new AbdmApiCallResult
                {
                    Success = false,
                    StatusCode = tokenResult.StatusCode ?? 400,
                    Environment = envName,
                    RequestId = tokenResult.RequestId,
                    Timestamp = tokenResult.Timestamp,
                    ErrorMessage = tokenResult.ErrorMessage ?? "Unable to obtain ABDM access token.",
                    RawBody = tokenResult.RawResponse
                };
            }

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                return ValidationError($"Base URL is not configured for {clientName} in AbdmSettings:{envName}.");
            }

            var requestId = AbdmTokenService.CreateRequestId();
            var timestamp = AbdmTokenService.CreateUtcTimestamp();
            var targetUri = AbdmTokenService.BuildTargetUri(baseUrl, path);

            using var request = new HttpRequestMessage(method, targetUri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenResult.AccessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("REQUEST-ID", requestId);
            request.Headers.Add("TIMESTAMP", timestamp);
            request.Headers.Add("X-CM-ID", profile.XCmId);

            if (extraHeaders != null)
            {
                foreach (var kv in extraHeaders)
                {
                    request.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                }
            }

            if (payload != null)
            {
                request.Content = new StringContent(
                    JsonSerializer.Serialize(payload, JsonOptions),
                    Encoding.UTF8,
                    "application/json");
            }

            try
            {
                var client = _httpClientFactory.CreateClient(clientName);
                client.Timeout = TimeSpan.FromSeconds(Math.Max(5, settings.TimeoutSeconds));

                using var response = await client.SendAsync(request, cancellationToken);
                var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

                return new AbdmApiCallResult
                {
                    Success = response.IsSuccessStatusCode,
                    StatusCode = (int)response.StatusCode,
                    Environment = envName,
                    RequestId = requestId,
                    Timestamp = timestamp,
                    Data = TryParseJson(rawBody),
                    RawBody = string.IsNullOrWhiteSpace(rawBody) ? null : rawBody,
                    ErrorMessage = response.IsSuccessStatusCode
                        ? null
                        : $"ABDM API returned HTTP {(int)response.StatusCode}."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ABDM request failed for {Uri}. RequestId: {RequestId}", targetUri, requestId);
                return new AbdmApiCallResult
                {
                    Success = false,
                    StatusCode = 500,
                    Environment = envName,
                    RequestId = requestId,
                    Timestamp = timestamp,
                    ErrorMessage = ex.Message
                };
            }
        }

        private AbdmApiCallResult ValidationError(string message) => new()
        {
            Success = false,
            StatusCode = 400,
            Environment = _settingsMonitor.CurrentValue.ResolvedEnvironmentName,
            ErrorMessage = message
        };

        private static string FormatBearerHeader(string rawToken)
        {
            var trimmed = rawToken.Trim();
            return trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : $"Bearer {trimmed}";
        }

        private static JsonElement? TryParseJson(string? rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody)) return null;
            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                return doc.RootElement.Clone();
            }
            catch
            {
                return null;
            }
        }

        private static string MaskValue(string? value, int visiblePrefix = 4, int visibleSuffix = 3)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var trimmed = value.Trim();
            if (trimmed.Length <= visiblePrefix + visibleSuffix)
                return new string('*', trimmed.Length);

            return string.Concat(
                trimmed.AsSpan(0, visiblePrefix),
                new string('*', Math.Min(8, trimmed.Length - visiblePrefix - visibleSuffix)),
                trimmed.AsSpan(trimmed.Length - visibleSuffix));
        }
    }
}
