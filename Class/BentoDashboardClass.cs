using Dapper;
using Npgsql;
using System.Data;

namespace Medico_Backend.Class
{
    public class BentoDashboardClass
    {
        private readonly string db_conn;
        private readonly string? cust_conn;
        private readonly string inv_conn;

        public BentoDashboardClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn")!;
            var env = configuration["Environment"] ?? "live";
            cust_conn = configuration[$"Environments:{env}:ConnectionStrings:cust_conn"]
                ?? configuration.GetConnectionString("cust_conn");
            inv_conn = configuration[$"Environments:{env}:ConnectionStrings:inventory_conn"]
                ?? configuration.GetConnectionString("inventory_conn")
                ?? db_conn;
        }

        private static (DateTime startDt, DateTime endExclusiveDt, DateOnly startDo, DateOnly endDo) ResolveRange(
            DateTime? date, DateTime? fromDate, DateTime? toDate)
        {
            var s = (fromDate ?? date ?? DateTime.Today).Date;
            var e = (toDate ?? date ?? s).Date;
            if (e < s) e = s;
            return (s, e.AddDays(1), DateOnly.FromDateTime(s), DateOnly.FromDateTime(e));
        }

        private async Task<Dictionary<long, string>> LoadCustomerNamesAsync(IEnumerable<long> custIds)
        {
            var ids = custIds.Where(id => id > 0).Distinct().ToArray();
            var map = new Dictionary<long, string>();
            if (ids.Length == 0 || string.IsNullOrWhiteSpace(cust_conn)) return map;

            try
            {
                using IDbConnection cdb = new NpgsqlConnection(cust_conn);
                var rows = await cdb.QueryAsync<(long custid, string? name)>(
                    "SELECT custid, name FROM customer_master WHERE custid = ANY(@ids) AND COALESCE(deleted, false) = false",
                    new { ids });
                foreach (var r in rows)
                {
                    if (!string.IsNullOrWhiteSpace(r.name)) map[r.custid] = r.name.Trim();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[BentoDashboard] LoadCustomerNamesAsync error: {ex.Message}");
            }
            return map;
        }

        // 1. GET /api/dashboard/op-summary
        public async Task<object> GetOpSummaryAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, endExcl, startDo, endDo) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            int totalOps = 0, completed = 0, waiting = 0, booked = 0, rescheduled = 0, walkIn = 0, avgWaitMins = 0, liveDoctors = 0;
            var doctorWise = new List<object>();

