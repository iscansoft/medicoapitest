using Dapper;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class DepartmentMasterClass
    {
        private readonly string db_conn;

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
        // (Includes Department, Group, Test, Paymode, Branch & Counter Breakdown)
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

            // 1. Fetch all master departments (deduplicated by dptcode)
            string deptSql = @"
                SELECT dptcode, name
                FROM department_master
                WHERE deleted = false
                  AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '')
                ORDER BY CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END, orderno, name";

            var rawMasterDepts = (await db.QueryAsync<(decimal dptcode, string name)>(deptSql, new { tenant_code })).ToList();
            if (dptcode.HasValue && dptcode.Value > 0)
            {
                rawMasterDepts = rawMasterDepts.Where(d => d.dptcode == dptcode.Value).ToList();
            }

            var masterDepts = rawMasterDepts
                .GroupBy(d => d.dptcode)
                .Select(g => (dptcode: g.Key, name: g.First().name))
                .ToList();

            // 2. Fetch bill line items within the date range, with branch & counter joins (using LATERAL LIMIT 1 to prevent row multiplication)
            string deptFilter = dptcode.HasValue && dptcode.Value > 0 ? " AND dm.dptcode = @dptcode " : "";
            string branchFilter = bhcode.HasValue && bhcode.Value > 0 ? " AND lrm.enteredbhcode = @bhcode " : "";
            string counterFilter = cntcode.HasValue && cntcode.Value > 0 ? " AND lrm.cntcode = @cntcode " : "";

            string linesSql = $@"
                SELECT
                    COALESCE(dm.dptcode, 0) AS dptcode,
                    COALESCE(dm.name, 'Unassigned Department') AS department_name,
                    COALESCE(gm.gcode, 0) AS gcode,
                    COALESCE(gm.name, 'Unassigned Group') AS group_name,
                    COALESCE(tm.tcode, lrd.tcode, 0) AS tcode,
                    COALESCE(NULLIF(TRIM(tm.name), ''), NULLIF(TRIM(lrd.item_name), ''), 'General Service') AS test_name,
                    COALESCE(lrm.enteredbhcode, 0) AS bhcode,
                    COALESCE(bm.name, CASE WHEN lrm.enteredbhcode IS NOT NULL AND lrm.enteredbhcode > 0 THEN 'Branch ' || lrm.enteredbhcode::text ELSE 'Main Branch' END) AS branch_name,
                    COALESCE(lrm.cntcode, 0) AS cntcode,
                    COALESCE(cnt.name, CASE WHEN lrm.cntcode IS NOT NULL AND lrm.cntcode > 0 THEN 'Counter ' || lrm.cntcode::text ELSE 'Main Counter' END) AS counter_name,
                    lrd.requestguid,
                    COALESCE(lrd.testamount, (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))) AS line_gross,
                    (COALESCE(lrd.discount, 0) + COALESCE(lrd.specialdiscount, 0)) AS line_discount,
                    COALESCE(lrd.newamount, lrd.testamount, (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))) AS line_net,
                    COALESCE(lrm.totalamount, 0) AS bill_total,
                    COALESCE(lrm.paidamount, 0) AS bill_paid,
                    COALESCE(pm.name, 'CASH') AS bill_paymode,
                    lrm.requestdatetime
                FROM lab_request_details lrd
                INNER JOIN lab_request_master lrm
                    ON lrm.requestguid = lrd.requestguid
                    AND lrm.tenant_code = lrd.tenant_code
                    AND COALESCE(lrm.isdeleted, false) = false
                    AND COALESCE(lrm.deleted, false) = false
                LEFT JOIN LATERAL (
                    SELECT tm.tcode, tm.name, tm.gcode
                    FROM test_master tm
                    WHERE tm.tcode = lrd.tcode
                      AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                      AND COALESCE(tm.deleted, false) = false
                    ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) tm ON true
                LEFT JOIN LATERAL (
                    SELECT gm.gcode, gm.name, gm.dptcode
                    FROM group_master gm
                    WHERE gm.gcode = tm.gcode
                      AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                      AND COALESCE(gm.deleted, false) = false
                    ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) gm ON true
                LEFT JOIN LATERAL (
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
                WHERE lrd.tenant_code = @tenant_code
                  AND COALESCE(lrd.isdeleted, false) = false
                  AND lrm.requestdatetime >= @from_date
                  AND lrm.requestdatetime <= @to_date
                  {deptFilter}
                  {branchFilter}
                  {counterFilter}
                ORDER BY dm.dptcode, gm.gcode, tm.tcode";

            var lines = (await db.QueryAsync<BilledLineRow>(linesSql, new { tenant_code, from_date, to_date, dptcode, bhcode, cntcode })).ToList();

            // 3. Fetch paymodes for these bills from balancecollectionby
            var billGuids = lines.Select(l => l.requestguid).Where(g => !string.IsNullOrEmpty(g)).Distinct().ToArray();
            var bcbList = new List<BcbPaymodeRow>();

            if (billGuids.Length > 0)
            {
                string bcbSql = @"
                    SELECT
                        bcb.request_guid,
                        COALESCE(NULLIF(TRIM(pm.name), ''), 'CASH') AS paymode_name,
                        COALESCE(SUM(bcb.collectedamount), 0) AS amount
                    FROM balancecollectionby bcb
                    LEFT JOIN LATERAL (
                        SELECT pm.name
                        FROM paymode_master pm
                        WHERE pm.pmcode = bcb.pmcode
                          AND (pm.tenant_code = bcb.tenant_code OR pm.tenant_code IS NULL OR pm.tenant_code = '')
                        ORDER BY CASE WHEN pm.tenant_code = bcb.tenant_code THEN 0 ELSE 1 END
                        LIMIT 1
                    ) pm ON true
                    WHERE bcb.tenant_code = @tenant_code
                      AND COALESCE(bcb.deleted, false) = false
                      AND bcb.request_guid = ANY(@billGuids)
                    GROUP BY bcb.request_guid, COALESCE(NULLIF(TRIM(pm.name), ''), 'CASH')";

                bcbList = (await db.QueryAsync<BcbPaymodeRow>(bcbSql, new { tenant_code, billGuids })).ToList();
            }

            var bcbLookup = bcbList.GroupBy(b => b.request_guid).ToDictionary(g => g.Key, g => g.ToList());

            // 4. Fetch overall due up to to_date per department
            string overallDueSql = $@"
                SELECT
                    COALESCE(dm.dptcode, 0) AS dptcode,
                    COALESCE(SUM(
                        ROUND(
                            (
                                COALESCE(lrd.newamount, lrd.testamount, (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1)))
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
                LEFT JOIN LATERAL (
                    SELECT tm.gcode
                    FROM test_master tm
                    WHERE tm.tcode = lrd.tcode
                      AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                    ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) tm ON true
                LEFT JOIN LATERAL (
                    SELECT gm.dptcode
                    FROM group_master gm
                    WHERE gm.gcode = tm.gcode
                      AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                    ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) gm ON true
                LEFT JOIN LATERAL (
                    SELECT dm.dptcode
                    FROM department_master dm
                    WHERE dm.dptcode = gm.dptcode
                      AND (dm.tenant_code = lrd.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '')
                    ORDER BY CASE WHEN dm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) dm ON true
                WHERE lrd.tenant_code = @tenant_code
                  AND COALESCE(lrd.isdeleted, false) = false
                  AND lrm.requestdatetime <= @to_date
                  AND COALESCE(lrm.totalamount, 0) > COALESCE(lrm.paidamount, 0)
                  {deptFilter}
                  {branchFilter}
                  {counterFilter}
                GROUP BY COALESCE(dm.dptcode, 0)";

            var overallDueDict = (await db.QueryAsync<(decimal dptcode, decimal overall_due)>(overallDueSql, new { tenant_code, to_date, dptcode, bhcode, cntcode }))
                .GroupBy(x => x.dptcode)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.overall_due));

            // 5. Fetch overall due up to to_date per branch
            string branchOverallDueSql = $@"
                SELECT
                    COALESCE(lrm.enteredbhcode, 0) AS bhcode,
                    COALESCE(SUM(
                        ROUND(
                            (
                                COALESCE(lrd.newamount, lrd.testamount, (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1)))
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
                LEFT JOIN LATERAL (
                    SELECT tm.gcode
                    FROM test_master tm
                    WHERE tm.tcode = lrd.tcode
                      AND (tm.tenant_code = lrd.tenant_code OR tm.tenant_code IS NULL OR tm.tenant_code = '')
                    ORDER BY CASE WHEN tm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) tm ON true
                LEFT JOIN LATERAL (
                    SELECT gm.dptcode
                    FROM group_master gm
                    WHERE gm.gcode = tm.gcode
                      AND (gm.tenant_code = lrd.tenant_code OR gm.tenant_code IS NULL OR gm.tenant_code = '')
                    ORDER BY CASE WHEN gm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) gm ON true
                LEFT JOIN LATERAL (
                    SELECT dm.dptcode
                    FROM department_master dm
                    WHERE dm.dptcode = gm.dptcode
                      AND (dm.tenant_code = lrd.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '')
                    ORDER BY CASE WHEN dm.tenant_code = lrd.tenant_code THEN 0 ELSE 1 END
                    LIMIT 1
                ) dm ON true
                WHERE lrd.tenant_code = @tenant_code
                  AND COALESCE(lrd.isdeleted, false) = false
                  AND lrm.requestdatetime <= @to_date
                  AND COALESCE(lrm.totalamount, 0) > COALESCE(lrm.paidamount, 0)
                  {deptFilter}
                  {branchFilter}
                  {counterFilter}
                GROUP BY COALESCE(lrm.enteredbhcode, 0)";

            var branchOverallDueDict = (await db.QueryAsync<(int bhcode, decimal overall_due)>(branchOverallDueSql, new { tenant_code, to_date, dptcode, bhcode, cntcode }))
                .GroupBy(x => x.bhcode)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.overall_due));

            // 6. Aggregate hierarchical result: Department -> Group -> Test -> Paymodes, and Branch & Counter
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

            // Find all department codes to include: all master departments + any billed departments
            var deptCodes = new HashSet<decimal>(masterDepts.Select(d => d.dptcode));
            foreach (var line in lines)
            {
                deptCodes.Add(line.dptcode);
            }

            var deptNameLookup = masterDepts.ToDictionary(d => d.dptcode, d => d.name);

            foreach (var code in deptCodes.OrderBy(c => c))
            {
                string deptName = deptNameLookup.TryGetValue(code, out var name)
                    ? name
                    : (code == 0 ? "Unassigned Department" : $"Department {code}");

                var deptLines = lines.Where(l => l.dptcode == code).ToList();

                var deptItem = new DepartmentCollectionItem
                {
                    dptcode = code,
                    department_name = deptName
                };

                var deptPaymodeMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                var deptBranchMap = new Dictionary<int, DepartmentBranchSummary>();
                var deptCounterMap = new Dictionary<decimal, DepartmentCounterSummary>();

                // Group by group_master
                var groupGroups = deptLines.GroupBy(l => new { l.gcode, l.group_name });
                foreach (var g in groupGroups)
                {
                    var groupItem = new DepartmentGroupBreakdown
                    {
                        gcode = g.Key.gcode,
                        group_name = g.Key.group_name
                    };

                    // Group by test_master
                    var testGroups = g.GroupBy(l => new { l.tcode, l.test_name });
                    foreach (var t in testGroups)
                    {
                        var testItem = new DepartmentTestBreakdown
                        {
                            tcode = t.Key.tcode,
                            test_name = t.Key.test_name,
                            billed_count = t.Count()
                        };

                        foreach (var row in t)
                        {
                            decimal lineGross = Math.Round((decimal)row.line_gross, 2);
                            decimal lineDiscount = Math.Round((decimal)row.line_discount, 2);
                            decimal lineNet = Math.Round((decimal)row.line_net, 2);

                            decimal billTotal = (decimal)row.bill_total;
                            decimal billPaid = (decimal)row.bill_paid;

                            // Calculate line collected amount proportionally
                            decimal lineCollected = 0;
                            if (billTotal > 0)
                            {
                                if (billPaid >= billTotal)
                                {
                                    lineCollected = lineNet;
                                }
                                else
                                {
                                    lineCollected = Math.Round((lineNet / billTotal) * billPaid, 2);
                                }
                            }

                            testItem.gross_amount += lineGross;
                            testItem.discount_amount += lineDiscount;
                            testItem.total_amount += lineNet;
                            testItem.collected_amount += lineCollected;

                            // ── Branch Accumulation (Department level) ──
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

                            // ── Counter Accumulation (Department level) ──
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

                            // ── Overall Branch Accumulation (Top level) ──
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

                            // ── Overall Counter Accumulation (Top level) ──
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

                            // Attribute paymodes
                            if (lineCollected > 0)
                            {
                                if (row.requestguid != null && bcbLookup.TryGetValue(row.requestguid, out var bcbs) && bcbs.Count > 0)
                                {
                                    decimal totalBcb = bcbs.Sum(b => b.amount);
                                    foreach (var bcb in bcbs)
                                    {
                                        decimal pmPortion = totalBcb > 0
                                            ? Math.Round(lineCollected * (bcb.amount / totalBcb), 2)
                                            : lineCollected;

                                        string pmName = string.IsNullOrWhiteSpace(bcb.paymode_name) ? "CASH" : bcb.paymode_name.Trim().ToUpper();
                                        deptPaymodeMap[pmName] = deptPaymodeMap.GetValueOrDefault(pmName) + pmPortion;
                                        overallPaymodeMap[pmName] = overallPaymodeMap.GetValueOrDefault(pmName) + pmPortion;
                                    }
                                }
                                else
                                {
                                    string pmName = string.IsNullOrWhiteSpace(row.bill_paymode) ? "CASH" : row.bill_paymode.Trim().ToUpper();
                                    deptPaymodeMap[pmName] = deptPaymodeMap.GetValueOrDefault(pmName) + lineCollected;
                                    overallPaymodeMap[pmName] = overallPaymodeMap.GetValueOrDefault(pmName) + lineCollected;
                                }
                            }
                        }

                        groupItem.gross_amount += testItem.gross_amount;
                        groupItem.discount_amount += testItem.discount_amount;
                        groupItem.total_amount += testItem.total_amount;
                        groupItem.collected_amount += testItem.collected_amount;
                        groupItem.tests.Add(testItem);
                    }

                    deptItem.gross_amount += groupItem.gross_amount;
                    deptItem.discount_amount += groupItem.discount_amount;
                    deptItem.total_amount += groupItem.total_amount;
                    deptItem.collected_amount += groupItem.collected_amount;
                    deptItem.groups.Add(groupItem);
                }

                // Today due = unpaid balance generated on bills within this period
                deptItem.today_due = Math.Max(0, deptItem.total_amount - deptItem.collected_amount);

                // Overall due = historical outstanding up to to_date
                if (overallDueDict.TryGetValue(code, out var od))
                {
                    deptItem.overall_due = od;
                }
                else
                {
                    deptItem.overall_due = deptItem.today_due;
                }

                deptItem.paymodes = deptPaymodeMap
                    .Select(p => new DepartmentPaymodeSummary { paymode = p.Key, amount = p.Value })
                    .OrderByDescending(p => p.amount)
                    .ToList();

                foreach (var br in deptBranchMap.Values)
                {
                    br.today_due = Math.Max(0, br.total_amount - br.collected_amount);
                }
                deptItem.branches = deptBranchMap.Values.OrderBy(b => b.bhcode).ToList();

                foreach (var dc in deptCounterMap.Values)
                {
                    dc.today_due = Math.Max(0, dc.total_amount - dc.collected_amount);
                }
                deptItem.counters = deptCounterMap.Values.OrderBy(c => c.cntcode).ToList();

                response.departments.Add(deptItem);

                response.total_gross_amount += deptItem.gross_amount;
                response.total_discount_amount += deptItem.discount_amount;
                response.total_net_amount += deptItem.total_amount;
                response.total_collected_amount += deptItem.collected_amount;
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
                ob.today_due = Math.Max(0, ob.total_amount - ob.collected_amount);
                ob.overall_due = branchOverallDueDict.TryGetValue(ob.bhcode, out var bod) ? bod : ob.today_due;
                foreach (var c in ob.counters)
                {
                    c.today_due = Math.Max(0, c.total_amount - c.collected_amount);
                }
            }
            response.branch_summary = overallBranchMap.Values.OrderBy(b => b.bhcode).ToList();

            // Counter summary overall
            foreach (var oc in overallCounterMap.Values)
            {
                oc.today_due = Math.Max(0, oc.total_amount - oc.collected_amount);
            }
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
            public double line_gross { get; set; }
            public double line_discount { get; set; }
            public double line_net { get; set; }
            public double bill_total { get; set; }
            public double bill_paid { get; set; }
            public string? bill_paymode { get; set; }
            public DateTime? requestdatetime { get; set; }
        }

        private class BcbPaymodeRow
        {
            public string request_guid { get; set; } = string.Empty;
            public string paymode_name { get; set; } = string.Empty;
            public decimal amount { get; set; }
        }
    }
}
