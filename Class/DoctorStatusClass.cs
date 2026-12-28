using Dapper;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class DoctorCurrentStatusClass
    {
        private readonly string db_conn;

        public DoctorCurrentStatusClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        // ─────────────────────────────────────────
        // SET / UPSERT STATUS (insert if not exists, else update)
        // ─────────────────────────────────────────
        public async Task<string> SetStatus(DoctorCurrentStatusModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                data.tenant_code = tenant_code;

                string sql = @"
                    INSERT INTO doctor_current_status
                    (
                        dcode,
                        tenant_code,
                        status,
                        remarks,
                        expected_return_time,
                        leave_from,
                        leave_to,
                        updated_by
                    )
                    VALUES
                    (
                        @dcode,
                        @tenant_code,
                        @status,
                        @remarks,
                        @expected_return_time,
                        @leave_from,
                        @leave_to,
                        @updated_by
                    )
                    ON CONFLICT (dcode, tenant_code)
                    DO UPDATE SET
                        status                = EXCLUDED.status,
                        remarks               = EXCLUDED.remarks,
                        expected_return_time  = EXCLUDED.expected_return_time,
                        leave_from            = EXCLUDED.leave_from,
                        leave_to              = EXCLUDED.leave_to,
                        updated_by            = EXCLUDED.updated_by,
                        updated_at            = CURRENT_TIMESTAMP";

                await db.ExecuteAsync(sql, data);
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // UPDATE (by status_id)
        // ─────────────────────────────────────────
        public async Task<string> Update(DoctorCurrentStatusModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                data.tenant_code = tenant_code;

                string sql = @"
                    UPDATE doctor_current_status
                    SET
                        status                = @status,
                        remarks               = @remarks,
                        expected_return_time  = @expected_return_time,
                        leave_from            = @leave_from,
                        leave_to              = @leave_to,
                        updated_by            = @updated_by
                    WHERE status_id = @status_id
                    AND tenant_code = @tenant_code";

                var rows = await db.ExecuteAsync(sql, data);
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // DELETE (by status_id)
        // ─────────────────────────────────────────
        public async Task<string> Delete(long status_id, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"
                    DELETE FROM doctor_current_status
                    WHERE status_id = @status_id
                    AND tenant_code = @tenant_code";

                var rows = await db.ExecuteAsync(sql, new { status_id, tenant_code });
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // GET ALL (by tenant + date filter)
        // ─────────────────────────────────────────
        public async Task<List<DoctorCurrentStatusModel>> Get(
            string tenant_code,
            DateOnly? from_date = null,
            DateOnly? to_date = null)
        {
            if (!from_date.HasValue && !to_date.HasValue)
            {
                var today = DateOnly.FromDateTime(
                    TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")));
                from_date = today;
                to_date = today;
            }

            var effectiveFrom = from_date ?? to_date!.Value;
            var effectiveTo = to_date ?? from_date!.Value;
            if (effectiveTo < effectiveFrom) effectiveTo = effectiveFrom;

            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM doctor_current_status
                WHERE tenant_code = @tenant_code
                  AND (
                        (COALESCE(updated_at, created_at) >= @from_dt
                         AND COALESCE(updated_at, created_at) < @to_dt_exclusive)
                        OR (leave_from IS NOT NULL
                            AND leave_from::date <= @to_dt::date
                            AND COALESCE(leave_to, leave_from)::date >= @from_dt::date)
                      )
                ORDER BY dcode";

            var result = await db.QueryAsync<DoctorCurrentStatusModel>(sql, new
            {
                tenant_code,
                from_dt = effectiveFrom.ToDateTime(TimeOnly.MinValue),
                to_dt = effectiveTo.ToDateTime(TimeOnly.MinValue),
                to_dt_exclusive = effectiveTo.AddDays(1).ToDateTime(TimeOnly.MinValue)
            });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY DCODE
        // ─────────────────────────────────────────
        public async Task<DoctorCurrentStatusModel?> GetByDcode(long dcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM doctor_current_status
                WHERE dcode = @dcode
                AND tenant_code = @tenant_code";

            return await db.QueryFirstOrDefaultAsync<DoctorCurrentStatusModel>(
                sql, new { dcode, tenant_code });
        }

        // ─────────────────────────────────────────
        // SEARCH / FILTER BY STATUS
        // ─────────────────────────────────────────
        public async Task<List<DoctorCurrentStatusModel>> SearchByStatus(string status, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM doctor_current_status
                WHERE tenant_code = @tenant_code
                AND status = @status
                ORDER BY dcode";

            var result = await db.QueryAsync<DoctorCurrentStatusModel>(
                sql, new { status, tenant_code });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // CHECK IF DOCTOR IS ON LEAVE ON A GIVEN DATE (e.g. tomorrow)
        // ─────────────────────────────────────────
        public async Task<object> CheckLeaveByDate(long dcode, DateTime date, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);
            var row = await GetByDcode(dcode, tenant_code);

            DateTime target = date.Date;
            bool inLeaveRange = row != null
                && row.leave_from.HasValue
                && target >= row.leave_from.Value.Date
                && target <= (row.leave_to?.Date ?? row.leave_from.Value.Date);

            bool isOnLeave = inLeaveRange
                || (row != null
                    && target == DateTime.Today
                    && (row.status.Equals("ON_LEAVE", StringComparison.OrdinalIgnoreCase)
                        || row.status.Equals("LEAVE", StringComparison.OrdinalIgnoreCase)));

            return new
            {
                dcode,
                date = target.ToString("yyyy-MM-dd"),
                is_on_leave = isOnLeave,
                status = isOnLeave ? "ON_LEAVE" : row?.status,
                current_status = row?.status,
                leave_from = row?.leave_from,
                leave_to = row?.leave_to,
                remarks = row?.remarks
            };
        }

        // ─────────────────────────────────────────
        // GET LEAVE LIST (all doctors or by dcode, with date filter)
        // ─────────────────────────────────────────
        public async Task<List<dynamic>> GetLeaveList(
            string tenant_code,
            long? dcode = null,
            DateOnly? from_date = null,
            DateOnly? to_date = null)
        {
            if (!from_date.HasValue && !to_date.HasValue)
            {
                var today = DateOnly.FromDateTime(
                    TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")));
                from_date = today;
                to_date = today;
            }

            var effectiveFrom = from_date ?? to_date!.Value;
            var effectiveTo = to_date ?? from_date!.Value;
            if (effectiveTo < effectiveFrom) effectiveTo = effectiveFrom;

            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT
                    dcs.status_id,
                    dcs.dcode,
                    COALESCE(dm.name, '') AS doctor_name,
                    dcs.tenant_code,
                    dcs.status,
                    dcs.remarks,
                    dcs.expected_return_time,
                    dcs.leave_from,
                    dcs.leave_to,
                    dcs.updated_by,
                    dcs.created_at,
                    dcs.updated_at
                FROM doctor_current_status dcs
                LEFT JOIN doctor_master dm
                       ON dm.dcode = dcs.dcode
                      AND dm.tenant_code = dcs.tenant_code
                WHERE dcs.tenant_code = @tenant_code
                  AND (@dcode IS NULL OR dcs.dcode = @dcode)
                  AND (UPPER(COALESCE(dcs.status, '')) IN ('ON_LEAVE', 'LEAVE') OR dcs.leave_from IS NOT NULL)
                  AND (
                        (dcs.leave_from IS NOT NULL
                         AND dcs.leave_from::date <= @to_dt::date
                         AND COALESCE(dcs.leave_to, dcs.leave_from)::date >= @from_dt::date)
                        OR
                        (dcs.leave_from IS NULL
                         AND COALESCE(dcs.updated_at, dcs.created_at) >= @from_dt
                         AND COALESCE(dcs.updated_at, dcs.created_at) < @to_dt_exclusive)
                      )
                ORDER BY dcs.leave_from ASC NULLS LAST, dcs.dcode";

            var rows = await db.QueryAsync<dynamic>(sql, new
            {
                tenant_code,
                dcode,
                from_dt = effectiveFrom.ToDateTime(TimeOnly.MinValue),
                to_dt = effectiveTo.ToDateTime(TimeOnly.MinValue),
                to_dt_exclusive = effectiveTo.AddDays(1).ToDateTime(TimeOnly.MinValue)
            });

            return rows.ToList();
        }
    }
}