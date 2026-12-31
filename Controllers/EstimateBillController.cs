using System.Threading.Tasks;
using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controller
{
    [ApiController]
    [Route("api/[controller]")]        // api/HmsEstimate
    public class HmsEstimateController : ControllerBase
    {
        private readonly HmsEstimateClass _estimateService;

        public HmsEstimateController(HmsEstimateClass estimateService)
        {
            _estimateService = estimateService;
        }

        // JWT claim first, then header. No "SYSTEM" fallback: a missing tenant is rejected.
        private string? GetTenantCode()
        {
            var claim = User.FindFirst("tenant_code")?.Value ?? User.FindFirst("TenantCode")?.Value;
            if (!string.IsNullOrEmpty(claim)) return claim;
            return Request.Headers.TryGetValue("tenant_code", out var h) && !string.IsNullOrWhiteSpace(h)
                ? h.ToString().Trim() : null;
        }

        private IActionResult NoTenant() => BadRequest(new { message = "tenant_code is required." });

        [HttpPost("save-estimate")]
        public async Task<IActionResult> Save([FromBody] SaveHmsEstimateRequest request)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var (status, data) = await _estimateService.SaveEstimate(request, tenant);
            return status == "SUCCESS" ? Ok(data) : BadRequest(new { message = status });
        }

        [HttpGet("get-estimate/{estimateid:long}")]
        public async Task<IActionResult> Get(long estimateid)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var data = await _estimateService.GetEstimate(estimateid, tenant);
            return data == null ? NotFound(new { message = "Estimate not found." }) : Ok(data);
        }

        [HttpPost("list-estimates")]
        public async Task<IActionResult> List([FromBody] HmsEstimateFilterRequest criteria)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var (data, total) = await _estimateService.ListEstimates(criteria, tenant);
            return Ok(new { total, page = criteria.page, pageSize = criteria.pagesize, data });
        }

        [HttpPost("cancel-estimate")]
        public async Task<IActionResult> Cancel([FromBody] CancelHmsEstimateRequest request)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var status = await _estimateService.CancelEstimate(request, tenant);
            return status == "SUCCESS"
                ? Ok(new { message = "Estimate cancelled." })
                : BadRequest(new { message = status });
        }

        [HttpGet("bill-payload/{estimateid:long}")]
        public async Task<IActionResult> BillPayload(long estimateid)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var (status, data) = await _estimateService.GetBillPayload(estimateid, tenant);
            return status == "SUCCESS" ? Ok(data) : BadRequest(new { message = status });
        }

        [HttpPost("mark-converted")]
        public async Task<IActionResult> MarkConverted([FromBody] ConvertHmsEstimateRequest request)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var (status, bill) = await _estimateService.MarkConverted(request, tenant);
            return status == "SUCCESS"
                ? Ok(new
                {
                    message = "Estimate marked as converted.",
                    estimateid = request.estimateid,
                    requestguid = bill?.requestguid ?? request.requestguid,
                    bill
                })
                : BadRequest(new { message = status });
        }

        [HttpGet("logs")]
        public async Task<IActionResult> Logs(
            [FromQuery] long? estimateid = null,
            [FromQuery] string? action = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null)
        {
            var tenant = GetTenantCode();
            if (tenant == null) return NoTenant();
            var data = await _estimateService.GetEstimateLogs(tenant, estimateid, action, from_date, to_date);
            return Ok(new { total = data.Count, data });
        }
    }
}