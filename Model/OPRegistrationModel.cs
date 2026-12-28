using Dapper.Contrib.Extensions;

namespace medico_backend.Model
{
    public class OPRegistrationModel
    {
        [Table("op_registration")]
        public class OpRegistrationModel
        {
            [ExplicitKey]
            public Guid op_id { get; set; } = Guid.NewGuid();
            public string op_no { get; set; } = string.Empty;
            public Guid? booking_id { get; set; }
            public string? booking_no { get; set; }
            public Guid? slot_detail_id { get; set; }   
            public decimal custid { get; set; }
            public int dcode { get; set; }
            public int? department_code { get; set; }
            public string visit_type { get; set; } = "NEWVISIT";
            public string reg_type { get; set; } = "WALKIN";    
            public DateOnly visit_date { get; set; }
            public string? token_no { get; set; }   
            public int? queue_no { get; set; }
            public string visit_status { get; set; } = "WAITING";
            public string? notes { get; set; }
            public string? tenant_code { get; set; }
            public bool isdeleted { get; set; } = false;
            public DateTime created_at { get; set; } =
                DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
            public DateTime updated_at { get; set; } =
                DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
            public bool is_direct_walkin { get; set; } = false;
            public int? duty_dcode { get; set; }
            public int? transferred_to_dcode { get; set; }
            public string? transfer_reason { get; set; }
            public bool is_dressing { get; set; } = false;
            public int? service_id { get; set; }
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }


        }

        [Table("patient_vitals")]
        public class PatientVitalsModel
        {
            [ExplicitKey]
            public Guid vital_id { get; set; } = Guid.NewGuid();
            public Guid? op_id { get; set; }          
            public string? op_no { get; set; }        
            public Guid? ip_id { get; set; }          
            public string? ip_no { get; set; }
            public decimal custid { get; set; }
            public int dcode { get; set; }

            // ── Basic Vitals ─────────────────────────────
            public decimal? height_cm { get; set; }
            public decimal? weight_kg { get; set; }
            public decimal? bmi { get; set; }               
            public decimal? temperature_f { get; set; }
            public int? pulse_rate { get; set; }
            public int? respiratory_rate { get; set; }
            public int? bp_systolic { get; set; }
            public int? bp_diastolic { get; set; }
            public decimal? spo2 { get; set; }

            // ── Additional Measurements ───────────────────
            public decimal? sugar_level { get; set; }
            public int? pain_scale { get; set; }
            public decimal? waist_cm { get; set; }          
            public decimal? hip_cm { get; set; }              

            // ── Clinical Examination ──────────────────────
            public string? pedal_oedema { get; set; }       
            public string? jvp { get; set; }               
            public string? cvs { get; set; }               
            public string? rs { get; set; }                 
            public string? cns { get; set; }                
            public string? abdomen { get; set; }            

            // ── Investigations ────────────────────────────
            public string? cardiac_monitor { get; set; }    
            public string? cd_echo { get; set; }            
            public string? blood_chemistry { get; set; }    
            public string? allergy_notes { get; set; }

            // ── Special Dept ──────────────────────────────
            public decimal? hba1c { get; set; }
            public string? ecg_notes { get; set; }
            public decimal? head_circumference_cm { get; set; }

            public string? entered_by { get; set; }
            public string? tenant_code { get; set; }
            public bool isdeleted { get; set; } = false;
            public DateTime created_at { get; set; } =
                DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
            public DateTime updated_at { get; set; } =
                DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        }

