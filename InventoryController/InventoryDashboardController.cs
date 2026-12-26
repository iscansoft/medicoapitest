using medico_backend.InventoryClass;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.InventoryController
{
    [Route("api/inventory-dashboard")]
    [ApiController]
    public class InventoryDashboardController : ControllerBase
    {
        private readonly InventoryDashboardClass _invDashboard;

        public InventoryDashboardController(InventoryDashboardClass invDashboard)
        {
            _invDashboard = invDashboard;
        }

        private string GetTenantCode() =>
            (Request.Headers["tenant_code"].FirstOrDefault()
             ?? Request.Headers["tenantcode"].FirstOrDefault())?.Trim() ?? "";

        // GET /api/inventory-dashboard/overview?from_date=2026-12-01&to_date=2026-12-26&warehousecode=1
        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview(
            [FromQuery] DateTime? date = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null,
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            [FromQuery] long? warehousecode = null)
        {
            var tenantcode = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenantcode))
                return BadRequest(new { message = "tenant_code header is required" });

            var result = await _invDashboard.GetDashboardAsync(
                tenantcode,
                date,
                from_date ?? fromDate,
                to_date ?? toDate,
                warehousecode);

            return Ok(result);
        }
    }
}
