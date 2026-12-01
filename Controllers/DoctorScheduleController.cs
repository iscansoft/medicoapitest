using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;
using static medico_backend.Model.DoctorScheduleModels;

namespace medico_backend.Controllers
{
    // ─────────────────────────────────────────────────────────────
    // DOCTOR SCHEDULE CONTROLLER
    // tenant_code comes from the request HEADER.
    // usercode comes from the request BODY (add call).
    // ─────────────────────────────────────────────────────────────
    [Route("api/[controller]")]
    [ApiController]
    public class DoctorScheduleController : ControllerBase
    {
        private readonly DoctorScheduleClass cls;

        public DoctorScheduleController(DoctorScheduleClass _cls)
        {
            cls = _cls;
        }

        private string GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault() ?? string.Empty;

        // Slot clash -> 409, other failures -> 400
        private IActionResult Fail(string res) =>
            res.Contains("already has a schedule")
                ? Conflict(new { message = res })
                : BadRequest(new { message = res });

        // POST api/DoctorSchedule/add
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] AddDoctorScheduleRequest req)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (req.usercode <= 0) return BadRequest("usercode is required");

            var res = await cls.AddSchedule(req, req.usercode, tenant);
            return res.StartsWith("Success") ? Ok(new { message = res }) : Fail(res);
        }

        // POST api/DoctorSchedule/update
        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] UpdateDoctorScheduleRequest req)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var res = await cls.UpdateSchedule(req, tenant);
            if (res == "Success") return Ok(new { message = res });
            return res == "Record not found" ? NotFound(new { message = res }) : Fail(res);
        }

        // POST api/DoctorSchedule/status
        [HttpPost("status")]
        public async Task<IActionResult> UpdateStatus([FromBody] UpdateDoctorScheduleStatusRequest req)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var res = await cls.UpdateStatus(req, tenant);
            if (res == "Success") return Ok(new { message = res });
            return res == "Record not found" ? NotFound(new { message = res }) : BadRequest(new { message = res });
        }

        // GET api/DoctorSchedule/list?dcode=101&from_date=2026-12-01&to_date=2026-12-07&status=PENDING
        // All query params are optional.
        [HttpGet("list")]
        public async Task<IActionResult> List(
            [FromQuery] int? dcode,
            [FromQuery] DateOnly? from_date,
            [FromQuery] DateOnly? to_date,
            [FromQuery] string? status)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            return Ok(await cls.GetSchedules(dcode, from_date, to_date, status, tenant));
        }

        // GET api/DoctorSchedule/detail?doctor_schedule_id=...
        [HttpGet("detail")]
        public async Task<IActionResult> Detail([FromQuery] Guid doctor_schedule_id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var res = await cls.GetScheduleById(doctor_schedule_id, tenant);
            return res != null ? Ok(res) : NotFound(new { message = "Record not found" });
        }

        // GET api/DoctorSchedule/delete?doctor_schedule_id=...
        [HttpGet("delete")]
        public async Task<IActionResult> Delete([FromQuery] Guid doctor_schedule_id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var res = await cls.DeleteSchedule(doctor_schedule_id, tenant);
            return res == "Success" ? Ok(new { message = res }) : NotFound(new { message = res });
        }
    }
}