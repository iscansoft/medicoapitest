using Microsoft.AspNetCore.Mvc;
using Medico_Backend.Class;
using Medico_Backend.Model;

namespace Medico_Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DepartmentMasterController : ControllerBase
    {
        private readonly DepartmentMasterClass cls;

        public DepartmentMasterController(DepartmentMasterClass _cls)
        {
            cls = _cls;
        }

        private string? GetTenantCode()
        {
            return Request.Headers["tenant_code"].FirstOrDefault()
                ?? Request.Query["tenant_code"].FirstOrDefault();
        }

        // ─────────────────────────────────────────
        // GET ALL DEPARTMENTS
        // ─────────────────────────────────────────
        [HttpGet("get")]
        public async Task<IActionResult> Get()
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var data = await cls.Get(tenant_code);
            return Ok(data);
        }

        // ─────────────────────────────────────────
        // GET BY DPTCODE
        // ─────────────────────────────────────────
        [HttpGet("get-by-dptcode")]
        public async Task<IActionResult> GetByDptCode([FromQuery] decimal dptcode)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var data = await cls.GetByDptCode(dptcode, tenant_code);

            if (data == null)
            {
                return NotFound("Department not found");
            }

            return Ok(data);
        }

        // ─────────────────────────────────────────
        // SEARCH BY NAME
        // ─────────────────────────────────────────
        [HttpGet("search-by-name")]
        public async Task<IActionResult> SearchByName([FromQuery] string name)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var data = await cls.SearchByName(name, tenant_code);
            return Ok(data);
        }

        // ─────────────────────────────────────────
        // GET NEXT DPTCODE
        // ─────────────────────────────────────────
        [HttpGet("get-next-dptcode")]
        public async Task<IActionResult> GetNextDptCode()
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var data = await cls.GetNextDptCode(tenant_code);
            return Ok(data);
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        [HttpPost("insert")]
        public async Task<IActionResult> Insert([FromBody] DepartmentMasterModel data)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var result = await cls.Insert(data, tenant_code);
            if (result == "Success")
                return Ok(new { message = "Success", dptcode = data.dptcode });

            return BadRequest(new { message = result });
        }

        // ─────────────────────────────────────────
        // UPDATE
        // ─────────────────────────────────────────
        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] DepartmentMasterModel data)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var result = await cls.Update(data, tenant_code);
            if (result == "Success")
                return Ok(new { message = "Success" });

            return BadRequest(new { message = result });
        }

        // ─────────────────────────────────────────
        // DELETE
        // ─────────────────────────────────────────
        [HttpGet("delete")]
        [HttpPost("delete")]
        public async Task<IActionResult> Delete([FromQuery] decimal dptcode)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            var result = await cls.Delete(dptcode, tenant_code);
            if (result == "Success")
                return Ok(new { message = "Success" });

            return BadRequest(new { message = result });
        }

        // ─────────────────────────────────────────
        // DEPARTMENT-WISE COLLECTION SUMMARY REPORT
        // (Supports Branch, Counter, and Department filtering & breakdown)
        // ─────────────────────────────────────────
        [HttpGet("collection-summary")]
        [HttpGet("reports/collection-summary")]
        public async Task<IActionResult> GetCollectionSummary(
            [FromQuery] string? from_date,
            [FromQuery] string? to_date,
            [FromQuery] decimal? dptcode,
            [FromQuery] int? bhcode,
            [FromQuery] decimal? cntcode)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header or query parameter is required");

            DateTime fromDt = DateTime.Today;
            DateTime toDt = DateTime.Today.AddDays(1).AddTicks(-1);

            if (!string.IsNullOrWhiteSpace(from_date) && DateTime.TryParse(from_date, out var parsedFrom))
            {
                fromDt = parsedFrom.Date;
            }

            if (!string.IsNullOrWhiteSpace(to_date) && DateTime.TryParse(to_date, out var parsedTo))
            {
                toDt = parsedTo.Date.AddDays(1).AddTicks(-1);
            }

            var report = await cls.GetDepartmentCollectionSummary(tenant_code, fromDt, toDt, dptcode, bhcode, cntcode);
            return Ok(report);
        }
    }
}
