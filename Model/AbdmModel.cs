using System.Text.Json;
using System.Text.Json.Serialization;

namespace medico_backend.Model
{
    /// <summary>
    /// Root ABDM configuration bound from the "AbdmSettings" section in appsettings.json.
    /// Supports switching between Sandbox and Production via ActiveEnvironment.
    /// </summary>
    public class AbdmSettings
    {
        public bool Enabled { get; set; } = true;
        public string ActiveEnvironment { get; set; } = "Sandbox";
        public int TokenExpiryBufferSeconds { get; set; } = 60;
        public int TimeoutSeconds { get; set; } = 30;
        public AbdmEnvironmentSettings Sandbox { get; set; } = new();
        public AbdmEnvironmentSettings Production { get; set; } = new();

        public bool IsProduction =>
            string.Equals(ActiveEnvironment?.Trim(), "Production", StringComparison.OrdinalIgnoreCase);

        public string ResolvedEnvironmentName => IsProduction ? "Production" : "Sandbox";

        public AbdmEnvironmentSettings GetActiveProfile() => IsProduction ? Production : Sandbox;
    }

    /// <summary>
    /// Environment-specific ABDM credentials and base endpoints.
    /// </summary>
    public class AbdmEnvironmentSettings
    {
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string GrantType { get; set; } = "client_credentials";
        public string XCmId { get; set; } = "sbx";
        public string GatewayBaseUrl { get; set; } = "https://dev.abdm.gov.in";
        public string AbhaBaseUrl { get; set; } = "https://abhasbx.abdm.gov.in";
        public string SessionPath { get; set; } = "/api/hiecm/gateway/v3/sessions";
        public string BridgeUrlPath { get; set; } = "/api/hiecm/gateway/v3/bridge/url";
        public string BridgeId { get; set; } = string.Empty;
        public string FacilityId { get; set; } = string.Empty;
        public string CallbackBaseUrl { get; set; } = string.Empty;
    }

    public class AbdmSessionRequest
    {
        [JsonPropertyName("clientId")]
        public string ClientId { get; set; } = string.Empty;

        [JsonPropertyName("clientSecret")]
        public string ClientSecret { get; set; } = string.Empty;

        [JsonPropertyName("grantType")]
        public string GrantType { get; set; } = "client_credentials";
    }

    public class AbdmSessionResponse
    {
        [JsonPropertyName("accessToken")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("expiresIn")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("refreshExpiresIn")]
        public int RefreshExpiresIn { get; set; }

        [JsonPropertyName("refreshToken")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("tokenType")]
        public string? TokenType { get; set; }
    }

    public class AbdmTokenResult
    {
        public bool Success { get; set; }
        public string Environment { get; set; } = "Sandbox";
        public string? AccessToken { get; set; }
        public string? TokenType { get; set; }
        public int ExpiresIn { get; set; }
        public bool FromCache { get; set; }
        public string RequestId { get; set; } = string.Empty;
        public string Timestamp { get; set; } = string.Empty;
        public int? StatusCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string? RawResponse { get; set; }
    }

    public class AbdmConfigStatusResponse
    {
        public bool Enabled { get; set; }
        public string ActiveEnvironment { get; set; } = "Sandbox";
        public string XCmId { get; set; } = string.Empty;
        public string GatewayBaseUrl { get; set; } = string.Empty;
        public string AbhaBaseUrl { get; set; } = string.Empty;
        public string SessionPath { get; set; } = string.Empty;
        public string BridgeUrlPath { get; set; } = string.Empty;
        public bool HasClientId { get; set; }
        public bool HasClientSecret { get; set; }
        public string MaskedClientId { get; set; } = string.Empty;
        public string BridgeId { get; set; } = string.Empty;
        public string FacilityId { get; set; } = string.Empty;
        public string CallbackBaseUrl { get; set; } = string.Empty;
    }

    public class AbdmRegisterBridgeUrlRequest
    {
        public string? Url { get; set; }
    }

