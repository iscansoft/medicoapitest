using Dapper.Contrib.Extensions;

namespace medico_backend.Model
{
    public class DoctorScheduleModels
    {
        // ─────────────────────────────────────────
        // DOCTOR SCHEDULE (separate from ip_nurse_note_schedule)
        // PK = doctor_schedule_id (uuid)
        // ─────────────────────────────────────────
        [Table("doctor_schedule")]
        public class DoctorScheduleModel
        {
            [ExplicitKey] public Guid doctor_schedule_id { get; set; } = Guid.NewGuid();
            public int dcode { get; set; }
            public DateOnly scheduled_date { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
            public TimeOnly scheduled_time { get; set; }
            public TimeOnly? end_time { get; set; }
            public string schedule_type { get; set; } = "ROUND";   // ROUND / SURGERY / CONSULTATION / PROCEDURE / OTHER
            public string title { get; set; } = string.Empty;
            public Guid? ip_id { get; set; }
            public decimal? custid { get; set; }
            public string? location { get; set; }
            public string? instructions { get; set; }
            public string status { get; set; } = "PENDING";        // PENDING / COMPLETED / CANCELLED / MISSED
            public string? remarks { get; set; }
            public int? usercode { get; set; }
            public string? tenant_code { get; set; }
            public bool isdeleted { get; set; } = false;
            public DateTime created_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
            public DateTime updated_at { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);
        }

        public class AddDoctorScheduleRequest
        {
            public int dcode { get; set; }
            public int usercode { get; set; }
            public DateOnly scheduled_date { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
            public TimeOnly scheduled_time { get; set; }
            public TimeOnly? end_time { get; set; }
            public string schedule_type { get; set; } = "ROUND";
            public string title { get; set; } = string.Empty;
            public Guid? ip_id { get; set; }
            public decimal? custid { get; set; }
            public string? location { get; set; }
            public string? instructions { get; set; }
            public string status { get; set; } = "PENDING";
            public string? remarks { get; set; }
        }

        public class UpdateDoctorScheduleRequest
        {
            public Guid doctor_schedule_id { get; set; }
            public int dcode { get; set; }
            public DateOnly scheduled_date { get; set; }
            public TimeOnly scheduled_time { get; set; }
            public TimeOnly? end_time { get; set; }
            public string schedule_type { get; set; } = "ROUND";
            public string title { get; set; } = string.Empty;
            public Guid? ip_id { get; set; }
            public decimal? custid { get; set; }
            public string? location { get; set; }
            public string? instructions { get; set; }
            public string status { get; set; } = "PENDING";
            public string? remarks { get; set; }
        }

        // Quick status change (tick "Completed" / "Cancelled" without resending everything)
        public class UpdateDoctorScheduleStatusRequest
        {
            public Guid doctor_schedule_id { get; set; }
            public string status { get; set; } = "COMPLETED";
            public string? remarks { get; set; }
        }
    }
}