        public class UpdateVisitStatusRequest
        {
            public Guid op_id { get; set; }
            public string visit_status { get; set; } = string.Empty;
        }
        // Direct walk-in — no booking needed
        public class DirectWalkinRequest
        {
            public decimal custid { get; set; }
            public int? dcode { get; set; }           // null if patient doesn't know which doctor
            public int? duty_dcode { get; set; }      // assigned at reception if no dcode
            public int? department_code { get; set; }
            public Guid? slot_detail_id { get; set; }
            public string visit_type { get; set; } = "NEWVISIT";
            public string? notes { get; set; }
            public int? service_id { get; set; }
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }
            public int? enteredbhcode { get; set; }
            public int? cntcode { get; set; }
            public List<int>? dcodes { get; set; }
            public List<DirectWalkinDoctorItem>? doctors { get; set; }
        }

        public class DirectWalkinDoctorItem
        {
            public int dcode { get; set; }
            public int? department_code { get; set; }
            public Guid? slot_detail_id { get; set; }
        }

        public class AddDoctorsToOpRequest
        {
            public Guid? op_id { get; set; }
            public decimal? custid { get; set; }
            public List<int> dcodes { get; set; } = new();
            public List<DirectWalkinDoctorItem>? doctors { get; set; }
            public int? department_code { get; set; }
            public string visit_type { get; set; } = "NEWVISIT";
            public string? notes { get; set; }
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }
            public int? enteredbhcode { get; set; }
            public int? cntcode { get; set; }
        }

        // Transfer to another doctor after duty doctor consultation
        public class TransferDoctorRequest
        {
            public Guid op_id { get; set; }
            public int transfer_to_dcode { get; set; }
            public string? transfer_reason { get; set; }
            public Guid? slot_detail_id { get; set; }
            public DateOnly visit_date { get; set; }
            public int? usercode { get; set; }
        }
        public class DoctorBookingListModel
        {
            public Guid booking_id { get; set; }
            public string? booking_no { get; set; }
            public decimal custid { get; set; }

            public string? patient_name { get; set; }

            public int dcode { get; set; }

            public DateOnly appointment_date { get; set; }

            public TimeOnly slot_start_time { get; set; }
            public TimeOnly slot_end_time { get; set; }

            public int token_no { get; set; }

            public string? booking_status { get; set; }
            public string? booking_type { get; set; }

            public string? notes { get; set; }
            public int? usercode { get; set; }
        }
        public class DressingRegistrationRequest
        {
            public decimal custid { get; set; }
            public int dcode { get; set; }
            public int? department_code { get; set; }
            public Guid? slot_detail_id { get; set; }
            public string? notes { get; set; }
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }

        }
        public class CancelOpRequest
        {
            public Guid op_id { get; set; }
            public string? cancel_reason { get; set; }
        }
        public class ServiceRegistrationRequest
        {
            public decimal custid { get; set; }
            public int dcode { get; set; }
            public int service_id { get; set; }
            public int? department_code { get; set; }
            public Guid? slot_detail_id { get; set; }
            public string? notes { get; set; }
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }

        }
        public class ComboRegistrationItemRequest
        {
            public string item_type { get; set; } = "SERVICE"; // "SERVICE" | "DRESSING"
            public int? service_id { get; set; }                // required when item_type = SERVICE
            public double? amount { get; set; }

        }

        public class ComboRegistrationRequest
        {
            public decimal custid { get; set; }
            public int dcode { get; set; }
            public int? department_code { get; set; }
            public Guid? slot_detail_id { get; set; }

            // What the single op_registration row itself represents
            public string primary_type { get; set; } = "CONSULTATION"; // "CONSULTATION" | "SERVICE" | "DRESSING"
            public int? primary_service_id { get; set; }               // required when primary_type = SERVICE/DRESSING
            public string? notes { get; set; }
            public int? enteredbhcode { get; set; }
            public int? cntcode { get; set; }

            // Everything else gets billed onto the SAME op_id, no separate token
            public List<ComboRegistrationItemRequest> additional_items { get; set; } = new();
            public int? usercode { get; set; }
            public string? walkin_time { get; set; }

        }
        // Add services (and/or dressing) to an ALREADY-REGISTERED op visit.
        // No new op_registration row, no token — purely billing line items
        // attached to the existing op_id, same as combo's "additional_items".
        public class AddServicesToOpRequest
        {
            public Guid op_id { get; set; }
            public string? op_no { get; set; }              // optional cross-check against op_id
            public List<ComboRegistrationItemRequest> items { get; set; } = new();
            public int? enteredbhcode { get; set; }
            public int? cntcode { get; set; }
            public int? usercode { get; set; }               // who added it — logged in notes only

        }
        // Response row for "services added to an OP visit"
        public class OpServiceItemModel
        {
            public string? unbilledid { get; set; }
            public string? op_id { get; set; }
            public string? entrytype { get; set; }       // SERVICE | DRESSING
            public int? tcode { get; set; }
            public string? service_name { get; set; }
            public double? rate { get; set; }
            public double? amount { get; set; }
            public double? quantity { get; set; }
            public bool billed_status { get; set; }
            public string? billid { get; set; }
            public DateTime? chargedate { get; set; }
        }

        public class OpServicesResponse
        {
            public Guid op_id { get; set; }
            public string? op_no { get; set; }
            public string? visit_status { get; set; }
            public int total_items { get; set; }
            public double total_amount { get; set; }
            public double unbilled_amount { get; set; }
            public List<OpServiceItemModel> items { get; set; } = new();
        }
    }
}
