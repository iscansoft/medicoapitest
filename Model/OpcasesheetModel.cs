using Dapper.Contrib.Extensions;


namespace medico_backend.Model
{

    [Table("op_case_sheet")]
    public class OpCaseSheetModel
    {
        [ExplicitKey]
        public Guid sheet_id { get; set; } = Guid.NewGuid();
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public DateTime? visit_date { get; set; } = DateTime.UtcNow.Date;


        // Clinical notes
        public string? chief_complaint { get; set; }
        public string? symptoms { get; set; }
        public string? examination { get; set; }
        public string? advise { get; set; }
        public string? notes { get; set; }


        // Follow up
        public DateTime? followup_date { get; set; }
        public string? followup_notes { get; set; }


        // Status
        public bool refer_to_ip { get; set; } = false;
        public bool referred_to_visiting_doctor { get; set; } = false;   // NEW
        //public string? visiting_doctor_name { get; set; }
        public bool referred_to_operation { get; set; } = false;
        public string? ot_procedure_name { get; set; }
        public List<VisitingDoctorItem> visiting_doctor_list { get; set; } = new();
        public bool is_consulted { get; set; } = false;
        public string sheet_status { get; set; } = "DRAFT";  // DRAFT / FINAL


        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public DateTime updated_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_case_sheet_diagnosis")]
    public class OpCaseSheetDiagnosisModel
    {
        [ExplicitKey]
        public Guid diag_id { get; set; } = Guid.NewGuid();
        public Guid sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public DateTime visit_date { get; set; }


        public int sno { get; set; }


        // ICD-10
        public string? icd_code { get; set; }
        public string? icd_description { get; set; }
        public string? diagnosis_text { get; set; }


        // Classification
        public string? diagnosis_type { get; set; }   // PRIMARY / SECONDARY / COMORBIDITY
        public string? condition_type { get; set; }   // ACUTE / CHRONIC / FOLLOWUP
        public string? severity { get; set; }         // MILD / MODERATE / SEVERE
        public string status { get; set; } = "ACTIVE"; // ACTIVE / RESOLVED / ONGOING


        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_case_sheet_symptoms")]
    public class OpCaseSheetSymptomModel
    {
        [ExplicitKey]
        public Guid symptom_id { get; set; } = Guid.NewGuid();
        public Guid sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int sno { get; set; }


        public string symptom_text { get; set; } = string.Empty;
        public string? duration { get; set; }
        public string? severity { get; set; }  // MILD / MODERATE / SEVERE
        public string? notes { get; set; }


        public string? tenant_code { get; set; }
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_prescription_master")]
    public class OpPrescriptionMasterModel
    {
        [ExplicitKey]
        public Guid pr_id { get; set; } = Guid.NewGuid();
        public string pr_code { get; set; } = string.Empty;   // PR/2026/06/0001
        public Guid? sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public DateTime visit_date { get; set; }


