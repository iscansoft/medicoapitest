using Dapper;
using Medico_Backend.Model;
using medico_backend.Model;
using Npgsql;
using System.Data;

namespace medico_backend.Class
{
    public class OpDashboardClass
    {
        private readonly string _db_conn;

        private static readonly TimeZoneInfo IstTz = GetIstTimeZone();

        private static readonly (string code, string name, int order)[] DefaultStatuses =
        {
            (OpStatusKeys.Waiting,        "Waiting",         1),
            (OpStatusKeys.InConsultation, "In Consultation", 2),
            (OpStatusKeys.Completed,      "Completed",       3),
            (OpStatusKeys.Cancelled,      "Cancelled",       4),
            (OpStatusKeys.Rescheduled,    "Rescheduled",     5),
            (OpStatusKeys.Report,         "Report",          6),
            (OpStatusKeys.Booked,         "Booked",          7),
            (OpStatusKeys.Arrived,        "Arrived",         8),
        };

        public OpDashboardClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
        }

        private static TimeZoneInfo GetIstTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); } catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); } catch { }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
        }

        private static (DateTime startDt, DateTime endExclDt, DateOnly startDo, DateOnly endDo, DateTime utcFrom, DateTime utcTo) ResolveRange(
            DateTime? date, DateTime? fromDate, DateTime? toDate)
        {
            var todayIst = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, IstTz).Date;
            var s = (fromDate ?? date ?? todayIst).Date;
            var e = (toDate ?? date ?? s).Date;
            if (e < s) e = s;

            var utcFrom = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(s, DateTimeKind.Unspecified), IstTz);
            var utcTo = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(e.AddDays(1), DateTimeKind.Unspecified), IstTz);
            return (s, e.AddDays(1), DateOnly.FromDateTime(s), DateOnly.FromDateTime(e), utcFrom, utcTo);
        }

        private async Task<List<OpStatusMasterItem>> LoadActiveOpStatusesAsync(IDbConnection db, string tenant_code)
        {
            var rows = (await db.QueryAsync<OpStatusMasterModel>(@"
                SELECT op_status_id, status_key, status_name, sort_order, is_active, is_fixed
                FROM op_status_master
                WHERE tenant_code = @tenant_code
                  AND COALESCE(deleted, false) = false
                  AND status_key IS NOT NULL",
                new { tenant_code })).ToList();

            var saved = rows
                .Where(r => !string.IsNullOrWhiteSpace(r.status_key) && !string.IsNullOrWhiteSpace(r.status_name))
                .GroupBy(r => r.status_key!.Trim().ToUpperInvariant())
                .ToDictionary(g => g.Key, g => g.First());

            var list = new List<OpStatusMasterItem>();

            foreach (var s in DefaultStatuses)
            {
                saved.TryGetValue(s.code, out var row);
                if (row != null && !row.is_active) continue;

                list.Add(new OpStatusMasterItem
                {
                    status_code = s.code,
                    display_status_name = row != null ? row.status_name.Trim() : s.name,
                    display_no = row != null && row.sort_order > 0 ? row.sort_order : s.order
                });
            }

            foreach (var kv in saved)
            {
                if (DefaultStatuses.Any(d => d.code == kv.Key)) continue;
                if (!kv.Value.is_active) continue;

                list.Add(new OpStatusMasterItem
                {
                    status_code = kv.Key,
                    display_status_name = kv.Value.status_name.Trim(),
                    display_no = kv.Value.sort_order > 0 ? kv.Value.sort_order : 999
                });
            }

            return list.OrderBy(x => x.display_no).ThenBy(x => x.status_code).ToList();
        }

        public async Task<OpDashboardResponse> GetDashboardAsync(
            string tenant_code,
            DateTime? date = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? bhcode = null,
            int? dcode = null)
        {
            var (startDt, endExclDt, startDo, endDo, utcFrom, utcTo) = ResolveRange(date, fromDate, toDate);

            // Previous period of same length for KPI comparison (e.g. yesterday when single day)
            int spanDays = Math.Max(1, (endExclDt - startDt).Days);
            var prevStartDt = startDt.AddDays(-spanDays);
            var prevEndExclDt = startDt;

            var response = new OpDashboardResponse
            {
                date_from = startDo.ToString("yyyy-MM-dd"),
                date_to = endDo.ToString("yyyy-MM-dd"),
                bhcode = bhcode,
                dcode = dcode
            };

            using IDbConnection db = new NpgsqlConnection(_db_conn);

            // 1. Load OP Status Master (system defaults + tenant customizations)
            List<OpStatusMasterItem> masterStatuses;
            try
            {
                masterStatuses = await LoadActiveOpStatusesAsync(db, tenant_code);
            }
            catch
            {
                masterStatuses = DefaultStatuses
                    .Select(s => new OpStatusMasterItem
                    {
                        status_code = s.code,
                        display_status_name = s.name,
                        display_no = s.order
                    })
                    .ToList();
            }

            // 2. KPIs + Yesterday comparison
            try
            {
                var opKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE o.visit_date >= @startDt AND o.visit_date < @endExclDt)::int AS total_op,
                        COUNT(*) FILTER (WHERE o.visit_date >= @startDt AND o.visit_date < @endExclDt AND UPPER(COALESCE(o.visit_type, '')) IN ('NEWVISIT', 'NEW'))::int AS new_visits,
                        COUNT(*) FILTER (WHERE o.visit_date >= @startDt AND o.visit_date < @endExclDt AND UPPER(COALESCE(o.visit_type, '')) NOT IN ('NEWVISIT', 'NEW'))::int AS followup_visits,
                        COUNT(*) FILTER (WHERE o.visit_date >= @prevStartDt AND o.visit_date < @prevEndExclDt)::int AS prev_total_op,
                        COUNT(*) FILTER (WHERE o.visit_date >= @prevStartDt AND o.visit_date < @prevEndExclDt AND UPPER(COALESCE(o.visit_type, '')) IN ('NEWVISIT', 'NEW'))::int AS prev_new_visits,
                        COUNT(*) FILTER (WHERE o.visit_date >= @prevStartDt AND o.visit_date < @prevEndExclDt AND UPPER(COALESCE(o.visit_type, '')) NOT IN ('NEWVISIT', 'NEW'))::int AS prev_followup_visits
                    FROM op_registration o
                    WHERE o.tenant_code = @tenant_code
                      AND COALESCE(o.isdeleted, false) = false
                      AND o.visit_date >= @prevStartDt AND o.visit_date < @endExclDt
                      AND (@dcode IS NULL OR o.dcode = @dcode)",
                    new { tenant_code, startDt, endExclDt, prevStartDt, prevEndExclDt, dcode });

                if (opKpi != null)
                {
                    response.kpis.total_op = (int)(opKpi.total_op ?? 0);
                    response.kpis.new_visits = (int)(opKpi.new_visits ?? 0);
                    response.kpis.followup_visits = (int)(opKpi.followup_visits ?? 0);
                    response.kpis.yesterday_total_op = (int)(opKpi.prev_total_op ?? 0);
                    response.kpis.yesterday_new_visits = (int)(opKpi.prev_new_visits ?? 0);
                    response.kpis.yesterday_followup_visits = (int)(opKpi.prev_followup_visits ?? 0);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] KPI op_registration error: {ex.Message}"); }

            try
            {
                var docKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*)::int AS total_doctors,
                        COUNT(*) FILTER (WHERE UPPER(COALESCE(dcs.status, 'AVAILABLE')) NOT IN ('OFF', 'INACTIVE', 'LEAVE', 'BREAK', 'OFF_DUTY'))::int AS active_doctors
                    FROM doctor_master dm
                    LEFT JOIN doctor_current_status dcs
                           ON dcs.dcode = dm.dcode AND dcs.tenant_code = dm.tenant_code
                    WHERE dm.tenant_code = @tenant_code
                      AND COALESCE(dm.deleted, false) = false
                      AND (@dcode IS NULL OR dm.dcode = @dcode)",
                    new { tenant_code, dcode });

                if (docKpi != null)
                {
                    response.kpis.total_doctors = (int)(docKpi.total_doctors ?? 0);
                    response.kpis.active_doctors = (int)(docKpi.active_doctors ?? 0);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] KPI doctors error: {ex.Message}"); }

            try
            {
                var apptKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE b.appointment_date >= @startDt::date AND b.appointment_date <= @endDoDt::date)::int AS cur_booked,
                        COUNT(*) FILTER (WHERE b.appointment_date >= @prevStartDt::date AND b.appointment_date < @startDt::date)::int AS prev_booked
                    FROM appointment_booking b
                    WHERE b.tenant_code = @tenant_code
                      AND COALESCE(b.isdeleted, false) = false
                      AND UPPER(COALESCE(b.booking_status, '')) <> 'CANCELLED'
                      AND b.appointment_date >= @prevStartDt::date AND b.appointment_date <= @endDoDt::date
                      AND (@dcode IS NULL OR b.dcode = @dcode)",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue), prevStartDt, dcode });

                if (apptKpi != null)
                {
                    response.kpis.appointments_booked = (int)(apptKpi.cur_booked ?? 0);
                    response.kpis.yesterday_appointments_booked = (int)(apptKpi.prev_booked ?? 0);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] KPI appointments error: {ex.Message}"); }

            // 3. Service-wise Token Count (Consultation, Dressing, and detailed per-service tokens)
            try
            {
                var svcRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        o.service_id,
                        CASE
                            WHEN COALESCE(o.is_dressing, false) = true AND o.service_id IS NULL THEN 'Dressing'
                            WHEN o.service_id IS NULL THEN 'Consultation'
                            ELSE COALESCE(stm.service_name, 'Service #' || o.service_id::text)
                        END AS service_name,
                        stm.token_prefix,
                        CASE
                            WHEN COALESCE(o.is_dressing, false) = true THEN 'DRESSING'
                            WHEN o.service_id IS NOT NULL THEN 'SERVICE'
                            ELSE 'CONSULTATION'
                        END AS category,
                        COUNT(*)::int AS token_count
                    FROM op_registration o
                    LEFT JOIN service_type_master stm
                           ON stm.service_id = o.service_id
                          AND stm.tenant_code = o.tenant_code
                          AND COALESCE(stm.deleted, false) = false
                    WHERE o.tenant_code = @tenant_code
                      AND COALESCE(o.isdeleted, false) = false
                      AND o.visit_date >= @startDt AND o.visit_date < @endExclDt
                      AND (@dcode IS NULL OR o.dcode = @dcode)
                    GROUP BY o.service_id, stm.service_name, stm.token_prefix, COALESCE(o.is_dressing, false)
                    ORDER BY token_count DESC, service_name",
                    new { tenant_code, startDt, endExclDt, dcode })).ToList();

                var svcDetails = svcRows.Select(r => new OpServiceTokenDetail
                {
                    service_id = r.service_id == null ? null : (int?)Convert.ToInt32(r.service_id),
                    service_name = (string)(r.service_name ?? "Consultation"),
                    token_prefix = (string?)r.token_prefix,
                    category = (string)(r.category ?? "CONSULTATION"),
                    token_count = (int)(r.token_count ?? 0)
                }).ToList();

                response.service_wise_tokens = new OpServiceWiseTokens
                {
                    total_tokens = svcDetails.Sum(x => x.token_count),
                    consultation_tokens = svcDetails.Where(x => x.category == "CONSULTATION").Sum(x => x.token_count),
                    dressing_tokens = svcDetails.Where(x => x.category == "DRESSING").Sum(x => x.token_count),
                    service_tokens = svcDetails.Where(x => x.category == "SERVICE").Sum(x => x.token_count),
                    services = svcDetails
                };
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] ServiceWiseTokens error: {ex.Message}"); }

            // 4. Today's OP Income (Gross, Discount, Net)
            try
            {
                var inc = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(lrm.requestamount, 0)), 0) AS gross_amount,
                        COALESCE(SUM(COALESCE(lrm.discountamount, 0) + COALESCE(lrm.ourdiscount, 0) + COALESCE(lrm.specialdiscount, 0)), 0) AS discount_amount,
                        COALESCE(SUM(COALESCE(lrm.totalamount, 0)), 0) AS net_amount
                    FROM lab_request_master lrm
                    WHERE lrm.tenant_code = @tenant_code
                      AND COALESCE(lrm.isdeleted, false) = false
                      AND COALESCE(lrm.deleted, false) = false
                      AND lrm.ip_id IS NULL
                      AND lrm.requestdatetime >= @utcFrom AND lrm.requestdatetime < @utcTo
                      AND (@bhcode IS NULL OR lrm.enteredbhcode = @bhcode)
                      AND (@dcode IS NULL OR lrm.dcode = @dcode)",
                    new { tenant_code, utcFrom, utcTo, bhcode, dcode });

                if (inc != null)
                {
                    response.op_income = new OpIncomeSummary
                    {
                        gross_amount = Convert.ToDecimal(inc.gross_amount ?? 0m),
                        discount_amount = Convert.ToDecimal(inc.discount_amount ?? 0m),
                        net_amount = Convert.ToDecimal(inc.net_amount ?? 0m)
                    };
                }
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] OpIncome error: {ex.Message}"); }

            // 5. Today's OP Queue & Token Status (per doctor, all statuses from op_status_master) + Status Graph
            try
            {
                var opRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        o.dcode,
                        COALESCE(dm.name, 'Doctor') AS doctor_name,
                        COALESCE(NULLIF(TRIM(dpm.name), ''), NULLIF(TRIM(sp.name), ''), 'General') AS department_name,
                        o.token_no,
                        o.queue_no,
                        UPPER(REPLACE(TRIM(COALESCE(o.visit_status, 'WAITING')), ' ', '_')) AS status_code
                    FROM op_registration o
                    LEFT JOIN doctor_master dm
                           ON dm.dcode = o.dcode AND dm.tenant_code = o.tenant_code
                    LEFT JOIN doctor_specialty_master sp
                           ON sp.spcode = dm.spcode AND sp.tenant_code = dm.tenant_code AND COALESCE(sp.deleted, false) = false
                    LEFT JOIN department_master dpm
                           ON dpm.dptcode = o.department_code AND dpm.tenant_code = o.tenant_code AND COALESCE(dpm.deleted, false) = false
                    WHERE o.tenant_code = @tenant_code
                      AND COALESCE(o.isdeleted, false) = false
                      AND o.visit_date >= @startDt AND o.visit_date < @endExclDt
                      AND (@dcode IS NULL OR o.dcode = @dcode)
                    ORDER BY o.dcode, COALESCE(o.queue_no, 999999), o.token_no",
                    new { tenant_code, startDt, endExclDt, dcode })).ToList();

                int totalQueueTokens = opRows.Count;

                // Overall status counts (mapped to op_status_master)
                var globalCounts = opRows
                    .GroupBy(r => (string)(r.status_code ?? "WAITING"))
                    .ToDictionary(g => g.Key, g => g.Count());

                // Include any status present in data even if not in master
                var statusOrder = new List<OpStatusMasterItem>();
                foreach (var st in masterStatuses)
                {
                    statusOrder.Add(new OpStatusMasterItem
                    {
                        status_code = st.status_code,
                        display_status_name = st.display_status_name,
                        display_no = st.display_no,
                        total_count = globalCounts.TryGetValue(st.status_code, out var c) ? c : 0
                    });
                }

                // Per-doctor rows
                var docGroups = opRows
                    .GroupBy(r => new
                    {
                        dcode = (int)(r.dcode ?? 0),
                        doctor_name = (string)(r.doctor_name ?? "Doctor"),
                        department_name = (string)(r.department_name ?? "General")
                    })
                    .OrderByDescending(g => g.Count())
                    .ToList();

                var docRows = new List<OpDoctorQueueRow>();
                foreach (var dg in docGroups)
                {
                    var tokens = dg
                        .Select(x => (string?)x.token_no)
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .ToList();

                    var currentToken = dg
                        .Where(x => string.Equals((string?)x.status_code, OpStatusKeys.InConsultation, StringComparison.OrdinalIgnoreCase))
                        .Select(x => (string?)x.token_no)
                        .LastOrDefault(t => !string.IsNullOrWhiteSpace(t));

                    var docStatusMap = dg
                        .GroupBy(x => (string)(x.status_code ?? "WAITING"))
                        .ToDictionary(g => g.Key, g => g.Count());

                    docRows.Add(new OpDoctorQueueRow
                    {
                        dcode = dg.Key.dcode,
                        doctor_name = dg.Key.doctor_name,
                        department_name = dg.Key.department_name,
                        first_token = tokens.FirstOrDefault(),
                        last_token = tokens.LastOrDefault(),
                        current_token = currentToken,
                        total_tokens = dg.Count(),
                        status_counts = statusOrder.Select(st => new OpDoctorStatusCount
                        {
                            status_code = st.status_code,
                            display_status_name = st.display_status_name,
                            count = docStatusMap.TryGetValue(st.status_code, out var cnt) ? cnt : 0
                        }).ToList()
                    });
                }

                response.today_queue = new OpQueueStatusSummary
                {
                    total_tokens = totalQueueTokens,
                    statuses = statusOrder,
                    doctors = docRows
                };

                // Across all doctor status graph
                response.doctor_status_graph = statusOrder.Select(st => new OpStatusGraphItem
                {
                    status_code = st.status_code,
                    display_status_name = st.display_status_name,
                    count = st.total_count,
                    percentage = totalQueueTokens > 0
                        ? Math.Round((decimal)st.total_count * 100m / totalQueueTokens, 1)
                        : 0m
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] TodayQueue & StatusGraph error: {ex.Message}"); }

            // 6. Upcoming Appointments (with slot details if they follow slots, otherwise future appointment count alone)
            try
            {
                var startDateVal = startDo.ToDateTime(TimeOnly.MinValue);
                var endDateVal = endDo.ToDateTime(TimeOnly.MinValue);

                int futureCount = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM appointment_booking b
                    WHERE b.tenant_code = @tenant_code
                      AND COALESCE(b.isdeleted, false) = false
                      AND UPPER(COALESCE(b.booking_status, '')) NOT IN ('CANCELLED', 'COMPLETED')
                      AND b.appointment_date >= @startDateVal::date
                      AND (@toDateGiven = false OR b.appointment_date <= @endDateVal::date)
                      AND (@dcode IS NULL OR b.dcode = @dcode)",
                    new { tenant_code, startDateVal, endDateVal, toDateGiven = toDate.HasValue || date.HasValue, dcode });

                var slotRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        sd.slot_detail_id,
                        sd.dcode,
                        COALESCE(dm.name, 'Doctor') AS doctor_name,
                        COALESCE(sp.name, 'General') AS department_name,
                        sd.appointment_date,
                        to_char(sd.slot_start_time, 'HH12:MI AM') AS start_time,
                        to_char(sd.slot_end_time, 'HH12:MI AM') AS end_time,
                        COALESCE(sd.max_patients, 0) AS max_patients,
                        COALESCE(sd.booked_count, 0) AS booked_count,
                        GREATEST(0, COALESCE(sd.max_patients, 0) - COALESCE(sd.booked_count, 0))::int AS remaining_seats,
                        COALESCE(sd.slot_status, 'OPEN') AS slot_status
                    FROM doctor_appointment_slot_details sd
                    LEFT JOIN doctor_master dm
                           ON dm.dcode = sd.dcode AND dm.tenant_code = sd.tenant_code
                    LEFT JOIN doctor_specialty_master sp
                           ON sp.spcode = dm.spcode AND sp.tenant_code = dm.tenant_code AND COALESCE(sp.deleted, false) = false
                    WHERE sd.tenant_code = @tenant_code
                      AND COALESCE(sd.isdeleted, false) = false
                      AND COALESCE(sd.is_active, true) = true
                      AND sd.appointment_date >= @startDateVal::date
                      AND sd.appointment_date <= @endDateVal::date
                      AND (@dcode IS NULL OR sd.dcode = @dcode)
                    ORDER BY sd.appointment_date, sd.dcode, sd.slot_start_time",
                    new { tenant_code, startDateVal, endDateVal, dcode })).ToList();

                bool usesSlots = slotRows.Count > 0;
                var schedules = new List<OpDoctorScheduleItem>();

                if (usesSlots)
                {
                    foreach (var g in slotRows.GroupBy(r => new
                    {
                        dcode = (int)(r.dcode ?? 0),
                        doctor_name = (string)(r.doctor_name ?? "Doctor"),
                        department_name = (string)(r.department_name ?? "General"),
                        appointment_date = DateOnly.FromDateTime((DateTime)r.appointment_date)
                    }))
                    {
                        var slots = g.Select(s => new OpSlotDetailItem
                        {
                            slot_detail_id = (Guid)s.slot_detail_id,
                            start_time = (string)(s.start_time ?? ""),
                            end_time = (string)(s.end_time ?? ""),
                            max_patients = (int)(s.max_patients ?? 0),
                            booked_count = (int)(s.booked_count ?? 0),
                            remaining_seats = (int)(s.remaining_seats ?? 0),
                            slot_status = (string)(s.slot_status ?? "OPEN")
                        }).ToList();

                        schedules.Add(new OpDoctorScheduleItem
                        {
                            dcode = g.Key.dcode,
                            doctor_name = g.Key.doctor_name,
                            department_name = g.Key.department_name,
                            appointment_date = g.Key.appointment_date,
                            bookings_count = slots.Sum(x => x.booked_count),
                            booked_slots = slots.Sum(x => x.booked_count),
                            available_slots = slots.Sum(x => x.remaining_seats),
                            slots = slots
                        });
                    }
                }

                response.upcoming_appointments = new OpUpcomingAppointmentsSummary
                {
                    future_appointment_count = futureCount,
                    uses_slots = usesSlots,
                    doctor_schedules = schedules
                };
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] UpcomingAppointments error: {ex.Message}"); }

            // 7. Hourly Patient Flow in OP Registration (with waiting time and booked time)
            try
            {
                var hourlyRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        EXTRACT(HOUR FROM (o.created_at AT TIME ZONE 'UTC' AT TIME ZONE 'Asia/Kolkata'))::int AS hr,
                        COUNT(*)::int AS patient_count,
                        COUNT(*) FILTER (WHERE o.booking_id IS NOT NULL OR UPPER(COALESCE(o.reg_type, '')) = 'APPOINTMENT')::int AS booked_count,
                        COUNT(*) FILTER (WHERE o.booking_id IS NULL AND (UPPER(COALESCE(o.reg_type, '')) = 'WALKIN' OR COALESCE(o.is_direct_walkin, false) = true))::int AS walkin_count,
                        ROUND(COALESCE(AVG(
                            CASE
                                WHEN UPPER(COALESCE(o.visit_status, '')) IN ('COMPLETED', 'DONE', 'CHECKED_OUT', 'IN_CONSULTATION') AND o.updated_at IS NOT NULL THEN
                                    GREATEST(0, EXTRACT(EPOCH FROM (o.updated_at - o.created_at)) / 60.0)
                                ELSE
                                    GREATEST(0, EXTRACT(EPOCH FROM (CURRENT_TIMESTAMP - (o.created_at AT TIME ZONE 'UTC'))) / 60.0)
                            END
                        ) FILTER (WHERE UPPER(COALESCE(o.visit_status, '')) <> 'CANCELLED'), 0)::numeric, 1) AS avg_waiting_mins,
                        ARRAY_REMOVE(ARRAY_AGG(DISTINCT to_char(b.slot_start_time, 'HH12:MI AM')), NULL) AS booked_times
                    FROM op_registration o
                    LEFT JOIN appointment_booking b
                           ON b.booking_id = o.booking_id
                          AND b.tenant_code = o.tenant_code
                    WHERE o.tenant_code = @tenant_code
                      AND COALESCE(o.isdeleted, false) = false
                      AND o.visit_date >= @startDt AND o.visit_date < @endExclDt
                      AND (@dcode IS NULL OR o.dcode = @dcode)
                    GROUP BY hr
                    ORDER BY hr",
                    new { tenant_code, startDt, endExclDt, dcode })).ToList();

                response.hourly_patient_flow = hourlyRows.Select(r =>
                {
                    int hr = (int)(r.hr ?? 0);
                    var dt = DateTime.Today.AddHours(hr);
                    string[]? times = r.booked_times as string[];
                    return new OpHourlyPatientFlowItem
                    {
                        hour = hr,
                        label = dt.ToString("h tt"),
                        patient_count = (int)(r.patient_count ?? 0),
                        booked_count = (int)(r.booked_count ?? 0),
                        walkin_count = (int)(r.walkin_count ?? 0),
                        avg_waiting_mins = Convert.ToDouble(r.avg_waiting_mins ?? 0.0),
                        booked_times = times != null ? times.OrderBy(t => t).ToList() : new List<string>()
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[OpDashboard] HourlyPatientFlow error: {ex.Message}"); }

            return response;
        }
    }
}
