using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using static medico_backend.Model.CustomVitalsModel;

namespace medico_backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CustomVitalsController : ControllerBase, IActionFilter
    {
        private readonly CustomVitalsClass cls;

        public CustomVitalsController(CustomVitalsClass _cls)
        {
            cls = _cls;
        }

        private string Tenant => Request.Headers["tenant_code"].ToString().Trim();

        // ── Runs before every endpoint: block the call if tenant_code header is missing ──
        [ApiExplorerSettings(IgnoreApi = true)]
        public void OnActionExecuting(ActionExecutingContext context)
        {
            if (string.IsNullOrWhiteSpace(Tenant))
            {
                context.Result = new BadRequestObjectResult(new
                {
                    Status = "Error",
                    Message = "Tenant code missing. Send 'tenant_code' in the request header."
                });
            }
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        public void OnActionExecuted(ActionExecutedContext context) { }

        // ═════════ FIELD MASTER ═════════

        // POST api/CustomVitals/field/save
        // field_id = 0 → create, field_id > 0 → update
        [HttpPost("field/save")]
        public async Task<IActionResult> SaveField([FromBody] VitalsFieldModel data)
        {
            var res = await cls.SaveField(data, Tenant);

            return res.StartsWith("Success")
                ? Ok(new { Status = "Success", FieldId = res.Split(':').Last() })
                : Ok(new { Status = "Error", Message = res });
        }

        // GET api/CustomVitals/fields
        [HttpGet("fields")]
        public async Task<IActionResult> GetFields()
            => Ok(await cls.GetFields(Tenant));

        // POST api/CustomVitals/field/delete
        [HttpPost("field/delete")]
        public async Task<IActionResult> DeleteField([FromBody] DeleteFieldRequest req)
        {
            var res = await cls.DeleteField(req.field_id, Tenant);

            return res == "Success"
                ? Ok(new { Status = "Success" })
                : Ok(new { Status = "Error", Message = res });
        }

        // ═════════ ENTRY ═════════

        // POST api/CustomVitals/save
        // entry_id null → new entry, entry_id set → update that entry
        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveCustomVitalsRequest req)
        {
            var res = await cls.SaveEntry(req, Tenant);

            return res.StartsWith("Success")
                ? Ok(new { Status = "Success", EntryId = res.Split(':').Last() })
                : Ok(new { Status = "Error", Message = res });
        }

        // GET api/CustomVitals/detail?entry_id=...
        [HttpGet("detail")]
        public async Task<IActionResult> Detail(Guid entry_id)
        {
            var data = await cls.GetEntryById(entry_id, Tenant);
            return data == null ? NotFound("Vitals entry not found") : Ok(data);
        }

        // GET api/CustomVitals/all?op_id=... | ip_id=... | custid=...
        [HttpGet("all")]
        public async Task<IActionResult> All(Guid? op_id, Guid? ip_id, decimal? custid)
        {
            if (op_id == null && ip_id == null && custid == null)
                return BadRequest("Provide at least one filter: op_id, ip_id, or custid");

            return Ok(await cls.GetAllEntries(Tenant, op_id, ip_id, custid));
        }

        // POST api/CustomVitals/delete?entry_id=...
        [HttpGet("delete")]
        public async Task<IActionResult> Delete(Guid entry_id)
        {
            var res = await cls.DeleteEntry(entry_id, Tenant);

            return res == "Success"
                ? Ok(new { Status = "Success" })
                : Ok(new { Status = "Error", Message = res });
        }
    }
}