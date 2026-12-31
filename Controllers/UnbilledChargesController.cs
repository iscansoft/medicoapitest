using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UnbilledChargesController : ControllerBase
    {
        private readonly UnbilledChargesClass cls;
        public UnbilledChargesController(UnbilledChargesClass _cls) => cls = _cls;

        // POST api/UnbilledCharges/add-consultation
        [HttpPost("add-consultation")]
        public async Task<IActionResult> AddConsultation([FromBody] AddUnbilledConsultationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.op_id))
                return BadRequest("op_id is required");

            var res = await cls.AddConsultationCharge(req, tenant);

            if (!res.StartsWith("Success"))
                return BadRequest(new { message = res });

            return Ok(new { message = res });
        }

        // GET api/UnbilledCharges/by-visit?opvisitid=...   (OP)
        // GET api/UnbilledCharges/by-visit?ip_id=...        (IP)
        [HttpGet("by-visit")]
        public async Task<IActionResult> GetByVisit(
    [FromQuery] string? opvisitid, [FromQuery] string? ip_id)
        {
            if (string.IsNullOrWhiteSpace(opvisitid) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("opvisitid or ip_id is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            // Keep ROOMRENT fresh before listing — same pattern as ip-room-rent-summary
            if (!string.IsNullOrWhiteSpace(ip_id) && Guid.TryParse(ip_id, out var ipGuid))
                await cls.RecalculateRoomRent(ipGuid, tenant);

            var data = await cls.GetUnbilledByVisit(opvisitid, ip_id, tenant);
            return Ok(data);
        }

        // GET api/UnbilledCharges/by-customer?custid=...
        [HttpGet("by-customer")]
        public async Task<IActionResult> GetByCustomer([FromQuery] decimal custid)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");
            if (custid <= 0)
                return BadRequest("custid is required");

            var data = await cls.GetUnbilledByCustomer(custid, tenant);
            return Ok(data);
        }
        [HttpPost("recalculate-room-rent")]
        public async Task<IActionResult> RecalcRoomRent(Guid ip_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            var res = await cls.RecalculateRoomRent(ip_id, tenant);
            return res.StartsWith("Success") ? Ok(new { message = res }) : BadRequest(new { message = res });
        }

        [HttpGet("ip-room-rent-summary")]
        public async Task<IActionResult> IpRoomRentSummary(Guid ip_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            await cls.RecalculateRoomRent(ip_id, tenant);       // always fresh
            var data = await cls.GetIpRoomRentSummary(ip_id, tenant);
            return Ok(data);
        }

        [HttpGet("room-testgroup-breakdown")]
        public async Task<IActionResult> RoomTestGroupBreakdown(int rmtcode)
        {
            var tenant = Request.Headers["tenant_code"].ToString(); 
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetTestGroupBreakdown(rmtcode, tenant));
        }

        // GET api/UnbilledCharges/get-all
        // GET api/UnbilledCharges/get-all?op_id=...
        // GET api/UnbilledCharges/get-all?ip_id=...
        [HttpGet("get-all")]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? op_id,
            [FromQuery] Guid? ip_id,
            [FromQuery] DateOnly? from_date = null,
            [FromQuery] DateOnly? to_date = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            var data = await cls.GetAllUnbilled(tenant, op_id, ip_id, from_date, to_date);
            return Ok(data);
        }
        // POST api/UnbilledCharges/update
        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] UpdateUnbilledChargeRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.unbilledid))
                return BadRequest("unbilledid is required");

            var res = await cls.UpdateUnbilledCharge(req, tenant);

            if (!res.StartsWith("Success"))
                return BadRequest(new { message = res });

            return Ok(new { message = res });
        }
        // POST api/UnbilledCharges/discard
        // Body: { "unbilledids": ["id1"] }  or  { "unbilledids": ["id1","id2","id3"] }
        [HttpPost("discard")]
        public async Task<IActionResult> Discard([FromBody] DiscardUnbilledChargesRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");
            if (req?.unbilledids == null || req.unbilledids.Count == 0)
                return BadRequest("unbilledids is required");

            try
            {
                var res = await cls.DiscardUnbilledCharges(req.unbilledids, tenant);

                if (res.discarded == 0)
                    return BadRequest(new { message = "No charges were discarded", result = res });

                return Ok(new
                {
                    message = $"Discarded {res.discarded} of {res.requested} charge(s)",
                    result = res
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message });
            }
        }

        // GET api/UnbilledCharges/op-ip-split?fromdate=2026-12-22&todate=2026-12-22&dept=OP
        [HttpGet("op-ip-split")]
        public async Task<IActionResult> GetOpIpSplit(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] string? dept = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");
            if (fromdate.HasValue && todate.HasValue && todate.Value.Date < fromdate.Value.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate" });

            var data = await cls.GetUnbilledOpIpSplit(tenant, fromdate, todate, dept);
            return Ok(data);
        }
    }
}