        public DateTime pr_date { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public bool is_dispensed { get; set; } = false;


        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public DateTime updated_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_prescription_detail")]
    public class OpPrescriptionDetailModel
    {
        [ExplicitKey]
        public Guid pr_det_id { get; set; } = Guid.NewGuid();
        public Guid pr_id { get; set; }
        public string pr_code { get; set; } = string.Empty;
        public Guid? diag_id { get; set; }
        public int sno { get; set; }


        // Drug info
        public string drug_name { get; set; } = string.Empty;
        public decimal? drug_code { get; set; }
        public string? generic_name { get; set; }
        public string? drug_category { get; set; }


        // Dosage
        public string morning { get; set; } = "0";
        public string afternoon { get; set; } = "0";
        public string evening { get; set; } = "0";
        public string night { get; set; } = "0";
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
        public string? dose_unit { get; set; } //unit master of pharmacy
        public bool before_food { get; set; } = false;
        public bool after_food { get; set; } = false;
        public int? days { get; set; }
        public string? frequency { get; set; }   // Daily / Weekly twice / Alternate days ...
        public string? category { get; set; } //tab,syr
        public string? dosage { get; set; } //mg,ml,gm
        public string? time { get; set; }  //5min,10min
        public decimal? qty { get; set; }
        public string? route { get; set; }   // ORAL / IV / IM / TOPICAL


        // Billing
        public decimal? rate { get; set; }
        public decimal? mrp { get; set; }
        public bool is_billed { get; set; } = false;

        // Batch
        public string? batch_no { get; set; }
        public DateTime? batch_expiry_date { get; set; }
        public long? stockcode { get; set; }
        public long? warehousecode { get; set; }


        public string? notes { get; set; }
        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_investigation_master")]
    public class OpInvestigationMasterModel
    {
        [ExplicitKey]
        public Guid inv_id { get; set; } = Guid.NewGuid();
        public string inv_code { get; set; } = string.Empty;   // INV/2026/06/0001
        public Guid? sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public DateTime visit_date { get; set; }


        public DateTime inv_date { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public string? notes { get; set; }
        public bool is_urgent { get; set; } = false;
        public string status { get; set; } = "ORDERED";  // ORDERED / PARTIAL / COMPLETED


        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public DateTime updated_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    [Table("op_investigation_detail")]
    public class OpInvestigationDetailModel
    {
        [ExplicitKey]
        public Guid inv_det_id { get; set; } = Guid.NewGuid();
        public Guid inv_id { get; set; }
        public Guid? diag_id { get; set; }
        public int sno { get; set; }


        public string test_name { get; set; } = string.Empty;
        public int? test_code { get; set; }
        public string? test_category { get; set; }


        public decimal quantity { get; set; } = 1;
        public decimal? rate { get; set; }
        public decimal? amount { get; set; }
        public decimal? discount { get; set; }
        public string? notes { get; set; }


        // Result tracking
        public string result_status { get; set; } = "PENDING";  // PENDING / COMPLETED
        public string? result_value { get; set; }
        public DateTime? result_date { get; set; }
        public string? result_notes { get; set; }


        public bool is_billed { get; set; } = false;
        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public DateTime updated_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }


    // ─────────────────────────────────────────────────────────────
    // REQUEST SHAPES
    // ─────────────────────────────────────────────────────────────


    /// <summary>
    /// Save the full OP Case Sheet in one call.
    /// Vitals are NOT included here — use the existing
    /// POST api/OpRegistration/save-vitals endpoint.
    /// </summary>
    public class SaveCaseSheetRequest
    {
        // Visit identifiers
        public string? op_id { get; set; } = string.Empty;
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }


        // null = new sheet; provide sheet_id to update existing
        public string? sheet_id { get; set; }


        // Clinical notes (free text)
        public string? chief_complaint { get; set; }
        public string? symptoms { get; set; }        // free-text paragraph (legacy support)
        public string? examination { get; set; }
        public string? advise { get; set; }
        public string? notes { get; set; }


        // Follow up
        public DateTime? followup_date { get; set; }
        public string? followup_notes { get; set; }


        // Sheet status
        public bool refer_to_ip { get; set; } = false;
        public bool referred_to_visiting_doctor { get; set; } = false;   // NEW
        public bool referred_to_operation { get; set; } = false;
        public string? ot_procedure_name { get; set; }
        public List<VisitingDoctorItem> visiting_doctor_list { get; set; } = new();
        public string sheet_status { get; set; } = "DRAFT";  // DRAFT / FINAL


        // Structured symptoms list
        public List<CaseSheetSymptomItem> symptom_list { get; set; } = new();


        // Structured diagnosis list
        public List<CaseSheetDiagnosisItem> diagnosis_list { get; set; } = new();


        // Prescription
        public CaseSheetPrescriptionRequest? prescription { get; set; }


        // Investigation
        public CaseSheetInvestigationRequest? investigation { get; set; }
    }


    public class CaseSheetSymptomItem
    {
        public int sno { get; set; }
        public string symptom_text { get; set; } = string.Empty;
        public string? duration { get; set; }        // "3 days", "1 week"
        public string? severity { get; set; }        // MILD / MODERATE / SEVERE
        public string? notes { get; set; }
    }


    public class CaseSheetDiagnosisItem
    {
        public int sno { get; set; }
        public string? icd_code { get; set; }
        public string? icd_description { get; set; }
        public string? diagnosis_text { get; set; }
        public string? diagnosis_type { get; set; }  // PRIMARY / SECONDARY / COMORBIDITY
        public string? condition_type { get; set; }  // ACUTE / CHRONIC / FOLLOWUP
        public string? severity { get; set; }        // MILD / MODERATE / SEVERE
        public string status { get; set; } = "ACTIVE";
    }


    public class CaseSheetPrescriptionRequest
    {
        /// <summary>null = new. Provide pr_code to update existing.</summary>
        public string? pr_code { get; set; }
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public List<CaseSheetPrescriptionItem> items { get; set; } = new();
    }


    public class CaseSheetPrescriptionItem
    {
        public int sno { get; set; }
        public string? diag_id { get; set; }         // link to specific diagnosis
        public string drug_name { get; set; } = string.Empty;
        public decimal? drug_code { get; set; }
        public string? generic_name { get; set; }
        public string? drug_category { get; set; }
        public string morning { get; set; } = "0";
        public string afternoon { get; set; } = "0";
        public string evening { get; set; } = "0";
        public string night { get; set; } = "0";
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
        public string? dose_unit { get; set; }
        public bool before_food { get; set; } = false;
        public bool after_food { get; set; } = false;
        public int? days { get; set; }
        public string? frequency { get; set; }   // Daily / Weekly twice / Alternate days ...
        public string? category { get; set; }
        public string? dosage { get; set; }
        public string? time { get; set; }
        public decimal? qty { get; set; }
        public string? route { get; set; }
        public decimal? rate { get; set; }
        public decimal? mrp { get; set; }

        // Batch
        public string? batch_no { get; set; }
        public DateTime? batch_expiry_date { get; set; }
        public long? stockcode { get; set; }
        public long? warehousecode { get; set; }

        public string? notes { get; set; }
    }


    public class CaseSheetInvestigationRequest
    {
        /// <summary>null = new. Provide inv_id to update existing.</summary>
        public string? inv_id { get; set; }
        public string? notes { get; set; }
        public bool is_urgent { get; set; } = false;
        public List<CaseSheetInvestigationItem> tests { get; set; } = new();
    }


    public class CaseSheetInvestigationItem
    {
        public int sno { get; set; }
        public string? diag_id { get; set; }         // link to specific diagnosis
        public string test_name { get; set; } = string.Empty;
        public int? test_code { get; set; }
        public string? test_category { get; set; }
        public decimal quantity { get; set; } = 1;
        public decimal? rate { get; set; }
        public decimal? amount { get; set; }
        public decimal? discount { get; set; }
        public string? notes { get; set; }
    }


    // ─────────────────────────────────────────────────────────────
    // FINALIZE REQUEST
    // ─────────────────────────────────────────────────────────────
    public class FinalizeCaseSheetRequest
    {
        public string sheet_id { get; set; } = string.Empty;
        public bool is_consulted { get; set; } = true;
    }


    // ─────────────────────────────────────────────────────────────
    // UPDATE RESULT REQUEST
    // ─────────────────────────────────────────────────────────────
    public class UpdateInvestigationResultRequest
    {
        public string inv_det_id { get; set; } = string.Empty;
        public string? result_value { get; set; }
        public string? result_notes { get; set; }
        public string result_status { get; set; } = "COMPLETED";
    }


    // ─────────────────────────────────────────────────────────────
    // RESPONSE / VIEW SHAPES
    // ─────────────────────────────────────────────────────────────


    public class CaseSheetViewModel
    {
        public string? sheet_id { get; set; }
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public DateTime? visit_date { get; set; }


        // Clinical notes
        public string? chief_complaint { get; set; }
        public string? symptoms { get; set; }
        public string? examination { get; set; }
        public string? advise { get; set; }
        public string? notes { get; set; }


        // Follow up
        public DateTime? followup_date { get; set; }
        public string? followup_notes { get; set; }


        // Status
        public bool is_consulted { get; set; }
        public string? sheet_status { get; set; }
        public bool refer_to_ip { get; set; } = false;
        public bool referred_to_visiting_doctor { get; set; } = false;   // NEW
        public bool referred_to_operation { get; set; } = false;
        public string? ot_procedure_name { get; set; }
        public List<OpCaseSheetVisitingDoctorModel> visiting_doctor_list { get; set; } = new();


        // Structured lists
        public List<OpCaseSheetSymptomModel> symptom_list { get; set; } = new();
        public List<OpCaseSheetDiagnosisModel> diagnosis_list { get; set; } = new();


        // Prescription
        public CaseSheetPrescriptionViewModel? prescription { get; set; }

        public List<CaseSheetPrescriptionViewModel> prescription_list { get; set; } = new();
        // Investigation
        public CaseSheetInvestigationViewModel? investigation { get; set; }
    }


    public class CaseSheetPrescriptionViewModel
    {
        public string? pr_id { get; set; }
        public string? pr_code { get; set; }
        public DateTime? pr_date { get; set; }
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public bool is_dispensed { get; set; }
        public List<OpPrescriptionDetailModel> items { get; set; } = new();
    }


    public class CaseSheetInvestigationViewModel
    {
        public string? inv_id { get; set; }
        public string? inv_code { get; set; }
        public DateTime? inv_date { get; set; }
        public string? notes { get; set; }
        public bool is_urgent { get; set; }
        public string? status { get; set; }
        public List<OpInvestigationDetailModel> tests { get; set; } = new();
    }
    [Table("icd_master")]
    public class IcdMasterModel
    {
        [Key]
        public int icd_id { get; set; }

        public string icd_code { get; set; } = string.Empty;

        public string icd_description { get; set; } = string.Empty;

        public string? icd_category { get; set; }

        public string? icd_chapter { get; set; }

        public bool is_active { get; set; } = true;
    }
    [Table("doctor_patient_visit_track")]
    public class DoctorPatientVisitTrack
    {
        [ExplicitKey] public string? visittrackid { get; set; }
        public int? dcode { get; set; }
        public decimal? custid { get; set; }
        public DateTime? episode_start_date { get; set; }
        public int visit_count_used { get; set; }
        public DateTime? last_visit_date { get; set; }
        public string? tenant_code { get; set; }
    }
    [Table("op_case_sheet_visiting_doctors")]
    public class OpCaseSheetVisitingDoctorModel
    {
        [ExplicitKey]
        public Guid visiting_doc_id { get; set; } = Guid.NewGuid();
        public Guid sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int sno { get; set; }

        public string doctor_name { get; set; } = string.Empty;
        public int? dcode { get; set; }
        public string? notes { get; set; }

        public string? tenant_code { get; set; }
        public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
    }

    public class VisitingDoctorItem
    {
        public int sno { get; set; }
        public string doctor_name { get; set; } = string.Empty;
        public int? dcode { get; set; }
        public string? notes { get; set; }
    }
    public class SavePrescriptionOnlyRequest
    {
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public CaseSheetPrescriptionRequest prescription { get; set; } = new();
    }
    public class LastVisitPrescriptionViewModel
    {
        public decimal custid { get; set; }
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public DateTime? visit_date { get; set; }
        public int dcode { get; set; }
        public string? doctor_name { get; set; }

        // all prescriptions of that visit, newest first
        public List<CaseSheetPrescriptionViewModel> prescription_list { get; set; } = new();
    }
    [Table("op_prescription_template")]
    public class OpPrescriptionTemplateModel
    {
        [ExplicitKey] public Guid template_id { get; set; } = Guid.NewGuid();
        public string template_name { get; set; } = string.Empty;
        public string? description { get; set; }
        public int dcode { get; set; }
        public bool is_shared { get; set; } = false;
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; } = false;
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
    }

    [Table("op_prescription_template_detail")]
    public class OpPrescriptionTemplateDetailModel
    {
        [ExplicitKey] public Guid tmpl_det_id { get; set; } = Guid.NewGuid();
        public Guid template_id { get; set; }
        public int sno { get; set; }
        public string drug_name { get; set; } = string.Empty;
        public decimal? drug_code { get; set; }
        public string? generic_name { get; set; }
        public string? drug_category { get; set; }
        public string morning { get; set; } = "0";
        public string afternoon { get; set; } = "0";
        public string evening { get; set; } = "0";
        public string night { get; set; } = "0";
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
        public string? dose_unit { get; set; }
        public bool before_food { get; set; }
        public bool after_food { get; set; }
        public int? days { get; set; }
        public string? frequency { get; set; }   // Daily / Weekly twice / Alternate days ...
        public decimal? qty { get; set; }
        public string? route { get; set; }
        public string? notes { get; set; }
        public string? tenant_code { get; set; }
        public bool isdeleted { get; set; }
        public DateTime created_at { get; set; }
    }

    // Request: items reuse your existing CaseSheetPrescriptionItem shape,
    // so the UI can send the same drug rows it already has on screen.
    public class SavePrescriptionTemplateRequest
    {
        public string? template_id { get; set; }          // null = new, value = update
        public string template_name { get; set; } = string.Empty;
        public string? description { get; set; }
        public int dcode { get; set; }
        public bool is_shared { get; set; } = false;
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public List<CaseSheetPrescriptionItem> items { get; set; } = new();
    }

    public class PrescriptionTemplateViewModel
    {
        public string? template_id { get; set; }
        public string? template_name { get; set; }
        public string? description { get; set; }
        public int dcode { get; set; }
        public string? doctor_name { get; set; }
        public bool is_shared { get; set; }
        public string? topremarks { get; set; }
        public string? bottonremarks { get; set; }
        public int item_count { get; set; }
        public DateTime? updated_at { get; set; }
        public List<OpPrescriptionTemplateDetailModel> items { get; set; } = new();
    }

    // One row per past visit with its prescriptions
    public class PrescriptionVisitHistoryViewModel
    {
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public string? op_number { get; set; }
        public string? ip_number { get; set; }
        public DateTime? visit_date { get; set; }
        public int dcode { get; set; }
        public string? doctor_name { get; set; }
        public List<CaseSheetPrescriptionViewModel> prescription_list { get; set; } = new();
    }

    [Table("op_casesheet_doctor_notes")]
    public class OpCaseSheetDoctorNoteModel
    {
        [ExplicitKey]
        public Guid note_id { get; set; } = Guid.NewGuid();
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public string? notes { get; set; }
        public DateTime entereddate { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public DateTime updateddate { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        public string? tenant_code { get; set; }
        public int? usercode { get; set; }
        public bool isdeleted { get; set; } = false;
        [Write(false)]
        public string? doctor_name { get; set; }
    }

    public class SaveDoctorNoteRequest
    {
        public string? note_id { get; set; }   // null = create, value = update
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public string? notes { get; set; }
        public int? usercode { get; set; }
    }

    public class SaveCaseSheetReferralRequest
    {
        public string? sheet_id { get; set; }
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public bool refer_to_ip { get; set; } = false;
        public bool referred_to_operation { get; set; } = false;
        public string? ot_procedure_name { get; set; }
        public bool referred_to_visiting_doctor { get; set; } = false;
        public List<VisitingDoctorItem> visiting_doctor_list { get; set; } = new();
    }

    public class CaseSheetReferralViewModel
    {
        public Guid sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }
        public int dcode { get; set; }
        public bool refer_to_ip { get; set; }
        public bool referred_to_operation { get; set; }
        public string? ot_procedure_name { get; set; }
        public bool referred_to_visiting_doctor { get; set; }
        public List<OpCaseSheetVisitingDoctorModel> visiting_doctor_list { get; set; } = new();
    }

    public class CaseSheetClinicalSummaryViewModel
    {
        public string sheet_id { get; set; } = string.Empty;
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public decimal custid { get; set; }
        public string? custcode { get; set; }
        public string? initial { get; set; }
        public string? patient_name { get; set; }
        public string? gender { get; set; }
        public int? ageyears { get; set; }
        public int? agemonths { get; set; }
        public int? agedays { get; set; }
        public DateTime? dateofbirth { get; set; }
        public string? mobile { get; set; }
        public int dcode { get; set; }
        public DateTime? visit_date { get; set; }
        public string sheet_status { get; set; } = "DRAFT";
        public string? advise { get; set; }
        public DateTime? followup_date { get; set; }
        public string? followup_notes { get; set; }
        public List<OpCaseSheetDiagnosisModel> diagnosis_list { get; set; } = new();
        public List<CaseSheetPrescriptionViewModel> prescription_list { get; set; } = new();
    }
}