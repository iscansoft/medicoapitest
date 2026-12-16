using medico_backend.Class;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    
    [ApiController]
    [Route("api/[controller]")]
    public class UserCollectionSummaryController : ControllerBase
    {
        private readonly UserCollectionSummaryClass _cls;

        public UserCollectionSummaryController(UserCollectionSummaryClass cls)
        {
            _cls = cls;
        }

        private string? GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault()?.Trim()
            ?? Request.Headers["tenantcode"].FirstOrDefault()?.Trim()
            ?? Request.Query["tenant_code"].FirstOrDefault()?.Trim()
            ?? Request.Query["tenantcode"].FirstOrDefault()?.Trim()
            ?? User.FindFirst("tenant_code")?.Value?.Trim()
            ?? User.FindFirst("TenantCode")?.Value?.Trim();

        [HttpGet("summary")]
        [HttpGet("get")]
        public async Task<IActionResult> GetSummary(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] int? cntcode = null,
            [FromQuery] int? usercode = null)
        {
            var tenantCode = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenantCode))
                return BadRequest(new { status = "Failed", message = "tenant_code header, claim, or query parameter is required" });

            var from = (fromdate ?? from_date ?? DateTime.Today).Date;
            var to = (todate ?? to_date ?? DateTime.Today).Date;

            var result = await _cls.GetUserCollectionSummary(tenantCode, from, to, bhcode, cntcode, usercode);
            return Ok(new { status = "Success", data = result });
        }

        [HttpGet("shift-summary")]
        [HttpGet("shift-wise")]
        public async Task<IActionResult> GetShiftSummary(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] int? cntcode = null,
            [FromQuery] string? cnttid = null,
            [FromQuery] int? usercode = null)
        {
            var tenantCode = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenantCode))
                return BadRequest(new { status = "Failed", message = "tenant_code header, claim, or query parameter is required" });

            var from = (fromdate ?? from_date ?? DateTime.Today).Date;
            var to = (todate ?? to_date ?? DateTime.Today).Date;

            var result = await _cls.GetShiftUserCollectionSummary(tenantCode, from, to, bhcode, cntcode, cnttid, usercode);
            return Ok(new { status = "Success", data = result });
        }
    }
}
