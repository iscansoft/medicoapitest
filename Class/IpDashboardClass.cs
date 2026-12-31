using Dapper;
using medico_backend.Model;
using Npgsql;
using System.Data;

namespace medico_backend.Class
{
    public class IpDashboardClass
    {
        private readonly string _db_conn;
        private readonly string? _cust_conn;

        private static readonly TimeZoneInfo IstTz = GetIstTimeZone();

        public IpDashboardClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
            var env = configuration["Environment"] ?? "live";
            _cust_conn = configuration[$"Environments:{env}:ConnectionStrings:cust_conn"]
                ?? configuration.GetConnectionString("cust_conn");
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

        private async Task<Dictionary<long, string>> LoadCustomerNamesAsync(IEnumerable<decimal> custIds)
        {
            var ids = custIds.Where(id => id > 0).Select(id => (long)id).Distinct().ToArray();
            var map = new Dictionary<long, string>();
            if (ids.Length == 0 || string.IsNullOrWhiteSpace(_cust_conn)) return map;

            try
            {
                using IDbConnection cdb = new NpgsqlConnection(_cust_conn);
                var rows = await cdb.QueryAsync<(long custid, string? name)>(@"
                    SELECT custid,
                           TRIM(CONCAT_WS(' ', NULLIF(TRIM(initial), ''), NULLIF(TRIM(name), ''))) AS name
                    FROM customer_master
                    WHERE custid = ANY(@ids)
                      AND COALESCE(deleted, false) = false",
                    new { ids });

                foreach (var r in rows)
                {
                    if (!string.IsNullOrWhiteSpace(r.name))
                        map[r.custid] = r.name.Trim();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[IpDashboard] LoadCustomerNamesAsync error: {ex.Message}");
            }

            return map;
        }

        public async Task<IpDashboardResponse> GetDashboardAsync(
            string tenant_code,
            DateTime? date = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? bhcode = null,
            int? dcode = null)
        {
            var (startDt, endExclDt, startDo, endDo, utcFrom, utcTo) = ResolveRange(date, fromDate, toDate);
            var prevUtcFrom = utcFrom.AddDays(-1);
            var prevUtcTo = utcFrom;

            var response = new IpDashboardResponse
            {
                date_from = startDo.ToString("yyyy-MM-dd"),
                date_to = endDo.ToString("yyyy-MM-dd"),
                bhcode = bhcode,
                dcode = dcode
            };

            using IDbConnection db = new NpgsqlConnection(_db_conn);

            // 1. Bed & Ward Occupancy (using ward_master + bed_master + latest bed_status)
            try
            {
                var bedRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        bm.bedcode,
                        COALESCE(bm.wrdcode, 0) AS wrdcode,
                        COALESCE(NULLIF(TRIM(wm.name), ''), 'Unassigned Ward') AS ward_name,
                        UPPER(COALESCE(bs.status, 'VACANT')) AS bed_status,
                        COALESCE(bs.is_cleaned, true) AS is_cleaned
                    FROM public.bed_master bm
                    LEFT JOIN public.ward_master wm
                           ON wm.wrdcode = bm.wrdcode
                          AND wm.tenant_code = bm.tenant_code
                          AND COALESCE(wm.deleted, false) = false
                    LEFT JOIN LATERAL (
                        SELECT b2.status, b2.is_cleaned
                        FROM public.bed_status b2
                        WHERE b2.bedcode = bm.bedcode
                          AND b2.tenant_code = bm.tenant_code
                        ORDER BY b2.created_at DESC
                        LIMIT 1
                    ) bs ON true
                    WHERE bm.tenant_code = @tenant_code
                      AND COALESCE(bm.deleted, false) = false
                      AND (@bhcode IS NULL OR bm.branchcode = @bhcode)",
                    new { tenant_code, bhcode })).ToList();

                int totalBeds = bedRows.Count;
                int occupiedBeds = bedRows.Count(b => string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase));
                int notCleanedBeds = bedRows.Count(b => !string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase) && !(bool)(b.is_cleaned ?? true));
                int availableBeds = bedRows.Count(b => !string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase) && (bool)(b.is_cleaned ?? true));

                response.kpis.total_beds = totalBeds;
                response.kpis.occupied_beds = occupiedBeds;
                response.kpis.not_cleaned_beds = notCleanedBeds;
                response.kpis.available_beds = availableBeds;

                response.bed_status_allocation = new IpBedStatusAllocation
                {
                    total_beds = totalBeds,
                    occupied_beds = occupiedBeds,
                    occupied_percent = totalBeds > 0 ? Math.Round((decimal)occupiedBeds * 100m / totalBeds, 1) : 0m,
                    available_beds = availableBeds,
                    available_percent = totalBeds > 0 ? Math.Round((decimal)availableBeds * 100m / totalBeds, 1) : 0m,
                    not_cleaned_beds = notCleanedBeds,
                    not_cleaned_percent = totalBeds > 0 ? Math.Round((decimal)notCleanedBeds * 100m / totalBeds, 1) : 0m
                };

                var wardIpRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        COALESCE(ip.wrdcode, 0) AS wrdcode,
                        COUNT(*) FILTER (WHERE ip.dischargedate IS NULL AND UPPER(COALESCE(ip.ip_status, 'ADMITTED')) <> 'DISCHARGED')::int AS patients_count,
                        COUNT(*) FILTER (
                            WHERE ip.dischargedate IS NULL
                              AND UPPER(COALESCE(ip.ip_status, 'ADMITTED')) <> 'DISCHARGED'
                              AND ip.expected_dischargedate IS NOT NULL
                              AND ip.expected_dischargedate::date <= @endDoDt::date
                        )::int AS pending_discharge,
                        COUNT(*) FILTER (WHERE ip.dischargedate >= @utcFrom AND ip.dischargedate < @utcTo)::int AS discharged_today
                    FROM public.ip_registration ip
                    WHERE ip.tenant_code = @tenant_code
                      AND COALESCE(ip.isdeleted, false) = false
                      AND (@bhcode IS NULL OR ip.branchcode = @bhcode)
                      AND (@dcode IS NULL OR ip.dcode = @dcode)
                    GROUP BY COALESCE(ip.wrdcode, 0)",
                    new { tenant_code, bhcode, dcode, utcFrom, utcTo, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) }))
                    .ToDictionary(r => (int)(r.wrdcode ?? 0), r => r);

                response.ward_wise_status = bedRows
                    .GroupBy(b => new { wrdcode = (int)(b.wrdcode ?? 0), ward_name = (string)(b.ward_name ?? "Unassigned Ward") })
                    .Select(g =>
                    {
                        wardIpRows.TryGetValue(g.Key.wrdcode, out var wip);
                        return new IpWardOccupancyRow
                        {
                            wrdcode = g.Key.wrdcode,
                            ward_name = g.Key.ward_name,
                            patients_count = wip != null ? (int)(wip.patients_count ?? 0) : 0,
                            total_beds = g.Count(),
                            occupied_beds = g.Count(b => string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase)),
                            not_cleaned_beds = g.Count(b => !string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase) && !(bool)(b.is_cleaned ?? true)),
                            available_beds = g.Count(b => !string.Equals((string?)b.bed_status, "OCCUPIED", StringComparison.OrdinalIgnoreCase) && (bool)(b.is_cleaned ?? true)),
                            pending_discharge = wip != null ? (int)(wip.pending_discharge ?? 0) : 0,
                            discharged_today = wip != null ? (int)(wip.discharged_today ?? 0) : 0
                        };
                    })
                    .OrderByDescending(x => x.patients_count)
                    .ThenBy(x => x.ward_name)
                    .ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] Ward/Bed occupancy error: {ex.Message}"); }

            // 2. IP Registration KPIs + Long Stay Patients
            try
            {
                var longStayCutoff = DateTime.UtcNow.AddDays(-10);

                var ipKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*) FILTER (WHERE ip.dischargedate IS NULL AND UPPER(COALESCE(ip.ip_status, 'ADMITTED')) <> 'DISCHARGED')::int AS active_admissions,
                        COUNT(*) FILTER (
                            WHERE ip.admitdate < @prevUtcTo
                              AND (ip.dischargedate IS NULL OR ip.dischargedate >= @prevUtcFrom)
                        )::int AS yesterday_active_admissions,
                        COUNT(*) FILTER (WHERE ip.dischargedate >= @utcFrom AND ip.dischargedate < @utcTo)::int AS discharged_today,
                        COUNT(*) FILTER (WHERE ip.admitdate >= @utcFrom AND ip.admitdate < @utcTo)::int AS admitted_today,
                        COUNT(*) FILTER (
                            WHERE ip.dischargedate IS NULL
                              AND UPPER(COALESCE(ip.ip_status, 'ADMITTED')) <> 'DISCHARGED'
                              AND ip.admitdate <= @longStayCutoff
                        )::int AS long_stay_count
                    FROM public.ip_registration ip
                    WHERE ip.tenant_code = @tenant_code
                      AND COALESCE(ip.isdeleted, false) = false
                      AND (@bhcode IS NULL OR ip.branchcode = @bhcode)
                      AND (@dcode IS NULL OR ip.dcode = @dcode)",
                    new { tenant_code, bhcode, dcode, utcFrom, utcTo, prevUtcFrom, prevUtcTo, longStayCutoff });

                if (ipKpi != null)
                {
                    response.kpis.active_admissions = (int)(ipKpi.active_admissions ?? 0);
                    response.kpis.yesterday_active_admissions = (int)(ipKpi.yesterday_active_admissions ?? 0);
                    response.kpis.discharged_today = (int)(ipKpi.discharged_today ?? 0);
                    response.kpis.admitted_today = (int)(ipKpi.admitted_today ?? 0);
                    response.kpis.long_stay_count = (int)(ipKpi.long_stay_count ?? 0);
                }

                var longStayRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        ip.ip_id,
                        ip.ip_no,
                        ip.custid,
                        GREATEST(0, EXTRACT(DAY FROM (CURRENT_TIMESTAMP - ip.admitdate)))::int AS stay_days,
                        COALESCE(NULLIF(TRIM(wm.name), ''), 'General Ward') AS ward_name
                    FROM public.ip_registration ip
                    LEFT JOIN public.ward_master wm
                           ON wm.wrdcode = ip.wrdcode
                          AND wm.tenant_code = ip.tenant_code
                    WHERE ip.tenant_code = @tenant_code
                      AND COALESCE(ip.isdeleted, false) = false
                      AND ip.dischargedate IS NULL
                      AND UPPER(COALESCE(ip.ip_status, 'ADMITTED')) <> 'DISCHARGED'
                      AND ip.admitdate <= @longStayCutoff
                      AND (@bhcode IS NULL OR ip.branchcode = @bhcode)
                      AND (@dcode IS NULL OR ip.dcode = @dcode)
                    ORDER BY ip.admitdate ASC
                    LIMIT 20",
                    new { tenant_code, bhcode, dcode, longStayCutoff })).ToList();

                var longStayNames = await LoadCustomerNamesAsync(longStayRows.Select(r => (decimal)(r.custid ?? 0m)));
                response.long_stay_patients = longStayRows.Select(r =>
                {
                    decimal cid = (decimal)(r.custid ?? 0m);
                    return new IpLongStayPatientItem
                    {
                        ip_id = (Guid)r.ip_id,
                        ip_no = (string)(r.ip_no ?? ""),
                        custid = cid,
                        patient_name = longStayNames.TryGetValue((long)cid, out var nm) ? nm : $"Patient #{cid}",
                        stay_days = (int)(r.stay_days ?? 0),
                        ward_name = (string)(r.ward_name ?? "General Ward")
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] IP KPI / LongStay error: {ex.Message}"); }

            // 3. Patient Advance Income & Refunds
            try
            {
                var adv = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(rm.amountpaid, 0)) FILTER (
                            WHERE UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE'
                              AND COALESCE(rm.isrefund, false) = false
                        ), 0)::numeric AS advance_collected,
                        COALESCE(SUM(COALESCE(rm.amountpaid, 0)) FILTER (
                            WHERE UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE_REFUND'
                               OR COALESCE(rm.isrefund, false) = true
                        ), 0)::numeric AS refunds_issued
                    FROM public.receipt_master rm
                    WHERE rm.tenant_code = @tenant_code
                      AND COALESCE(rm.isdeleted, false) = false
                      AND COALESCE(rm.deleted, false) = false
                      AND COALESCE(rm.receiptdate, rm.entereddate) >= @utcFrom
                      AND COALESCE(rm.receiptdate, rm.entereddate) < @utcTo",
                    new { tenant_code, utcFrom, utcTo });

                if (adv != null)
                {
                    decimal collected = Convert.ToDecimal(adv.advance_collected ?? 0m);
                    decimal refunds = Convert.ToDecimal(adv.refunds_issued ?? 0m);
                    response.patient_advance = new IpPatientAdvanceSummary
                    {
                        advance_collected = collected,
                        refunds_issued = refunds,
                        net_deposits = collected - refunds
                    };
                }
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] PatientAdvance error: {ex.Message}"); }

            // 4. OT & Surgery Movement (from ot_master + ot_schedule + ot_surgery_request)
            try
            {
                var otRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        m.ot_id,
                        COALESCE(NULLIF(TRIM(m.ot_name), ''), 'OT-' || m.ot_id::text) AS ot_name,
                        COALESCE(s.status, 'READY') AS status,
                        COALESCE(dm.name, '-') AS doctor_name,
                        COALESCE(sp.name, '') AS specialty,
                        COALESCE(r.procedure_name, '') AS procedure_name,
                        COALESCE(r.custid, 0)::numeric AS custid,
                        to_char(s.scheduled_time, 'HH12:MI AM') AS scheduled_time
                    FROM public.ot_master m
                    LEFT JOIN LATERAL (
                        SELECT s2.*
                        FROM public.ot_schedule s2
                        WHERE s2.ot_id = m.ot_id
                          AND s2.tenant_code = m.tenant_code
                          AND COALESCE(s2.isdeleted, false) = false
                          AND s2.scheduled_date >= @startDt::date
                          AND s2.scheduled_date <= @endDoDt::date
                        ORDER BY
                            CASE UPPER(COALESCE(s2.status, ''))
                                WHEN 'IN_PROGRESS' THEN 1
                                WHEN 'IN PROGRESS' THEN 1
                                WHEN 'BOOKED' THEN 2
                                WHEN 'SCHEDULED' THEN 2
                                ELSE 3
                            END,
                            s2.scheduled_time ASC
                        LIMIT 1
                    ) s ON true
                    LEFT JOIN public.ot_surgery_request r
                           ON r.request_id = s.request_id AND r.tenant_code = s.tenant_code
                    LEFT JOIN public.doctor_master dm
                           ON dm.dcode = r.dcode AND dm.tenant_code = r.tenant_code
                    LEFT JOIN public.doctor_specialty_master sp
                           ON sp.spcode = dm.spcode AND sp.tenant_code = dm.tenant_code
                    WHERE m.tenant_code = @tenant_code
                      AND COALESCE(m.isdeleted, false) = false
                      AND (@dcode IS NULL OR r.dcode = @dcode)
                    ORDER BY m.ot_id",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue), dcode })).ToList();

                int ipInOt = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM public.ot_schedule s
                    LEFT JOIN public.ot_surgery_request r
                           ON r.request_id = s.request_id AND r.tenant_code = s.tenant_code
                    WHERE s.tenant_code = @tenant_code
                      AND COALESCE(s.isdeleted, false) = false
                      AND s.scheduled_date >= @startDt::date
                      AND s.scheduled_date <= @endDoDt::date
                      AND (@dcode IS NULL OR r.dcode = @dcode)",
                    new { tenant_code, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue), dcode });

                var otNames = await LoadCustomerNamesAsync(otRows.Select(r => (decimal)(r.custid ?? 0m)));
                response.ot_movement = new IpOtMovementSummary
                {
                    ip_patients_in_ot = ipInOt,
                    rooms = otRows.Select(r =>
                    {
                        decimal cid = (decimal)(r.custid ?? 0m);
                        return new IpOtRoomItem
                        {
                            ot_id = (int)(r.ot_id ?? 0),
                            ot_name = (string)(r.ot_name ?? "OT"),
                            status = (string)(r.status ?? "READY"),
                            doctor_name = (string)(r.doctor_name ?? "-"),
                            specialty = (string)(r.specialty ?? ""),
                            procedure_name = (string)(r.procedure_name ?? ""),
                            patient_name = cid > 0 && otNames.TryGetValue((long)cid, out var nm) ? nm : "",
                            scheduled_time = (string?)r.scheduled_time
                        };
                    }).ToList()
                };
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] OT movement error: {ex.Message}"); }

            // 5. Bed Transfers (from bed_transfer + bed_master + ward_master)
            try
            {
                var btRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        bt.transferid,
                        COALESCE(bt.custid, 0)::numeric AS custid,
                        COALESCE(NULLIF(TRIM(wf.name), ''), 'Ward') AS from_ward,
                        COALESCE(NULLIF(TRIM(wt.name), ''), 'Ward') AS to_ward,
                        bt.transferdate,
                        CASE WHEN COALESCE(bt.ischeckout, false) = true THEN 'Completed' ELSE 'Pending' END AS status
                    FROM public.bed_transfer bt
                    LEFT JOIN public.bed_master bf
                           ON bf.bedcode = bt.currentbed AND bf.tenant_code = bt.tenant_code
                    LEFT JOIN public.ward_master wf
                           ON wf.wrdcode = bf.wrdcode AND wf.tenant_code = bt.tenant_code
                    LEFT JOIN public.bed_master btm
                           ON btm.bedcode = bt.transbed AND btm.tenant_code = bt.tenant_code
                    LEFT JOIN public.ward_master wt
                           ON wt.wrdcode = btm.wrdcode AND wt.tenant_code = bt.tenant_code
                    WHERE bt.tenant_code = @tenant_code
                      AND bt.transferdate >= @utcFrom
                      AND bt.transferdate < @utcTo
                    ORDER BY bt.transferdate DESC
                    LIMIT 20",
                    new { tenant_code, utcFrom, utcTo })).ToList();

                var btNames = await LoadCustomerNamesAsync(btRows.Select(r => (decimal)(r.custid ?? 0m)));
                response.bed_transfers = btRows.Select(r =>
                {
                    decimal cid = (decimal)(r.custid ?? 0m);
                    return new IpBedTransferItem
                    {
                        transferid = (int)(r.transferid ?? 0),
                        custid = cid,
                        patient_name = btNames.TryGetValue((long)cid, out var nm) ? nm : $"Patient #{cid}",
                        from_ward = (string)(r.from_ward ?? "Ward"),
                        to_ward = (string)(r.to_ward ?? "Ward"),
                        transfer_date = (DateTime?)r.transferdate,
                        status = (string)(r.status ?? "Pending")
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] BedTransfer error: {ex.Message}"); }

            // 6. Daily Admitted vs Discharged (last 4 weeks ending at endDo)
            try
            {
                var trendEndUtc = utcTo;
                var trendStartUtc = trendEndUtc.AddDays(-28);

                var trendRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        LEAST(3, GREATEST(0, FLOOR(EXTRACT(EPOCH FROM ((@trendEndUtc - dt) - interval '1 second')) / (7 * 86400))::int)) AS rev_week,
                        SUM(adm)::int AS admissions,
                        SUM(dis)::int AS discharges
                    FROM (
                        SELECT admitdate AS dt, 1 AS adm, 0 AS dis
                        FROM public.ip_registration
                        WHERE tenant_code = @tenant_code
                          AND COALESCE(isdeleted, false) = false
                          AND admitdate >= @trendStartUtc AND admitdate < @trendEndUtc
                          AND (@bhcode IS NULL OR branchcode = @bhcode)
                          AND (@dcode IS NULL OR dcode = @dcode)
                        UNION ALL
                        SELECT dischargedate AS dt, 0 AS adm, 1 AS dis
                        FROM public.ip_registration
                        WHERE tenant_code = @tenant_code
                          AND COALESCE(isdeleted, false) = false
                          AND dischargedate >= @trendStartUtc AND dischargedate < @trendEndUtc
                          AND (@bhcode IS NULL OR branchcode = @bhcode)
                          AND (@dcode IS NULL OR dcode = @dcode)
                    ) t
                    GROUP BY rev_week",
                    new { tenant_code, bhcode, dcode, trendStartUtc, trendEndUtc })).ToList();

                var weekMap = trendRows.ToDictionary(r => (int)(r.rev_week ?? 0), r => r);
                for (int w = 1; w <= 4; w++)
                {
                    int rev = 4 - w; // rev_week 3 = oldest (Week 1), 0 = most recent (Week 4)
                    weekMap.TryGetValue(rev, out var row);
                    response.daily_admitted_vs_discharged.Add(new IpAdmissionDischargeTrendItem
                    {
                        label = $"Week {w}",
                        admissions = row != null ? (int)(row.admissions ?? 0) : 0,
                        discharges = row != null ? (int)(row.discharges ?? 0) : 0
                    });
                }
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] Trend error: {ex.Message}"); }

            // 7. Patient & Visiting Doctor Details (from ip_nurse_note_visiting_doctor + ip_registration)
            try
            {
                var vdRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        vd.ip_id,
                        COALESCE(ip.ip_no, '') AS ip_no,
                        vd.custid,
                        GREATEST(0, EXTRACT(DAY FROM (CURRENT_TIMESTAMP - ip.admitdate)))::int AS stay_days,
                        COALESCE(vd.doctor_name, '') AS visiting_doctor,
                        COALESCE(vd.specialization, '') AS specialty,
                        COALESCE(NULLIF(TRIM(vd.diagnosis_notes), ''), NULLIF(TRIM(vd.advice), ''), COALESCE(vd.remarks, '')) AS visit_purpose
                    FROM public.ip_nurse_note_visiting_doctor vd
                    INNER JOIN public.ip_registration ip
                            ON ip.ip_id = vd.ip_id AND ip.tenant_code = vd.tenant_code
                    WHERE vd.tenant_code = @tenant_code
                      AND COALESCE(vd.isdeleted, false) = false
                      AND COALESCE(ip.isdeleted, false) = false
                      AND vd.entry_date >= @startDt::date
                      AND vd.entry_date <= @endDoDt::date
                      AND (@bhcode IS NULL OR ip.branchcode = @bhcode)
                      AND (@dcode IS NULL OR ip.dcode = @dcode)
                    ORDER BY vd.entry_date DESC, vd.entry_time DESC
                    LIMIT 20",
                    new { tenant_code, bhcode, dcode, startDt, endDoDt = endDo.ToDateTime(TimeOnly.MinValue) })).ToList();

                var vdNames = await LoadCustomerNamesAsync(vdRows.Select(r => (decimal)(r.custid ?? 0m)));
                response.visiting_doctor_details = vdRows.Select(r =>
                {
                    decimal cid = (decimal)(r.custid ?? 0m);
                    return new IpVisitingDoctorDetailItem
                    {
                        ip_id = (Guid)r.ip_id,
                        ip_no = (string)(r.ip_no ?? ""),
                        custid = cid,
                        patient_name = vdNames.TryGetValue((long)cid, out var nm) ? nm : $"Patient #{cid}",
                        stay_days = (int)(r.stay_days ?? 0),
                        visiting_doctor = (string)(r.visiting_doctor ?? ""),
                        specialty = (string)(r.specialty ?? ""),
                        visit_purpose = (string)(r.visit_purpose ?? "")
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[IpDashboard] VisitingDoctor error: {ex.Message}"); }

            return response;
        }
    }
}
