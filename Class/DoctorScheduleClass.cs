using Dapper;
using medico_backend.Model;
using Npgsql;
using System.Data;
using static medico_backend.Model.DoctorScheduleModels;

namespace medico_backend.Class
{
    // ─────────────────────────────────────────────────────────
    // DOCTOR SCHEDULE — timetable per doctor (dcode).
    // Table: doctor_schedule  (PK: doctor_schedule_id)
    // Unique slot: tenant_code + dcode + scheduled_date + scheduled_time
    //              (only for isdeleted = false)
    // ─────────────────────────────────────────────────────────
    public class DoctorScheduleClass
    {
        private readonly string _db_conn;

        private static readonly string[] ValidTypes =
            { "ROUND", "SURGERY", "CONSULTATION", "PROCEDURE", "OTHER" };
        private static readonly string[] ValidStatuses =
            { "PENDING", "COMPLETED", "CANCELLED", "MISSED" };

        private const string SlotConflictMsg = "Doctor already has a schedule at this date and time";

        public DoctorScheduleClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
        }

        // ── helpers ─────────────────────────────────────────
        private static string? Validate(int dcode, string? title, string? type, string? status,
                                        TimeOnly start, TimeOnly? end)
        {
            if (dcode <= 0) return "dcode is required";
            if (string.IsNullOrWhiteSpace(title)) return "title is required";
            if (!ValidTypes.Contains((type ?? "").Trim().ToUpper()))
                return $"schedule_type must be one of: {string.Join(", ", ValidTypes)}";
            if (!ValidStatuses.Contains((status ?? "").Trim().ToUpper()))
                return $"status must be one of: {string.Join(", ", ValidStatuses)}";
            if (end.HasValue && end.Value <= start)
                return "end_time must be later than scheduled_time";
            return null;
        }

