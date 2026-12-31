namespace medico_backend.Model
{
    public class IpDashboardResponse
    {
        public string date_from { get; set; } = string.Empty;
        public string date_to { get; set; } = string.Empty;
        public int? bhcode { get; set; }
        public int? dcode { get; set; }

        public IpDashboardKpis kpis { get; set; } = new();
        public List<IpWardOccupancyRow> ward_wise_status { get; set; } = new();
        public IpPatientAdvanceSummary patient_advance { get; set; } = new();
        public List<IpLongStayPatientItem> long_stay_patients { get; set; } = new();
        public IpOtMovementSummary ot_movement { get; set; } = new();
        public List<IpBedTransferItem> bed_transfers { get; set; } = new();
        public List<IpAdmissionDischargeTrendItem> daily_admitted_vs_discharged { get; set; } = new();
        public IpBedStatusAllocation bed_status_allocation { get; set; } = new();
        public List<IpVisitingDoctorDetailItem> visiting_doctor_details { get; set; } = new();
    }

    public class IpDashboardKpis
    {
        public int active_admissions { get; set; }
        public int yesterday_active_admissions { get; set; }
        public int available_beds { get; set; }
        public int occupied_beds { get; set; }
        public int not_cleaned_beds { get; set; }
        public int total_beds { get; set; }
        public int discharged_today { get; set; }
        public int admitted_today { get; set; }
        public int long_stay_count { get; set; }
    }

    public class IpWardOccupancyRow
    {
        public int wrdcode { get; set; }
        public string ward_name { get; set; } = string.Empty;
        public int patients_count { get; set; }
        public int total_beds { get; set; }
        public int available_beds { get; set; }
        public int occupied_beds { get; set; }
        public int not_cleaned_beds { get; set; }
        public int pending_discharge { get; set; }
        public int discharged_today { get; set; }
    }

    public class IpPatientAdvanceSummary
    {
        public decimal advance_collected { get; set; }
        public decimal refunds_issued { get; set; }
        public decimal net_deposits { get; set; }
    }

    public class IpLongStayPatientItem
    {
        public Guid ip_id { get; set; }
        public string ip_no { get; set; } = string.Empty;
        public decimal custid { get; set; }
        public string patient_name { get; set; } = string.Empty;
        public int stay_days { get; set; }
        public string ward_name { get; set; } = string.Empty;
    }

    public class IpOtMovementSummary
    {
        public int ip_patients_in_ot { get; set; }
        public List<IpOtRoomItem> rooms { get; set; } = new();
    }

    public class IpOtRoomItem
    {
        public int ot_id { get; set; }
        public string ot_name { get; set; } = string.Empty;
        public string status { get; set; } = string.Empty;
        public string doctor_name { get; set; } = string.Empty;
        public string specialty { get; set; } = string.Empty;
        public string procedure_name { get; set; } = string.Empty;
        public string patient_name { get; set; } = string.Empty;
        public string? scheduled_time { get; set; }
    }

    public class IpBedTransferItem
    {
        public int transferid { get; set; }
        public decimal custid { get; set; }
        public string patient_name { get; set; } = string.Empty;
        public string from_ward { get; set; } = string.Empty;
        public string to_ward { get; set; } = string.Empty;
        public DateTime? transfer_date { get; set; }
        public string status { get; set; } = string.Empty;
    }

    public class IpAdmissionDischargeTrendItem
    {
        public string label { get; set; } = string.Empty;
        public int admissions { get; set; }
        public int discharges { get; set; }
    }

    public class IpBedStatusAllocation
    {
        public int total_beds { get; set; }
        public int occupied_beds { get; set; }
        public decimal occupied_percent { get; set; }
        public int available_beds { get; set; }
        public decimal available_percent { get; set; }
        public int not_cleaned_beds { get; set; }
        public decimal not_cleaned_percent { get; set; }
    }

    public class IpVisitingDoctorDetailItem
    {
        public Guid ip_id { get; set; }
        public string ip_no { get; set; } = string.Empty;
        public decimal custid { get; set; }
        public string patient_name { get; set; } = string.Empty;
        public int stay_days { get; set; }
        public string visiting_doctor { get; set; } = string.Empty;
        public string specialty { get; set; } = string.Empty;
        public string visit_purpose { get; set; } = string.Empty;
    }
}
