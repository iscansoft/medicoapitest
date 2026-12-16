using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    // ─────────────────────────────────────────────────────────────
    // OP CASE SHEET MASTERS
    //
    // M-A-E-N     api/OpCaseSheetMaster/mane/save | list | get | delete
    // Frequency   api/OpCaseSheetMaster/frequency/save | list | get | delete
    // Time        api/OpCaseSheetMaster/time/save | list | get | delete
    // Dosage      api/OpCaseSheetMaster/dosage/save | list | get | delete
    //
    // Header: tenant_code (required)
    // usercode is sent in the request body for save / delete.
    //
    // POST mane/save           { "mane_id": null, "pattern_text": "1-0-1-0", "usercode": "U01" }
    // POST frequency/save      { "id": null, "name": "Daily", "description": "", "usercode": "U01" }
    // GET  {kind}/list?search=
    // GET  {kind}/get?id=...
    // POST {kind}/delete       { "id": "<uuid>", "usercode": "U01" }
    // ─────────────────────────────────────────────────────────────
    [Route("api/[controller]")]
    [ApiController]
    public class OpCaseSheetMasterController : ControllerBase
    {
        private readonly OpCaseSheetMasterClass cls;

        public OpCaseSheetMasterController(OpCaseSheetMasterClass _cls)
        {
            cls = _cls;
        }

        private string Tenant() => Request.Headers["tenant_code"].ToString();

        // ═════════════ M-A-E-N ═════════════
        [HttpPost("mane/save")]
        public async Task<IActionResult> SaveMane([FromBody] SaveManeRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SaveMane(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        [HttpGet("mane/list")]
        public async Task<IActionResult> GetManeList([FromQuery] string? search)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetManeList(tenant, search));
        }

        [HttpGet("mane/get")]
        public async Task<IActionResult> GetMane([FromQuery] string id)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(id)) return BadRequest("id is required");
            var data = await cls.GetMane(id, tenant);
            return data == null ? NotFound("Record not found") : Ok(data);
        }

        [HttpPost("mane/delete")]
        public async Task<IActionResult> DeleteMane([FromBody] DeleteMasterRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.id)) return BadRequest("id is required");
            var res = await cls.DeleteMane(req, tenant);
            return res == "Success" ? Ok(res) : BadRequest(res);
        }

        // ═════════════ FREQUENCY ═════════════
        [HttpPost("frequency/save")]
        public async Task<IActionResult> SaveFrequency([FromBody] SaveFrequencyRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SaveFrequency(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        [HttpGet("frequency/list")]
        public async Task<IActionResult> GetFrequencyList(
            [FromQuery] string? search, [FromQuery] bool include_deleted = false)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetFrequencyList(tenant, search, include_deleted));
        }

        [HttpGet("frequency/get")]
        public async Task<IActionResult> GetFrequency([FromQuery] string id)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(id)) return BadRequest("id is required");
            var data = await cls.GetFrequency(id, tenant);
            return data == null ? NotFound("Record not found") : Ok(data);
        }

        [HttpPost("frequency/delete")]
        public async Task<IActionResult> DeleteFrequency([FromBody] DeleteMasterRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.id)) return BadRequest("id is required");
            var res = await cls.DeleteFrequency(req, tenant);
            return res == "Success" ? Ok(res) : BadRequest(res);
        }

        // ═════════════ TIME ═════════════
        [HttpPost("time/save")]
        public async Task<IActionResult> SaveTime([FromBody] SaveTimeRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SaveTime(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        [HttpGet("time/list")]
        public async Task<IActionResult> GetTimeList(
            [FromQuery] string? search, [FromQuery] bool include_deleted = false)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetTimeList(tenant, search, include_deleted));
        }

        [HttpGet("time/get")]
        public async Task<IActionResult> GetTime([FromQuery] string id)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(id)) return BadRequest("id is required");
            var data = await cls.GetTime(id, tenant);
            return data == null ? NotFound("Record not found") : Ok(data);
        }

        [HttpPost("time/delete")]
        public async Task<IActionResult> DeleteTime([FromBody] DeleteMasterRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.id)) return BadRequest("id is required");
            var res = await cls.DeleteTime(req, tenant);
            return res == "Success" ? Ok(res) : BadRequest(res);
        }

        // ═════════════ DOSAGE ═════════════
        [HttpPost("dosage/save")]
        public async Task<IActionResult> SaveDosage([FromBody] SaveDosageRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SaveDosage(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        [HttpGet("dosage/list")]
        public async Task<IActionResult> GetDosageList(
            [FromQuery] string? search, [FromQuery] bool include_deleted = false)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetDosageList(tenant, search, include_deleted));
        }

        [HttpGet("dosage/get")]
        public async Task<IActionResult> GetDosage([FromQuery] string id)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(id)) return BadRequest("id is required");
            var data = await cls.GetDosage(id, tenant);
            return data == null ? NotFound("Record not found") : Ok(data);
        }

        [HttpPost("dosage/delete")]
        public async Task<IActionResult> DeleteDosage([FromBody] DeleteMasterRequest req)
        {
            var tenant = Tenant();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(req.id)) return BadRequest("id is required");
            var res = await cls.DeleteDosage(req, tenant);
            return res == "Success" ? Ok(res) : BadRequest(res);
        }
    }
}