    public class AbdmApiCallResult
    {
        public bool Success { get; set; }
        public int StatusCode { get; set; }
        public string RequestId { get; set; } = string.Empty;
        public string Timestamp { get; set; } = string.Empty;
        public string Environment { get; set; } = "Sandbox";
        public JsonElement? Data { get; set; }
        public string? RawBody { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class AbdmPublicCertificateResponse
    {
        [JsonPropertyName("publicKey")]
        public string? PublicKey { get; set; }

        [JsonPropertyName("encryptionAlgorithm")]
        public string? EncryptionAlgorithm { get; set; }
    }

    public class AbdmEnrollSendOtpRequest
    {
        public string Aadhaar { get; set; } = string.Empty;
        public string? TxnId { get; set; }
    }

    public class AbdmEnrollVerifyOtpRequest
    {
        public string TxnId { get; set; } = string.Empty;
        public string Otp { get; set; } = string.Empty;
        public string? Mobile { get; set; }
        public string ConsentVersion { get; set; } = "1.4";
    }

    public class AbdmLoginSendOtpRequest
    {
        /// <summary>
        /// "mobile", "abha-number", or "aadhaar".
        /// </summary>
        public string LoginHint { get; set; } = "mobile";

        /// <summary>
        /// Plain mobile number, ABHA number, or Aadhaar number (encrypted server-side).
        /// </summary>
        public string LoginId { get; set; } = string.Empty;

        /// <summary>
        /// "abdm" or "aadhaar". Defaults to "aadhaar" when LoginHint is "aadhaar", otherwise "abdm".
        /// </summary>
        public string? OtpSystem { get; set; }

        public string[]? Scope { get; set; }
    }

    public class AbdmLoginVerifyOtpRequest
    {
        public string TxnId { get; set; } = string.Empty;
        public string Otp { get; set; } = string.Empty;
        public string[]? Scope { get; set; }
    }

    public class AbdmLoginSelectUserRequest
    {
        [JsonPropertyName("ABHANumber")]
        public string AbhaNumber { get; set; } = string.Empty;

        public string TxnId { get; set; } = string.Empty;
        public string TToken { get; set; } = string.Empty;
    }

    public class AbdmSearchByMobileRequest
    {
        public string Mobile { get; set; } = string.Empty;
    }

    public class AbdmSearchByAddressRequest
    {
        public string AbhaAddress { get; set; } = string.Empty;
    }

    public class PatientAbhaLinkRequest
    {
        public decimal CustId { get; set; }
        public string? CustCode { get; set; }
        public string? AbhaNumber { get; set; }
        public string? AbhaAddress { get; set; }
        public string? AbhaStatus { get; set; }
        public string? FullName { get; set; }
        public string? FirstName { get; set; }
        public string? MiddleName { get; set; }
        public string? LastName { get; set; }
        public string? Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string? DayOfBirth { get; set; }
        public string? MonthOfBirth { get; set; }
        public string? YearOfBirth { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? StateCode { get; set; }
        public string? StateName { get; set; }
        public string? DistrictCode { get; set; }
        public string? DistrictName { get; set; }
        public string? SubDistrictName { get; set; }
        public string? TownName { get; set; }
        public string? VillageName { get; set; }
        public string? WardName { get; set; }
        public string? Pincode { get; set; }
        public string? ProfilePhoto { get; set; }
        public bool KycVerified { get; set; }
        public string? VerificationStatus { get; set; }
        public string? VerificationType { get; set; }
        public string[]? AuthMethods { get; set; }
        public JsonElement? RawProfileJson { get; set; }
        public string? LastTxnId { get; set; }
        public int? CreatedBy { get; set; }
    }

    public class PatientWithAbhaSearchResult
    {
        public decimal custid { get; set; }
        public string? custcode { get; set; }
        public string? patient_name { get; set; }
        public string? mobile { get; set; }
        public string? gender { get; set; }
        public DateTime? dateofbirth { get; set; }
        public string? email { get; set; }
        public string? tenant_code { get; set; }
        public Guid? abha_link_id { get; set; }
        public string? abha_number { get; set; }
        public string? abha_address { get; set; }
        public string? abha_status { get; set; }
        public bool? kyc_verified { get; set; }
        public string? verification_type { get; set; }
        public bool? hip_linked { get; set; }
        public DateTime? linked_at { get; set; }
        public bool has_abha_link => abha_link_id.HasValue;
    }

    public class AbdmScanShareOnShareRequest
    {
        public string RequestId { get; set; } = string.Empty;
        public string AbhaAddress { get; set; } = string.Empty;
        public string Context { get; set; } = "1";
        public string TokenNumber { get; set; } = string.Empty;
        public int ExpirySeconds { get; set; } = 180;
        public string? Status { get; set; } = "SUCCESS";
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class AbdmCallbackLogEntry
    {
        public DateTime ReceivedAtUtc { get; set; }
        public string Path { get; set; } = string.Empty;
        public string? RequestId { get; set; }
        public string? CmId { get; set; }
        public string? HipId { get; set; }
        public string RawBody { get; set; } = string.Empty;
    }
}
