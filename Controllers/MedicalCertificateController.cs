using System;
using System.Threading.Tasks;
using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class MedicalCertificateController : ControllerBase
    {
        private readonly MedicalCertificateClass _certService;

        public MedicalCertificateController(MedicalCertificateClass certService)
        {
            _certService = certService;
        }

        private string T => Request.Headers["tenant_code"].ToString();
        private string UserCode => User.FindFirst("user_code")?.Value ?? "system";

        private int GetUserCodeInt()
        {
            var raw = User.FindFirst("user_code")?.Value;
            return int.TryParse(raw, out var code) ? code : 1;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  1. TEMPLATE ENDPOINTS (CRUD)
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Get all active templates for the tenant, with optional certificate_type filtering.
        /// </summary>
        [HttpGet("templates")]
        public async Task<IActionResult> GetTemplates([FromQuery] string? certificate_type, [FromQuery] bool? active_only = true)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var templates = await _certService.GetTemplatesAsync(T, certificate_type, active_only);
                return Ok(new { success = true, data = templates });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Get a specific template by ID.
        /// </summary>
        [HttpGet("template/{id}")]
        public async Task<IActionResult> GetTemplateById([FromRoute] long id)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var template = await _certService.GetTemplateByIdAsync(id, T);
                if (template == null)
                    return NotFound(new { success = false, message = $"Template with ID {id} not found." });

                return Ok(new { success = true, data = template });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Create a new template or save changes.
        /// </summary>
        [HttpPost("template")]
        public async Task<IActionResult> CreateOrSaveTemplate([FromBody] MedicalCertificateModel.SaveCertificateTemplateRequest request)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var templateId = await _certService.SaveTemplateAsync(request, T, UserCode, GetUserCodeInt());
                return Ok(new { success = true, template_id = templateId, message = "Template saved successfully." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Update an existing template by ID.
        /// </summary>
        [HttpPost("template/{id}")]
        public async Task<IActionResult> UpdateTemplate([FromRoute] long id, [FromBody] MedicalCertificateModel.SaveCertificateTemplateRequest request)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            request.template_id = id;

            try
            {
                var templateId = await _certService.SaveTemplateAsync(request, T, UserCode, GetUserCodeInt());
                return Ok(new { success = true, template_id = templateId, message = "Template updated successfully." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Soft-delete a certificate template.
        /// </summary>
        [HttpGet("template/{id}")]
        public async Task<IActionResult> DeleteTemplate([FromRoute] long id)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var deleted = await _certService.DeleteTemplateAsync(id, T, UserCode);
                if (!deleted)
                    return NotFound(new { success = false, message = $"Template with ID {id} not found." });

                return Ok(new { success = true, message = "Template deleted successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Mark a template as default for its certificate type.
        /// </summary>
        [HttpPost("template/{id}/set-default")]
        public async Task<IActionResult> SetDefaultTemplate([FromRoute] long id)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var success = await _certService.SetDefaultTemplateAsync(id, T, UserCode);
                if (!success)
                    return NotFound(new { success = false, message = $"Template with ID {id} not found." });

                return Ok(new { success = true, message = "Default template updated successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Get the list of supported dynamic placeholders for template design.
        /// </summary>
        [HttpGet("placeholders")]
        public IActionResult GetSupportedPlaceholders()
        {
            var placeholders = MedicalCertificateClass.GetSupportedPlaceholders();
            return Ok(new { success = true, data = placeholders });
        }

        // ════════════════════════════════════════════════════════════════════════
        //  2. PREVIEW ALONE
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Preview populated certificate HTML without creating any certificate record.
        /// </summary>
        [HttpPost("preview")]
        public async Task<IActionResult> PreviewCertificate([FromBody] MedicalCertificateModel.PreviewCertificateRequest request)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            try
            {
                var previewHtml = await _certService.PreviewCertificateAsync(request, T);
                return Ok(new { success = true, preview_html = previewHtml });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
    }
}
