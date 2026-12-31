using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class MedicalCertificateController : ControllerBase
    {
        private readonly MedicalCertificateClass _cls;

        public MedicalCertificateController(MedicalCertificateClass cls)
        {
            _cls = cls;
        }

        private string? GetTenantCode() =>
            Request.Headers["tenant_code"].FirstOrDefault()?.Trim()
            ?? Request.Headers["tenantcode"].FirstOrDefault()?.Trim();

        private IActionResult MissingTenant() =>
            BadRequest(new { status = "Failed", message = "tenant_code header is required" });

        // ═══════════════════════════════════════════════════════════════════════
        //  CATEGORY MASTER
        // ═══════════════════════════════════════════════════════════════════════

        [HttpGet("category/get")]
        public async Task<IActionResult> GetCategories()
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            return Ok(new { status = "Success", data = await _cls.GetCategories(tenant) });
        }

        [HttpGet("category/get-by-id/{id:int}")]
        public async Task<IActionResult> GetCategoryById(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var data = await _cls.GetCategoryById(id, tenant);
            return data == null ? NotFound(new { status = "Failed", message = "Category not found" }) : Ok(new { status = "Success", data });
        }

        [HttpPost("category/insert")]
        public async Task<IActionResult> InsertCategory([FromBody] MedicalCategoryMasterModel data)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var (status, id) = await _cls.InsertCategory(data, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Category added successfully", medicalcategoryid = id })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpPost("category/update")]
        public async Task<IActionResult> UpdateCategory([FromBody] MedicalCategoryMasterModel data)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var status = await _cls.UpdateCategory(data, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Category updated successfully" })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpGet("category/delete/{id:int}")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var status = await _cls.DeleteCategory(id, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Category deleted successfully" })
                : NotFound(new { status = "Failed", message = status });
        }

        // ═══════════════════════════════════════════════════════════════════════
        //  TEMPLATE MASTER
        // ═══════════════════════════════════════════════════════════════════════

        [HttpGet("template/get")]
        public async Task<IActionResult> GetTemplates([FromQuery] int? medicalcategoryid = null)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            return Ok(new { status = "Success", data = await _cls.GetTemplates(tenant, medicalcategoryid) });
        }

        [HttpGet("template/get-by-id/{id:int}")]
        public async Task<IActionResult> GetTemplateById(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var data = await _cls.GetTemplateById(id, tenant);
            return data == null ? NotFound(new { status = "Failed", message = "Template not found" }) : Ok(new { status = "Success", data });
        }

        [HttpPost("template/insert")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> InsertTemplate([FromForm] MedicalTemplateSaveForm form)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var (status, data) = await _cls.InsertTemplate(form, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Template added successfully", data })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpPost("template/update")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UpdateTemplate([FromForm] MedicalTemplateSaveForm form)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var (status, data) = await _cls.UpdateTemplate(form, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Template updated successfully", data })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpGet("template/decode/{id:int}")]
        public async Task<IActionResult> DecodeTemplateById(int id, [FromQuery] bool raw = false)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var file = await _cls.DecodeTemplateByIdAsync(id, tenant);
            if (file == null) return NotFound(new { status = "Failed", message = "Template PDF not found" });

            if (raw)
                return File(file.Value.Data, file.Value.ContentType, file.Value.FileName);

            return Ok(new
            {
                status = "Success",
                fileName = file.Value.FileName,
                contentType = file.Value.ContentType,
                base64 = Convert.ToBase64String(file.Value.Data)
            });
        }

        [HttpGet("template/delete/{id:int}")]
        public async Task<IActionResult> DeleteTemplate(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var status = await _cls.DeleteTemplate(id, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Template deleted successfully" })
                : NotFound(new { status = "Failed", message = status });
        }

        // ═══════════════════════════════════════════════════════════════════════
        //  MEDICAL CERTIFICATE MASTER (PDF -> MinIO)
        // ═══════════════════════════════════════════════════════════════════════

        [HttpGet("get")]
        public async Task<IActionResult> GetCertificates(
            [FromQuery] decimal? custid = null,
            [FromQuery] Guid? op_id = null,
            [FromQuery] Guid? ip_id = null,
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            if (fromdate.HasValue && todate.HasValue && todate.Value.Date < fromdate.Value.Date)
                return BadRequest(new { status = "Failed", message = "todate cannot be earlier than fromdate" });

            return Ok(new { status = "Success", data = await _cls.GetCertificates(tenant, custid, op_id, ip_id, fromdate, todate) });
        }

        [HttpGet("get-by-id/{id:int}")]
        public async Task<IActionResult> GetCertificateById(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var data = await _cls.GetCertificateById(id, tenant);
            return data == null ? NotFound(new { status = "Failed", message = "Medical certificate not found" }) : Ok(new { status = "Success", data });
        }

        [HttpPost("insert")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> InsertCertificate([FromForm] MedicalCertificateSaveForm form)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var (status, data) = await _cls.InsertCertificate(form, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Medical certificate saved successfully", data })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpPost("update")]
        [HttpPut("update")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UpdateCertificate([FromForm] MedicalCertificateSaveForm form)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var (status, data) = await _cls.UpdateCertificate(form, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Medical certificate updated successfully", data })
                : BadRequest(new { status = "Failed", message = status });
        }

        [HttpGet("delete/{id:int}")]
        public async Task<IActionResult> DeleteCertificate(int id)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var status = await _cls.DeleteCertificate(id, tenant);
            return status == "Success"
                ? Ok(new { status = "Success", message = "Medical certificate deleted successfully" })
                : NotFound(new { status = "Failed", message = status });
        }

        // Decode PDF from MinIO by certificate ID (returns Base64 JSON by default, or PDF file when raw=true)
        [HttpGet("decode/{id:int}")]
        public async Task<IActionResult> DecodeById(int id, [FromQuery] bool raw = false)
        {
            var tenant = GetTenantCode();
            if (string.IsNullOrWhiteSpace(tenant)) return MissingTenant();
            var file = await _cls.DecodeCertificateByIdAsync(id, tenant);
            if (file == null) return NotFound(new { status = "Failed", message = "Medical certificate PDF not found" });

            if (raw)
                return File(file.Value.Data, file.Value.ContentType, file.Value.FileName);

            return Ok(new
            {
                status = "Success",
                fileName = file.Value.FileName,
                contentType = file.Value.ContentType,
                base64 = Convert.ToBase64String(file.Value.Data)
            });
        }

        // Decode PDF from MinIO by stored medicalcertificatepath (matches /api/files/download pattern)
        [HttpGet("decode-path")]
        public async Task<IActionResult> DecodeByPath([FromQuery] string path, [FromQuery] bool raw = false)
        {
            if (string.IsNullOrWhiteSpace(path))
                return BadRequest(new { status = "Failed", message = "path is required" });

            var file = await _cls.DecodeCertificateByPathAsync(path);
            if (file == null) return NotFound(new { status = "Failed", message = "Medical certificate PDF not found" });

            if (raw)
                return File(file.Value.Data, file.Value.ContentType, file.Value.FileName);

            return Ok(new
            {
                status = "Success",
                fileName = file.Value.FileName,
                contentType = file.Value.ContentType,
                base64 = Convert.ToBase64String(file.Value.Data)
            });
        }
    }
}
