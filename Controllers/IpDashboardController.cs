using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Route("api/ip-dashboard")]
    [ApiController]
    public class IpDashboardController : ControllerBase
    {
        private readonly IpDashboardClass _ipDashboard;

        public IpDashboardController(IpDashboardClass ipDashboard)
        {
            _ipDashboard = ipDashboard;
        }

        private string GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault()?.Trim() ?? "";

        // GET /api/ip-dashboard/overview?from_date=2026-12-01&to_date=2026-12-26&bhcode=1&dcode=12
        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview(
            [FromQuery] DateTime? date = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] int? branchcode = null,
            [FromQuery] int? dcode = null)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant_code))
                return BadRequest(new { message = "tenant_code header is required" });

            var result = await _ipDashboard.GetDashboardAsync(
                tenant_code,
                date,
                from_date ?? fromDate,
                to_date ?? toDate,
                bhcode ?? branchcode,
                dcode);

            return Ok(result);
        }
    }
}
