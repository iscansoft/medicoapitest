namespace medico_backend.Model
{
    public class OpDashboardResponse
    {
        public string date_from { get; set; } = string.Empty;
        public string date_to { get; set; } = string.Empty;
        public int? bhcode { get; set; }
        public int? dcode { get; set; }

        public OpDashboardKpis kpis { get; set; } = new();
        public OpServiceWiseTokens service_wise_tokens { get; set; } = new();
        public OpIncomeSummary op_income { get; set; } = new();
        public OpQueueStatusSummary today_queue { get; set; } = new();
        public OpUpcomingAppointmentsSummary upcoming_appointments { get; set; } = new();
        public List<OpHourlyPatientFlowItem> hourly_patient_flow { get; set; } = new();
        public List<OpStatusGraphItem> doctor_status_graph { get; set; } = new();
    }

    public class OpDashboardKpis
    {
        public int total_op { get; set; }
        public int yesterday_total_op { get; set; }
        public int new_visits { get; set; }
        public int yesterday_new_visits { get; set; }
        public int followup_visits { get; set; }
        public int yesterday_followup_visits { get; set; }
        public int active_doctors { get; set; }
        public int total_doctors { get; set; }
        public int appointments_booked { get; set; }
        public int yesterday_appointments_booked { get; set; }
    }

    public class OpServiceWiseTokens
    {
        public int total_tokens { get; set; }
        public int consultation_tokens { get; set; }
        public int dressing_tokens { get; set; }
        public int service_tokens { get; set; }
        public List<OpServiceTokenDetail> services { get; set; } = new();
    }

    public class OpServiceTokenDetail
    {
        public int? service_id { get; set; }
        public string service_name { get; set; } = string.Empty;
        public string? token_prefix { get; set; }
        public string category { get; set; } = string.Empty; // CONSULTATION | DRESSING | SERVICE
        public int token_count { get; set; }
    }

    public class OpIncomeSummary
    {
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal net_amount { get; set; }
    }

    public class OpStatusMasterItem
    {
        public string status_code { get; set; } = string.Empty;
        public string display_status_name { get; set; } = string.Empty;
        public int display_no { get; set; }
        public int total_count { get; set; }
    }

    public class OpQueueStatusSummary
    {
        public int total_tokens { get; set; }
        public List<OpStatusMasterItem> statuses { get; set; } = new();
        public List<OpDoctorQueueRow> doctors { get; set; } = new();
    }

    public class OpDoctorQueueRow
    {
        public int dcode { get; set; }
        public string doctor_name { get; set; } = string.Empty;
        public string department_name { get; set; } = string.Empty;
        public string? first_token { get; set; }
        public string? last_token { get; set; }
        public string? current_token { get; set; }
        public int total_tokens { get; set; }
        public List<OpDoctorStatusCount> status_counts { get; set; } = new();
    }

    public class OpDoctorStatusCount
    {
        public string status_code { get; set; } = string.Empty;
        public string display_status_name { get; set; } = string.Empty;
        public int count { get; set; }
    }

    public class OpUpcomingAppointmentsSummary
    {
        public int future_appointment_count { get; set; }
        public bool uses_slots { get; set; }
        public List<OpDoctorScheduleItem> doctor_schedules { get; set; } = new();
    }

    public class OpDoctorScheduleItem
    {
        public int dcode { get; set; }
        public string doctor_name { get; set; } = string.Empty;
        public string department_name { get; set; } = string.Empty;
        public DateOnly appointment_date { get; set; }
        public int bookings_count { get; set; }
        public int? booked_slots { get; set; }
        public int? available_slots { get; set; }
        public List<OpSlotDetailItem> slots { get; set; } = new();
    }

    public class OpSlotDetailItem
    {
        public Guid slot_detail_id { get; set; }
        public string start_time { get; set; } = string.Empty;
        public string end_time { get; set; } = string.Empty;
        public int max_patients { get; set; }
        public int booked_count { get; set; }
        public int remaining_seats { get; set; }
        public string slot_status { get; set; } = string.Empty;
    }

    public class OpHourlyPatientFlowItem
    {
        public int hour { get; set; }
        public string label { get; set; } = string.Empty;
        public int patient_count { get; set; }
        public int booked_count { get; set; }
        public int walkin_count { get; set; }
        public double avg_waiting_mins { get; set; }
        public List<string> booked_times { get; set; } = new();
    }

    public class OpStatusGraphItem
    {
        public string status_code { get; set; } = string.Empty;
        public string display_status_name { get; set; } = string.Empty;
        public int count { get; set; }
        public decimal percentage { get; set; }
    }
}
