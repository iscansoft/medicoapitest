using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    // ─────────────────────────────────────────────────────────────
    // NEW OP CASE SHEET CONTROLLER
    // Uses new normalized tables:
    //   op_case_sheet, op_case_sheet_diagnosis,
    //   op_case_sheet_symptoms, op_prescription_master,
    //   op_prescription_detail, op_investigation_master,
    //   op_investigation_detail
    //
    // NOTE: Vitals are NOT handled here.
    //   Use existing endpoints:
    //     POST api/OpRegistration/save-vitals
    //     POST api/OpRegistration/update-vitals
    //     GET  api/OpRegistration/vitals/all
    //     GET  api/OpRegistration/vitals/detail
    // ─────────────────────────────────────────────────────────────
    [Route("api/[controller]")]
    [ApiController]
    public class CaseSheetController : ControllerBase
    {
        private readonly NewOPCaseSheetClass cls;
        private readonly HmsBillingClass billingCls;

        public CaseSheetController(NewOPCaseSheetClass _cls, HmsBillingClass _billingCls)
        {
            cls = _cls;
            billingCls = _billingCls;
        }

        // ─────────────────────────────────────────────────────────
        // POST api/CaseSheet/save
        //
        // Save the full OP Case Sheet in one call.
        // Handles: chief complaint + symptoms + examination +
        //          diagnosis + advise + prescription + investigation.
        //
        // CREATE (new sheet):
        // {
        //   "op_id": "<uuid>",
        //   "custid": 1001,
        //   "dcode": 12,
        //   "sheet_status": "DRAFT",
        //   "chief_complaint": "Fever for 3 days",
        //   "symptoms": "Fever, headache",
        //   "examination": "Throat congested",
        //   "diagnosis": "Viral fever",
        //   "advise": "Rest and fluids",
        //   "followup_date": "2026-06-10",
        //   "symptom_list": [
        //     { "sno": 1, "symptom_text": "Fever", "duration": "3 days", "severity": "MODERATE" },
        //     { "sno": 2, "symptom_text": "Headache", "duration": "2 days", "severity": "MILD" }
        //   ],
        //   "diagnosis_list": [
        //     {
        //       "sno": 1,
        //       "icd_code": "J06.9",
        //       "icd_description": "Acute upper respiratory infection",
        //       "diagnosis_text": "Viral fever",
        //       "diagnosis_type": "PRIMARY",
        //       "condition_type": "ACUTE",
        //       "severity": "MODERATE",
        //       "status": "ACTIVE"
        //     }
        //   ],
        //   "prescription": {
        //     "topremarks": "Take after food",
        //     "bottonremarks": "Review after 5 days",
        //     "items": [
        //       {
        //         "sno": 1,
        //         "drug_name": "Paracetamol 500mg",
        //         "morning": "1", "afternoon": "1", "evening": "0", "night": "1",
        //         "before_food": false, "after_food": true,
        //         "days": 5, "qty": 15, "route": "ORAL",
        //         "rate": 10.0, "mrp": 12.0,
        //         "batch_no": "B123", "batch_expiry_date": "2027-12-31",
        //         "stockcode": 100, "warehousecode": 1
        //       }
        //     ]
        //   },
        //   "investigation": {
        //     "is_urgent": false,
        //     "notes": "Fasting required for blood sugar",
        //     "tests": [
        //       { "sno": 1, "test_name": "CBC", "test_code": 10, "test_category": "Haematology" },
        //       { "sno": 2, "test_name": "Blood Sugar Fasting", "test_category": "Biochemistry" }
        //     ]
        //   }
        // }
        //
        // UPDATE — include "sheet_id": "<existing-uuid>"
        //   and/or "prescription": { "pr_code": "PR/2026/06/0001", ... }
        //   and/or "investigation": { "inv_id": "<uuid>", ... }
        // ─────────────────────────────────────────────────────────
        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveCaseSheetRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            var res = await cls.SaveCaseSheet(req, tenant);

            if (res.StartsWith("OP Registration not found") ||
                res.StartsWith("Case sheet not found"))
                return NotFound(res);

            return Ok(res);
        }

        // ─────────────────────────────────────────────────────────
        // POST api/CaseSheet/finalize
        //
        // Mark a DRAFT sheet as FINAL after consultation.
        // {
        //   "sheet_id": "<uuid>",
        //   "is_consulted": true
        // }
        // ─────────────────────────────────────────────────────────
        [HttpPost("finalize")]
        public async Task<IActionResult> Finalize([FromBody] FinalizeCaseSheetRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            if (string.IsNullOrWhiteSpace(req.sheet_id))
                return BadRequest("sheet_id is required");

            var res = await cls.FinalizeCaseSheet(req, tenant);
            return Ok(res);
        }

        // ─────────────────────────────────────────────────────────
        // GET api/CaseSheet/by-visit?op_id=...
        //
        // Returns the full case sheet for a visit:
        // {
        //   "sheet_id": "...",
        //   "op_id": "...",
        //   "custid": 1001,
        //   "dcode": 12,
        //   "visit_date": "...",
        //   "chief_complaint": "...",
        //   "symptoms": "...",
        //   "examination": "...",
        //   "diagnosis": "...",
        //   "advise": "...",
        //   "sheet_status": "DRAFT",
        //   "symptom_list": [...],
        //   "diagnosis_list": [...],
        //   "prescription": { "pr_code": "...", "items": [...] },
        //   "investigation": { "inv_code": "...", "tests": [...] }
        // }
        // ─────────────────────────────────────────────────────────
        [HttpGet("by-visit")]
        public async Task<IActionResult> GetByVisit(
    [FromQuery] string? op_id, [FromQuery] string? ip_id)
        {
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("op_id or ip_id is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetCaseSheetByVisit(op_id, ip_id, tenant);

            if (data == null)
                return NotFound("No case sheet found for this visit");

            return Ok(data);
        }

        [HttpGet("prescription")]
        public async Task<IActionResult> GetPrescription(
            [FromQuery] string? op_id, [FromQuery] string? ip_id)
        {
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("op_id or ip_id is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetPrescription(op_id, ip_id, tenant);

            if (data == null)
                return NotFound("No prescription found for this visit");

            return Ok(data);
        }

        [HttpGet("investigation")]
        public async Task<IActionResult> GetInvestigation(
            [FromQuery] string? op_id, [FromQuery] string? ip_id)
        {
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("op_id or ip_id is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetInvestigation(op_id, ip_id, tenant);

            if (data == null)
                return NotFound("No investigation found for this visit");

            return Ok(data);
        }
        // ─────────────────────────────────────────────────────────
        // GET api/CaseSheet/history?custid=...&pageNo=1&pageSize=10
        // Returns all past case sheets for a patient (for EMR view)
        // ─────────────────────────────────────────────────────────
        [HttpGet("history")]
        public async Task<IActionResult> GetHistory(
            [FromQuery] decimal custid,
            [FromQuery] int pageNo = 1,
            [FromQuery] int pageSize = 10)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetPatientHistory(custid, tenant, pageSize, pageNo);
            return Ok(data);
        }

        // ─────────────────────────────────────────────────────────
        // GET api/CaseSheet/icd-search?query=fever&limit=20
        // Search ICD-10 codes for diagnosis autocomplete
        // ─────────────────────────────────────────────────────────
        [HttpGet("icd-search")]
        public async Task<IActionResult> IcdSearch(
            [FromQuery] string query,
            [FromQuery] int limit = 20)
        {
            if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
                return BadRequest("Query must be at least 2 characters");

            var data = await cls.SearchIcd(query, limit);
            return Ok(data);
        }

        // ─────────────────────────────────────────────────────────
        // PUT api/CaseSheet/investigation/result
        //
        // Update a lab/investigation test result.
        // {
        //   "inv_det_id": "<uuid>",
        //   "result_value": "13.5 g/dL",
        //   "result_notes": "Within normal range",
        //   "result_status": "COMPLETED"
        // }
        // ─────────────────────────────────────────────────────────
        [HttpPost("investigation/result")]
        public async Task<IActionResult> UpdateResult(
            [FromBody] UpdateInvestigationResultRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();

            if (string.IsNullOrWhiteSpace(req.inv_det_id))
                return BadRequest("inv_det_id is required");

            var res = await cls.UpdateInvestigationResult(req, tenant);
            return Ok(res);
        }

        // ─────────────────────────────────────────────────────────
        // DELETE api/CaseSheet/prescription/delete?pr_code=...
        // Soft delete a prescription
        // ─────────────────────────────────────────────────────────
        [HttpGet("prescription/delete")]
        public async Task<IActionResult> DeletePrescription([FromQuery] string pr_code)
        {
            if (string.IsNullOrWhiteSpace(pr_code))
                return BadRequest("pr_code is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.DeletePrescription(pr_code, tenant);
            return Ok(res);
        }

        // ─────────────────────────────────────────────────────────
        // DELETE api/CaseSheet/investigation/delete?inv_id=...
        // Soft delete an investigation order
        // ─────────────────────────────────────────────────────────
        [HttpGet("investigation/delete")]
        public async Task<IActionResult> DeleteInvestigation([FromQuery] string inv_id)
        {
            if (string.IsNullOrWhiteSpace(inv_id))
                return BadRequest("inv_id is required");

            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.DeleteInvestigation(inv_id, tenant);
            return Ok(res);
        }
        [HttpGet("getall")]
        public async Task<IActionResult> GetAll()
        {
            var result = await cls.GetAllIcd();

            if (result == null || result.Count == 0)
                return NotFound("No ICD records found");

            return Ok(result);
        }
        [HttpGet("investigation/all")]
        public async Task<IActionResult> GetAllInvestigations(
[FromQuery] string? search = "")
        {
            var tenant = Request.Headers["tenant_code"].ToString();

            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            var result = await cls.GetAllInvestigations(tenant, search);

            return Ok(result);
        }
        [HttpPost("prescription/save")]
        public async Task<IActionResult> SavePrescriptionOnly([FromBody] SavePrescriptionOnlyRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SavePrescriptionOnly(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        [HttpGet("prescription/list")]
        public async Task<IActionResult> GetPrescriptionList([FromQuery] string? op_id, [FromQuery] string? ip_id)
        {
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("op_id or ip_id is required");
            var tenant = Request.Headers["tenant_code"].ToString();
            return Ok(await cls.GetPrescriptionList(op_id, ip_id, tenant));
        }
        // ─────────────────────────────────────────────────────────
        // GET api/CaseSheet/prescription/last-visit?custid=1001
        // Optional: &exclude_op_id=<uuid>  or  &exclude_ip_id=<uuid>
        // Returns the patient's last visit prescription(s).
        // ─────────────────────────────────────────────────────────
        [HttpGet("prescription/last-visit")]
        public async Task<IActionResult> GetLastVisitPrescription(
            [FromQuery] decimal custid,
            [FromQuery] string? exclude_op_id,
            [FromQuery] string? exclude_ip_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest("tenant_code header is required");

            if (custid <= 0)
                return BadRequest("custid is required");

            var data = await cls.GetLastVisitPrescription(custid, tenant, exclude_op_id, exclude_ip_id);

            if (data == null)
                return NotFound("No previous prescription found for this patient");

            return Ok(data);
        }
        // POST api/CaseSheet/prescription/template/save
        [HttpPost("prescription/template/save")]
        public async Task<IActionResult> SavePrescriptionTemplate([FromBody] SavePrescriptionTemplateRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            var res = await cls.SavePrescriptionTemplate(req, tenant);
            return res.StartsWith("Success") ? Ok(res) : BadRequest(res);
        }

        // GET api/CaseSheet/prescription/template/list?dcode=12&search=fever
        [HttpGet("prescription/template/list")]
        public async Task<IActionResult> GetPrescriptionTemplateList([FromQuery] int? dcode, [FromQuery] string? search)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            return Ok(await cls.GetPrescriptionTemplateList(tenant, dcode, search));
        }

        // GET api/CaseSheet/prescription/template/get?template_id=...
        [HttpGet("prescription/template/get")]
        public async Task<IActionResult> GetPrescriptionTemplate([FromQuery] string template_id)
        {
            if (string.IsNullOrWhiteSpace(template_id)) return BadRequest("template_id is required");
            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetPrescriptionTemplate(template_id, tenant);
            return data == null ? NotFound("Template not found") : Ok(data);
        }

        // POST api/CaseSheet/prescription/template/delete?template_id=...
        [HttpPost("prescription/template/delete")]
        public async Task<IActionResult> DeletePrescriptionTemplate([FromQuery] string template_id)
        {
            if (string.IsNullOrWhiteSpace(template_id)) return BadRequest("template_id is required");
            var tenant = Request.Headers["tenant_code"].ToString();
            return Ok(await cls.DeletePrescriptionTemplate(template_id, tenant));
        }

        // GET api/CaseSheet/prescription/history?custid=1001&pageNo=1&pageSize=10
        // Optional: &exclude_op_id=...  &exclude_ip_id=...  (skip the current visit)
        [HttpGet("prescription/history")]
        public async Task<IActionResult> GetPrescriptionVisitHistory(
            [FromQuery] decimal custid,
            [FromQuery] int pageNo = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? exclude_op_id = null,
            [FromQuery] string? exclude_ip_id = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (custid <= 0) return BadRequest("custid is required");

            return Ok(await cls.GetPrescriptionVisitHistory(custid, tenant, pageNo, pageSize, exclude_op_id, exclude_ip_id));
        }

        // ─────────────────────────────────────────────────────────
        // DOCTOR NOTES CRUD (op_casesheet_doctor_notes)
        // ─────────────────────────────────────────────────────────

        // POST api/CaseSheet/doctor-notes/save
        [HttpPost("doctor-notes/save")]
        public async Task<IActionResult> SaveDoctorNote([FromBody] SaveDoctorNoteRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var (success, message, noteId) = await cls.SaveDoctorNote(req, tenant);
            if (!success) return BadRequest(new { status = "Failed", message });
            return Ok(new { status = "Success", message, note_id = noteId });
        }

        // GET api/CaseSheet/doctor-notes/list?op_id=...&ip_id=...&custid=...&dcode=...
        [HttpGet("doctor-notes/list")]
        public async Task<IActionResult> GetDoctorNotes(
            [FromQuery] string? op_id = null,
            [FromQuery] string? ip_id = null,
            [FromQuery] decimal? custid = null,
            [FromQuery] int? dcode = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            return Ok(await cls.GetDoctorNotes(tenant, op_id, ip_id, custid, dcode));
        }

        // GET api/CaseSheet/doctor-notes/{note_id}
        [HttpGet("doctor-notes/{note_id:guid}")]
        public async Task<IActionResult> GetDoctorNoteById(Guid note_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var data = await cls.GetDoctorNoteById(note_id, tenant);
            return data == null ? NotFound("Doctor note not found") : Ok(data);
        }

        // POST api/CaseSheet/doctor-notes/delete?note_id=...&usercode=...
        [HttpPost("doctor-notes/delete")]
        [HttpDelete("doctor-notes/{note_id:guid}")]
        public async Task<IActionResult> DeleteDoctorNote(Guid note_id, [FromQuery] int? usercode = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var res = await cls.DeleteDoctorNote(note_id, tenant, usercode);
            return res == "Success" ? Ok(new { status = "Success", message = res }) : NotFound(new { status = "Failed", message = res });
        }

        // POST api/CaseSheet/referral/save
        [HttpPost("referral/save")]
        public async Task<IActionResult> SaveReferral([FromBody] SaveCaseSheetReferralRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var (success, message, sheetId) = await cls.SaveCaseSheetReferral(req, tenant);
            if (!success) return BadRequest(new { status = "Failed", message });
            return Ok(new { status = "Success", message, sheet_id = sheetId });
        }

        // PUT/POST api/CaseSheet/referral/update
        [HttpPost("referral/update")]
        public async Task<IActionResult> UpdateReferral([FromBody] SaveCaseSheetReferralRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var (success, message, sheetId) = await cls.UpdateCaseSheetReferral(req, tenant);
            if (!success) return BadRequest(new { status = "Failed", message });
            return Ok(new { status = "Success", message, sheet_id = sheetId });
        }

        // GET api/CaseSheet/referral/get?op_id=...&ip_id=...&sheet_id=...
        [HttpGet("referral/get")]
        public async Task<IActionResult> GetReferral(
            [FromQuery] string? op_id = null,
            [FromQuery] string? ip_id = null,
            [FromQuery] string? sheet_id = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");

            var data = await cls.GetCaseSheetReferral(op_id, ip_id, sheet_id, tenant);
            return data == null ? NotFound(new { status = "Failed", message = "Referral details not found" }) : Ok(data);
        }

        // GET api/CaseSheet/visit-billing-status?op_id=...&ip_id=...&status=UNBILLED|UNPAID|PAID
        [HttpGet("visit-billing-status")]
        public async Task<IActionResult> GetVisitBillingStatus(
            [FromQuery] string? op_id = null,
            [FromQuery] string? ip_id = null,
            [FromQuery] string? status = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id))
                return BadRequest("Either op_id or ip_id is required");

            var result = await cls.GetVisitBillingStatus(op_id, ip_id, status, tenant);
            return Ok(result);
        }

        // GET api/CaseSheet/clinical-summary?op_id=...&ip_id=...&sheet_id=...
        [HttpGet("clinical-summary")]
        public async Task<IActionResult> GetClinicalSummary(
            [FromQuery] string? op_id = null,
            [FromQuery] string? ip_id = null,
            [FromQuery] string? sheet_id = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant)) return BadRequest("tenant_code header is required");
            if (string.IsNullOrWhiteSpace(op_id) && string.IsNullOrWhiteSpace(ip_id) && string.IsNullOrWhiteSpace(sheet_id))
                return BadRequest("op_id, ip_id, or sheet_id is required");

            var data = await cls.GetClinicalSummary(op_id, ip_id, sheet_id, tenant);
            if (data == null)
                return NotFound("No case sheet found for this visit");

            return Ok(data);
        }
    }
}