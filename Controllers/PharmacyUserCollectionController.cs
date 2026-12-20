using medico_backend.InventoryClass;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PharmacyUserCollectionController : ControllerBase
    {
        private readonly PharmacyUserCollectionClass _cls;

        public PharmacyUserCollectionController(PharmacyUserCollectionClass cls)
        {
            _cls = cls;
        }

        private string? GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault()?.Trim()
            ?? Request.Headers["tenantcode"].FirstOrDefault()?.Trim();

        [HttpGet("summary")]
        [HttpGet("get")]
        public async Task<IActionResult> GetSummary(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] int? cntcode = null,
            [FromQuery] int? warehousecode = null,
            [FromQuery] int? usercode = null)
        {
            var tenantCode = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenantCode))
                return BadRequest(new { status = "Failed", message = "tenant_code header is required" });

            var from = (fromdate ?? from_date ?? DateTime.Today).Date;
            var to = (todate ?? to_date ?? DateTime.Today).Date;
            if (to < from)
                return BadRequest(new { status = "Failed", message = "todate cannot be earlier than fromdate" });

            var result = await _cls.GetPharmacyUserCollectionSummary(
                tenantCode, from, to, bhcode, cntcode, warehousecode, usercode);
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
            [FromQuery] int? warehousecode = null,
            [FromQuery] int? usercode = null)
        {
            var tenantCode = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenantCode))
                return BadRequest(new { status = "Failed", message = "tenant_code header is required" });

            var from = (fromdate ?? from_date ?? DateTime.Today).Date;
            var to = (todate ?? to_date ?? DateTime.Today).Date;
            if (to < from)
                return BadRequest(new { status = "Failed", message = "todate cannot be earlier than fromdate" });

            var result = await _cls.GetPharmacyShiftUserCollectionSummary(
                tenantCode, from, to, bhcode, cntcode, cnttid, warehousecode, usercode);
            return Ok(new { status = "Success", data = result });
        }
    }
}
