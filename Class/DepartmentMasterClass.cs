using Dapper;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class DepartmentMasterClass
    {
        private readonly string db_conn;

        private static readonly TimeZoneInfo Tz = GetIndianTimeZone();

        private static TimeZoneInfo GetIndianTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
            catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
            catch { }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
        }

        public DepartmentMasterClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        // ─────────────────────────────────────────
        // GET NEXT DPTCODE
        // ─────────────────────────────────────────
        public async Task<decimal> GetNextDptCode(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT COALESCE(MAX(dptcode), 0) + 1
                           FROM department_master
                           WHERE (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')";

            return await db.ExecuteScalarAsync<decimal>(sql, new { tenant_code });
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        public async Task<string> Insert(DepartmentMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                if (!data.dptcode.HasValue || data.dptcode.Value <= 0)
                {
                    data.dptcode = await GetNextDptCode(tenant_code);
                }

                data.tenant_code = tenant_code;
                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                string sql = @"
                    INSERT INTO department_master
                    (
                        dptcode,
                        tenant_code,
                        orderno,
                        name,
                        shortname,
                        description,
                        footer,
                        isscan,
                        islab,
                        deleted,
                        usercode,
                        computercode,
                        entereddate,
                        ibsdate,
                        ischarges,
                        isinventory,
                        ispackage,
                        istreatment
                    )
                    VALUES
                    (
                        @dptcode,
                        @tenant_code,
                        @orderno,
                        @name,
                        @shortname,
                        @description,
                        @footer,
                        @isscan,
                        @islab,
                        @deleted,
                        @usercode,
                        @computercode,
                        @entereddate,
                        @ibsdate,
                        @ischarges,
                        @isinventory,
                        @ispackage,
                        @istreatment
                    )";

                await db.ExecuteAsync(sql, data);
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // UPDATE
        // ─────────────────────────────────────────
        public async Task<string> Update(DepartmentMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                data.tenant_code = tenant_code;
                data.ibsdate = DateTime.UtcNow;

                string sql = @"
                    UPDATE department_master
                    SET
                        orderno = @orderno,
                        name = @name,
                        shortname = @shortname,
                        description = @description,
                        footer = @footer,
                        isscan = @isscan,
                        islab = @islab,
                        deleted = @deleted,
                        usercode = @usercode,
                        computercode = @computercode,
                        ibsdate = @ibsdate,
                        ischarges = @ischarges,
                        isinventory = @isinventory,
                        ispackage = @ispackage,
                        istreatment = @istreatment
                    WHERE dptcode = @dptcode
                      AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')";

                await db.ExecuteAsync(sql, data);
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // DELETE
        // ─────────────────────────────────────────
        public async Task<string> Delete(decimal dptcode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"
                    UPDATE department_master
                    SET deleted = true,
                        ibsdate = now()
                    WHERE dptcode = @dptcode
                      AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')";

                await db.ExecuteAsync(sql, new { dptcode, tenant_code });
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // GET ALL
        // ─────────────────────────────────────────
        public async Task<List<DepartmentMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM department_master
                WHERE deleted = false
                  AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')
                ORDER BY orderno, name";

            var result = await db.QueryAsync<DepartmentMasterModel>(sql, new { tenant_code });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY DPTCODE
        // ─────────────────────────────────────────
        public async Task<DepartmentMasterModel?> GetByDptCode(decimal dptcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM department_master
                WHERE deleted = false
                  AND dptcode = @dptcode
                  AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')";

            return await db.QueryFirstOrDefaultAsync<DepartmentMasterModel>(sql, new { dptcode, tenant_code });
        }

        // ─────────────────────────────────────────
        // SEARCH BY NAME
        // ─────────────────────────────────────────
        public async Task<List<DepartmentMasterModel>> SearchByName(string name, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT *
                FROM department_master
                WHERE deleted = false
                  AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')
                  AND LOWER(name) LIKE LOWER(@name)
                ORDER BY orderno, name";

            var result = await db.QueryAsync<DepartmentMasterModel>(sql, new { name = $"%{name}%", tenant_code });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // DEPARTMENT COLLECTION SUMMARY REPORT
        // (Aligned with OP Category and Fast Summary calculation logic)
        // ─────────────────────────────────────────
        public async Task<DepartmentCollectionSummaryResponse> GetDepartmentCollectionSummary(
            string tenant_code,
            DateTime from_date,
            DateTime to_date,
            decimal? dptcode = null,
            int? bhcode = null,
            decimal? cntcode = null)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            // 1. Timezone-aligned date range (IST day boundaries converted to UTC, identical to BillingClass)
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(from_date.Date, DateTimeKind.Unspecified), Tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(to_date.Date.AddDays(1), DateTimeKind.Unspecified), Tz);
            var fromLocal = from_date.Date;
            var toLocal = to_date.Date.AddDays(1);

            // 2. Filters
            string deptFilter = dptcode.HasValue && dptcode.Value > 0 ? " AND dm.dptcode = @dptcode " : "";
            string branchFilter = bhcode.HasValue && bhcode.Value > 0 ? " AND lrm.enteredbhcode = @bhcode " : "";
            string counterFilter = cntcode.HasValue && cntcode.Value > 0 ? " AND lrm.cntcode = @cntcode " : "";

            // 3. Query billed lines for tests that belong to groups under departments present in department_master.
            //    Note: bill_lines_gross_sum is computed over ALL lines on the bill so that bill discount distribution is 100% accurate.
            string linesSql = $@"
                WITH all_bill_lines AS (
                    SELECT
                        lrd.requestguid,
                        SUM(GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8) AS bill_lines_gross_sum,
                        SUM(COALESCE(lrd.newamount, lrd.testamount, 0)::float8) AS bill_lines_total,
                        SUM(COALESCE(lrd.discount, 0)::float8) AS bill_lines_discount_sum
                    FROM lab_request_details lrd
                    WHERE lrd.tenant_code = @t
                      AND COALESCE(lrd.isdeleted, false) = false
                    GROUP BY lrd.requestguid
                ),
                dept_lines AS (
                    SELECT
                        dm.dptcode,
                        dm.name AS department_name,
                        gm.gcode,
                        gm.name AS group_name,
                        tm.tcode,
                        COALESCE(NULLIF(TRIM(tm.name), ''), NULLIF(TRIM(lrd.item_name), ''), 'General Service') AS test_name,
                        COALESCE(lrm.enteredbhcode, 0) AS bhcode,
                        COALESCE(bm.name, CASE WHEN lrm.enteredbhcode IS NOT NULL AND lrm.enteredbhcode > 0 THEN 'Branch ' || lrm.enteredbhcode::text ELSE 'Main Branch' END) AS branch_name,
                        COALESCE(lrm.cntcode, 0) AS cntcode,
                        COALESCE(cnt.name, CASE WHEN lrm.cntcode IS NOT NULL AND lrm.cntcode > 0 THEN 'Counter ' || lrm.cntcode::text ELSE 'Main Counter' END) AS counter_name,
                        lrd.requestguid,
                        lrm.requestsnoprint AS bill_no,
                        COALESCE(lrm.totalamount, 0)::float8 AS bill_total,
                        COALESCE(lrm.paidamount, 0)::float8 AS bill_paid,
                        COALESCE(lrm.advanceamount, 0)::float8 AS bill_advance,
                        COALESCE(lrm.requestamount, 0)::float8 AS bill_gross,
                        (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0))::float8 AS bill_discount,
                        COALESCE(lrd.discount, 0)::float8 AS line_discount_raw,
                        GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8 AS line_gross,
                        COALESCE(lrd.newamount, lrd.testamount, 0)::float8 AS line_net_raw,
                        COALESCE(abl.bill_lines_gross_sum, 0) AS bill_lines_gross_sum,
                        COALESCE(abl.bill_lines_total, 0) AS bill_lines_total,
                        COALESCE(pm.name, 'CASH') AS bill_paymode,
                        lrm.requestdatetime
                    FROM lab_request_details lrd
                    INNER JOIN lab_request_master lrm
                        ON lrm.requestguid = lrd.requestguid
                        AND lrm.tenant_code = lrd.tenant_code
                        AND COALESCE(lrm.isdeleted, false) = false
                        AND COALESCE(lrm.deleted, false) = false
                    LEFT JOIN all_bill_lines abl
                        ON abl.requestguid = lrd.requestguid
                    INNER JOIN LATERAL (
                        SELECT tm.tcode, tm.name, tm.gcode
                        FROM test_master tm
                        WHERE tm.tcode = lrd.tcode
                          AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                          AND COALESCE(tm.deleted, false) = false
                        ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) tm ON true
                    INNER JOIN LATERAL (
                        SELECT gm.gcode, gm.name, COALESCE(gm.dptcode, gm.departmentcode) AS dptcode
                        FROM group_master gm
                        WHERE gm.gcode = tm.gcode
                          AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                          AND COALESCE(gm.deleted, false) = false
                        ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) gm ON true
                    INNER JOIN LATERAL (
                        SELECT dm.dptcode, dm.name
                        FROM department_master dm
                        WHERE dm.dptcode = gm.dptcode
                          AND (dm.tenant_code = lrd.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '')
                          AND COALESCE(dm.deleted, false) = false
                        ORDER BY CASE WHEN dm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) dm ON true
                    LEFT JOIN LATERAL (
                        SELECT pm.name
                        FROM paymode_master pm
                        WHERE pm.pmcode = lrm.pmcode
                          AND (pm.tenant_code = lrd.tenant_code OR pm.tenant_code IS NULL OR pm.tenant_code = '')
                          AND COALESCE(pm.deleted, false) = false
                        ORDER BY CASE WHEN pm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) pm ON true
                    LEFT JOIN LATERAL (
                        SELECT bm.name
                        FROM mastertenant.branch_master bm
                        WHERE bm.bh_code = lrm.enteredbhcode
                          AND (bm.tenant_code = lrm.tenant_code OR bm.tenant_code IS NULL OR bm.tenant_code = '')
                          AND COALESCE(bm.deleted, false) = false
                        ORDER BY CASE WHEN bm.tenant_code = lrm.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) bm ON true
                    LEFT JOIN LATERAL (
                        SELECT cnt.name
                        FROM counter_master cnt
                        WHERE cnt.cntcode = lrm.cntcode
                          AND (cnt.tenant_code = lrm.tenant_code OR cnt.tenant_code IS NULL OR cnt.tenant_code = '')
                          AND COALESCE(cnt.deleted, false) = false
                        ORDER BY CASE WHEN cnt.tenant_code = lrm.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) cnt ON true
                    WHERE lrd.tenant_code = @t
                      AND COALESCE(lrd.isdeleted, false) = false
                      AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP') OR lrm.ip_id IS NOT NULL OR lrm.sheet_id ILIKE '%IP%' OR lrm.opvisitid ILIKE '%IP%')
                      AND ((lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc)
                           OR (lrm.requestdatetime >= @fromLocal AND lrm.requestdatetime < @toLocal))
                      {deptFilter}
                      {branchFilter}
                      {counterFilter}
                )
                SELECT
                    dptcode,
                    department_name,
                    gcode,
                    group_name,
                    tcode,
                    test_name,
                    bhcode,
                    branch_name,
                    cntcode,
                    counter_name,
                    requestguid,
                    bill_no,
                    bill_total,
                    bill_paid,
                    bill_advance,
                    bill_paymode,
                    requestdatetime,
                    line_gross AS gross,
                    CASE
                        WHEN bill_discount > 0 AND bill_lines_gross_sum > 0
                            THEN bill_discount * (line_gross / bill_lines_gross_sum)
                        WHEN bill_discount > 0 AND bill_lines_total > 0
                            THEN bill_discount * (line_net_raw / bill_lines_total)
                        ELSE line_discount_raw
                    END AS discount,
                    CASE
                        WHEN bill_discount > 0 AND bill_lines_gross_sum > 0
                            THEN line_gross - (bill_discount * (line_gross / bill_lines_gross_sum))
                        WHEN bill_discount > 0 AND bill_lines_total > 0
                            THEN line_net_raw - (bill_discount * (line_net_raw / bill_lines_total))
                        ELSE line_net_raw
                    END AS net,
                    CASE
                        WHEN bill_total > 0 AND bill_lines_gross_sum > 0
                            THEN (line_gross - (bill_discount * (line_gross / bill_lines_gross_sum))) / bill_total
                        WHEN bill_total > 0 AND bill_lines_total > 0
                            THEN (line_net_raw - (bill_discount * (line_net_raw / bill_lines_total))) / bill_total
                        WHEN bill_total > 0
                            THEN line_net_raw / bill_total
                        ELSE 0
                    END AS ratio
                FROM dept_lines
                ORDER BY dptcode, gcode, tcode";

            var lines = (await db.QueryAsync<BilledLineRow>(linesSql, new { t = tenant_code, fromUtc, toUtc, fromLocal, toLocal, dptcode, bhcode, cntcode })).ToList();

            // 4. Fetch paymodes for these bills from balancecollectionby
            var billGuids = lines.Select(l => l.requestguid).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToArray();
            var payRows = billGuids.Length == 0
                ? new List<BcbPaymodeRow>()
                : (await db.QueryAsync<BcbPaymodeRow>(@"
                    SELECT
                        bcb.request_guid,
                        CASE WHEN UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                             THEN 'ADVANCE ADJUSTED'
                             ELSE UPPER(COALESCE(NULLIF(TRIM(pm.name), ''),
                                                 NULLIF(TRIM(bcb.collection_type), ''),
                                                 'UNSPECIFIED')) END AS paymode_name,
                        MAX(CASE WHEN UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                                 THEN NULL ELSE bcb.pmcode END) AS pmcode,
                        COALESCE(SUM(bcb.collectedamount), 0)::float8 AS amount
                    FROM balancecollectionby bcb
                    LEFT JOIN paymode_master pm
                           ON pm.pmcode = bcb.pmcode
                          AND pm.tenant_code = bcb.tenant_code
                          AND COALESCE(pm.deleted, false) = false
                    WHERE bcb.tenant_code = @t
                      AND COALESCE(bcb.deleted, false) = false
                      AND bcb.request_guid = ANY(@guids)
                    GROUP BY 1, 2",
                    new { t = tenant_code, guids = billGuids })).ToList();

            // Real-money payments vs Advance usage separation (identical to OP Category)
            var realPayRows = payRows.Where(x => x.paymode_name != "ADVANCE ADJUSTED").ToList();
            var advPayRows = payRows.Where(x => x.paymode_name == "ADVANCE ADJUSTED").ToList();

            var payByBillReal = realPayRows.ToLookup(x => x.request_guid);
            var advByBill = advPayRows.GroupBy(x => x.request_guid).ToDictionary(g => g.Key, g => g.Sum(x => x.amount));
            var billKnownReal = realPayRows.GroupBy(x => x.request_guid).ToDictionary(g => g.Key, g => g.Sum(x => x.amount));

            var billMasterInfo = lines
                .GroupBy(l => l.requestguid)
                .ToDictionary(g => g.Key!, g => (advanceamount: g.First().bill_advance, paidamount: g.First().bill_paid));

            var billRealPaid = new Dictionary<string, double>();
            var billAdvAdjusted = new Dictionary<string, double>();

            foreach (var guid in billGuids)
            {
                double advFromBcb = advByBill.TryGetValue(guid, out var aBcb) ? aBcb : 0;
                double paidFromMaster = billMasterInfo.TryGetValue(guid, out var m) ? m.paidamount : 0;
                double advFromMaster = billMasterInfo.TryGetValue(guid, out var m2) ? m2.advanceamount : 0;

                double totalAdv = advFromBcb > 0.01 ? advFromBcb : Math.Min(advFromMaster, paidFromMaster);
                if (advFromMaster > totalAdv)
                    totalAdv = advFromMaster;

                double realPaid = Math.Max(paidFromMaster - totalAdv, 0);
                double knownReal = billKnownReal.TryGetValue(guid, out var kr) ? kr : 0;

                if (paidFromMaster > 0 || advFromMaster > 0)
                {
                    if (totalAdv >= paidFromMaster && paidFromMaster > 0)
                    {
                        realPaid = 0;
                    }
                    else if (paidFromMaster > totalAdv)
                    {
                        realPaid = paidFromMaster - totalAdv;
                    }
                }
                else
                {
                    if (knownReal > realPaid)
                    {
                        realPaid = knownReal;
                    }
                }

                billRealPaid[guid] = realPaid;
                billAdvAdjusted[guid] = totalAdv;
            }

            // 5. Fetch overall due up to toUtc per department (matches fast summary / GetHospitalOutstanding)
            string overallDueSql = $@"
                WITH all_bill_lines_due AS (
                    SELECT
                        lrd.requestguid,
                        SUM(GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8) AS bill_lines_gross_sum,
                        SUM(COALESCE(lrd.newamount, lrd.testamount, 0)::float8) AS bill_lines_total
                    FROM lab_request_details lrd
                    WHERE lrd.tenant_code = @t
                      AND COALESCE(lrd.isdeleted, false) = false
                    GROUP BY lrd.requestguid
                )
                SELECT
                    dm.dptcode,
                    COALESCE(SUM(
                        ROUND(
                            (
                                (CASE
                                    WHEN (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) > 0 AND abl.bill_lines_gross_sum > 0
                                        THEN line_gross - ((COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) * (line_gross / abl.bill_lines_gross_sum))
                                    WHEN (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) > 0 AND abl.bill_lines_total > 0
                                        THEN line_net_raw - ((COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) * (line_net_raw / abl.bill_lines_total))
                                    ELSE line_net_raw
                                END)
                                / NULLIF(lrm.totalamount, 0)
                            )::numeric * GREATEST(0, (COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0)))::numeric
                        , 2)
                    ), 0) AS overall_due
                FROM lab_request_details lrd
                INNER JOIN lab_request_master lrm
                    ON lrm.requestguid = lrd.requestguid
                    AND lrm.tenant_code = lrd.tenant_code
                    AND COALESCE(lrm.isdeleted, false) = false
                    AND COALESCE(lrm.deleted, false) = false
                LEFT JOIN all_bill_lines_due abl
                    ON abl.requestguid = lrd.requestguid
                INNER JOIN LATERAL (
                    SELECT tm.tcode, tm.gcode
                    FROM test_master tm
                    WHERE tm.tcode = lrd.tcode
                      AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                      AND COALESCE(tm.deleted, false) = false
                    ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) tm ON true
                INNER JOIN LATERAL (
                    SELECT gm.gcode, COALESCE(gm.dptcode, gm.departmentcode) AS dptcode
                    FROM group_master gm
                    WHERE gm.gcode = tm.gcode
                      AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                      AND COALESCE(gm.deleted, false) = false
                    ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) gm ON true
                INNER JOIN LATERAL (
                    SELECT dm.dptcode
                    FROM department_master dm
                    WHERE dm.dptcode = gm.dptcode
                      AND (dm.tenant_code = lrd.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '')
                      AND COALESCE(dm.deleted, false) = false
                    ORDER BY CASE WHEN dm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) dm ON true
                CROSS JOIN LATERAL (
                    SELECT
                        GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8 AS line_gross,
                        COALESCE(lrd.newamount, lrd.testamount, 0)::float8 AS line_net_raw
                ) calc
                WHERE lrd.tenant_code = @t
                  AND COALESCE(lrd.isdeleted, false) = false
                  AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                  AND lrm.requestdatetime < @toUtc
                  AND (COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0)) > 0.05
                  {deptFilter}
                  {branchFilter}
                  {counterFilter}
                GROUP BY dm.dptcode";

            var overallDueDict = (await db.QueryAsync<(decimal dptcode, decimal overall_due)>(overallDueSql, new { t = tenant_code, toUtc, dptcode, bhcode, cntcode }))
                .GroupBy(x => x.dptcode)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.overall_due));

            // 6. Fetch overall due up to toUtc per branch
            string branchOverallDueSql = $@"
                WITH all_bill_lines_due AS (
                    SELECT
                        lrd.requestguid,
                        SUM(GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8) AS bill_lines_gross_sum,
                        SUM(COALESCE(lrd.newamount, lrd.testamount, 0)::float8) AS bill_lines_total
                    FROM lab_request_details lrd
                    WHERE lrd.tenant_code = @t
                      AND COALESCE(lrd.isdeleted, false) = false
                    GROUP BY lrd.requestguid
                )
                SELECT
                    COALESCE(lrm.enteredbhcode, 0) AS bhcode,
                    COALESCE(SUM(
                        ROUND(
                            (
                                (CASE
                                    WHEN (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) > 0 AND abl.bill_lines_gross_sum > 0
                                        THEN line_gross - ((COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) * (line_gross / abl.bill_lines_gross_sum))
                                    WHEN (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) > 0 AND abl.bill_lines_total > 0
                                        THEN line_net_raw - ((COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) * (line_net_raw / abl.bill_lines_total))
                                    ELSE line_net_raw
                                END)
                                / NULLIF(lrm.totalamount, 0)
                            )::numeric * GREATEST(0, (COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0)))::numeric
                        , 2)
                    ), 0) AS overall_due
                FROM lab_request_details lrd
                INNER JOIN lab_request_master lrm
                    ON lrm.requestguid = lrd.requestguid
                    AND lrm.tenant_code = lrd.tenant_code
                    AND COALESCE(lrm.isdeleted, false) = false
                    AND COALESCE(lrm.deleted, false) = false
                LEFT JOIN all_bill_lines_due abl
                    ON abl.requestguid = lrd.requestguid
                INNER JOIN LATERAL (
                    SELECT tm.tcode, tm.gcode
                    FROM test_master tm
                    WHERE tm.tcode = lrd.tcode
                      AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                      AND COALESCE(tm.deleted, false) = false
                    ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) tm ON true
                INNER JOIN LATERAL (
                    SELECT gm.gcode, COALESCE(gm.dptcode, gm.departmentcode) AS dptcode
                    FROM group_master gm
                    WHERE gm.gcode = tm.gcode
                      AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                      AND COALESCE(gm.deleted, false) = false
                    ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) gm ON true
                INNER JOIN LATERAL (
                    SELECT dm.dptcode
                    FROM department_master dm
                    WHERE dm.dptcode = gm.dptcode
                      AND (dm.tenant_code = lrd.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '')
                      AND COALESCE(dm.deleted, false) = false
                    ORDER BY CASE WHEN dm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) dm ON true
                CROSS JOIN LATERAL (
                    SELECT
                        GREATEST(
                            COALESCE(lrd.testamount, 0),
                            COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                            (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
                        )::float8 AS line_gross,
                        COALESCE(lrd.newamount, lrd.testamount, 0)::float8 AS line_net_raw
                ) calc
                WHERE lrd.tenant_code = @t
                  AND COALESCE(lrd.isdeleted, false) = false
                  AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                  AND lrm.requestdatetime < @toUtc
                  AND (COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0)) > 0.05
                  {deptFilter}
                  {branchFilter}
                  {counterFilter}
                GROUP BY COALESCE(lrm.enteredbhcode, 0)";

            var branchOverallDueDict = (await db.QueryAsync<(int bhcode, decimal overall_due)>(branchOverallDueSql, new { t = tenant_code, toUtc, dptcode, bhcode, cntcode }))
                .GroupBy(x => x.bhcode)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.overall_due));

            // 7. Aggregate hierarchical result: ONLY show departments present in billed data
            var response = new DepartmentCollectionSummaryResponse
            {
                from_date = from_date,
                to_date = to_date,
                filtered_bhcode = bhcode,
                filtered_cntcode = cntcode,
                filtered_dptcode = dptcode
            };

            var overallPaymodeMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var overallBranchMap = new Dictionary<int, DepartmentBranchSummary>();
            var overallCounterMap = new Dictionary<decimal, DepartmentCounterSummary>();

            // Group strictly by department
            var deptGroups = lines.GroupBy(l => new { l.dptcode, l.department_name });

            foreach (var deptGroup in deptGroups.OrderBy(d => d.Key.dptcode))
            {
                var deptItem = new DepartmentCollectionItem
                {
                    dptcode = deptGroup.Key.dptcode,
                    department_name = deptGroup.Key.department_name
                };

                var deptPaymodeMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                var deptBranchMap = new Dictionary<int, DepartmentBranchSummary>();
                var deptCounterMap = new Dictionary<decimal, DepartmentCounterSummary>();

                // Group strictly by group under this department
                var groupGroups = deptGroup.GroupBy(l => new { l.gcode, l.group_name });
                foreach (var g in groupGroups.OrderBy(x => x.Key.gcode))
                {
                    var groupItem = new DepartmentGroupBreakdown
                    {
                        gcode = g.Key.gcode,
                        group_name = g.Key.group_name
                    };

                    // Group strictly by test under this group
                    var testGroups = g.GroupBy(l => new { l.tcode, l.test_name });
                    foreach (var t in testGroups.OrderBy(x => x.Key.tcode))
                    {
                        var testItem = new DepartmentTestBreakdown
                        {
                            tcode = t.Key.tcode,
                            test_name = t.Key.test_name,
                            billed_count = t.Count()
                        };

                        foreach (var row in t)
                        {
                            double realPaid = billRealPaid.TryGetValue(row.requestguid ?? "", out var rp) ? rp : 0;
                            double advAdj = billAdvAdjusted.TryGetValue(row.requestguid ?? "", out var aa) ? aa : 0;

                            decimal lineGross = Math.Round((decimal)row.gross, 2);
                            decimal lineDiscount = Math.Round((decimal)row.discount, 2);
                            decimal lineNet = Math.Round((decimal)row.net, 2);

                            decimal lineCollected;
                            decimal lineAdvanceUsed;
                            decimal lineDue;

                            if (row.bill_total > 0 && row.bill_paid >= row.bill_total)
                            {
                                lineAdvanceUsed = Math.Round((decimal)(advAdj * row.ratio), 2);
                                lineCollected = Math.Max(0, lineNet - lineAdvanceUsed);
                                lineDue = 0;
                            }
                            else
                            {
                                lineCollected = Math.Round((decimal)(realPaid * row.ratio), 2);
                                lineAdvanceUsed = Math.Round((decimal)(advAdj * row.ratio), 2);
                                lineDue = Math.Max(0, lineNet - lineCollected - lineAdvanceUsed);
                            }

                            testItem.gross_amount += lineGross;
                            testItem.discount_amount += lineDiscount;
                            testItem.total_amount += lineNet;
                            testItem.collected_amount += lineCollected;
                            testItem.advance_used += lineAdvanceUsed;
                            testItem.due_amount += lineDue;

                            // ── Branch Accumulation ──
                            if (!deptBranchMap.TryGetValue(row.bhcode, out var dBranch))
                            {
                                dBranch = new DepartmentBranchSummary
                                {
                                    bhcode = row.bhcode,
                                    branch_name = row.branch_name
                                };
                                deptBranchMap[row.bhcode] = dBranch;
                            }
                            dBranch.gross_amount += lineGross;
                            dBranch.discount_amount += lineDiscount;
                            dBranch.total_amount += lineNet;
                            dBranch.collected_amount += lineCollected;
                            dBranch.advance_used += lineAdvanceUsed;
                            dBranch.today_due += lineDue;

                            if (!overallBranchMap.TryGetValue(row.bhcode, out var oBranch))
                            {
                                oBranch = new DepartmentBranchSummary
                                {
                                    bhcode = row.bhcode,
                                    branch_name = row.branch_name
                                };
                                overallBranchMap[row.bhcode] = oBranch;
                            }
                            oBranch.gross_amount += lineGross;
                            oBranch.discount_amount += lineDiscount;
                            oBranch.total_amount += lineNet;
                            oBranch.collected_amount += lineCollected;
                            oBranch.advance_used += lineAdvanceUsed;
                            oBranch.today_due += lineDue;

                            // ── Counter Accumulation ──
                            if (!deptCounterMap.TryGetValue(row.cntcode, out var dCounter))
                            {
                                dCounter = new DepartmentCounterSummary
                                {
                                    cntcode = row.cntcode,
                                    counter_name = row.counter_name,
                                    bhcode = row.bhcode,
                                    branch_name = row.branch_name
                                };
                                deptCounterMap[row.cntcode] = dCounter;
                            }
                            dCounter.gross_amount += lineGross;
                            dCounter.discount_amount += lineDiscount;
                            dCounter.total_amount += lineNet;
                            dCounter.collected_amount += lineCollected;
                            dCounter.advance_used += lineAdvanceUsed;
                            dCounter.today_due += lineDue;

                            if (!overallCounterMap.TryGetValue(row.cntcode, out var oCounter))
                            {
                                oCounter = new DepartmentCounterSummary
                                {
                                    cntcode = row.cntcode,
                                    counter_name = row.counter_name,
                                    bhcode = row.bhcode,
                                    branch_name = row.branch_name
                                };
                                overallCounterMap[row.cntcode] = oCounter;
                            }
                            oCounter.gross_amount += lineGross;
                            oCounter.discount_amount += lineDiscount;
                            oCounter.total_amount += lineNet;
                            oCounter.collected_amount += lineCollected;
                            oCounter.advance_used += lineAdvanceUsed;
                            oCounter.today_due += lineDue;

                            // ── Branch's inner Counter Accumulation ──
                            var branchInnerCounter = oBranch.counters.FirstOrDefault(c => c.cntcode == row.cntcode);
                            if (branchInnerCounter == null)
                            {
                                branchInnerCounter = new DepartmentCounterSummary
                                {
                                    cntcode = row.cntcode,
                                    counter_name = row.counter_name,
                                    bhcode = row.bhcode,
                                    branch_name = row.branch_name
                                };
                                oBranch.counters.Add(branchInnerCounter);
                            }
                            branchInnerCounter.gross_amount += lineGross;
                            branchInnerCounter.discount_amount += lineDiscount;
                            branchInnerCounter.total_amount += lineNet;
                            branchInnerCounter.collected_amount += lineCollected;
                            branchInnerCounter.advance_used += lineAdvanceUsed;
                            branchInnerCounter.today_due += lineDue;

                            // ── Paymode Split (Identical to OP Category) ──
                            double known = billKnownReal.TryGetValue(row.requestguid ?? "", out var k) ? k : 0;
                            double scale = (known > realPaid + 0.01 && known > 0) ? realPaid / known : 1.0;

                            if (realPaid > 0.004 && row.requestguid != null && payByBillReal.Contains(row.requestguid))
                            {
                                foreach (var pr in payByBillReal[row.requestguid])
                                {
                                    decimal pAmt = Math.Round((decimal)(pr.amount * scale * row.ratio), 2);
                                    if (pAmt > 0)
                                    {
                                        string pmName = string.IsNullOrWhiteSpace(pr.paymode_name) ? "CASH" : pr.paymode_name.Trim().ToUpper();
                                        deptPaymodeMap[pmName] = deptPaymodeMap.GetValueOrDefault(pmName) + pAmt;
                                        overallPaymodeMap[pmName] = overallPaymodeMap.GetValueOrDefault(pmName) + pAmt;
                                    }
                                }

                                double unspecified = realPaid - known * scale;
                                if (unspecified > 0.01)
                                {
                                    decimal unspecAmt = Math.Round((decimal)(unspecified * row.ratio), 2);
                                    if (unspecAmt > 0)
                                    {
                                        string pmName = string.IsNullOrWhiteSpace(row.bill_paymode) ? "CASH" : row.bill_paymode.Trim().ToUpper();
                                        deptPaymodeMap[pmName] = deptPaymodeMap.GetValueOrDefault(pmName) + unspecAmt;
                                        overallPaymodeMap[pmName] = overallPaymodeMap.GetValueOrDefault(pmName) + unspecAmt;
                                    }
                                }
                            }
                            else if (lineCollected > 0)
                            {
                                string pmName = string.IsNullOrWhiteSpace(row.bill_paymode) ? "CASH" : row.bill_paymode.Trim().ToUpper();
                                deptPaymodeMap[pmName] = deptPaymodeMap.GetValueOrDefault(pmName) + lineCollected;
                                overallPaymodeMap[pmName] = overallPaymodeMap.GetValueOrDefault(pmName) + lineCollected;
                            }

                            if (lineAdvanceUsed > 0)
                            {
                                deptPaymodeMap["ADVANCE"] = deptPaymodeMap.GetValueOrDefault("ADVANCE") + lineAdvanceUsed;
                                overallPaymodeMap["ADVANCE"] = overallPaymodeMap.GetValueOrDefault("ADVANCE") + lineAdvanceUsed;
                            }
                        }

                        groupItem.gross_amount += testItem.gross_amount;
                        groupItem.discount_amount += testItem.discount_amount;
                        groupItem.total_amount += testItem.total_amount;
                        groupItem.collected_amount += testItem.collected_amount;
                        groupItem.advance_used += testItem.advance_used;
                        groupItem.due_amount += testItem.due_amount;
                        groupItem.tests.Add(testItem);
                    }

                    deptItem.gross_amount += groupItem.gross_amount;
                    deptItem.discount_amount += groupItem.discount_amount;
                    deptItem.total_amount += groupItem.total_amount;
                    deptItem.collected_amount += groupItem.collected_amount;
                    deptItem.advance_used += groupItem.advance_used;
                    deptItem.today_due += groupItem.due_amount;
                    deptItem.groups.Add(groupItem);
                }

                // Overall due
                deptItem.overall_due = overallDueDict.TryGetValue(deptItem.dptcode, out var od) ? od : deptItem.today_due;

                deptItem.paymodes = deptPaymodeMap
                    .Select(p => new DepartmentPaymodeSummary { paymode = p.Key, amount = p.Value })
                    .OrderByDescending(p => p.amount)
                    .ToList();

                deptItem.branches = deptBranchMap.Values.OrderBy(b => b.bhcode).ToList();
                deptItem.counters = deptCounterMap.Values.OrderBy(c => c.cntcode).ToList();

                response.departments.Add(deptItem);

                response.total_gross_amount += deptItem.gross_amount;
                response.total_discount_amount += deptItem.discount_amount;
                response.total_net_amount += deptItem.total_amount;
                response.total_collected_amount += deptItem.collected_amount;
                response.total_advance_used += deptItem.advance_used;
                response.total_today_due += deptItem.today_due;
                response.total_overall_due += deptItem.overall_due;
            }

            // Paymode summary overall
            response.paymode_summary = overallPaymodeMap
                .Select(p => new DepartmentPaymodeSummary { paymode = p.Key, amount = p.Value })
                .OrderByDescending(p => p.amount)
                .ToList();

            // Branch summary overall
            foreach (var ob in overallBranchMap.Values)
            {
                ob.overall_due = branchOverallDueDict.TryGetValue(ob.bhcode, out var bod) ? bod : ob.today_due;
            }
            response.branch_summary = overallBranchMap.Values.OrderBy(b => b.bhcode).ToList();
            response.counter_summary = overallCounterMap.Values.OrderBy(c => c.cntcode).ToList();

            return response;
        }

        // Helper private classes for Dapper row mapping
        private class BilledLineRow
        {
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = string.Empty;
            public decimal gcode { get; set; }
            public string group_name { get; set; } = string.Empty;
            public decimal tcode { get; set; }
            public string test_name { get; set; } = string.Empty;
            public int bhcode { get; set; }
            public string branch_name { get; set; } = string.Empty;
            public decimal cntcode { get; set; }
            public string counter_name { get; set; } = string.Empty;
            public string? requestguid { get; set; }
            public string? bill_no { get; set; }
            public double bill_total { get; set; }
            public double bill_paid { get; set; }
            public double bill_advance { get; set; }
            public string? bill_paymode { get; set; }
            public DateTime? requestdatetime { get; set; }
            public double gross { get; set; }
            public double discount { get; set; }
            public double net { get; set; }
            public double ratio { get; set; }
        }

        private class BcbPaymodeRow
        {
            public string request_guid { get; set; } = string.Empty;
            public string paymode_name { get; set; } = string.Empty;
            public decimal? pmcode { get; set; }
            public double amount { get; set; }
        }
    }
}
