using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;
using static medico_backend.Model.IPRegistrationModel;

namespace medico_backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class IpRegistrationController : ControllerBase
    {
        private readonly IpRegistrationClass cls;

        public IpRegistrationController(IpRegistrationClass _cls)
        {
            cls = _cls;
        }

        [HttpPost("admit")]
        public async Task<IActionResult> Admit([FromBody] CreateIpRegistrationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.CreateIpRegistration(req, tenant);
            return Ok(res);
        }

        [HttpPost("discharge")]
        public async Task<IActionResult> Discharge([FromBody] DischargeRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.Discharge(req, tenant);

            if (res == "Success") return Ok(new { message = res });
            if (res.Contains("not found")) return NotFound(new { message = res });
            return BadRequest(new { message = res });
        }

        // NOTE: bed/room transfers now go through BedTransferController -> POST /api/BedTransfer/insert
        // That endpoint updates ip_registration's bed/room fields AND bed_status in one transaction.

        [HttpGet("get")]
        public async Task<IActionResult> GetAll(
            string? ip_status, int? dcode, DateTime? from_date = null, DateTime? to_date = null,
            DateTime? fromdate = null, DateTime? todate = null,
            int? rmtcode = null, int? wrdcode = null, int? roomtype = null, int? ward = null,
            string? admission_type = null, string? plannedtype = null, string? planned_type = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetAll(
                tenant, ip_status, dcode, from_date ?? fromdate, to_date ?? todate,
                rmtcode ?? roomtype, wrdcode ?? ward,
                admission_type ?? plannedtype ?? planned_type);
            return Ok(res);
        }

        [HttpGet("get-by-id")]
        public async Task<IActionResult> GetById(Guid ip_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetById(ip_id, tenant);
            if (res == null) return NotFound(new { message = "IP Registration not found" });
            return Ok(res);
        }

        [HttpGet("active-admissions")]
        public async Task<IActionResult> GetActiveAdmissions()
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetActiveAdmissions(tenant);
            return Ok(res);
        }

        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] UpdateIpRegistrationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.Update(req, tenant);
            return Ok(res);
        }

        [HttpPost("cancel")]
        public async Task<IActionResult> Cancel([FromBody] CancelAdmissionRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.CancelAdmission(req, tenant);
            return Ok(res);
        }
        // Admitted patients: patient + bed details + unbilled amount + advance balance
        [HttpGet("admitted-summary")]
        public async Task<IActionResult> GetAdmittedSummary()
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetAdmittedPatientsSummary(tenant);
            return Ok(res);
        }

        // Discharged patients: bill amount, unbilled, advance used, refunded
        [HttpGet("discharged-summary")]
        public async Task<IActionResult> GetDischargedSummary(
            DateTime? from_date, DateTime? to_date, string? search, int page = 1, int pagesize = 20)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetDischargedPatientsSummary(tenant, from_date, to_date, search, page, pagesize);
            return Ok(res);
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary(
            [FromQuery] string? summary_year = null,
            [FromQuery] string? summary_period = null,
            [FromQuery] int? dcode = null,
            [FromQuery] DateTime? from_date = null,
            [FromQuery] DateTime? to_date = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.GetSummary(
                tenant, summary_year, summary_period, dcode, from_date, to_date);
            return Ok(res);
        }
    }
}