        private async Task<bool> IpExists(IDbConnection db, Guid ip_id, string tenant_code)
        {
            var row = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT tenant_code FROM ip_registration WHERE ip_id = @ip_id", new { ip_id });
            if (row == null) return false;
            string? dbTenant = (string?)row.tenant_code;
            return string.Equals(dbTenant?.Trim(), tenant_code?.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private async Task<decimal?> ResolveCustId(IDbConnection db, Guid ip_id, string tenant_code)
        {
            return await db.QueryFirstOrDefaultAsync<decimal?>(
                "SELECT custid FROM ip_registration WHERE ip_id = @ip_id AND tenant_code = @tenant_code LIMIT 1",
                new { ip_id, tenant_code });
        }

        // ── ADD ─────────────────────────────────────────────
        public async Task<string> AddSchedule(AddDoctorScheduleRequest req, int usercode, string tenant_code)
        {
            var err = Validate(req.dcode, req.title, req.schedule_type, req.status, req.scheduled_time, req.end_time);
            if (err != null) return err;

            using IDbConnection db = new NpgsqlConnection(_db_conn);

            decimal? custid = req.custid;
            if (req.ip_id.HasValue)
            {
                if (!await IpExists(db, req.ip_id.Value, tenant_code)) return "IP Registration not found";
                if (!custid.HasValue || custid.Value <= 0)
                    custid = await ResolveCustId(db, req.ip_id.Value, tenant_code);
            }

            var id = Guid.NewGuid();
            try
            {
                await db.ExecuteAsync(@"
                    INSERT INTO doctor_schedule
                    (doctor_schedule_id, dcode, scheduled_date, scheduled_time, end_time, schedule_type, title,
                     ip_id, custid, location, instructions, status, remarks, usercode, tenant_code,
                     isdeleted, created_at, updated_at)
                    VALUES
                    (@doctor_schedule_id, @dcode, @scheduled_date, @scheduled_time, @end_time, @schedule_type, @title,
                     @ip_id, @custid, @location, @instructions, @status, @remarks, @usercode, @tenant_code,
                     false, now(), now())",
                    new
                    {
                        doctor_schedule_id = id,
                        req.dcode,
                        scheduled_date = req.scheduled_date.ToDateTime(TimeOnly.MinValue),
                        scheduled_time = req.scheduled_time.ToTimeSpan(),
                        end_time = req.end_time?.ToTimeSpan(),
                        schedule_type = req.schedule_type.Trim().ToUpper(),
                        title = req.title.Trim(),
                        req.ip_id,
                        custid,
                        req.location,
                        req.instructions,
                        status = req.status.Trim().ToUpper(),
                        req.remarks,
                        usercode,
                        tenant_code
                    });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return SlotConflictMsg;
            }

            return $"Success|Id:{id}";
        }

        // ── UPDATE ──────────────────────────────────────────
        public async Task<string> UpdateSchedule(UpdateDoctorScheduleRequest req, string tenant_code)
        {
            var err = Validate(req.dcode, req.title, req.schedule_type, req.status, req.scheduled_time, req.end_time);
            if (err != null) return err;

            using IDbConnection db = new NpgsqlConnection(_db_conn);

            decimal? custid = req.custid;
            if (req.ip_id.HasValue)
            {
                if (!await IpExists(db, req.ip_id.Value, tenant_code)) return "IP Registration not found";
                if (!custid.HasValue || custid.Value <= 0)
                    custid = await ResolveCustId(db, req.ip_id.Value, tenant_code);
            }

            try
            {
                int rows = await db.ExecuteAsync(@"
                    UPDATE doctor_schedule
                    SET dcode = @dcode,
                        scheduled_date = @scheduled_date,
                        scheduled_time = @scheduled_time,
                        end_time = @end_time,
                        schedule_type = @schedule_type,
                        title = @title,
                        ip_id = @ip_id,
                        custid = @custid,
                        location = @location,
                        instructions = @instructions,
                        status = @status,
                        remarks = @remarks,
                        updated_at = now()
                    WHERE doctor_schedule_id = @doctor_schedule_id
                      AND tenant_code = @tenant_code
                      AND isdeleted = false",
                    new
                    {
                        req.doctor_schedule_id,
                        req.dcode,
                        scheduled_date = req.scheduled_date.ToDateTime(TimeOnly.MinValue),
                        scheduled_time = req.scheduled_time.ToTimeSpan(),
                        end_time = req.end_time?.ToTimeSpan(),
                        schedule_type = req.schedule_type.Trim().ToUpper(),
                        title = req.title.Trim(),
                        req.ip_id,
                        custid,
                        req.location,
                        req.instructions,
                        status = req.status.Trim().ToUpper(),
                        req.remarks,
                        tenant_code
                    });

                return rows > 0 ? "Success" : "Record not found";
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return SlotConflictMsg;
            }
        }

        // ── STATUS ONLY ─────────────────────────────────────
        public async Task<string> UpdateStatus(UpdateDoctorScheduleStatusRequest req, string tenant_code)
        {
            string status = (req.status ?? "").Trim().ToUpper();
            if (!ValidStatuses.Contains(status))
                return $"status must be one of: {string.Join(", ", ValidStatuses)}";

            using IDbConnection db = new NpgsqlConnection(_db_conn);
            int rows = await db.ExecuteAsync(@"
                UPDATE doctor_schedule
                SET status = @status,
                    remarks = COALESCE(@remarks, remarks),
                    updated_at = now()
                WHERE doctor_schedule_id = @doctor_schedule_id
                  AND tenant_code = @tenant_code
                  AND isdeleted = false",
                new { req.doctor_schedule_id, status, req.remarks, tenant_code });

            return rows > 0 ? "Success" : "Record not found";
        }

        // ── LIST (all optional filters) ─────────────────────
        public async Task<List<DoctorScheduleModel>> GetSchedules(
            int? dcode, DateOnly? from_date, DateOnly? to_date, string? status, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var res = await db.QueryAsync<DoctorScheduleModel>(@"
                SELECT * FROM doctor_schedule
                WHERE tenant_code = @tenant_code
                  AND isdeleted = false
                  AND (@dcode::int IS NULL OR dcode = @dcode::int)
                  AND (@from_date::date IS NULL OR scheduled_date >= @from_date::date)
                  AND (@to_date::date IS NULL OR scheduled_date <= @to_date::date)
                  AND (@status::text IS NULL OR status = @status::text)
                ORDER BY scheduled_date, scheduled_time",
                new
                {
                    tenant_code,
                    dcode,
                    from_date = from_date?.ToDateTime(TimeOnly.MinValue),
                    to_date = to_date?.ToDateTime(TimeOnly.MinValue),
                    status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpper()
                });
            return res.ToList();
        }

        // ── DETAIL ──────────────────────────────────────────
        public async Task<DoctorScheduleModel?> GetScheduleById(Guid doctor_schedule_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            return await db.QueryFirstOrDefaultAsync<DoctorScheduleModel>(@"
                SELECT * FROM doctor_schedule
                WHERE doctor_schedule_id = @doctor_schedule_id
                  AND tenant_code = @tenant_code
                  AND isdeleted = false",
                new { doctor_schedule_id, tenant_code });
        }

        // ── DELETE (soft) ───────────────────────────────────
        public async Task<string> DeleteSchedule(Guid doctor_schedule_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            int rows = await db.ExecuteAsync(@"
                UPDATE doctor_schedule SET isdeleted = true, updated_at = now()
                WHERE doctor_schedule_id = @doctor_schedule_id
                  AND tenant_code = @tenant_code
                  AND isdeleted = false",
                new { doctor_schedule_id, tenant_code });
            return rows > 0 ? "Success" : "Record not found";
        }
    }
}