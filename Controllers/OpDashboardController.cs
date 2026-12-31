using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Route("api/op-dashboard")]
    [ApiController]
    public class OpDashboardController : ControllerBase
    {
        private readonly OpDashboardClass _opDashboard;

        public OpDashboardController(OpDashboardClass opDashboard)
        {
            _opDashboard = opDashboard;
        }

        private string GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault()?.Trim() ?? "";

        // GET /api/op-dashboard/overview?date=2026-12-25&bhcode=1&dcode=12
        // or  /api/op-dashboard/overview?from_date=2026-12-01&to_date=2026-12-25
        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview(
            [FromQuery] DateTime? date = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] int? dcode = null)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant_code))
                return BadRequest(new { message = "tenant_code header is required" });

            var result = await _opDashboard.GetDashboardAsync(
                tenant_code,
                date,
                from_date ?? fromDate,
                to_date ?? toDate,
                bhcode,
                dcode);

            return Ok(result);
        }
    }
}
