using Dapper;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class DepartmentMasterClass
    {
        private readonly string db_conn;
        private readonly string _cust_conn;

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
            var env = configuration["Environment"] ?? "live";
            _cust_conn = configuration[$"Environments:{env}:ConnectionStrings:cust_conn"] ?? configuration.GetConnectionString("cust_conn")!;
        }

        private static async Task<string?> ValidateDepartmentAsync(
            IDbConnection db, DepartmentMasterModel data, string tenant_code, decimal? excludeDptcode)
        {
            if (string.IsNullOrWhiteSpace(data.name))
                return "Department name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.orderno < 0)
                return "Order no cannot be negative.";

            string cleanName = data.name.Trim();
            string cleanShort = data.shortname.Trim();
            data.name = cleanName;
            data.shortname = cleanShort;

            bool nameExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM department_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeDptcode IS NULL OR dptcode <> @excludeDptcode)
                      AND LOWER(TRIM(name)) = LOWER(@cleanName)
                )",
                new { tenant_code, excludeDptcode, cleanName });

            if (nameExists)
                return $"Department name '{cleanName}' already exists.";

            bool shortExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM department_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeDptcode IS NULL OR dptcode <> @excludeDptcode)
                      AND shortname IS NOT NULL AND TRIM(shortname) <> ''
                      AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                )",
                new { tenant_code, excludeDptcode, cleanShort });

            if (shortExists)
                return $"Short name '{cleanShort}' already exists.";

            return null;
        }

        // ───────── INSERT (tenant-wise, auto-increment key) ─────────
        public async Task<string> Insert(DepartmentMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateDepartmentAsync(db, data, tenant_code, null);
                if (validationError != null)
                    return validationError;

                data.tenant_code = tenant_code;           // always from header, never from body
                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                string sql = @"
                    INSERT INTO department_master
                    (tenant_code, orderno, name, shortname, description, footer,
                     isscan, islab, deleted, usercode, computercode,
                     entereddate, ibsdate, ischarges, isinventory, ispackage, istreatment)
                    VALUES
                    (@tenant_code, @orderno, @name, @shortname, @description, @footer,
                     @isscan, @islab, @deleted, @usercode, @computercode,
                     @entereddate, @ibsdate, @ischarges, @isinventory, @ispackage, @istreatment)
                    RETURNING dptcode";

                data.dptcode = await db.ExecuteScalarAsync<long>(sql, data);
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ───────── UPDATE (only own tenant's rows) ─────────
        public async Task<string> Update(DepartmentMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateDepartmentAsync(db, data, tenant_code, data.dptcode);
                if (validationError != null)
                    return validationError;

                data.tenant_code = tenant_code;
                data.ibsdate = DateTime.UtcNow;

                string sql = @"
                    UPDATE department_master
                    SET orderno = @orderno,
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
                      AND tenant_code = @tenant_code";

                int rows = await db.ExecuteAsync(sql, data);
                return rows > 0 ? "Success" : "Department not found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ───────── DELETE (soft delete, own tenant only) ─────────
        public async Task<string> Delete(long dptcode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"
                    UPDATE department_master
                    SET deleted = true, ibsdate = now()
                    WHERE dptcode = @dptcode
                      AND tenant_code = @tenant_code
                      AND deleted = false";

                int rows = await db.ExecuteAsync(sql, new { dptcode, tenant_code });
                return rows > 0 ? "Success" : "Department not found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ───────── GET ALL (tenant-wise) ─────────
        public async Task<List<DepartmentMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM department_master
                WHERE deleted = false
                  AND (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code = '0')
                ORDER BY orderno, name";

            return (await db.QueryAsync<DepartmentMasterModel>(sql, new { tenant_code })).ToList();
        }

        // ───────── GET BY DPTCODE ─────────
        public async Task<DepartmentMasterModel?> GetByDptCode(long dptcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM department_master
                WHERE deleted = false
                  AND dptcode = @dptcode
                  AND tenant_code = @tenant_code";

            return await db.QueryFirstOrDefaultAsync<DepartmentMasterModel>(sql, new { dptcode, tenant_code });
        }

        // ───────── SEARCH BY NAME ─────────
        public async Task<List<DepartmentMasterModel>> SearchByName(string name, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM department_master
                WHERE deleted = false
                  AND tenant_code = @tenant_code
                  AND name ILIKE @name
                ORDER BY orderno, name";

            return (await db.QueryAsync<DepartmentMasterModel>(sql, new { name = $"%{name}%", tenant_code })).ToList();
        }

        // ─────────────────────────────────────────
        // SHARED SQL PIECES
        // ─────────────────────────────────────────
        private const string Live = " AND COALESCE(lrm.isdeleted,false)=false AND COALESCE(lrm.deleted,false)=false ";
        private const string BranchCnt = " AND (@bh IS NULL OR lrm.enteredbhcode=@bh) AND (@cnt IS NULL OR lrm.cntcode=@cnt) ";
        private const string InPeriod = " AND lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc ";

        // One row per bill line, with its department / group / test and its share of the bill.
        // Filters on department are applied OUTSIDE so the share is always computed over all lines of the bill.
        private static string LinesCte(string billFilter, bool cancelled) => $@"
bill_lines AS (
    SELECT lrm.requestguid::text AS requestguid,
           lrm.requestsnoprint   AS bill_no,
           lrm.requestdatetime   AS bill_date,
           lrm.name              AS patient_name,
           lrm.mobileno,
           lrm.custid,
           lrm.dcode,
           lrm.usercode,
           lrm.concessionreason  AS reason,
           (COALESCE(lrm.discountamount,0)+COALESCE(lrm.specialdiscount,0)+COALESCE(lrm.ourdiscount,0))::float8 AS bill_discount,
           COALESCE(lrm.totalamount,0)::float8 AS bill_total,
           GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid)::float8 AS bill_paid,
           LEAST(GREATEST(GREATEST(0, COALESCE(lrm.advanceamount,0) - fp.future_adv), fp.period_adv), GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid))::float8 AS bill_adv,
           COALESCE(dm.dptcode,0)::numeric AS dptcode,
           COALESCE(dm.name,'OTHER SERVICES') AS department_name,
           COALESCE(gm.gcode,0)::numeric AS gcode,
           COALESCE(gm.name, NULLIF(UPPER(lrd.chargetype),''), 'GENERAL') AS group_name,
           COALESCE(lrd.tcode,0)::numeric AS tcode,
           COALESCE(NULLIF(TRIM(tm.name),''), NULLIF(TRIM(lrd.item_name),''), 'General Service') AS test_name,
           g.line_gross,
           CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w
                ELSE 1.0 / COUNT(*) OVER w END AS share
      FROM lab_request_master lrm
      JOIN lab_request_details lrd
        ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code
       {(cancelled ? "" : "AND COALESCE(lrd.isdeleted,false)=false")}
     CROSS JOIN LATERAL (SELECT GREATEST(COALESCE(lrd.testamount,0),
                                         COALESCE(lrd.newamount,0)+COALESCE(lrd.discount,0),
                                         COALESCE(lrd.testrate,0)*COALESCE(lrd.qty,1))::float8 AS line_gross) g
      LEFT JOIN LATERAL (
          SELECT COALESCE(SUM(CASE WHEN COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc
                                   THEN bcb.collectedamount ELSE 0 END), 0)::float8 AS future_paid,
                 COALESCE(SUM(CASE WHEN COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc
                                    AND UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED')
                                   THEN bcb.collectedamount ELSE 0 END), 0)::float8 AS future_adv,
                 COALESCE(SUM(CASE WHEN COALESCE(bcb.collected_date, bcb.entereddate) < @toUtc
                                    AND UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED')
                                   THEN bcb.collectedamount ELSE 0 END), 0)::float8 AS period_adv
            FROM balancecollectionby bcb
           WHERE bcb.request_guid = lrm.requestguid::text
             AND bcb.tenant_code = lrm.tenant_code
             AND COALESCE(bcb.deleted,false) = false
      ) fp ON true
      LEFT JOIN test_master tm
        ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted,false)=false
      LEFT JOIN group_master gm
        ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted,false)=false
      LEFT JOIN department_master dm
        ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode)
       AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted,false)=false
     WHERE lrm.tenant_code = @t
       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
       {billFilter}
    WINDOW w AS (PARTITION BY lrm.requestguid)
)";

        private static decimal M(double v) => Math.Round((decimal)v, 2);

        // ─────────────────────────────────────────
        // DEPARTMENT COLLECTION SUMMARY REPORT
        // ─────────────────────────────────────────
        public async Task<DepartmentCollectionSummaryResponse> GetDepartmentCollectionSummary(
            string tenant_code, DateTime from_date, DateTime to_date,
            decimal? dptcode = null, int? bhcode = null, decimal? cntcode = null)
        {
            // IST day boundaries -> UTC (bills are stored with DateTime.UtcNow)
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(from_date.Date, DateTimeKind.Unspecified), Tz);
            var toUtc   = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(to_date.Date.AddDays(1), DateTimeKind.Unspecified), Tz);

            if (dptcode.HasValue && dptcode.Value <= 0) dptcode = null;
            if (cntcode.HasValue && cntcode.Value <= 0) cntcode = null;
            if (bhcode.HasValue && bhcode.Value <= 0) bhcode = null;

            DynamicParameters P()
            {
                var p = new DynamicParameters();
                p.Add("t", tenant_code, DbType.String);
                p.Add("fromUtc", fromUtc);
                p.Add("toUtc", toUtc);
                p.Add("bh", bhcode, DbType.Int32);
                p.Add("cnt", cntcode, DbType.Decimal);
                p.Add("dpt", dptcode, DbType.Decimal);
                return p;
            }

            async Task<List<T>> Run<T>(string sql)
            {
                using var c = new NpgsqlConnection(db_conn);
                return (await c.QueryAsync<T>(sql, P())).ToList();
            }

            // 1) Billed department -> group -> test in the period, with money split by line share
            string linesSql = $@"
                WITH {LinesCte(Live + InPeriod + BranchCnt, false)}
                SELECT dptcode, department_name, gcode, group_name, tcode, test_name,
                       COUNT(*)::int                                   AS billed_count,
                       SUM(line_gross)::float8                         AS gross,
                       SUM(bill_total * share)::float8                 AS net,
                       SUM(bill_adv * share)::float8                   AS advance_used,
                       SUM((bill_paid - bill_adv) * share)::float8     AS collected,
                       SUM((bill_total - bill_paid) * share)::float8   AS due
                  FROM bill_lines
                 WHERE dptcode > 0 AND (@dpt IS NULL OR dptcode = @dpt)
                 GROUP BY dptcode, department_name, gcode, group_name, tcode, test_name
                 ORDER BY dptcode, gcode, tcode";

            // 2) Real money collected in the period, by paymode. OLD_DUE = bill dated before from_date.
            string paySql = $@"
                WITH coll_base AS (
                    SELECT bcb.request_guid,
                           CASE WHEN lrm.requestdatetime < @fromUtc THEN 'OLD_DUE' ELSE 'BILL' END AS source,
                           UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')) AS raw_paymode,
                           bcb.collectedamount::float8 AS collectedamount,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name),''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name),''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name),''), 'UPI'))  AS pmc3_name
                      FROM balancecollectionby bcb
                      JOIN lab_request_master lrm
                        ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code
                      LEFT JOIN paymode_master pm
                        ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted,false)=false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0','')) AND COALESCE(pm1.deleted,false)=false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0','')) AND COALESCE(pm2.deleted,false)=false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0','')) AND COALESCE(pm3.deleted,false)=false
                     WHERE bcb.tenant_code = @t
                       AND COALESCE(bcb.deleted,false) = false
                       AND COALESCE(bcb.collectedamount,0) > 0.004
                       AND UPPER(COALESCE(bcb.collection_type,'')) NOT IN ('ADVANCE','ADVANCE ADJUSTED')
                       AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc
                       AND COALESCE(bcb.collected_date, bcb.entereddate) <  @toUtc
                       AND (@bh  IS NULL OR bcb.bhcode  = @bh)
                       AND (@cnt IS NULL OR bcb.cntcode = @cnt)
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
                       {Live}
                ),
                coll AS (
                    SELECT cb.request_guid,
                           cb.source,
                           split.paymode,
                           SUM(split.amt)::float8 AS amount
                      FROM coll_base cb
                      CROSS JOIN LATERAL (
                          SELECT cb.pmc1_name AS paymode, cb.collectedamount * (cb.pmc1_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt
                           WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)
                             AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc1_amt > 0.004
                          UNION ALL
                          SELECT cb.pmc2_name AS paymode, cb.collectedamount * (cb.pmc2_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt
                           WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)
                             AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc2_amt > 0.004
                          UNION ALL
                          SELECT cb.pmc3_name AS paymode, cb.collectedamount * (cb.pmc3_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt
                           WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)
                             AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc3_amt > 0.004
                          UNION ALL
                          SELECT cb.raw_paymode AS paymode, cb.collectedamount AS amt
                           WHERE NOT ((cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)
                             AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004)
                      ) split
                     GROUP BY 1, 2, 3
                ),
                {LinesCte(Live + " AND lrm.requestguid::text IN (SELECT request_guid FROM coll)", false)},
                dept_share AS (
                    SELECT requestguid, dptcode, department_name, SUM(share) AS share
                      FROM bill_lines GROUP BY 1, 2, 3
                )
                SELECT ds.dptcode, ds.department_name, c.source, c.paymode,
                       SUM(c.amount * ds.share)::float8   AS amount,
                       COUNT(DISTINCT c.request_guid)::int AS bill_count
                  FROM coll c
                  JOIN dept_share ds ON ds.requestguid = c.request_guid
                 WHERE ds.dptcode > 0 AND (@dpt IS NULL OR ds.dptcode = @dpt)
                 GROUP BY 1, 2, 3, 4";

            // 3) Overall outstanding up to to_date
            string dueSql = $@"
                WITH {LinesCte(Live + " AND lrm.requestdatetime < @toUtc" + BranchCnt, false)}
                SELECT dptcode, department_name, SUM((bill_total - bill_paid) * share)::float8 AS due
                  FROM bill_lines
                 WHERE dptcode > 0 AND (@dpt IS NULL OR dptcode = @dpt)
                   AND (bill_total - bill_paid) > 0.05
                 GROUP BY dptcode, department_name";

            // 4) Cancelled bills in the period (their lines are flagged isdeleted, so no line filter)
            string cancelSql = $@"
                WITH {LinesCte(" AND (COALESCE(lrm.isdeleted,false) OR COALESCE(lrm.deleted,false)) " + InPeriod + BranchCnt, true)}
                SELECT requestguid, bill_no, bill_date, patient_name, mobileno, reason,
                       dptcode, department_name, SUM(bill_total * share)::float8 AS amount
                  FROM bill_lines
                 WHERE dptcode > 0 AND (@dpt IS NULL OR dptcode = @dpt)
                 GROUP BY requestguid, bill_no, bill_date, patient_name, mobileno, reason, dptcode, department_name
                 ORDER BY bill_date DESC";

            // 5) Advance ledger (money movement in the period)
            //    DEPOSIT / REFUND come from receipts, USED comes from the ADVANCE rows on live bills
            string advSql = @"
                SELECT source, paymode, SUM(amount)::float8 AS amount, COUNT(DISTINCT ref_id)::int AS cnt
                  FROM (
                    SELECT CASE WHEN rm.receipttype = 'ADVANCE' THEN 'DEPOSIT' ELSE 'REFUND' END AS source,
                           UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(b.collection_type),''), 'CASH')) AS paymode,
                           rm.amountpaid AS amount,
                           rm.receiptguid::text AS ref_id
                      FROM receipt_master rm
                      LEFT JOIN paymode_master pm
                        ON pm.pmcode = rm.pmcode AND pm.tenant_code = rm.tenant_code AND COALESCE(pm.deleted,false)=false
                      LEFT JOIN LATERAL (SELECT collection_type FROM balancecollectionby
                                          WHERE receipt_guid = rm.receiptguid AND COALESCE(deleted,false)=false LIMIT 1) b ON true
                     WHERE rm.tenant_code = @t
                       AND rm.receipttype IN ('ADVANCE','ADVANCE_REFUND')
                       AND COALESCE(rm.isdeleted,false)=false AND COALESCE(rm.deleted,false)=false
                       AND rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc
                       AND (@bh  IS NULL OR rm.enteredbhcode = @bh)
                       AND (@cnt IS NULL OR rm.cntcode = @cnt)

                    UNION ALL

                    SELECT 'USED', 'ADVANCE', bcb.collectedamount, bcb.request_guid
                      FROM balancecollectionby bcb
                      JOIN lab_request_master lrm
                        ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code
                     WHERE bcb.tenant_code = @t
                       AND COALESCE(bcb.deleted,false)=false
                       AND COALESCE(bcb.collectedamount,0) > 0.004
                       AND UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED')
                       AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc
                       AND COALESCE(bcb.collected_date, bcb.entereddate) <  @toUtc
                       AND (@bh  IS NULL OR bcb.bhcode  = @bh)
                       AND (@cnt IS NULL OR bcb.cntcode = @cnt)
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
                       AND COALESCE(lrm.isdeleted,false)=false AND COALESCE(lrm.deleted,false)=false
                  ) x
                 GROUP BY source, paymode";

            // 6) Receipt-wise list of deposits and refunds
            string advDetailSql = @"
                SELECT CASE WHEN rm.receipttype = 'ADVANCE' THEN 'DEPOSIT' ELSE 'REFUND' END AS source,
                       rm.receiptguid::text AS receipt_guid,
                       rm.receiptsnoprint   AS receipt_no,
                       rm.receiptdate       AS receipt_date,
                       rm.custid::numeric   AS custid,
                       UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(b.collection_type),''), 'CASH')) AS paymode,
                       rm.paymentreference  AS reference_no,
                       COALESCE(rm.amountpaid,0)::float8 AS amount
                  FROM receipt_master rm
                  LEFT JOIN LATERAL (
                      SELECT collection_type, pmcode
                        FROM balancecollectionby
                       WHERE COALESCE(NULLIF(TRIM(receipt_guid),''), receiptguid) = rm.receiptguid
                         AND tenant_code = rm.tenant_code
                         AND COALESCE(deleted,false)=false
                       LIMIT 1
                  ) b ON true
                  LEFT JOIN paymode_master pm
                    ON pm.pmcode = COALESCE(NULLIF(b.pmcode, 0), NULLIF(rm.pmcode, 0))
                   AND (pm.tenant_code = rm.tenant_code OR pm.tenant_code IS NULL OR pm.tenant_code IN ('0',''))
                   AND COALESCE(pm.deleted,false)=false
                 WHERE rm.tenant_code = @t
                   AND rm.receipttype IN ('ADVANCE','ADVANCE_REFUND')
                   AND COALESCE(rm.isdeleted,false)=false AND COALESCE(rm.deleted,false)=false
                   AND rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc
                   AND (@bh  IS NULL OR rm.enteredbhcode = @bh)
                   AND (@cnt IS NULL OR rm.cntcode = @cnt)
                 ORDER BY rm.receiptdate DESC";

            // 7) Doctor Cash Advice (separate summary, does not alter department/net cash totals)
            string docAdviceSql = @"
                SELECT dca.dcode,
                       COALESCE(NULLIF(TRIM(dm.doctorfullname),''), NULLIF(TRIM(dm.name),''), '') AS doctor_name,
                       COALESCE(SUM(dca.amount), 0)::float8      AS amount,
                       COALESCE(SUM(dca.pmc1_amount), 0)::float8 AS cash_amount,
                       COALESCE(SUM(dca.pmc2_amount), 0)::float8 AS card_amount,
                       COALESCE(SUM(dca.pmc3_amount), 0)::float8 AS upi_amount,
                       COUNT(*)::int                             AS count
                  FROM doctor_cash_advice dca
                  LEFT JOIN doctor_master dm ON dm.dcode = dca.dcode
                 WHERE COALESCE(dca.deleted, false) = false
                   AND (dca.tenant_code = @t OR dca.tenant_code IS NULL)
                   AND dca.entereddate >= @fromUtc
                   AND dca.entereddate <  @toUtc
                 GROUP BY dca.dcode, COALESCE(NULLIF(TRIM(dm.doctorfullname),''), NULLIF(TRIM(dm.name),''), '')
                 ORDER BY amount DESC";

            async Task<List<DocAdviceRow>> RunDocAdvice(string sql)
            {
                try
                {
                    using var c = new NpgsqlConnection(db_conn);
                    return (await c.QueryAsync<DocAdviceRow>(sql, P())).ToList();
                }
                catch
                {
                    return new List<DocAdviceRow>();
                }
            }

            string billsSql = $@"
                WITH {LinesCte(Live + InPeriod + BranchCnt, false)}
                SELECT bl.dptcode,
                       bl.department_name,
                       COALESCE(NULLIF(TRIM(bl.bill_no),''), bl.requestguid) AS bill_no,
                       bl.bill_date,
                       bl.custid::numeric AS custid,
                       COALESCE(NULLIF(TRIM(bl.patient_name),''), '') AS patient_name,
                       COALESCE(bl.custid::text, '') AS uhid,
                       COALESCE(NULLIF(TRIM(bl.mobileno),''), '') AS mobileno,
                       COALESCE(NULLIF(TRIM(dm.doctorfullname),''), NULLIF(TRIM(dm.name),''), '') AS ref_by,
                       SUM(bl.bill_discount * bl.share)::float8 AS discount_amount,
                       SUM(bl.bill_total * bl.share)::float8 AS net_amount,
                       SUM(bl.bill_paid * bl.share)::float8 AS paid_amount,
                       SUM((bl.bill_total - bl.bill_paid) * bl.share)::float8 AS balance_amount,
                       COALESCE(NULLIF(TRIM(um.name),''), '') AS user_name
                  FROM bill_lines bl
                  LEFT JOIN doctor_master dm ON dm.dcode = bl.dcode AND dm.tenant_code = @t
                  LEFT JOIN mastertenant.user_master um ON um.user_code = bl.usercode
                 WHERE bl.dptcode > 0 AND (@dpt IS NULL OR bl.dptcode = @dpt)
                 GROUP BY bl.dptcode, bl.department_name, bl.requestguid, bl.bill_no, bl.bill_date, bl.patient_name,
                          bl.custid, bl.mobileno, dm.doctorfullname, dm.name, um.name
                 ORDER BY bl.dptcode, bl.bill_date DESC";

            var tLines     = Run<LineRow>(linesSql);
            var tPay       = Run<PayRow>(paySql);
            var tDue       = Run<DueRow>(dueSql);
            var tCancel    = Run<CancelRow>(cancelSql);
            var tAdv       = Run<AdvRow>(advSql);
            var tAdvDet    = Run<AdvDetailRow>(advDetailSql);
            var tDocAdvice = RunDocAdvice(docAdviceSql);
            var tBills     = Run<BillRow>(billsSql);
            await Task.WhenAll(tLines, tPay, tDue, tCancel, tAdv, tAdvDet, tDocAdvice, tBills);

            var allCustIds = tAdvDet.Result.Where(x => x.custid.HasValue).Select(x => (long)x.custid!.Value)
                .Concat(tBills.Result.Where(x => x.custid.HasValue).Select(x => (long)x.custid!.Value))
                .Distinct().ToArray();
            if (allCustIds.Length > 0)
            {
                using var custDb = new NpgsqlConnection(_cust_conn);
                var custRows = await custDb.QueryAsync<(long custid, string? patient_name, string? mobileno, string? uhid)>(@"
                    SELECT cm.custid::bigint,
                           COALESCE(NULLIF(TRIM(CONCAT(cm.initial,' ',cm.name)),''), NULLIF(cm.name,''), '') AS patient_name,
                           COALESCE(NULLIF(cm.mobile,''), NULLIF(cm.phone,''), '') AS mobileno,
                           COALESCE(NULLIF(TRIM(cm.custcode),''), NULLIF(TRIM(cm.bhcustcode),''), '') AS uhid
                    FROM customer_master cm
                    WHERE cm.custid = ANY(@allCustIds)",
                    new { allCustIds });
                var custMap = custRows.ToDictionary(x => x.custid);

                foreach (var a in tAdvDet.Result)
                {
                    if (a.custid.HasValue && custMap.TryGetValue((long)a.custid.Value, out var c))
                    {
                        a.patient_name = c.patient_name;
                        a.mobileno = c.mobileno;
                    }
                    else
                    {
                        a.patient_name ??= "";
                        a.mobileno ??= "";
                    }
                }

                foreach (var b in tBills.Result)
                {
                    if (b.custid.HasValue && custMap.TryGetValue((long)b.custid.Value, out var c) && !string.IsNullOrWhiteSpace(c.uhid))
                    {
                        b.uhid = c.uhid;
                    }
                }
            }

            // ── assemble ──
            var depts = new Dictionary<decimal, DepartmentCollectionItem>();
            DepartmentCollectionItem D(decimal code, string name)
            {
                if (!depts.TryGetValue(code, out var d))
                    depts[code] = d = new DepartmentCollectionItem { dptcode = code, department_name = name };
                return d;
            }

            foreach (var r in tLines.Result)
            {
                var d = D(r.dptcode, r.department_name);
                var g = d.groups.FirstOrDefault(x => x.gcode == r.gcode);
                if (g == null)
                {
                    g = new DepartmentGroupBreakdown { gcode = r.gcode, group_name = r.group_name };
                    d.groups.Add(g);
                }
                decimal gross = M(r.gross), net = M(r.net);
                g.tests.Add(new DepartmentTestBreakdown
                {
                    tcode = r.tcode,
                    test_name = r.test_name,
                    billed_count = r.billed_count,
                    gross_amount = gross,
                    discount_amount = Math.Max(gross - net, 0),
                    total_amount = net,
                    collected_amount = M(r.collected),
                    advance_used = M(r.advance_used),
                    due_amount = M(r.due)
                });
            }

            foreach (var d in depts.Values)
            {
                foreach (var g in d.groups)
                {
                    g.gross_amount = g.tests.Sum(t => t.gross_amount);
                    g.discount_amount = g.tests.Sum(t => t.discount_amount);
                    g.total_amount = g.tests.Sum(t => t.total_amount);
                    g.collected_amount = g.tests.Sum(t => t.collected_amount);
                    g.advance_used = g.tests.Sum(t => t.advance_used);
                    g.due_amount = g.tests.Sum(t => t.due_amount);
                }
                d.gross_amount = d.groups.Sum(g => g.gross_amount);
                d.discount_amount = d.groups.Sum(g => g.discount_amount);
                d.total_amount = d.groups.Sum(g => g.total_amount);
                d.collected_amount = d.groups.Sum(g => g.collected_amount);
                d.advance_used = d.groups.Sum(g => g.advance_used);
                d.today_due = d.groups.Sum(g => g.due_amount);
            }

            foreach (var grp in tPay.Result.GroupBy(p => p.dptcode))
            {
                var d = D(grp.Key, grp.First().department_name);
                d.paymodes = grp.GroupBy(p => p.paymode)
                    .Select(g =>
                    {
                        var bill = M(g.Where(x => x.source == "BILL").Sum(x => x.amount));
                        var old = M(g.Where(x => x.source == "OLD_DUE").Sum(x => x.amount));
                        return new DepartmentPaymodeSummary { paymode = g.Key, bill_amount = bill, old_due_amount = old, amount = bill + old };
                    })
                    .OrderByDescending(p => p.amount).ToList();
                d.old_due_collected = d.paymodes.Sum(p => p.old_due_amount);
            }

            foreach (var r in tDue.Result)
                D(r.dptcode, r.department_name).overall_due = M(r.due);

            foreach (var grp in tCancel.Result.GroupBy(c => c.dptcode))
            {
                var d = D(grp.Key, grp.First().department_name);
                d.cancelled_bills = grp.Select(c => new DepartmentCancelledBill
                {
                    requestguid = c.requestguid,
                    bill_no = c.bill_no,
                    bill_date = c.bill_date,
                    patient_name = c.patient_name,
                    mobileno = c.mobileno,
                    reason = c.reason,
                    amount = M(c.amount)
                }).ToList();
                d.cancelled_count = grp.Select(c => c.requestguid).Distinct().Count();
                d.cancelled_amount = d.cancelled_bills.Sum(c => c.amount);
            }

            foreach (var grp in tBills.Result.GroupBy(b => b.dptcode))
            {
                var d = D(grp.Key, grp.First().department_name);
                d.bills = grp.Select((b, idx) =>
                {
                    decimal netAmt = M(b.net_amount);
                    return new DepartmentBillItem
                    {
                        sno = idx + 1,
                        bill_no = b.bill_no,
                        bill_date = b.bill_date,
                        patient_name = b.patient_name,
                        uhid = b.uhid,
                        mobileno = b.mobileno,
                        ref_by = b.ref_by,
                        discount_amount = M(b.discount_amount),
                        net_amount = netAmt,
                        amount = netAmt,
                        paid_amount = M(b.paid_amount),
                        balance_amount = M(b.balance_amount),
                        user_name = b.user_name
                    };
                }).ToList();
            }

            foreach (var d in depts.Values)
                d.total_cash_in = d.collected_amount + d.old_due_collected;

            var response = new DepartmentCollectionSummaryResponse
            {
                from_date = from_date,
                to_date = to_date,
                filtered_bhcode = bhcode,
                filtered_cntcode = cntcode,
                filtered_dptcode = dptcode,
                departments = depts.Values.OrderBy(d => d.dptcode).ToList()
            };

            foreach (var d in response.departments)
            {
                response.total_gross_amount += d.gross_amount;
                response.total_discount_amount += d.discount_amount;
                response.total_net_amount += d.total_amount;
                response.total_collected_amount += d.collected_amount;
                response.total_old_due_collected += d.old_due_collected;
                response.total_advance_used += d.advance_used;
                response.total_today_due += d.today_due;
                response.total_overall_due += d.overall_due;
                response.total_cancelled_amount += d.cancelled_amount;
            }
            response.total_cancelled_count = tCancel.Result.Select(c => c.requestguid).Distinct().Count();

            response.paymode_summary = response.departments.SelectMany(d => d.paymodes)
                .GroupBy(p => p.paymode)
                .Select(g => new DepartmentPaymodeSummary
                {
                    paymode = g.Key,
                    bill_amount = g.Sum(x => x.bill_amount),
                    old_due_amount = g.Sum(x => x.old_due_amount),
                    amount = g.Sum(x => x.amount)
                })
                .OrderByDescending(p => p.amount).ToList();

            // ── advance summary ──
            var adv = new DepartmentAdvanceSummary();
            foreach (var a in tAdv.Result)
            {
                switch (a.source)
                {
                    case "DEPOSIT": adv.deposited += M(a.amount); adv.deposit_count += a.cnt; break;
                    case "REFUND":  adv.refunded  += M(a.amount); adv.refund_count  += a.cnt; break;
                    case "USED":    adv.used      += M(a.amount); adv.used_bill_count += a.cnt; break;
                }
            }
            adv.net_advance_movement = adv.deposited - adv.refunded;

            List<DepartmentPaymodeAmount> ByPaymode(string src) =>
                tAdv.Result.Where(a => a.source == src)
                    .GroupBy(a => a.paymode)
                    .Select(g => new DepartmentPaymodeAmount { paymode = g.Key, amount = M(g.Sum(x => x.amount)), count = g.Sum(x => x.cnt) })
                    .OrderByDescending(p => p.amount).ToList();

            adv.deposited_by_paymode = ByPaymode("DEPOSIT");
            adv.refunded_by_paymode  = ByPaymode("REFUND");

            DepartmentAdvanceReceipt ToReceipt(AdvDetailRow r) => new()
            {
                receipt_guid = r.receipt_guid, receipt_no = r.receipt_no, receipt_date = r.receipt_date,
                custid = r.custid, patient_name = r.patient_name, mobileno = r.mobileno,
                paymode = r.paymode, reference_no = r.reference_no, amount = M(r.amount)
            };
            adv.deposits = tAdvDet.Result.Where(r => r.source == "DEPOSIT").Select(ToReceipt).ToList();
            adv.refunds  = tAdvDet.Result.Where(r => r.source == "REFUND").Select(ToReceipt).ToList();

            response.advance_summary = adv;
            response.total_advance_deposited = adv.deposited;
            response.total_advance_refunded = adv.refunded;
            response.total_net_cash_in = response.total_collected_amount + response.total_old_due_collected
                                       + adv.deposited - adv.refunded;

            // ── doctor cash advice (separate) ──
            var docAdviceItems = tDocAdvice.Result.Select(x => new DepartmentDoctorCashAdviceItem
            {
                dcode = x.dcode,
                doctor_name = x.doctor_name,
                amount = M(x.amount),
                cash_amount = M(x.cash_amount),
                card_amount = M(x.card_amount),
                upi_amount = M(x.upi_amount),
                count = x.count
            }).ToList();

            response.doctor_cash_advice = new DepartmentDoctorCashAdviceSummary
            {
                total_amount = docAdviceItems.Sum(x => x.amount),
                cash_amount = docAdviceItems.Sum(x => x.cash_amount),
                card_amount = docAdviceItems.Sum(x => x.card_amount),
                upi_amount = docAdviceItems.Sum(x => x.upi_amount),
                count = docAdviceItems.Sum(x => x.count),
                doctors = docAdviceItems
            };
            response.total_doctor_cash_advice_amount = response.doctor_cash_advice.total_amount;

            return response;
        }

        // Row classes for Dapper (replace BilledLineRow and BcbPaymodeRow)
        private class LineRow
        {
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = "";
            public decimal gcode { get; set; }
            public string group_name { get; set; } = "";
            public decimal tcode { get; set; }
            public string test_name { get; set; } = "";
            public int billed_count { get; set; }
            public double gross { get; set; }
            public double net { get; set; }
            public double advance_used { get; set; }
            public double collected { get; set; }
            public double due { get; set; }
        }
        private class PayRow
        {
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = "";
            public string source { get; set; } = "";
            public string paymode { get; set; } = "";
            public double amount { get; set; }
            public int bill_count { get; set; }
        }
        private class DueRow
        {
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = "";
            public double due { get; set; }
        }
        private class BillRow
        {
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = "";
            public string bill_no { get; set; } = "";
            public DateTime? bill_date { get; set; }
            public decimal? custid { get; set; }
            public string patient_name { get; set; } = "";
            public string uhid { get; set; } = "";
            public string mobileno { get; set; } = "";
            public string ref_by { get; set; } = "";
            public double discount_amount { get; set; }
            public double net_amount { get; set; }
            public double paid_amount { get; set; }
            public double balance_amount { get; set; }
            public string user_name { get; set; } = "";
        }
        private class CancelRow
        {
            public string requestguid { get; set; } = "";
            public string? bill_no { get; set; }
            public DateTime? bill_date { get; set; }
            public string? patient_name { get; set; }
            public string? mobileno { get; set; }
            public string? reason { get; set; }
            public decimal dptcode { get; set; }
            public string department_name { get; set; } = "";
            public double amount { get; set; }
        }
        private class AdvRow
        {
            public string source { get; set; } = "";
            public string paymode { get; set; } = "";
            public double amount { get; set; }
            public int cnt { get; set; }
        }
        private class AdvDetailRow
        {
            public string source { get; set; } = "";
            public string? receipt_guid { get; set; }
            public string? receipt_no { get; set; }
            public DateTime? receipt_date { get; set; }
            public decimal? custid { get; set; }
            public string? patient_name { get; set; }
            public string? mobileno { get; set; }
            public string paymode { get; set; } = "";
            public string? reference_no { get; set; }
            public double amount { get; set; }
        }
        private class DocAdviceRow
        {
            public int dcode { get; set; }
            public string doctor_name { get; set; } = "";
            public double amount { get; set; }
            public double cash_amount { get; set; }
            public double card_amount { get; set; }
            public double upi_amount { get; set; }
            public int count { get; set; }
        }
    }
}
