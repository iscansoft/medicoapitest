using System.Text;
using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Route("api/abdm")]
    [ApiController]
    public class AbdmController : ControllerBase
    {
        private readonly AbdmClass _abdm;

        public AbdmController(AbdmClass abdm)
        {
            _abdm = abdm;
        }

        private IActionResult FromAbdmResult(AbdmApiCallResult result)
        {
            if (!result.Success)
                return StatusCode(result.StatusCode == 0 ? 400 : result.StatusCode, result);

            return Ok(result);
        }

        /// <summary>
        /// Returns active ABDM configuration status (Sandbox/Production) without exposing secrets.
        /// </summary>
        [HttpGet("status")]
        public IActionResult GetStatus()
        {
            return Ok(_abdm.GetStatus());
        }

        /// <summary>
        /// Tests ABDM Gateway session token generation using active appsettings credentials.
        /// </summary>
        [HttpPost("auth/test-token")]
        public async Task<IActionResult> TestToken(
            [FromQuery] bool forceRefresh = false,
            CancellationToken cancellationToken = default)
        {
            var result = await _abdm.TestTokenAsync(forceRefresh, cancellationToken);
            if (!result.Success)
                return StatusCode(result.StatusCode ?? 400, result);

            return Ok(result);
        }

        /// <summary>
        /// Registers or updates the Bridge callback URL with the ABDM Gateway.
        /// </summary>
        [HttpPost("bridge/register-url")]
        public async Task<IActionResult> RegisterBridgeUrl(
            [FromBody] AbdmRegisterBridgeUrlRequest? request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.RegisterBridgeUrlAsync(request?.Url, cancellationToken));
        }

        // ── Milestone 1 (ABHA V3) ──────────────────────────────────────────────

        /// <summary>
        /// Fetches ABDM ABHA RSA public certificate used for encrypting Aadhaar/Mobile/OTP.
        /// </summary>
        [HttpGet("abha/certificate")]
        public async Task<IActionResult> GetPublicCertificate(
            [FromQuery] bool forceRefresh = false,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.GetPublicCertificateAsync(forceRefresh, cancellationToken));
        }

        /// <summary>
        /// Sends Aadhaar OTP for new ABHA enrollment (backend RSA-encrypts Aadhaar automatically).
        /// </summary>
        [HttpPost("abha/enroll/send-otp")]
        public async Task<IActionResult> EnrollSendOtp(
            [FromBody] AbdmEnrollSendOtpRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.EnrollSendOtpAsync(request, cancellationToken));
        }

        /// <summary>
        /// Verifies Aadhaar OTP and creates an ABHA account.
        /// </summary>
        [HttpPost("abha/enroll/verify-otp")]
        public async Task<IActionResult> EnrollVerifyOtp(
            [FromBody] AbdmEnrollVerifyOtpRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.EnrollVerifyOtpAsync(request, cancellationToken));
        }

        /// <summary>
        /// Sends login OTP for existing ABHA verification (mobile, abha-number, or aadhaar).
        /// </summary>
        [HttpPost("abha/login/send-otp")]
        public async Task<IActionResult> LoginSendOtp(
            [FromBody] AbdmLoginSendOtpRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.LoginSendOtpAsync(request, cancellationToken));
        }

        /// <summary>
        /// Verifies login OTP and returns ABHA accounts / X-token or T-token.
        /// </summary>
        [HttpPost("abha/login/verify-otp")]
        public async Task<IActionResult> LoginVerifyOtp(
            [FromBody] AbdmLoginVerifyOtpRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.LoginVerifyOtpAsync(request, cancellationToken));
        }

        /// <summary>
        /// Selects a specific ABHA number when multiple accounts are linked to a mobile number.
        /// </summary>
        [HttpPost("abha/login/verify-user")]
        public async Task<IActionResult> LoginVerifyUser(
            [FromBody] AbdmLoginSelectUserRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.LoginSelectUserAsync(request, cancellationToken));
        }

        /// <summary>
        /// Fetches the verified ABHA user profile using the X-token header or xToken query parameter.
        /// </summary>
        [HttpGet("abha/profile")]
        public async Task<IActionResult> GetProfile(
            [FromHeader(Name = "X-token")] string? xTokenHeader,
            [FromQuery] string? xToken,
            CancellationToken cancellationToken = default)
        {
            var token = !string.IsNullOrWhiteSpace(xTokenHeader) ? xTokenHeader : xToken;
            return FromAbdmResult(await _abdm.GetAbhaProfileAsync(token ?? string.Empty, cancellationToken));
        }

        /// <summary>
        /// Checks if ABHA accounts exist for a mobile number without sending an OTP.
        /// </summary>
        [HttpPost("abha/search-by-mobile")]
        public async Task<IActionResult> SearchByMobile(
            [FromBody] AbdmSearchByMobileRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.SearchByMobileAsync(request?.Mobile ?? string.Empty, cancellationToken));
        }

        /// <summary>
        /// Checks if an ABHA address (e.g. name@sbx) exists and returns supported auth methods.
        /// </summary>
        [HttpPost("abha/search-by-address")]
        public async Task<IActionResult> SearchByAddress(
            [FromBody] AbdmSearchByAddressRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.SearchByAddressAsync(request?.AbhaAddress ?? string.Empty, cancellationToken));
        }

        // ── Patient Master + patient_abha_links ────────────────────────────────

        /// <summary>
        /// Saves or updates verified ABHA details in public.patient_abha_links for a customer_master patient.
        /// </summary>
        [HttpPost("patient/link")]
        public async Task<IActionResult> LinkPatient(
            [FromBody] PatientAbhaLinkRequest request,
            CancellationToken cancellationToken = default)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var (success, statusCode, message, data) = await _abdm.LinkPatientAbhaAsync(request, tenant, cancellationToken);
            if (!success)
                return StatusCode(statusCode, new { success = false, message });

            return Ok(new { success = true, message, data });
        }

        /// <summary>
        /// Searches Medico patients (customer_master) joined with their ABHA link status (patient_abha_links).
        /// </summary>
        [HttpGet("patient/search")]
        public async Task<IActionResult> SearchPatients(
            [FromQuery] decimal? custid,
            [FromQuery] string? mobile,
            [FromQuery] string? name,
            [FromQuery] string? abhaNumber,
            [FromQuery] string? abhaAddress,
            CancellationToken cancellationToken = default)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var (success, statusCode, message, data) = await _abdm.SearchPatientsWithAbhaAsync(
                tenant, custid, mobile, name, abhaNumber, abhaAddress, cancellationToken);

            if (!success)
                return StatusCode(statusCode, new { success = false, message });

            return Ok(new { success = true, count = data.Count, data });
        }

        // ── Scan & Share (OPD Counter QR Flow) ─────────────────────────────────

        /// <summary>
        /// Returns the QR JSON payload to display at the OPD registration counter for Scan &amp; Share.
        /// </summary>
        [HttpGet("scan-share/qr-data")]
        public IActionResult GetScanShareQrData([FromQuery] string? counterId = "1")
        {
            return Ok(_abdm.GetScanShareQrData(counterId));
        }

        /// <summary>
        /// Sends OPD token acknowledgement back to ABDM Gateway for an incoming Scan &amp; Share request.
        /// </summary>
        [HttpPost("scan-share/on-share")]
        public async Task<IActionResult> SendScanShareOnShare(
            [FromBody] AbdmScanShareOnShareRequest request,
            CancellationToken cancellationToken = default)
        {
            return FromAbdmResult(await _abdm.SendScanShareOnShareAsync(request, cancellationToken));
        }

        /// <summary>
        /// Returns the most recent callbacks received from ABDM (including Scan &amp; Share pushes) for Sandbox debugging.
        /// </summary>
        [HttpGet("callback/recent")]
        public IActionResult GetRecentCallbacks()
        {
            var logs = _abdm.GetRecentCallbacks();
            return Ok(new { count = logs.Count, data = logs });
        }

        /// <summary>
        /// Receives asynchronous callbacks/webhooks from the ABDM Gateway (Sandbox &amp; Production).
        /// </summary>
        [AllowAnonymous]
        [HttpPost("callback/{**callbackPath}")]
        public async Task<IActionResult> ReceiveCallback(string? callbackPath)
        {
            Request.EnableBuffering();
            using var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true);
            var rawBody = await reader.ReadToEndAsync();
            Request.Body.Position = 0;

            var requestId = Request.Headers["REQUEST-ID"].FirstOrDefault();
            var cmId = Request.Headers["X-CM-ID"].FirstOrDefault();
            var hipId = Request.Headers["X-HIP-ID"].FirstOrDefault();

            _abdm.LogCallback(callbackPath ?? string.Empty, requestId, cmId, hipId, rawBody);

            return Accepted(new
            {
                status = "Accepted",
                path = callbackPath ?? string.Empty,
                requestId
            });
        }
    }
}
