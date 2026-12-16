using medico_backend.Model;
using Medico_Backend.Class;
using Medico_Backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace Medico_Backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DoctorCashAdviceController : ControllerBase
    {
        private readonly DoctorCashAdviceClass cls;

        public DoctorCashAdviceController(DoctorCashAdviceClass _cls)
        {
            cls = _cls;
        }

        private string? GetTenantCode()
        {
            return Request.Headers["tenant_code"].FirstOrDefault();
        }

        private static string? Validate(DoctorCashAdviceModel d)
        {
            if (d == null) return "Request body is required.";
            if (d.dcode <= 0) return "dcode is required.";
            if (d.amount < 0 || d.pmc1_amount < 0 || d.pmc2_amount < 0 || d.pmc3_amount < 0)
                return "Amounts cannot be negative.";
            return null;
        }

        // GET api/DoctorCashAdvice/get
        [HttpGet("get")]
        public async Task<IActionResult> Get(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var result = await cls.Get(tenant_code, fromdate, todate);
            return result.Success ? Ok(result) : StatusCode(500, result);
        }

        // GET api/DoctorCashAdvice/get-by-id?advise_id=1
        [HttpGet("get-by-id")]
        public async Task<IActionResult> GetById(long advise_id)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var result = await cls.GetById(advise_id, tenant_code);
            if (result.Success) return Ok(result);
            return result.Message == "Data Not Found" ? NotFound(result) : StatusCode(500, result);
        }

        // GET api/DoctorCashAdvice/get-by-dcode?dcode=101
        [HttpGet("get-by-dcode")]
        public async Task<IActionResult> GetByDcode(int dcode)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var result = await cls.GetByDcode(dcode, tenant_code);
            return result.Success ? Ok(result) : StatusCode(500, result);
        }

        // POST api/DoctorCashAdvice/insert
        [HttpPost("insert")]
        public async Task<IActionResult> Insert([FromBody] DoctorCashAdviceModel data)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var error = Validate(data);
            if (error != null) return BadRequest(error);

            var result = await cls.Insert(data, tenant_code);
            return result.Success ? Ok(result) : StatusCode(500, result);
        }

        // POST api/DoctorCashAdvice/update
        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] DoctorCashAdviceModel data)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var error = Validate(data);
            if (error != null) return BadRequest(error);
            if (data.advise_id <= 0) return BadRequest("advise_id is required.");

            var result = await cls.Update(data, tenant_code);
            if (result.Success) return Ok(result);
            return result.Message == "Record not found." ? NotFound(result) : StatusCode(500, result);
        }

        // DELETE api/DoctorCashAdvice/delete?advise_id=1
        [HttpGet("delete")]
        public async Task<IActionResult> Delete(long advise_id)
        {
            var tenant_code = GetTenantCode();
            if (string.IsNullOrEmpty(tenant_code))
                return BadRequest("tenant_code header is required");

            var result = await cls.Delete(advise_id, tenant_code);
            if (result.Success) return Ok(result);
            return result.Message == "Record not found." ? NotFound(result) : StatusCode(500, result);
        }
    }
}