            try
            {
                var summary = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) <> 'CANCELLED')::int AS total_ops,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) IN ('COMPLETED', 'DONE', 'CHECKED_OUT', 'REVIEWED'))::int AS completed,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) IN ('WAITING', 'IN_CONSULTATION', 'ARRIVED', 'REPORT', 'TRANSFERRED', ''))::int AS waiting,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) = 'BOOKED')::int AS op_booked,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) = 'RESCHEDULED')::int AS op_rescheduled,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(reg_type, '')) = 'WALKIN' OR COALESCE(is_direct_walkin, false) = true)::int AS walk_in,
                        COALESCE(AVG(
                            CASE
                                WHEN UPPER(COALESCE(visit_status, '')) IN ('COMPLETED', 'DONE', 'CHECKED_OUT') THEN
                                    CASE
                                        WHEN updated_at IS NULL THEN
                                            GREATEST(0, EXTRACT(EPOCH FROM (CURRENT_TIMESTAMP - CASE WHEN (created_at::timestamp AT TIME ZONE 'UTC') <= CURRENT_TIMESTAMP + interval '1 minute' THEN (created_at::timestamp AT TIME ZONE 'UTC') ELSE created_at END)) / 60.0)
                                        ELSE
                                            LEAST(
                                                ABS(EXTRACT(EPOCH FROM (updated_at - created_at)) / 60.0),
                                                ABS(EXTRACT(EPOCH FROM (updated_at - (created_at::timestamp AT TIME ZONE 'UTC'))) / 60.0)
                                            )
                                    END
                                ELSE
                                    GREATEST(0, EXTRACT(EPOCH FROM (CURRENT_TIMESTAMP - CASE WHEN (created_at::timestamp AT TIME ZONE 'UTC') <= CURRENT_TIMESTAMP + interval '1 minute' THEN (created_at::timestamp AT TIME ZONE 'UTC') ELSE created_at END)) / 60.0)
                            END
                        ) FILTER (WHERE UPPER(COALESCE(visit_status, '')) <> 'CANCELLED'), 0)::int AS avg_wait
                    FROM op_registration
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND visit_date >= @startDt AND visit_date < @endExcl",
                    new { tenant_code, startDt, endExcl });

                if (summary != null)
                {
                    totalOps = (int)(summary.total_ops ?? 0);
                    completed = (int)(summary.completed ?? 0);
                    waiting = (int)(summary.waiting ?? 0);
                    booked = (int)(summary.op_booked ?? 0);
                    rescheduled = (int)(summary.op_rescheduled ?? 0);
                    walkIn = (int)(summary.walk_in ?? 0);
                    avgWaitMins = Math.Max(0, (int)(summary.avg_wait ?? 0));
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] OpSummary op_registration error: {ex.Message}"); }

            try
            {
                var apptAgg = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(booking_status, '')) NOT IN ('CANCELLED', 'RESCHEDULED'))::int AS booked_cnt,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(booking_status, '')) = 'RESCHEDULED')::int AS resched_cnt
                    FROM appointment_booking
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND appointment_date >= @startDt::date AND appointment_date <= @endDoDt::date",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) });

                if (apptAgg != null)
                {
                    booked += (int)(apptAgg.booked_cnt ?? 0);
                    rescheduled += (int)(apptAgg.resched_cnt ?? 0);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] OpSummary appointment_booking error: {ex.Message}"); }

            try
            {
                liveDoctors = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM doctor_master dm
                    LEFT JOIN doctor_current_status dcs
                           ON dcs.dcode = dm.dcode AND dcs.tenant_code = dm.tenant_code
                    WHERE dm.tenant_code = @tenant_code
                      AND COALESCE(dm.deleted, false) = false
                      AND UPPER(COALESCE(dcs.status, 'AVAILABLE')) NOT IN ('OFF', 'INACTIVE', 'LEAVE', 'BREAK', 'OFF_DUTY')",
                    new { tenant_code });
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] OpSummary liveDoctors error: {ex.Message}"); }

            try
            {
                var bookedByDoc = (await db.QueryAsync<(int dcode, int cnt)>(@"
                    SELECT dcode, COUNT(*)::int AS cnt
                    FROM appointment_booking
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND appointment_date >= @startDt::date AND appointment_date <= @endDoDt::date
                      AND UPPER(COALESCE(booking_status, '')) NOT IN ('CANCELLED')
                    GROUP BY dcode",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) }))
                    .ToDictionary(x => x.dcode, x => x.cnt);

                var rows = await db.QueryAsync<dynamic>(@"
                    SELECT
                        o.dcode,
                        COALESCE(dm.name, 'Doctor') AS doctor_name,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(o.visit_status, '')) IN ('COMPLETED', 'DONE', 'CHECKED_OUT'))::int AS completed,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(o.visit_status, '')) NOT IN ('COMPLETED', 'DONE', 'CHECKED_OUT', 'CANCELLED'))::int AS waiting
                    FROM op_registration o
                    LEFT JOIN doctor_master dm ON dm.dcode = o.dcode AND dm.tenant_code = o.tenant_code
                    WHERE o.tenant_code = @tenant_code
                      AND COALESCE(o.isdeleted, false) = false
                      AND o.visit_date >= @startDt AND o.visit_date < @endExcl
                    GROUP BY o.dcode, dm.name
                    ORDER BY COUNT(*) DESC
                    LIMIT 6",
                    new { tenant_code, startDt, endExcl });

                doctorWise = rows.Select(r =>
                {
                    int dc = (int)(r.dcode ?? 0);
                    int c = (int)(r.completed ?? 0);
                    int w = (int)(r.waiting ?? 0);
                    int b = bookedByDoc.TryGetValue(dc, out var bk) ? bk : 0;
                    return (object)new
                    {
                        dcode = dc,
                        doctor_name = (string)(r.doctor_name ?? "Doctor"),
                        completed = c,
                        waiting = w,
                        booked = b,
                        total = c + w + b
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] OpSummary doctorWise error: {ex.Message}"); }

            return new
            {
                total_ops = totalOps,
                completed,
                waiting,
                booked_appointments = booked,
                rescheduled,
                walk_in_count = walkIn,
                avg_wait_mins = avgWaitMins,
                live_doctors_count = liveDoctors,
                doctor_wise_op = doctorWise
            };
        }

        // 2. GET /api/dashboard/upcoming-appointments
        public async Task<object> GetUpcomingAppointmentsAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, _, _, endDo) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            var appointments = new List<object>();
            int remaining = 0, arrived = 0, next2Hours = 0;

            try
            {
                var rows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        b.booking_id,
                        b.custid::bigint AS custid,
                        b.dcode,
                        COALESCE(dm.name, 'Doctor') AS doctor_name,
                        COALESCE(to_char(b.slot_start_time, 'HH12:MI AM'), to_char(b.appointment_date, 'DD-Mon')) AS slot_time,
                        COALESCE(b.booking_status, 'BOOKED') AS status
                    FROM appointment_booking b
                    LEFT JOIN doctor_master dm ON dm.dcode = b.dcode AND dm.tenant_code = b.tenant_code
                    WHERE b.tenant_code = @tenant_code
                      AND COALESCE(b.isdeleted, false) = false
                      AND b.appointment_date >= @startDt::date AND b.appointment_date <= @endDoDt::date
                      AND UPPER(COALESCE(b.booking_status, '')) NOT IN ('CANCELLED', 'COMPLETED')
                    ORDER BY b.appointment_date, b.slot_start_time, b.token_no
                    LIMIT 25",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) })).ToList();

                var custMap = await LoadCustomerNamesAsync(rows.Select(r => (long)(r.custid ?? 0L)));
                remaining = rows.Count;
                arrived = rows.Count(r => string.Equals((string?)r.status, "ARRIVED", StringComparison.OrdinalIgnoreCase)
                    || string.Equals((string?)r.status, "CHECKED_IN", StringComparison.OrdinalIgnoreCase));
                next2Hours = Math.Min(remaining, 6);

                appointments = rows.Select(r =>
                {
                    long cid = (long)(r.custid ?? 0L);
                    string pName = custMap.TryGetValue(cid, out var found) ? found : $"Patient #{cid}";
                    string st = (string)(r.status ?? "BOOKED");
                    return (object)new
                    {
                        slot_time = (string)(r.slot_time ?? "Today"),
                        patient_name = pName,
                        uhid = $"UHID: {cid}",
                        doctor_name = (string)(r.doctor_name ?? "Doctor"),
                        status = st
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] UpcomingAppointments error: {ex.Message}"); }

            return new
            {
                next_2_hours_count = next2Hours,
                remaining_count = remaining,
                arrived_count = arrived,
                appointments
            };
        }

        // 3. GET /api/dashboard/doctors-live-detail
        public async Task<object> GetDoctorsLiveDetailAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, endExcl, _, _) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            var list = new List<object>();
            int liveCount = 0, inactiveCount = 0, opdCount = 0, roundsCount = 0, otCount = 0;

            try
            {
                var docs = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        dm.dcode,
                        dm.name AS doctor_name,
                        COALESCE(dm.qualification, 'Consultant') AS specialty,
                        COALESCE(dcs.status, 'In OPD') AS current_status,
                        COALESCE(dcs.remarks, '') AS remarks
                    FROM doctor_master dm
                    LEFT JOIN doctor_current_status dcs
                           ON dcs.dcode = dm.dcode AND dcs.tenant_code = dm.tenant_code
                    WHERE dm.tenant_code = @tenant_code
                      AND COALESCE(dm.deleted, false) = false
                    ORDER BY (dcs.status IS NOT NULL) DESC, dm.name
                    LIMIT 100",
                    new { tenant_code })).ToList();

                var opStats = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        dcode,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) IN ('COMPLETED', 'DONE', 'CHECKED_OUT', 'REVIEWED'))::int AS done_cnt,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(visit_status, '')) IN ('WAITING', 'IN_CONSULTATION', 'ARRIVED', 'REPORT', 'TRANSFERRED', ''))::int AS wait_cnt
                    FROM op_registration
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND visit_date >= @startDt AND visit_date < @endExcl
                    GROUP BY dcode",
                    new { tenant_code, startDt, endExcl }))
                    .ToDictionary(x => (int)x.dcode, x => ((int)x.done_cnt, (int)x.wait_cnt));

                foreach (var d in docs)
                {
                    int dcode = (int)d.dcode;
                    string rawStatus = ((string?)d.current_status ?? "In OPD").Trim();
                    string upper = rawStatus.ToUpperInvariant();
                    bool isInactive = upper.Contains("OFF") || upper.Contains("BREAK") || upper.Contains("LEAVE") || upper.Contains("INACTIVE");
                    string zone = isInactive
                        ? "Inactive"
                        : (upper.Contains("OT") ? "In OT" : (upper.Contains("ROUND") || upper.Contains("IP") || upper.Contains("WARD") ? "Ward Rounds" : "In OPD"));

                    if (isInactive) inactiveCount++;
                    else
                    {
                        liveCount++;
                        if (zone == "In OT") otCount++;
                        else if (zone == "Ward Rounds") roundsCount++;
                        else opdCount++;
                    }

                    var (doneCnt, waitCnt) = opStats.TryGetValue(dcode, out var st) ? st : (0, 0);
                    string activity = !string.IsNullOrWhiteSpace((string?)d.remarks)
                        ? (string)d.remarks
                        : (isInactive ? $"Off-Duty ({rawStatus})" : (zone == "In OT" ? "In Operation Theatre" : (zone == "Ward Rounds" ? "IP Ward Rounds" : "OPD Consultation")));

                    list.Add(new
                    {
                        dcode,
                        doctor_name = (string)(d.doctor_name ?? "Doctor"),
                        specialty = (string)(d.specialty ?? "Consultant"),
                        zone,
                        is_active = !isInactive,
                        current_location = zone == "Inactive" ? rawStatus : zone,
                        current_activity = activity,
                        current_patient = isInactive ? "No active patient" : (waitCnt > 0 ? $"{waitCnt} patient(s) in queue" : "Available"),
                        elapsed_text = isInactive ? "Off" : "Live",
                        completed_count = doneCnt,
                        waiting_count = waitCnt,
                        next_queue = Array.Empty<string>()
                    });
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] DoctorsLiveDetail error: {ex.Message}"); }

            return new
            {
                live_count = liveCount,
                inactive_count = inactiveCount,
                opd_count = opdCount,
                rounds_count = roundsCount,
                ot_count = otCount,
                doctors = list
            };
        }

        // 4. GET /api/dashboard/ip-summary
        public async Task<object> GetIpSummaryAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, endExcl, _, _) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            int totalBeds = 0, occupiedBeds = 0, dischargedToday = 0;
            int inHospitalVisited = 0, outsideVisited = 0, totalVisitingEntries = 0;
            string icuBeds = "0/0", generalBeds = "0/0", deluxeBeds = "0/0";
            var roomTypes = new List<object>();
            var visitedDoctors = new List<object>();
            var visitedDoctorPatients = new List<object>();
            var admissionsDischarges = new List<object>();

            try
            {
                var wardRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        COALESCE(NULLIF(TRIM(rm.name), ''), COALESCE(NULLIF(TRIM(wm.name), ''), 'General')) AS ward_name,
                        COUNT(DISTINCT bm.bedcode)::int AS total_cnt,
                        COUNT(DISTINCT bm.bedcode) FILTER (WHERE UPPER(COALESCE(bs.status, '')) = 'OCCUPIED')::int AS occ_cnt
                    FROM public.bed_master bm
                    LEFT JOIN public.roomtype_master rm ON rm.rmtcode = bm.rmtcode AND rm.tenant_code = bm.tenant_code AND COALESCE(rm.deleted, false) = false
                    LEFT JOIN public.ward_master wm ON wm.wrdcode = bm.wrdcode AND wm.tenant_code = bm.tenant_code AND COALESCE(wm.deleted, false) = false
                    LEFT JOIN LATERAL (
                        SELECT status
                        FROM public.bed_status b2
                        WHERE b2.bedcode = bm.bedcode AND b2.tenant_code = bm.tenant_code
                        ORDER BY b2.created_at DESC
                        LIMIT 1
                    ) bs ON true
                    WHERE bm.tenant_code = @tenant_code AND COALESCE(bm.deleted, false) = false
                    GROUP BY COALESCE(NULLIF(TRIM(rm.name), ''), COALESCE(NULLIF(TRIM(wm.name), ''), 'General'))
                    ORDER BY COUNT(DISTINCT bm.bedcode) DESC",
                    new { tenant_code })).ToList();

                totalBeds = wardRows.Sum(w => (int)(w.total_cnt ?? 0));
                occupiedBeds = wardRows.Sum(w => (int)(w.occ_cnt ?? 0));
                roomTypes = wardRows.Select(w => (object)new
                {
                    name = (string)w.ward_name,
                    occupied = (int)(w.occ_cnt ?? 0),
                    total = (int)(w.total_cnt ?? 0)
                }).ToList();

                var icu = wardRows.Where(w => ((string)w.ward_name).Contains("ICU", StringComparison.OrdinalIgnoreCase)).ToList();
                var del = wardRows.Where(w => ((string)w.ward_name).Contains("DELUXE", StringComparison.OrdinalIgnoreCase) || ((string)w.ward_name).Contains("PRIVATE", StringComparison.OrdinalIgnoreCase)).ToList();
                var gen = wardRows.Except(icu).Except(del).ToList();

                icuBeds = $"{icu.Sum(x => (int)x.occ_cnt)}/{icu.Sum(x => (int)x.total_cnt)}";
                deluxeBeds = $"{del.Sum(x => (int)x.occ_cnt)}/{del.Sum(x => (int)x.total_cnt)}";
                generalBeds = $"{gen.Sum(x => (int)x.occ_cnt)}/{gen.Sum(x => (int)x.total_cnt)}";
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] IpSummary beds error: {ex.Message}"); }

            try
            {
                dischargedToday = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int FROM ip_registration
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND discharge_date >= @startDt AND discharge_date < @endExcl",
                    new { tenant_code, startDt, endExcl });

                var ipRows = (await db.QueryAsync<dynamic>(@"
                    SELECT ip.ip_no, ip.custid::bigint AS custid,
                           COALESCE(wm.name, 'Ward') AS ward_name,
                           COALESCE(bm.bedname, 'Bed') AS bed_name,
                           COALESCE(dm.name, 'Consultant') AS doctor_name,
                           CASE WHEN ip.discharge_date IS NOT NULL THEN 'Discharged' ELSE 'Admitted' END AS status
                    FROM ip_registration ip
                    LEFT JOIN public.ward_master wm ON wm.wrdcode = ip.wrdcode AND wm.tenant_code = ip.tenant_code
                    LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code
                    LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode AND dm.tenant_code = ip.tenant_code
                    WHERE ip.tenant_code = @tenant_code AND COALESCE(ip.isdeleted, false) = false
                    ORDER BY ip.created_at DESC
                    LIMIT 15",
                    new { tenant_code })).ToList();

                var custMap = await LoadCustomerNamesAsync(ipRows.Select(r => (long)(r.custid ?? 0L)));
                admissionsDischarges = ipRows.Select(r =>
                {
                    long cid = (long)(r.custid ?? 0L);
                    string pName = custMap.TryGetValue(cid, out var found) ? found : $"Patient #{cid}";
                    return (object)new
                    {
                        patient_name = $"{pName} ({r.ip_no})",
                        ward_bed = $"{r.ward_name} - {r.bed_name}",
                        doctor_name = (string)(r.doctor_name ?? "Consultant"),
                        status = (string)(r.status ?? "Admitted")
                    };
                }).ToList();

                // Query actual IP visiting doctor entries (In-Hospital vs Outside + Patient-wise)
                try
                {
                    var visitRows = (await db.QueryAsync<dynamic>(@"
                        SELECT v.custid::bigint AS custid,
                               TRIM(v.doctor_name) AS doctor_name,
                               COALESCE(v.specialization, '') AS specialization,
                               COALESCE(to_char(v.visit_time, 'HH12:MI AM'), to_char(v.entry_time, 'HH12:MI AM')) AS visit_time_str,
                               CASE WHEN dm.dcode IS NOT NULL THEN 'In-Hospital' ELSE 'Outside' END AS doctor_type
                        FROM public.ip_nurse_note_visiting_doctor v
                        LEFT JOIN public.doctor_master dm
                               ON LOWER(TRIM(dm.name)) = LOWER(TRIM(v.doctor_name))
                              AND dm.tenant_code = v.tenant_code
                              AND COALESCE(dm.deleted, false) = false
                        WHERE v.tenant_code = @tenant_code
                          AND COALESCE(v.isdeleted, false) = false
                          AND v.entry_date >= @startDt::date AND v.entry_date < @endExcl::date
                        ORDER BY v.entry_date DESC, v.entry_time DESC
                        LIMIT 50",
                        new { tenant_code, startDt, endExcl })).ToList();

                    totalVisitingEntries = visitRows.Count;
                    var vCustMap = await LoadCustomerNamesAsync(visitRows.Select(r => (long)(r.custid ?? 0L)));

                    var groupedDocs = visitRows
                        .GroupBy(r => ((string)r.doctor_name, (string)r.doctor_type))
                        .ToList();

                    inHospitalVisited = groupedDocs.Count(g => g.Key.Item2 == "In-Hospital");
                    outsideVisited = groupedDocs.Count(g => g.Key.Item2 == "Outside");

                    visitedDoctors = groupedDocs
                        .OrderByDescending(g => g.Count())
                        .Take(6)
                        .Select(g => (object)new
                        {
                            doctor_name = g.Key.Item1,
                            doctor_type = g.Key.Item2,
                            patient_count = g.Select(x => (long)(x.custid ?? 0L)).Distinct().Count(),
                            visit_count = g.Count(),
                            status = $"{g.Key.Item2} ({g.Count()})"
                        }).ToList();

                    visitedDoctorPatients = visitRows.Select(r =>
                    {
                        long cid = (long)(r.custid ?? 0L);
                        string pName = vCustMap.TryGetValue(cid, out var found) ? found : $"Patient #{cid}";
                        return (object)new
                        {
                            patient_name = pName,
                            doctor_name = (string)r.doctor_name,
                            doctor_type = (string)r.doctor_type,
                            visit_time = (string)(r.visit_time_str ?? "-"),
                            status = (string)r.doctor_type
                        };
                    }).ToList();
                }
                catch (Exception vex) { Console.WriteLine($"[BentoDashboard] IpSummary visiting doctors error: {vex.Message}"); }

                if (visitedDoctors.Count == 0)
                {
                    visitedDoctors = ipRows
                        .Select(r => (string)(r.doctor_name ?? "Consultant"))
                        .Distinct()
                        .Take(4)
                        .Select(doc => (object)new { doctor_name = doc, doctor_type = "In-Hospital", patient_count = 1, visit_count = 1, status = "Visited" })
                        .ToList();
                    inHospitalVisited = visitedDoctors.Count;
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] IpSummary ip_registration error: {ex.Message}"); }

            return new
            {
                total_beds = totalBeds,
                occupied_beds = occupiedBeds,
                available_beds = Math.Max(0, totalBeds - occupiedBeds),
                discharged_today = dischargedToday,
                ward_beds = new { icu = icuBeds, general = generalBeds, deluxe = deluxeBeds },
                room_types = roomTypes,
                critical_count = 0,
                stable_count = occupiedBeds,
                critical_percent = 0,
                stable_percent = occupiedBeds > 0 ? 100 : 0,
                visited_rounds = visitedDoctors.Count,
                total_rounds = visitedDoctors.Count,
                visiting_total_entries = totalVisitingEntries,
                in_hospital_visited_count = inHospitalVisited,
                outside_visited_count = outsideVisited,
                visited_doctors = visitedDoctors,
                visited_doctor_patients = visitedDoctorPatients,
                admissions_discharges = admissionsDischarges
            };
        }

        // 5. GET /api/dashboard/ot-live
        public async Task<object> GetOtLiveAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, _, _, endDo) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            int completed = 0, inProgress = 0, scheduled = 0;
            string currentProc = "No active surgery", otRoomName = "OT-1", otRoomStatus = "Idle", otSurgeon = "-", otCompletedTime = "-", otInProgressTime = "-", otScheduledTime = "-";
            var otRows = new List<object>();
            var otRooms = new List<object>();

            try
            {
                var masterRooms = (await db.QueryAsync<dynamic>(@"
                    SELECT ot_id, COALESCE(ot_name, 'OT-1') AS ot_name
                    FROM ot_master
                    WHERE tenant_code = @tenant_code AND COALESCE(isdeleted, false) = false
                    ORDER BY ot_name",
                    new { tenant_code })).ToList();

                var rows = (await db.QueryAsync<dynamic>(@"
                    SELECT s.schedule_id,
                           s.ot_id,
                           CASE
                               WHEN UPPER(COALESCE(s.status, '')) IN ('COMPLETED', 'DONE', 'FINISHED')
                                 OR UPPER(COALESCE(r.status, '')) IN ('COMPLETED', 'DONE', 'FINISHED') THEN 'COMPLETED'
                               WHEN UPPER(COALESCE(s.status, '')) IN ('IN_PROGRESS', 'IN PROGRESS', 'STARTED')
                                 OR UPPER(COALESCE(r.status, '')) IN ('IN_PROGRESS', 'IN PROGRESS', 'STARTED') THEN 'IN_PROGRESS'
                               WHEN UPPER(COALESCE(s.status, '')) = 'CANCELLED'
                                 OR UPPER(COALESCE(r.status, '')) = 'CANCELLED' THEN 'CANCELLED'
                               ELSE COALESCE(NULLIF(s.status, ''), r.status, 'BOOKED')
                           END AS status,
                           COALESCE(to_char(s.scheduled_time, 'HH12:MI AM'), '-') AS from_time,
                           COALESCE(m.ot_name, 'OT-1') AS ot_name,
                           COALESCE(r.procedure_name, 'Surgery') AS procedure_name,
                           COALESCE(dm.name, '-') AS surgeon_name,
                           r.custid::bigint AS custid
                    FROM ot_schedule s
                    LEFT JOIN ot_master m ON m.ot_id = s.ot_id AND m.tenant_code = s.tenant_code
                    LEFT JOIN ot_surgery_request r ON r.request_id = s.request_id AND r.tenant_code = s.tenant_code
                    LEFT JOIN doctor_master dm ON dm.dcode = r.dcode AND dm.tenant_code = r.tenant_code
                    WHERE s.tenant_code = @tenant_code
                      AND COALESCE(s.isdeleted, false) = false
                      AND s.scheduled_date >= @startDt::date AND s.scheduled_date <= @endDoDt::date
                    ORDER BY s.scheduled_date, s.scheduled_time",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) })).ToList();

                var activeRows = rows.Where(r => !string.Equals((string?)r.status, "CANCELLED", StringComparison.OrdinalIgnoreCase)).ToList();
                var compRow = activeRows.FirstOrDefault(r => string.Equals((string?)r.status, "COMPLETED", StringComparison.OrdinalIgnoreCase));
                var liveRow = activeRows.FirstOrDefault(r => string.Equals((string?)r.status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase));
                var nextRow = activeRows.FirstOrDefault(r => !string.Equals((string?)r.status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals((string?)r.status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase));

                completed = activeRows.Count(r => string.Equals((string?)r.status, "COMPLETED", StringComparison.OrdinalIgnoreCase));
                inProgress = activeRows.Count(r => string.Equals((string?)r.status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase));
                scheduled = Math.Max(0, activeRows.Count - completed - inProgress);

                if (compRow != null) otCompletedTime = (string)compRow.from_time;
                if (liveRow != null)
                {
                    otInProgressTime = (string)liveRow.from_time;
                    currentProc = $"{liveRow.ot_name} • {liveRow.procedure_name}";
                    otRoomName = (string)liveRow.ot_name;
                    otRoomStatus = "In Progress";
                    otSurgeon = (string)liveRow.surgeon_name;
                }
                if (nextRow != null) otScheduledTime = (string)nextRow.from_time;

                var custMap = await LoadCustomerNamesAsync(activeRows.Select(r => (long)(r.custid ?? 0L)));
                otRows = activeRows.Select(r =>
                {
                    long cid = (long)(r.custid ?? 0L);
                    string pName = cid > 0 && custMap.TryGetValue(cid, out var found) ? $"{found} (UHID: {cid})" : (string)r.procedure_name;
                    return (object)new
                    {
                        patient_name = pName,
                        procedure_name = (string)r.procedure_name,
                        ot_name = (string)r.ot_name,
                        surgeon_name = (string)r.surgeon_name,
                        scheduled_time = (string)r.from_time,
                        status = (string)r.status
                    };
                }).ToList();

                foreach (var mr in masterRooms)
                {
                    Guid otId = (Guid)mr.ot_id;
                    string rName = (string)mr.ot_name;
                    var roomSched = activeRows.Where(x => x.ot_id != null && (Guid)x.ot_id == otId).ToList();
                    var rLive = roomSched.FirstOrDefault(x => string.Equals((string?)x.status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase))
                        ?? roomSched.FirstOrDefault(x => !string.Equals((string?)x.status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                        ?? roomSched.FirstOrDefault();

                    string rStatus = roomSched.Any(x => string.Equals((string?)x.status, "IN_PROGRESS", StringComparison.OrdinalIgnoreCase))
                        ? "In Progress"
                        : (roomSched.Any(x => !string.Equals((string?)x.status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                            ? "Scheduled"
                            : (roomSched.Count > 0 ? "Completed" : "Idle"));

                    long rCid = rLive != null ? (long)(rLive.custid ?? 0L) : 0L;
                    string rPat = rCid > 0 && custMap.TryGetValue(rCid, out var pn) ? pn : "-";
                    otRooms.Add(new
                    {
                        ot_name = rName,
                        status = rStatus,
                        surgeon_name = rLive != null ? (string)rLive.surgeon_name : "-",
                        procedure_name = rLive != null ? (string)rLive.procedure_name : "No surgery",
                        patient_name = rPat,
                        total_count = roomSched.Count,
                        completed_count = roomSched.Count(x => string.Equals((string?)x.status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                    });
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] OtLive error: {ex.Message}"); }

            return new
            {
                completed_count = completed,
                in_progress_count = inProgress,
                scheduled_count = scheduled,
                current_procedure = currentProc,
                completed_time = otCompletedTime,
                in_progress_time = otInProgressTime,
                scheduled_time = otScheduledTime,
                room_name = otRoomName,
                room_status = otRoomStatus,
                room_surgeon = otSurgeon,
                rooms = otRooms,
                schedule = otRows
            };
        }

        // 6. GET /api/dashboard/pharmacy-summary
        public async Task<object> GetPharmacySummaryAsync(string tenant_code, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var today = DateTime.Today;
            var (startDt, endExcl, _, _) = ResolveRange(null, fromDate, toDate);
            var trendEnd = (toDate ?? DateTime.Today).Date;
            var trendStart = trendEnd.AddDays(-6);
            var trendEndExcl = trendEnd.AddDays(1);

            using IDbConnection db = new NpgsqlConnection(inv_conn);

            decimal totalSales = 0m, totalDiscount = 0m, totalPurchaseAmt = 0m, payableOutstanding = 0m, sevenDaySales = 0m;
            int totalPurchaseCount = 0;
            int expired = 0, exp30 = 0, exp60 = 0, exp90 = 0;
            var expiryItems = new List<object>();
            var dailyTrend = new List<object>();

            try
            {
                var sAgg = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(netamount, 0)), 0) AS total_sales,
                        COALESCE(SUM(ABS(COALESCE(discountamount, 0))), 0) AS total_discount
                    FROM public.sales_master
                    WHERE COALESCE(deleted, false) = false
                      AND (tenantcode = @tenant_code OR TRIM(tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(billdate, createddate) >= @startDt
                      AND COALESCE(billdate, createddate) < @endExcl",
                    new { tenant_code, startDt, endExcl });

                if (sAgg != null)
                {
                    totalSales = (decimal)(sAgg.total_sales ?? 0m);
                    totalDiscount = (decimal)(sAgg.total_discount ?? 0m);
                }

                var pAgg = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*)::int AS purchase_cnt,
                        COALESCE(SUM(COALESCE(netamount, 0)), 0) AS purchase_amt,
                        COALESCE(SUM(CASE
                            WHEN UPPER(COALESCE(paymentstatus, '')) IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID', 'PARTIAL')
                            THEN COALESCE(netamount, 0) ELSE 0 END), 0) AS payable_amt
                    FROM public.purchase_master
                    WHERE COALESCE(deleted, false) = false
                      AND COALESCE(isdraft, false) = false
                      AND (tenantcode = @tenant_code OR TRIM(tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(billdate, invoicedate, createddate) >= @startDt
                      AND COALESCE(billdate, invoicedate, createddate) < @endExcl",
                    new { tenant_code, startDt, endExcl });

                if (pAgg != null)
                {
                    totalPurchaseCount = (int)(pAgg.purchase_cnt ?? 0);
                    totalPurchaseAmt = (decimal)(pAgg.purchase_amt ?? 0m);
                    payableOutstanding = (decimal)(pAgg.payable_amt ?? 0m);
                }

                var salesByDay = (await db.QueryAsync<(DateTime dt, decimal sales, decimal disc)>(@"
                    SELECT DATE(COALESCE(billdate, createddate))::timestamp AS dt,
                           COALESCE(SUM(COALESCE(netamount, 0)), 0) AS sales,
                           COALESCE(SUM(ABS(COALESCE(discountamount, 0))), 0) AS disc
                    FROM public.sales_master
                    WHERE COALESCE(deleted, false) = false
                      AND (tenantcode = @tenant_code OR TRIM(tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(billdate, createddate) >= @trendStart
                      AND COALESCE(billdate, createddate) < @trendEndExcl
                    GROUP BY DATE(COALESCE(billdate, createddate))",
                    new { tenant_code, trendStart, trendEndExcl }))
                    .ToDictionary(x => x.dt.Date, x => (x.sales, x.disc));

                var purchByDay = (await db.QueryAsync<(DateTime dt, decimal purch)>(@"
                    SELECT DATE(COALESCE(billdate, invoicedate, createddate))::timestamp AS dt,
                           COALESCE(SUM(COALESCE(netamount, 0)), 0) AS purch
                    FROM public.purchase_master
                    WHERE COALESCE(deleted, false) = false
                      AND COALESCE(isdraft, false) = false
                      AND (tenantcode = @tenant_code OR TRIM(tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(billdate, invoicedate, createddate) >= @trendStart
                      AND COALESCE(billdate, invoicedate, createddate) < @trendEndExcl
                    GROUP BY DATE(COALESCE(billdate, invoicedate, createddate))",
                    new { tenant_code, trendStart, trendEndExcl }))
                    .ToDictionary(x => x.dt.Date, x => x.purch);

                sevenDaySales = salesByDay.Values.Sum(v => v.sales);

                for (int d = 0; d < 7; d++)
                {
                    var cur = trendStart.AddDays(d);
                    var (sVal, dVal) = salesByDay.TryGetValue(cur, out var sv) ? sv : (0m, 0m);
                    var pVal = purchByDay.TryGetValue(cur, out var pv) ? pv : 0m;
                    dailyTrend.Add(new
                    {
                        day = cur.ToString("ddd"),
                        sales = sVal,
                        discount = dVal,
                        purchase = pVal
                    });
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] PharmacySummary sales/purchase error: {ex.Message}"); }

            try
            {
                var expCounts = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE expirydate IS NOT NULL AND expirydate < @today)::int AS expired_cnt,
                        COUNT(*) FILTER (WHERE expirydate >= @today AND expirydate <= @d30)::int AS exp30_cnt,
                        COUNT(*) FILTER (WHERE expirydate > @d30 AND expirydate <= @d60)::int AS exp60_cnt,
                        COUNT(*) FILTER (WHERE expirydate > @d60 AND expirydate <= @d90)::int AS exp90_cnt
                    FROM public.stock_master
                    WHERE (tenantcode = @tenant_code OR TRIM(tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(deleted, false) = false
                      AND COALESCE(isactive, true) = true
                      AND COALESCE(closingstock, 0) > 0",
                    new { tenant_code, today, d30 = today.AddDays(30), d60 = today.AddDays(60), d90 = today.AddDays(90) });

                if (expCounts != null)
                {
                    expired = (int)(expCounts.expired_cnt ?? 0);
                    exp30 = (int)(expCounts.exp30_cnt ?? 0);
                    exp60 = (int)(expCounts.exp60_cnt ?? 0);
                    exp90 = (int)(expCounts.exp90_cnt ?? 0);
                }

                var items = await db.QueryAsync<dynamic>(@"
                    SELECT COALESCE(im.itemname, sm.itemcode::text) AS item_name,
                           COALESCE(sm.batchno, '-') AS batch_no,
                           COALESCE(sm.closingstock, 0)::int AS qty,
                           sm.expirydate
                    FROM public.stock_master sm
                    LEFT JOIN public.item_master im ON im.itemcode = sm.itemcode AND TRIM(im.tenantcode) = TRIM(sm.tenantcode) AND COALESCE(im.deleted, false) = false
                    WHERE (sm.tenantcode = @tenant_code OR TRIM(sm.tenantcode) = TRIM(@tenant_code))
                      AND COALESCE(sm.deleted, false) = false
                      AND COALESCE(sm.isactive, true) = true
                      AND COALESCE(sm.closingstock, 0) > 0
                      AND sm.expirydate IS NOT NULL
                      AND sm.expirydate <= @d90
                    ORDER BY sm.expirydate ASC
                    LIMIT 100",
                    new { tenant_code, d90 = today.AddDays(90) });

                expiryItems = items.Select(i =>
                {
                    DateTime exp = (DateTime)i.expirydate;
                    string lvl = exp < today ? "Expired" : (exp <= today.AddDays(30) ? "≤ 30 Days" : (exp <= today.AddDays(60) ? "≤ 60 Days" : "≤ 90 Days"));
                    return (object)new
                    {
                        item_name = $"{i.item_name} ({i.batch_no})",
                        stock_qty = $"{i.qty} Qty",
                        expiry_date = exp.ToString("dd-MMM-yyyy"),
                        alert_level = lvl
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] PharmacySummary expiry error: {ex.Message}"); }

            return new
            {
                total_sales = totalSales,
                seven_day_sales = sevenDaySales,
                total_discount = totalDiscount,
                total_purchase_count = totalPurchaseCount,
                total_purchase_amount = totalPurchaseAmt,
                payable_outstanding = payableOutstanding,
                daily_trend = dailyTrend,
                expiry_alert = new
                {
                    expired_count = expired,
                    exp_30_days = exp30,
                    exp_60_days = exp60,
                    exp_90_days = exp90
                },
                expiry_items = expiryItems
            };
        }

        // 7. GET /api/dashboard/lab-summary
        public async Task<object> GetLabSummaryAsync(string tenant_code, DateTime? date = null, DateTime? fromDate = null, DateTime? toDate = null, int? bhcode = null)
        {
            var (startDt, endExcl, _, _) = ResolveRange(date, fromDate, toDate);
            using IDbConnection db = new NpgsqlConnection(db_conn);

            int totalCases = 0, completedCases = 0, pendingCases = 0;
            int outlabIssued = 0, outlabReceived = 0, outlabPending = 0;
            var outlabSamples = new List<object>();

            try
            {
                var lab = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*)::int AS total_cases,
                        COUNT(*) FILTER (WHERE COALESCE(resultstatus, false) = true OR COALESCE(isverified, false) = true)::int AS completed_cases
                    FROM lab_request_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND COALESCE(deleted, false) = false
                      AND requestdatetime >= @startDt AND requestdatetime < @endExcl",
                    new { tenant_code, startDt, endExcl });

                if (lab != null)
                {
                    totalCases = (int)(lab.total_cases ?? 0);
                    completedCases = (int)(lab.completed_cases ?? 0);
                    pendingCases = Math.Max(0, totalCases - completedCases);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] LabSummary lab_request_master error: {ex.Message}"); }

            try
            {
                var transfers = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        t.lrsptid::text AS sample_no,
                        COALESCE(t.status, 'TRANSFERRED') AS status
                    FROM lab_request_specimentransfer t
                    WHERE t.tenant_code = @tenant_code
                      AND COALESCE(t.deleted, false) = false
                      AND t.created_at >= @startDt AND t.created_at < @endExcl
                    ORDER BY t.created_at DESC
                    LIMIT 20",
                    new { tenant_code, startDt, endExcl })).ToList();

                outlabIssued = transfers.Count;
                outlabReceived = transfers.Count(x => string.Equals((string?)x.status, "RECEIVED", StringComparison.OrdinalIgnoreCase));
                outlabPending = Math.Max(0, outlabIssued - outlabReceived);
                outlabSamples = transfers.Select(x => (object)new
                {
                    test_name = $"Sample ({x.sample_no})",
                    source = "Lab",
                    reference_lab = "Outlab",
                    status = string.Equals((string?)x.status, "RECEIVED", StringComparison.OrdinalIgnoreCase) ? "Receive" : "Issue"
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[BentoDashboard] LabSummary outlab error: {ex.Message}"); }

            return new
            {
                total_cases = totalCases,
                completed_cases = completedCases,
                pending_cases = pendingCases,
                outlab_issued = outlabIssued,
                outlab_received = outlabReceived,
                outlab_pending = outlabPending,
                outlab_samples = outlabSamples
            };
        }
    }
}
