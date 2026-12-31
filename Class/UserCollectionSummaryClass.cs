using System.Data;
using Dapper;
using medico_backend.Model;
using Npgsql;

namespace medico_backend.Class
{
    public class UserCollectionSummaryClass
    {
        private readonly string _conn;

        private static readonly TimeZoneInfo Tz = GetIndianTimeZone();

        private static TimeZoneInfo GetIndianTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
            catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
            catch { }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
        }

        public UserCollectionSummaryClass(IConfiguration configuration)
        {
            _conn = configuration.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Connection string 'conn' not found.");
        }

        private static double R(double v) => Math.Round(v, 2);

        public async Task<UserCollectionSummaryResponse> GetUserCollectionSummary(
            string tenantCode,
            DateTime fromdate,
            DateTime todate,
            int? bhcode = null,
            int? cntcode = null,
            int? usercode = null)
        {
            if (bhcode.HasValue && bhcode.Value <= 0) bhcode = null;
            if (cntcode.HasValue && cntcode.Value <= 0) cntcode = null;
            if (usercode.HasValue && usercode.Value <= 0) usercode = null;

            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromdate.Date, DateTimeKind.Unspecified), Tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(todate.Date.AddDays(1), DateTimeKind.Unspecified), Tz);

            DynamicParameters P()
            {
                var p = new DynamicParameters();
                p.Add("t", tenantCode, DbType.String);
                p.Add("fromUtc", fromUtc);
                p.Add("toUtc", toUtc);
                p.Add("bh", bhcode, DbType.Int32);
                p.Add("cnt", cntcode, DbType.Int32);
                p.Add("uc", usercode, DbType.Int32);
                return p;
            }

            async Task<List<T>> Run<T>(string sql)
            {
                await using var db = new NpgsqlConnection(_conn);
                return (await db.QueryAsync<T>(sql, P(), commandTimeout: 120)).ToList();
            }

            // 1) User-wise bill details from lab_request_master
            const string billedSql = @"
                SELECT COALESCE(lrm.usercode, 0)::int AS usercode,
                       COUNT(*) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false)::int AS bill_count,
                       COALESCE(SUM(lrm.requestamount) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS gross_amount,
                       COALESCE(SUM(COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS discount_amount,
                       COALESCE(SUM(COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS concession_amount,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS net_amount,
                       COALESCE(SUM(COALESCE(lrm.advanceamount, 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS advance_used,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS due_amount,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND lrm.ip_id IS NULL AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS op_balance,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND lrm.ip_id IS NOT NULL AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS ip_balance,
                       COUNT(*) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND (COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true))::int AS cancelled_count,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND (COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true)), 0)::float8 AS cancelled_amount,
                       COUNT(*) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false AND lrm.alteredbhcode IS NOT NULL)::int AS edited_count,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE lrm.requestdatetime >= @fromUtc AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false AND lrm.alteredbhcode IS NOT NULL), 0)::float8 AS edited_amount
                  FROM lab_request_master lrm
                  LEFT JOIN LATERAL (
                      SELECT COALESCE(SUM(rd.receiptamount), 0)::float8 AS later_paid
                        FROM receipt_details rd
                        JOIN receipt_master rm
                          ON rm.receiptguid = rd.receiptguid
                         AND rm.tenant_code = rd.tenant_code
                       WHERE rd.requestguid = lrm.requestguid
                         AND rd.tenant_code = lrm.tenant_code
                         AND COALESCE(rd.deleted, false) = false
                         AND COALESCE(rm.isdeleted, false) = false
                         AND rm.receiptdate >= @toUtc
                  ) lp ON true
                 WHERE lrm.tenant_code = @t
                   AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                   AND lrm.requestdatetime >= @fromUtc
                   AND lrm.requestdatetime <  @toUtc
                   AND (@bh  IS NULL OR lrm.enteredbhcode = @bh)
                   AND (@cnt IS NULL OR lrm.cntcode = @cnt)
                   AND (@uc  IS NULL OR COALESCE(lrm.usercode, 0) = @uc)
                 GROUP BY COALESCE(lrm.usercode, 0)
                 HAVING COUNT(*) FILTER (WHERE lrm.requestdatetime >= @fromUtc) > 0";

            // 2) User-wise cash collected from receipt_master (+ receipt_details -> lab_request_master for today vs old due & pmc split)
            const string cashSql = @"
                WITH rm_base AS (
                    SELECT rm.receiptguid,
                           COALESCE(NULLIF(rm.usercode, 0), NULLIF(lrm.usercode, 0), 0)::int AS usercode,
                           CASE WHEN lrm.ip_id IS NOT NULL THEN 'IP' ELSE 'OP' END AS dept,
                           CASE
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE' THEN 'ADVANCE_DEPOSIT'
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE_REFUND' OR COALESCE(rm.isrefund, false) = true THEN 'ADVANCE_REFUND'
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'DUE' THEN 'OLD_DUE'
                               WHEN lrm.requestguid IS NOT NULL AND COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc THEN 'OLD_DUE'
                               ELSE 'TODAY_BILL'
                           END AS source,
                           COALESCE(rd.receiptamount, rm.amountpaid, 0)::float8 AS amount,
                           COALESCE(NULLIF(bcb.pmcode, 0), NULLIF(rm.pmcode, 0))::float8 AS rm_pmcode,
                           UPPER(COALESCE(
                               NULLIF(TRIM(pm_rm.name), ''),
                               CASE WHEN UPPER(COALESCE(bcb.bcb_coltype, '')) NOT IN ('', 'DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL') THEN UPPER(TRIM(bcb.bcb_coltype)) END,
                               CASE WHEN UPPER(COALESCE(rm.receipttype, '')) IN ('DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL', '') THEN 'CASH'
                                    ELSE UPPER(TRIM(rm.receipttype)) END
                           )) AS rm_paymode,
                           UPPER(COALESCE(rm.receipttype, '')) AS receipt_type,
                           lrm.pmc1::float8 AS pmc1,
                           lrm.pmc2::float8 AS pmc2,
                           lrm.pmc3::float8 AS pmc3,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name), ''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name), ''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name), ''), 'UPI'))  AS pmc3_name
                      FROM receipt_master rm
                      LEFT JOIN receipt_details rd
                        ON rd.receiptguid = rm.receiptguid
                       AND rd.tenant_code = rm.tenant_code
                       AND COALESCE(rd.deleted, false) = false
                      LEFT JOIN lab_request_master lrm
                        ON lrm.requestguid::text = rd.requestguid::text
                       AND lrm.tenant_code = rm.tenant_code
                      LEFT JOIN LATERAL (
                          SELECT b.pmcode,
                                 NULLIF(TRIM(COALESCE(NULLIF(TRIM(b.collection_type), ''), b.collectiontype)), '') AS bcb_coltype
                            FROM balancecollectionby b
                           WHERE COALESCE(NULLIF(TRIM(b.receipt_guid), ''), b.receiptguid) = rm.receiptguid
                             AND (rd.requestguid IS NULL OR COALESCE(NULLIF(TRIM(b.request_guid), ''), b.requestguid) = rd.requestguid::text)
                             AND b.tenant_code = rm.tenant_code
                             AND COALESCE(b.deleted, false) = false
                             AND UPPER(COALESCE(b.collection_type, b.collectiontype, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                           ORDER BY b.balancecollectionbyid
                           LIMIT 1
                      ) bcb ON true
                      LEFT JOIN paymode_master pm_rm
                        ON pm_rm.pmcode = COALESCE(NULLIF(bcb.pmcode, 0), NULLIF(rm.pmcode, 0))
                       AND (pm_rm.tenant_code = rm.tenant_code OR pm_rm.tenant_code IS NULL OR pm_rm.tenant_code IN ('0', ''))
                       AND COALESCE(pm_rm.deleted, false) = false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0', '')) AND COALESCE(pm1.deleted, false) = false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0', '')) AND COALESCE(pm2.deleted, false) = false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0', '')) AND COALESCE(pm3.deleted, false) = false
                     WHERE rm.tenant_code = @t
                       AND COALESCE(rm.isdeleted, false) = false
                       AND COALESCE(rm.deleted, false) = false
                       AND UPPER(COALESCE(rm.receipttype, '')) NOT IN ('ADVANCE ADJUSTED')
                       AND COALESCE(rd.receiptamount, rm.amountpaid, 0) > 0.004
                       AND (
                           lrm.requestguid IS NULL
                           OR (
                               COALESCE(lrm.isdeleted, false) = false
                               AND COALESCE(lrm.deleted, false) = false
                               AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                           )
                       )
                       AND COALESCE(rm.receiptdate, rm.entereddate) >= @fromUtc
                       AND COALESCE(rm.receiptdate, rm.entereddate) <  @toUtc
                       AND (@bh  IS NULL OR COALESCE(rm.enteredbhcode, lrm.enteredbhcode) = @bh)
                       AND (@cnt IS NULL OR rm.cntcode = @cnt)
                       AND (@uc  IS NULL OR COALESCE(NULLIF(rm.usercode, 0), NULLIF(lrm.usercode, 0), 0) = @uc)

                    UNION ALL

                    SELECT COALESCE(NULLIF(TRIM(bcb.receipt_guid), ''), bcb.receiptguid, bcb.balancecollectionbyid) AS receiptguid,
                           COALESCE(NULLIF(bcb.usercode, 0), NULLIF(lrm.usercode, 0), 0)::int AS usercode,
                           CASE WHEN lrm.ip_id IS NOT NULL THEN 'IP' ELSE 'OP' END AS dept,
                           CASE
                               WHEN UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) = 'DUE' THEN 'OLD_DUE'
                               WHEN COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc THEN 'OLD_DUE'
                               ELSE 'TODAY_BILL'
                           END AS source,
                           COALESCE(bcb.collectedamount, 0)::float8 AS amount,
                           bcb.pmcode::float8 AS rm_pmcode,
                           UPPER(COALESCE(
                               NULLIF(TRIM(pm_b.name), ''),
                               CASE WHEN UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) NOT IN ('', 'DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL')
                                    THEN UPPER(TRIM(COALESCE(bcb.collection_type, bcb.collectiontype))) END,
                               'CASH'
                           )) AS rm_paymode,
                           UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) AS receipt_type,
                           lrm.pmc1::float8 AS pmc1,
                           lrm.pmc2::float8 AS pmc2,
                           lrm.pmc3::float8 AS pmc3,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name), ''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name), ''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name), ''), 'UPI'))  AS pmc3_name
                      FROM balancecollectionby bcb
                      JOIN lab_request_master lrm
                        ON lrm.requestguid::text = COALESCE(NULLIF(TRIM(bcb.request_guid), ''), bcb.requestguid)
                       AND lrm.tenant_code = bcb.tenant_code
                      LEFT JOIN paymode_master pm_b
                        ON pm_b.pmcode = bcb.pmcode
                       AND (pm_b.tenant_code = bcb.tenant_code OR pm_b.tenant_code IS NULL OR pm_b.tenant_code IN ('0', ''))
                       AND COALESCE(pm_b.deleted, false) = false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0', '')) AND COALESCE(pm1.deleted, false) = false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0', '')) AND COALESCE(pm2.deleted, false) = false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0', '')) AND COALESCE(pm3.deleted, false) = false
                     WHERE bcb.tenant_code = @t
                       AND COALESCE(bcb.deleted, false) = false
                       AND COALESCE(bcb.collectedamount, 0) > 0.004
                       AND UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                       AND COALESCE(lrm.isdeleted, false) = false
                       AND COALESCE(lrm.deleted, false) = false
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                       AND COALESCE(bcb.collected_date, bcb.collecteddate, bcb.entereddate) >= @fromUtc
                       AND COALESCE(bcb.collected_date, bcb.collecteddate, bcb.entereddate) <  @toUtc
                       AND (@bh  IS NULL OR COALESCE(bcb.bhcode, lrm.enteredbhcode) = @bh)
                       AND (@cnt IS NULL OR bcb.cntcode = @cnt)
                       AND (@uc  IS NULL OR COALESCE(NULLIF(bcb.usercode, 0), NULLIF(lrm.usercode, 0), 0) = @uc)
                       AND NOT EXISTS (
                           SELECT 1 FROM receipt_master rm_chk
                           WHERE rm_chk.receiptguid = COALESCE(NULLIF(TRIM(bcb.receipt_guid), ''), bcb.receiptguid)
                             AND rm_chk.tenant_code = bcb.tenant_code
                       )
                ),
                rm_split AS (
                    SELECT r.receiptguid,
                           r.usercode,
                           r.dept,
                           r.source,
                           split.pmcode,
                           split.paymode,
                           split.amt
                      FROM rm_base r
                      CROSS JOIN LATERAL (
                          SELECT r.pmc1 AS pmcode, r.pmc1_name AS paymode, r.amount * (r.pmc1_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc1_amt > 0.004
                          UNION ALL
                          SELECT r.pmc2 AS pmcode, r.pmc2_name AS paymode, r.amount * (r.pmc2_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc2_amt > 0.004
                          UNION ALL
                          SELECT r.pmc3 AS pmcode, r.pmc3_name AS paymode, r.amount * (r.pmc3_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc3_amt > 0.004
                          UNION ALL
                          SELECT r.rm_pmcode AS pmcode, r.rm_paymode AS paymode, r.amount AS amt
                           WHERE NOT ((r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004)
                      ) split
                )
                SELECT s.usercode,
                       s.dept,
                       s.source,
                       s.pmcode,
                       s.paymode,
                       COALESCE(SUM(s.amt), 0)::float8 AS amount,
                       COUNT(DISTINCT s.receiptguid)::int AS receipt_count
                  FROM rm_split s
                 GROUP BY s.usercode, s.dept, s.source, s.pmcode, s.paymode";

            var tBilled = Run<BilledRow>(billedSql);
            var tCash = Run<CashRow>(cashSql);
            var tUsers = LoadUserNamesAsync(tenantCode);
            await Task.WhenAll(tBilled, tCash, tUsers);

            var userNames = tUsers.Result;
            string ResolveUserName(int uc) =>
                uc == 0 ? "Unknown" : (userNames.TryGetValue(uc, out var n) ? n : $"User #{uc}");

            var billMap = new Dictionary<int, UserBillDetailItem>();
            foreach (var b in tBilled.Result)
            {
                billMap[b.usercode] = new UserBillDetailItem
                {
                    usercode = b.usercode,
                    user_name = ResolveUserName(b.usercode),
                    bill_count = b.bill_count,
                    gross_amount = R(b.gross_amount),
                    discount_amount = R(b.discount_amount),
                    concession_amount = R(b.concession_amount),
                    net_amount = R(b.net_amount),
                    advance_used = R(b.advance_used),
                    due_amount = R(b.due_amount),
                    op_balance = R(b.op_balance),
                    ip_balance = R(b.ip_balance),
                    balance = R(b.op_balance + b.ip_balance),
                    cancelled_count = b.cancelled_count,
                    cancelled_amount = R(b.cancelled_amount),
                    edited_count = b.edited_count,
                    edited_amount = R(b.edited_amount)
                };
            }

            var cashMap = new Dictionary<int, UserCashDetailItem>();
            var userPaymodes = new Dictionary<int, Dictionary<string, UserPaymodeSummary>>();

            foreach (var c in tCash.Result)
            {
                if (!cashMap.TryGetValue(c.usercode, out var uCash))
                {
                    uCash = new UserCashDetailItem
                    {
                        usercode = c.usercode,
                        user_name = ResolveUserName(c.usercode)
                    };
                    cashMap[c.usercode] = uCash;
                }

                if (c.source == "OLD_DUE")
                {
                    if (!billMap.TryGetValue(c.usercode, out var uBill))
                    {
                        uBill = new UserBillDetailItem
                        {
                            usercode = c.usercode,
                            user_name = ResolveUserName(c.usercode)
                        };
                        billMap[c.usercode] = uBill;
                    }
                    if (c.dept == "IP") uBill.ip_old_due_collected = R(uBill.ip_old_due_collected + c.amount);
                    else uBill.op_old_due_collected = R(uBill.op_old_due_collected + c.amount);
                    uBill.old_due_collected = R(uBill.op_old_due_collected + uBill.ip_old_due_collected);
                }

                ApplyCashRow(uCash, userPaymodes, c.usercode, c.dept, c.source, c.pmcode, c.paymode, c.amount, c.receipt_count);
            }

            foreach (var u in cashMap.Values)
            {
                u.total_collected = R(u.today_bill_collected + u.old_due_collected);
                u.net_cash_in = R(u.total_collected + u.advance_deposited - u.advance_refunded);
                if (billMap.TryGetValue(u.usercode, out var ub))
                {
                    u.advance_used = ub.advance_used;
                    u.op_balance = ub.op_balance;
                    u.ip_balance = ub.ip_balance;
                    u.balance = ub.balance;
                }
                if (userPaymodes.TryGetValue(u.usercode, out var pmDict))
                    u.paymodes = pmDict.Values.OrderByDescending(p => p.amount).ToList();
            }

            var billDetails = billMap.Values
                .OrderByDescending(b => b.net_amount)
                .ThenBy(b => b.user_name)
                .ToList();

            var cashDetails = cashMap.Values
                .OrderByDescending(c => c.net_cash_in)
                .ThenBy(c => c.user_name)
                .ToList();

            var (summary, paymodeWise) = BuildSummaryAndPaymodes(billDetails, cashDetails);

            return new UserCollectionSummaryResponse
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                usercode = usercode,
                summary = summary,
                paymode_wise = paymodeWise,
                bill_details = billDetails,
                cash_details = cashDetails
            };
        }

        public async Task<ShiftUserCollectionSummaryResponse> GetShiftUserCollectionSummary(
            string tenantCode,
            DateTime fromdate,
            DateTime todate,
            int? bhcode = null,
            int? cntcode = null,
            string? cnttid = null,
            int? usercode = null)
        {
            if (bhcode.HasValue && bhcode.Value <= 0) bhcode = null;
            if (cntcode.HasValue && cntcode.Value <= 0) cntcode = null;
            if (usercode.HasValue && usercode.Value <= 0) usercode = null;
            cnttid = string.IsNullOrWhiteSpace(cnttid) ? null : cnttid.Trim();

            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromdate.Date, DateTimeKind.Unspecified), Tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(todate.Date.AddDays(1), DateTimeKind.Unspecified), Tz);

            DynamicParameters P()
            {
                var p = new DynamicParameters();
                p.Add("t", tenantCode, DbType.String);
                p.Add("fromUtc", fromUtc);
                p.Add("toUtc", toUtc);
                p.Add("bh", bhcode, DbType.Int32);
                p.Add("cnt", cntcode, DbType.Int32);
                p.Add("cnttid", cnttid, DbType.String);
                p.Add("uc", usercode, DbType.Int32);
                return p;
            }

            async Task<List<T>> Run<T>(string sql)
            {
                await using var db = new NpgsqlConnection(_conn);
                return (await db.QueryAsync<T>(sql, P(), commandTimeout: 120)).ToList();
            }

            const string billedSql = @"
                SELECT COALESCE(NULLIF(TRIM(lrm.cnttid), ''), '') AS cnttid,
                       COALESCE(lrm.usercode, 0)::int AS usercode,
                       COUNT(*) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false)::int AS bill_count,
                       COALESCE(SUM(lrm.requestamount) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS gross_amount,
                       COALESCE(SUM(COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS discount_amount,
                       COALESCE(SUM(COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS concession_amount,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS net_amount,
                       COALESCE(SUM(COALESCE(lrm.advanceamount, 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS advance_used,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS due_amount,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND lrm.ip_id IS NULL AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS op_balance,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)) - COALESCE(lp.later_paid, 0)), 0)) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND lrm.ip_id IS NOT NULL AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false), 0)::float8 AS ip_balance,
                       COUNT(*) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND (COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true))::int AS cancelled_count,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND (COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true)), 0)::float8 AS cancelled_amount,
                       COUNT(*) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false AND lrm.alteredbhcode IS NOT NULL)::int AS edited_count,
                       COALESCE(SUM(lrm.totalamount) FILTER (WHERE (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc) AND COALESCE(lrm.isdeleted, false) = false AND COALESCE(lrm.deleted, false) = false AND lrm.alteredbhcode IS NOT NULL), 0)::float8 AS edited_amount
                  FROM lab_request_master lrm
                  LEFT JOIN LATERAL (
                      SELECT COALESCE(SUM(rd.receiptamount), 0)::float8 AS later_paid
                        FROM receipt_details rd
                        JOIN receipt_master rm
                          ON rm.receiptguid = rd.receiptguid
                         AND rm.tenant_code = rd.tenant_code
                       WHERE rd.requestguid = lrm.requestguid
                         AND rd.tenant_code = lrm.tenant_code
                         AND COALESCE(rd.deleted, false) = false
                         AND COALESCE(rm.isdeleted, false) = false
                         AND rm.receiptdate >= @toUtc
                  ) lp ON true
                 WHERE lrm.tenant_code = @t
                   AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                   AND (@cnttid IS NOT NULL OR lrm.requestdatetime >= @fromUtc)
                   AND (@cnttid IS NOT NULL OR lrm.requestdatetime < @toUtc)
                   AND (@cnttid IS NULL OR lrm.cnttid = @cnttid)
                   AND (@bh  IS NULL OR lrm.enteredbhcode = @bh)
                   AND (@cnt IS NULL OR lrm.cntcode = @cnt)
                   AND (@uc  IS NULL OR COALESCE(lrm.usercode, 0) = @uc)
                 GROUP BY COALESCE(NULLIF(TRIM(lrm.cnttid), ''), ''), COALESCE(lrm.usercode, 0)
                 HAVING @cnttid IS NOT NULL
                     OR COUNT(*) FILTER (WHERE lrm.requestdatetime >= @fromUtc) > 0";

            const string cashSql = @"
                WITH rm_base AS (
                    SELECT rm.receiptguid,
                           COALESCE(NULLIF(TRIM(rm.cnttid), ''), NULLIF(TRIM(lrm.cnttid), ''), '') AS cnttid,
                           COALESCE(NULLIF(rm.usercode, 0), NULLIF(lrm.usercode, 0), 0)::int AS usercode,
                           CASE WHEN lrm.ip_id IS NOT NULL THEN 'IP' ELSE 'OP' END AS dept,
                           CASE
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE' THEN 'ADVANCE_DEPOSIT'
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'ADVANCE_REFUND' OR COALESCE(rm.isrefund, false) = true THEN 'ADVANCE_REFUND'
                               WHEN UPPER(COALESCE(rm.receipttype, '')) = 'DUE' THEN 'OLD_DUE'
                               WHEN lrm.requestguid IS NOT NULL AND COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc THEN 'OLD_DUE'
                               ELSE 'TODAY_BILL'
                           END AS source,
                           COALESCE(rd.receiptamount, rm.amountpaid, 0)::float8 AS amount,
                           COALESCE(NULLIF(bcb.pmcode, 0), NULLIF(rm.pmcode, 0))::float8 AS rm_pmcode,
                           UPPER(COALESCE(
                               NULLIF(TRIM(pm_rm.name), ''),
                               CASE WHEN UPPER(COALESCE(bcb.bcb_coltype, '')) NOT IN ('', 'DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL') THEN UPPER(TRIM(bcb.bcb_coltype)) END,
                               CASE WHEN UPPER(COALESCE(rm.receipttype, '')) IN ('DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL', '') THEN 'CASH'
                                    ELSE UPPER(TRIM(rm.receipttype)) END
                           )) AS rm_paymode,
                           UPPER(COALESCE(rm.receipttype, '')) AS receipt_type,
                           lrm.pmc1::float8 AS pmc1,
                           lrm.pmc2::float8 AS pmc2,
                           lrm.pmc3::float8 AS pmc3,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name), ''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name), ''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name), ''), 'UPI'))  AS pmc3_name
                      FROM receipt_master rm
                      LEFT JOIN receipt_details rd
                        ON rd.receiptguid = rm.receiptguid
                       AND rd.tenant_code = rm.tenant_code
                       AND COALESCE(rd.deleted, false) = false
                      LEFT JOIN lab_request_master lrm
                        ON lrm.requestguid::text = rd.requestguid::text
                       AND lrm.tenant_code = rm.tenant_code
                      LEFT JOIN LATERAL (
                          SELECT b.pmcode,
                                 NULLIF(TRIM(COALESCE(NULLIF(TRIM(b.collection_type), ''), b.collectiontype)), '') AS bcb_coltype
                            FROM balancecollectionby b
                           WHERE COALESCE(NULLIF(TRIM(b.receipt_guid), ''), b.receiptguid) = rm.receiptguid
                             AND (rd.requestguid IS NULL OR COALESCE(NULLIF(TRIM(b.request_guid), ''), b.requestguid) = rd.requestguid::text)
                             AND b.tenant_code = rm.tenant_code
                             AND COALESCE(b.deleted, false) = false
                             AND UPPER(COALESCE(b.collection_type, b.collectiontype, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                           ORDER BY b.balancecollectionbyid
                           LIMIT 1
                      ) bcb ON true
                      LEFT JOIN paymode_master pm_rm
                        ON pm_rm.pmcode = COALESCE(NULLIF(bcb.pmcode, 0), NULLIF(rm.pmcode, 0))
                       AND (pm_rm.tenant_code = rm.tenant_code OR pm_rm.tenant_code IS NULL OR pm_rm.tenant_code IN ('0', ''))
                       AND COALESCE(pm_rm.deleted, false) = false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0', '')) AND COALESCE(pm1.deleted, false) = false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0', '')) AND COALESCE(pm2.deleted, false) = false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0', '')) AND COALESCE(pm3.deleted, false) = false
                     WHERE rm.tenant_code = @t
                       AND COALESCE(rm.isdeleted, false) = false
                       AND COALESCE(rm.deleted, false) = false
                       AND UPPER(COALESCE(rm.receipttype, '')) NOT IN ('ADVANCE ADJUSTED')
                       AND COALESCE(rd.receiptamount, rm.amountpaid, 0) > 0.004
                       AND (
                           lrm.requestguid IS NULL
                           OR (
                               COALESCE(lrm.isdeleted, false) = false
                               AND COALESCE(lrm.deleted, false) = false
                               AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                           )
                       )
                       AND (@cnttid IS NOT NULL OR (COALESCE(rm.receiptdate, rm.entereddate) >= @fromUtc AND COALESCE(rm.receiptdate, rm.entereddate) < @toUtc))
                       AND (@cnttid IS NULL OR COALESCE(NULLIF(TRIM(rm.cnttid), ''), NULLIF(TRIM(lrm.cnttid), ''), '') = @cnttid)
                       AND (@bh  IS NULL OR COALESCE(rm.enteredbhcode, lrm.enteredbhcode) = @bh)
                       AND (@cnt IS NULL OR rm.cntcode = @cnt)
                       AND (@uc  IS NULL OR COALESCE(NULLIF(rm.usercode, 0), NULLIF(lrm.usercode, 0), 0) = @uc)

                    UNION ALL

                    SELECT COALESCE(NULLIF(TRIM(bcb.receipt_guid), ''), bcb.receiptguid, bcb.balancecollectionbyid) AS receiptguid,
                           COALESCE(NULLIF(TRIM(bcb.cnttid), ''), NULLIF(TRIM(lrm.cnttid), ''), '') AS cnttid,
                           COALESCE(NULLIF(bcb.usercode, 0), NULLIF(lrm.usercode, 0), 0)::int AS usercode,
                           CASE WHEN lrm.ip_id IS NOT NULL THEN 'IP' ELSE 'OP' END AS dept,
                           CASE
                               WHEN UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) = 'DUE' THEN 'OLD_DUE'
                               WHEN COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc THEN 'OLD_DUE'
                               ELSE 'TODAY_BILL'
                           END AS source,
                           COALESCE(bcb.collectedamount, 0)::float8 AS amount,
                           bcb.pmcode::float8 AS rm_pmcode,
                           UPPER(COALESCE(
                               NULLIF(TRIM(pm_b.name), ''),
                               CASE WHEN UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) NOT IN ('', 'DUE', 'ADVANCE', 'ADVANCE_REFUND', 'BILL')
                                    THEN UPPER(TRIM(COALESCE(bcb.collection_type, bcb.collectiontype))) END,
                               'CASH'
                           )) AS rm_paymode,
                           UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) AS receipt_type,
                           lrm.pmc1::float8 AS pmc1,
                           lrm.pmc2::float8 AS pmc2,
                           lrm.pmc3::float8 AS pmc3,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name), ''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name), ''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name), ''), 'UPI'))  AS pmc3_name
                      FROM balancecollectionby bcb
                      JOIN lab_request_master lrm
                        ON lrm.requestguid::text = COALESCE(NULLIF(TRIM(bcb.request_guid), ''), bcb.requestguid)
                       AND lrm.tenant_code = bcb.tenant_code
                      LEFT JOIN paymode_master pm_b
                        ON pm_b.pmcode = bcb.pmcode
                       AND (pm_b.tenant_code = bcb.tenant_code OR pm_b.tenant_code IS NULL OR pm_b.tenant_code IN ('0', ''))
                       AND COALESCE(pm_b.deleted, false) = false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0', '')) AND COALESCE(pm1.deleted, false) = false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0', '')) AND COALESCE(pm2.deleted, false) = false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0', '')) AND COALESCE(pm3.deleted, false) = false
                     WHERE bcb.tenant_code = @t
                       AND COALESCE(bcb.deleted, false) = false
                       AND COALESCE(bcb.collectedamount, 0) > 0.004
                       AND UPPER(COALESCE(bcb.collection_type, bcb.collectiontype, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                       AND COALESCE(lrm.isdeleted, false) = false
                       AND COALESCE(lrm.deleted, false) = false
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                       AND (@cnttid IS NOT NULL OR (COALESCE(bcb.collected_date, bcb.collecteddate, bcb.entereddate) >= @fromUtc AND COALESCE(bcb.collected_date, bcb.collecteddate, bcb.entereddate) < @toUtc))
                       AND (@cnttid IS NULL OR COALESCE(NULLIF(TRIM(bcb.cnttid), ''), NULLIF(TRIM(lrm.cnttid), ''), '') = @cnttid)
                       AND (@bh  IS NULL OR COALESCE(bcb.bhcode, lrm.enteredbhcode) = @bh)
                       AND (@cnt IS NULL OR bcb.cntcode = @cnt)
                       AND (@uc  IS NULL OR COALESCE(NULLIF(bcb.usercode, 0), NULLIF(lrm.usercode, 0), 0) = @uc)
                       AND NOT EXISTS (
                           SELECT 1 FROM receipt_master rm_chk
                           WHERE rm_chk.receiptguid = COALESCE(NULLIF(TRIM(bcb.receipt_guid), ''), bcb.receiptguid)
                             AND rm_chk.tenant_code = bcb.tenant_code
                       )
                ),
                rm_split AS (
                    SELECT r.receiptguid,
                           r.cnttid,
                           r.usercode,
                           r.dept,
                           r.source,
                           split.pmcode,
                           split.paymode,
                           split.amt
                      FROM rm_base r
                      CROSS JOIN LATERAL (
                          SELECT r.pmc1 AS pmcode, r.pmc1_name AS paymode, r.amount * (r.pmc1_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc1_amt > 0.004
                          UNION ALL
                          SELECT r.pmc2 AS pmcode, r.pmc2_name AS paymode, r.amount * (r.pmc2_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc2_amt > 0.004
                          UNION ALL
                          SELECT r.pmc3 AS pmcode, r.pmc3_name AS paymode, r.amount * (r.pmc3_amt / (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt)) AS amt
                           WHERE (r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004 AND r.pmc3_amt > 0.004
                          UNION ALL
                          SELECT r.rm_pmcode AS pmcode, r.rm_paymode AS paymode, r.amount AS amt
                           WHERE NOT ((r.rm_pmcode IS NULL OR r.rm_pmcode = 0 OR r.receipt_type = 'MIXED')
                             AND r.source = 'TODAY_BILL'
                             AND (r.pmc1_amt + r.pmc2_amt + r.pmc3_amt) > 0.004)
                      ) split
                )
                SELECT s.cnttid,
                       s.usercode,
                       s.dept,
                       s.source,
                       s.pmcode,
                       s.paymode,
                       COALESCE(SUM(s.amt), 0)::float8 AS amount,
                       COUNT(DISTINCT s.receiptguid)::int AS receipt_count
                  FROM rm_split s
                 GROUP BY s.cnttid, s.usercode, s.dept, s.source, s.pmcode, s.paymode";

            var tBilled = Run<ShiftBilledRow>(billedSql);
            var tCash = Run<ShiftCashRow>(cashSql);
            var tUsers = LoadUserNamesAsync(tenantCode);
            var tOldDue = LoadOldDueByDeptAsync(tenantCode, fromUtc, bhcode, cntcode, usercode);
            await Task.WhenAll(tBilled, tCash, tUsers, tOldDue);

            var userNames = tUsers.Result;
            string ResolveUserName(int uc) =>
                uc == 0 ? "Unknown" : (userNames.TryGetValue(uc, out var n) ? n : $"User #{uc}");

            var shiftIds = tBilled.Result.Select(x => x.cnttid)
                .Concat(tCash.Result.Select(x => x.cnttid))
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToArray();

            var shiftMetaMap = new Dictionary<string, ShiftMetaRow>();
            if (shiftIds.Length > 0)
            {
                await using var db = new NpgsqlConnection(_conn);
                var metas = await db.QueryAsync<ShiftMetaRow>(@"
                    SELECT ct.cnttid,
                           ct.shiftsno,
                           ct.counterdate,
                           ct.fromdate AS shift_from,
                           ct.todate AS shift_to,
                           ct.shift_mode,
                           ct.close_type,
                           ct.bhcode,
                           ct.cntcode,
                           COALESCE(NULLIF(TRIM(cm.name), ''), '') AS counter_name
                      FROM counter_timing ct
                      LEFT JOIN counter_master cm
                        ON cm.cntcode = ct.cntcode
                       AND cm.tenant_code = ct.tenant_code
                     WHERE ct.tenant_code = @t
                       AND ct.cnttid = ANY(@shiftIds)",
                    new { t = tenantCode, shiftIds });
                foreach (var m in metas)
                    shiftMetaMap[m.cnttid] = m;
            }

            var shiftMap = new Dictionary<string, (ShiftCollectionSummaryItem shift, Dictionary<int, UserBillDetailItem> bills, Dictionary<int, UserCashDetailItem> cash, Dictionary<int, Dictionary<string, UserPaymodeSummary>> paymodes)>();

            (ShiftCollectionSummaryItem shift, Dictionary<int, UserBillDetailItem> bills, Dictionary<int, UserCashDetailItem> cash, Dictionary<int, Dictionary<string, UserPaymodeSummary>> paymodes) GetOrAddShift(string sid)
            {
                if (!shiftMap.TryGetValue(sid, out var entry))
                {
                    shiftMetaMap.TryGetValue(sid, out var meta);
                    var item = new ShiftCollectionSummaryItem
                    {
                        cnttid = sid,
                        shiftsno = meta?.shiftsno ?? 0,
                        counterdate = meta?.counterdate,
                        shift_from = meta?.shift_from,
                        shift_to = meta?.shift_to,
                        shift_mode = meta?.shift_mode,
                        close_type = meta?.close_type,
                        bhcode = meta?.bhcode,
                        cntcode = meta?.cntcode,
                        counter_name = string.IsNullOrEmpty(sid) ? "Unassigned Shift" : (meta?.counter_name ?? "")
                    };
                    entry = (item, new Dictionary<int, UserBillDetailItem>(), new Dictionary<int, UserCashDetailItem>(), new Dictionary<int, Dictionary<string, UserPaymodeSummary>>());
                    shiftMap[sid] = entry;
                }
                return entry;
            }

            foreach (var b in tBilled.Result)
            {
                var sEntry = GetOrAddShift(b.cnttid);
                sEntry.bills[b.usercode] = new UserBillDetailItem
                {
                    usercode = b.usercode,
                    user_name = ResolveUserName(b.usercode),
                    bill_count = b.bill_count,
                    gross_amount = R(b.gross_amount),
                    discount_amount = R(b.discount_amount),
                    concession_amount = R(b.concession_amount),
                    net_amount = R(b.net_amount),
                    advance_used = R(b.advance_used),
                    due_amount = R(b.due_amount),
                    op_balance = R(b.op_balance),
                    ip_balance = R(b.ip_balance),
                    balance = R(b.op_balance + b.ip_balance),
                    cancelled_count = b.cancelled_count,
                    cancelled_amount = R(b.cancelled_amount),
                    edited_count = b.edited_count,
                    edited_amount = R(b.edited_amount)
                };
            }

            foreach (var c in tCash.Result)
            {
                var sEntry = GetOrAddShift(c.cnttid);
                if (!sEntry.cash.TryGetValue(c.usercode, out var uCash))
                {
                    uCash = new UserCashDetailItem { usercode = c.usercode, user_name = ResolveUserName(c.usercode) };
                    sEntry.cash[c.usercode] = uCash;
                }

                if (c.source == "OLD_DUE")
                {
                    if (!sEntry.bills.TryGetValue(c.usercode, out var uBill))
                    {
                        uBill = new UserBillDetailItem { usercode = c.usercode, user_name = ResolveUserName(c.usercode) };
                        sEntry.bills[c.usercode] = uBill;
                    }
                    if (c.dept == "IP") uBill.ip_old_due_collected = R(uBill.ip_old_due_collected + c.amount);
                    else uBill.op_old_due_collected = R(uBill.op_old_due_collected + c.amount);
                    uBill.old_due_collected = R(uBill.op_old_due_collected + uBill.ip_old_due_collected);
                }

                ApplyCashRow(uCash, sEntry.paymodes, c.usercode, c.dept, c.source, c.pmcode, c.paymode, c.amount, c.receipt_count);
            }

            var shifts = new List<ShiftCollectionSummaryItem>();
            foreach (var entry in shiftMap.Values)
            {
                foreach (var u in entry.cash.Values)
                {
                    u.total_collected = R(u.today_bill_collected + u.old_due_collected);
                    u.net_cash_in = R(u.total_collected + u.advance_deposited - u.advance_refunded);
                    if (entry.bills.TryGetValue(u.usercode, out var ub))
                    {
                        u.advance_used = ub.advance_used;
                        u.op_balance = ub.op_balance;
                        u.ip_balance = ub.ip_balance;
                        u.balance = ub.balance;
                    }
                    if (entry.paymodes.TryGetValue(u.usercode, out var pmDict))
                        u.paymodes = pmDict.Values.OrderByDescending(p => p.amount).ToList();
                }

                entry.shift.bill_details = entry.bills.Values.OrderByDescending(b => b.net_amount).ThenBy(b => b.user_name).ToList();
                entry.shift.cash_details = entry.cash.Values.OrderByDescending(c => c.net_cash_in).ThenBy(c => c.user_name).ToList();
                var (sSummary, sPaymodes) = BuildSummaryAndPaymodes(entry.shift.bill_details, entry.shift.cash_details);
                entry.shift.summary = sSummary;
                entry.shift.paymode_wise = sPaymodes;
                shifts.Add(entry.shift);
            }

            shifts = shifts
                .OrderByDescending(s => s.shift_from ?? s.counterdate ?? DateTime.MinValue)
                .ThenBy(s => s.shiftsno)
                .ToList();

            var (allSummary, allPaymodes) = BuildSummaryAndPaymodes(
                shifts.SelectMany(s => s.bill_details).ToList(),
                shifts.SelectMany(s => s.cash_details).ToList());

            allSummary.op_old_due = tOldDue.Result.op_old_due;
            allSummary.ip_old_due = tOldDue.Result.ip_old_due;
            allSummary.old_due = R(allSummary.op_old_due + allSummary.ip_old_due);

            return new ShiftUserCollectionSummaryResponse
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                cnttid = cnttid,
                usercode = usercode,
                summary = allSummary,
                paymode_wise = allPaymodes,
                shifts = shifts
            };
        }

        private async Task<(double op_old_due, double ip_old_due)> LoadOldDueByDeptAsync(
            string tenantCode, DateTime fromUtc, int? bhcode, int? cntcode, int? usercode)
        {
            try
            {
                await using var db = new NpgsqlConnection(_conn);
                var row = await db.QueryFirstOrDefaultAsync<(double op_old_due, double ip_old_due)>(@"
                    SELECT COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)), 0)) FILTER (WHERE lrm.ip_id IS NULL), 0)::float8 AS op_old_due,
                           COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount, 0) - LEAST(COALESCE(lrm.paidamount, 0), COALESCE(lrm.totalamount, 0)), 0)) FILTER (WHERE lrm.ip_id IS NOT NULL), 0)::float8 AS ip_old_due
                      FROM lab_request_master lrm
                     WHERE lrm.tenant_code = @t
                       AND COALESCE(lrm.isdeleted, false) = false
                       AND COALESCE(lrm.deleted, false) = false
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))
                       AND lrm.requestdatetime < @fromUtc
                       AND (@bh  IS NULL OR lrm.enteredbhcode = @bh)
                       AND (@cnt IS NULL OR lrm.cntcode = @cnt)
                       AND (@uc  IS NULL OR COALESCE(lrm.usercode, 0) = @uc)",
                    new { t = tenantCode, fromUtc, bh = bhcode, cnt = cntcode, uc = usercode },
                    commandTimeout: 120);
                return (R(row.op_old_due), R(row.ip_old_due));
            }
            catch { return (0, 0); }
        }

        private async Task<Dictionary<int, string>> LoadUserNamesAsync(string tenantCode)
        {
            var map = new Dictionary<int, string>();
            try
            {
                await using var db = new NpgsqlConnection(_conn);
                var rows = await db.QueryAsync<(int user_code, string name)>(@"
                    SELECT user_code::int AS user_code, TRIM(name) AS name
                      FROM mastertenant.user_master
                     WHERE tenant_code = @t
                       AND COALESCE(deleted, false) = false
                       AND NULLIF(TRIM(name), '') IS NOT NULL",
                    new { t = tenantCode }, commandTimeout: 60);
                foreach (var r in rows)
                {
                    if (!map.ContainsKey(r.user_code))
                        map[r.user_code] = r.name;
                }
            }
            catch { }
            return map;
        }

        private static void ApplyCashRow(
            UserCashDetailItem u,
            Dictionary<int, Dictionary<string, UserPaymodeSummary>> userPaymodes,
            int uc,
            string dept,
            string source,
            double? pmcode,
            string paymode,
            double amount,
            int receiptCount)
        {
            if (Math.Abs(amount) <= 0.004) return;

            if (!userPaymodes.TryGetValue(uc, out var pmDict))
                userPaymodes[uc] = pmDict = new Dictionary<string, UserPaymodeSummary>(StringComparer.OrdinalIgnoreCase);

            string pmKey = $"{pmcode ?? 0}:{paymode}";
            if (!pmDict.TryGetValue(pmKey, out var pmRow))
                pmDict[pmKey] = pmRow = new UserPaymodeSummary { pmcode = pmcode, paymode = paymode };

            switch (source)
            {
                case "TODAY_BILL":
                    u.today_bill_collected = R(u.today_bill_collected + amount);
                    u.receipt_count += receiptCount;
                    pmRow.today_bill_amount = R(pmRow.today_bill_amount + amount);
                    pmRow.amount = R(pmRow.amount + amount);
                    pmRow.count += receiptCount;
                    break;
                case "OLD_DUE":
                    if (dept == "IP") u.ip_old_due_collected = R(u.ip_old_due_collected + amount);
                    else u.op_old_due_collected = R(u.op_old_due_collected + amount);
                    u.old_due_collected = R(u.op_old_due_collected + u.ip_old_due_collected);
                    u.receipt_count += receiptCount;
                    pmRow.old_due_amount = R(pmRow.old_due_amount + amount);
                    pmRow.amount = R(pmRow.amount + amount);
                    pmRow.count += receiptCount;
                    break;
                case "ADVANCE_DEPOSIT":
                    u.advance_deposited = R(u.advance_deposited + amount);
                    u.receipt_count += receiptCount;
                    pmRow.advance_deposit_amount = R(pmRow.advance_deposit_amount + amount);
                    pmRow.amount = R(pmRow.amount + amount);
                    pmRow.count += receiptCount;
                    break;
                case "ADVANCE_REFUND":
                    u.advance_refunded = R(u.advance_refunded + amount);
                    u.receipt_count += receiptCount;
                    pmRow.advance_refund_amount = R(pmRow.advance_refund_amount + amount);
                    pmRow.amount = R(pmRow.amount - amount);
                    pmRow.count += receiptCount;
                    break;
            }
        }

        private static (UserCollectionTotals summary, List<UserPaymodeSummary> paymodes) BuildSummaryAndPaymodes(
            List<UserBillDetailItem> bills,
            List<UserCashDetailItem> cash)
        {
            var userCount = bills.Select(b => b.usercode).Concat(cash.Select(c => c.usercode)).Distinct().Count();
            var summary = new UserCollectionTotals
            {
                user_count = userCount,
                bill_count = bills.Sum(b => b.bill_count),
                gross_amount = R(bills.Sum(b => b.gross_amount)),
                discount_amount = R(bills.Sum(b => b.discount_amount)),
                concession_amount = R(bills.Sum(b => b.concession_amount)),
                net_amount = R(bills.Sum(b => b.net_amount)),
                advance_used = R(bills.Sum(b => b.advance_used)),
                due_amount = R(bills.Sum(b => b.due_amount)),
                op_balance = R(bills.Sum(b => b.op_balance)),
                ip_balance = R(bills.Sum(b => b.ip_balance)),
                balance = R(bills.Sum(b => b.balance)),
                cancelled_count = bills.Sum(b => b.cancelled_count),
                cancelled_amount = R(bills.Sum(b => b.cancelled_amount)),
                edited_count = bills.Sum(b => b.edited_count),
                edited_amount = R(bills.Sum(b => b.edited_amount)),
                today_bill_collected = R(cash.Sum(c => c.today_bill_collected)),
                op_old_due_collected = R(cash.Sum(c => c.op_old_due_collected)),
                ip_old_due_collected = R(cash.Sum(c => c.ip_old_due_collected)),
                old_due_collected = R(cash.Sum(c => c.old_due_collected)),
                total_collected = R(cash.Sum(c => c.total_collected)),
                advance_deposited = R(cash.Sum(c => c.advance_deposited)),
                advance_refunded = R(cash.Sum(c => c.advance_refunded)),
                net_cash_in = R(cash.Sum(c => c.net_cash_in))
            };

            var paymodes = cash
                .SelectMany(c => c.paymodes)
                .GroupBy(p => new { p.pmcode, paymode = p.paymode.ToUpperInvariant() })
                .Select(g => new UserPaymodeSummary
                {
                    pmcode = g.Key.pmcode,
                    paymode = g.Key.paymode,
                    today_bill_amount = R(g.Sum(x => x.today_bill_amount)),
                    old_due_amount = R(g.Sum(x => x.old_due_amount)),
                    advance_deposit_amount = R(g.Sum(x => x.advance_deposit_amount)),
                    advance_refund_amount = R(g.Sum(x => x.advance_refund_amount)),
                    amount = R(g.Sum(x => x.amount)),
                    count = g.Sum(x => x.count)
                })
                .OrderByDescending(p => p.amount)
                .ToList();

            return (summary, paymodes);
        }

        private class BilledRow
        {
            public int usercode { get; set; }
            public string user_name { get; set; } = string.Empty;
            public int bill_count { get; set; }
            public double gross_amount { get; set; }
            public double discount_amount { get; set; }
            public double concession_amount { get; set; }
            public double net_amount { get; set; }
            public double advance_used { get; set; }
            public double due_amount { get; set; }
            public double op_balance { get; set; }
            public double ip_balance { get; set; }
            public int cancelled_count { get; set; }
            public double cancelled_amount { get; set; }
            public int edited_count { get; set; }
            public double edited_amount { get; set; }
        }

        private class CashRow
        {
            public int usercode { get; set; }
            public string dept { get; set; } = "OP";
            public string user_name { get; set; } = string.Empty;
            public string source { get; set; } = string.Empty;
            public double? pmcode { get; set; }
            public string paymode { get; set; } = string.Empty;
            public double amount { get; set; }
            public int receipt_count { get; set; }
        }

        private class ShiftBilledRow : BilledRow
        {
            public string cnttid { get; set; } = string.Empty;
        }

        private class ShiftCashRow : CashRow
        {
            public string cnttid { get; set; } = string.Empty;
        }

        private class ShiftMetaRow
        {
            public string cnttid { get; set; } = string.Empty;
            public int shiftsno { get; set; }
            public DateTime? counterdate { get; set; }
            public DateTime? shift_from { get; set; }
            public DateTime? shift_to { get; set; }
            public string? shift_mode { get; set; }
            public string? close_type { get; set; }
            public int? bhcode { get; set; }
            public int? cntcode { get; set; }
            public string counter_name { get; set; } = string.Empty;
        }
    }
}
