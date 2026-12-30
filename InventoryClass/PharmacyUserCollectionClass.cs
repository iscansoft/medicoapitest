using System.Data;
using Dapper;
using medico_backend.InventoryModel;
using Npgsql;

namespace medico_backend.InventoryClass
{
    public class PharmacyUserCollectionClass
    {
        private readonly string _conn;
        private readonly string _inventoryConn;

        private static readonly TimeZoneInfo Tz = GetIndianTimeZone();

        private static TimeZoneInfo GetIndianTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
            catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
            catch { }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
        }

        public PharmacyUserCollectionClass(IConfiguration configuration)
        {
            _conn = configuration.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Connection string 'conn' not found.");
            var inv = configuration.GetConnectionString("inventory_conn");
            _inventoryConn = !string.IsNullOrWhiteSpace(inv) ? inv : _conn;
        }

        private static double R(double v) => Math.Round(v, 2);

        public Task<PharmacyUserCollectionResponse> GetPharmacyUserCollectionSummary(
            string tenantCode,
            DateTime fromdate,
            DateTime todate,
            int? bhcode = null,
            int? cntcode = null,
            int? warehousecode = null,
            int? usercode = null)
        {
            return BuildReportAsync(
                tenantCode, fromdate, todate, bhcode, cntcode, null, warehousecode, usercode,
                includeShifts: false,
                (res, _) => res);
        }

        public Task<PharmacyShiftCollectionResponse> GetPharmacyShiftUserCollectionSummary(
            string tenantCode,
            DateTime fromdate,
            DateTime todate,
            int? bhcode = null,
            int? cntcode = null,
            string? cnttid = null,
            int? warehousecode = null,
            int? usercode = null)
        {
            return BuildReportAsync(
                tenantCode, fromdate, todate, bhcode, cntcode, cnttid, warehousecode, usercode,
                includeShifts: true,
                (res, shifts) => new PharmacyShiftCollectionResponse
                {
                    fromdate = res.fromdate,
                    todate = res.todate,
                    bhcode = res.bhcode,
                    cntcode = res.cntcode,
                    cnttid = string.IsNullOrWhiteSpace(cnttid) ? null : cnttid.Trim(),
                    warehousecode = res.warehousecode,
                    usercode = res.usercode,
                    summary = res.summary,
                    paymode_wise = res.paymode_wise,
                    store_wise = res.store_wise,
                    shifts = shifts
                });
        }

        private async Task<TOut> BuildReportAsync<TOut>(
            string tenantCode,
            DateTime fromdate,
            DateTime todate,
            int? bhcode,
            int? cntcode,
            string? cnttid,
            int? warehousecode,
            int? usercode,
            bool includeShifts,
            Func<PharmacyUserCollectionResponse, List<PharmacyShiftCollectionItem>, TOut> project)
        {
            if (bhcode.HasValue && bhcode.Value <= 0) bhcode = null;
            if (cntcode.HasValue && cntcode.Value <= 0) cntcode = null;
            if (warehousecode.HasValue && warehousecode.Value <= 0) warehousecode = null;
            if (usercode.HasValue && usercode.Value <= 0) usercode = null;
            cnttid = string.IsNullOrWhiteSpace(cnttid) ? null : cnttid.Trim();

            var fromLocal = fromdate.Date;
            var toLocal = todate.Date.AddDays(1);
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), Tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(toLocal, DateTimeKind.Unspecified), Tz);

            var baseRes = new PharmacyUserCollectionResponse
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                warehousecode = warehousecode,
                usercode = usercode
            };

            await using var invDb = new NpgsqlConnection(_inventoryConn);
            await invDb.OpenAsync();

            if (!await TableExistsAsync(invDb, "sales_master"))
                return project(baseRes, new List<PharmacyShiftCollectionItem>());

            bool hasDueTables = await TableExistsAsync(invDb, "due_collection_detail")
                             && await TableExistsAsync(invDb, "due_collection_master");
            bool hasReturnTable = await TableExistsAsync(invDb, "sales_return_master");
            bool hasWarehouseTable = await TableExistsAsync(invDb, "warehouse_master");

            bool smHasCnttid = await ColumnExistsAsync(invDb, "sales_master", "cnttid");
            bool smHasWh = await ColumnExistsAsync(invDb, "sales_master", "warehousecode");
            bool smHasCreated = await ColumnExistsAsync(invDb, "sales_master", "createddate");
            bool dcmHasCnttid = hasDueTables && await ColumnExistsAsync(invDb, "due_collection_master", "cnttid");
            bool dcmHasWh = hasDueTables && await ColumnExistsAsync(invDb, "due_collection_master", "warehousecode");
            bool srmHasCnttid = hasReturnTable && await ColumnExistsAsync(invDb, "sales_return_master", "cnttid");
            bool srmHasWh = hasReturnTable && await ColumnExistsAsync(invDb, "sales_return_master", "warehousecode");
            bool srmHasCreated = hasReturnTable && await ColumnExistsAsync(invDb, "sales_return_master", "createddate");

            var tPaymodes = LoadPaymodeMapAsync(tenantCode);
            var tUsers = LoadUserNamesAsync(tenantCode);
            var tWarehouses = hasWarehouseTable ? LoadWarehouseMapAsync(invDb, tenantCode) : Task.FromResult(new Dictionary<int, string>());
            var tShiftMeta = includeShifts ? LoadShiftMetasAsync(tenantCode, fromUtc, toUtc, bhcode, cntcode, cnttid) : Task.FromResult(new List<ShiftMetaRow>());

            await Task.WhenAll(tPaymodes, tUsers, tWarehouses, tShiftMeta);

            var pmMap = tPaymodes.Result;
            var userNames = tUsers.Result;
            var warehouseNames = tWarehouses.Result;
            var shiftMetas = tShiftMeta.Result;

            var p = new DynamicParameters();
            p.Add("t", tenantCode, DbType.String);
            p.Add("fromLocal", fromLocal, DbType.DateTime);
            p.Add("toLocal", toLocal, DbType.DateTime);
            p.Add("bh", bhcode, DbType.Int32);
            p.Add("cnt", cntcode, DbType.Int32);
            p.Add("wh", warehousecode, DbType.Int32);
            p.Add("uc", usercode, DbType.Int32);

            string futureDueJoin = hasDueTables
                ? @"LEFT JOIN (
                        SELECT d.salescode, SUM(d.collectedamount) AS future_due
                          FROM public.due_collection_detail d
                          JOIN public.due_collection_master m ON m.duecollectioncode = d.duecollectioncode
                         WHERE COALESCE(m.deleted, false) = false
                           AND m.tenantcode = @t
                           AND m.requestdate >= @toLocal
                         GROUP BY d.salescode
                    ) fd ON fd.salescode = sm.salescode"
                : string.Empty;
            string futureDueExpr = hasDueTables ? "COALESCE(fd.future_due, 0)" : "0";

            string paidExpr = $@"GREATEST(0, (CASE WHEN UPPER(COALESCE(sm.paymentstatus, '')) IN ('DUE', 'PARTIAL', 'PENDING', 'UNPAID', 'CREDIT')
                                            THEN LEAST(COALESCE(sm.netamount, 0), COALESCE(sm.collectedamount, 0) + COALESCE(sm.paidviarecipt, 0))
                                            ELSE COALESCE(sm.netamount, 0) END) - {futureDueExpr})";
            string dueExpr = $"(COALESCE(sm.netamount, 0) - {paidExpr})";

            static string SafeInt(string col) =>
                $"(CASE WHEN TRIM(COALESCE({col}::text, '')) ~ '^-?[0-9]+$' THEN TRIM({col}::text)::int ELSE 0 END)";
            static string SafePosIntOrNull(string col) =>
                $"NULLIF({SafeInt(col)}, 0)";

            string smUserExpr = SafeInt("sm.usercode");
            string smCntExpr = SafeInt("sm.cntcode");
            string smBhExpr = SafeInt("sm.bh_code");
            string smWhSelect = smHasWh ? SafeInt("sm.warehousecode") : "0";
            string smWhFilter = smHasWh ? $"AND (@wh IS NULL OR {smWhSelect} = @wh)" : "AND (@wh IS NULL OR @wh = 0)";
            string smCnttidSelect = smHasCnttid ? "COALESCE(NULLIF(TRIM(sm.cnttid::text), ''), '')" : "''";
            string smTxTimeSelect = smHasCreated ? "COALESCE(sm.createddate, sm.billdate)" : "sm.billdate";

            string salesSql = $@"
                SELECT sm.salescode,
                       {smUserExpr} AS usercode,
                       {smWhSelect} AS warehousecode,
                       {smCntExpr} AS cntcode,
                       {smCnttidSelect} AS cnttid,
                       {smTxTimeSelect} AS tx_time,
                       UPPER(COALESCE(NULLIF(TRIM(sm.salestype), ''), '')) AS salestype,
                       COALESCE(NULLIF(TRIM(sm.paymentmode), ''), 'CASH') AS raw_paymode,
                       COALESCE(sm.grossamount, sm.netamount + ABS(COALESCE(sm.discountamount, 0)))::float8 AS gross_amount,
                       (ABS(COALESCE(sm.discountamount, 0)) + COALESCE(sdisc.item_discount, 0))::float8 AS discount_amount,
                       COALESCE(sm.roundoff, 0)::float8 AS roundoff,
                       COALESCE(sm.netamount, 0)::float8 AS net_amount,
                       ({paidExpr})::float8 AS paid_amount,
                       ({dueExpr})::float8 AS due_amount,
                       COALESCE(sm.pmc1::text, '') AS pmc1,
                       COALESCE(sm.pmc2::text, '') AS pmc2,
                       COALESCE(sm.pmc3::text, '') AS pmc3,
                       COALESCE(sm.pmc1_amount, 0)::float8 AS pmc1_amt,
                       COALESCE(sm.pmc2_amount, 0)::float8 AS pmc2_amt,
                       COALESCE(sm.pmc3_amount, 0)::float8 AS pmc3_amt
                  FROM public.sales_master sm
                  {futureDueJoin}
                  LEFT JOIN (
                      SELECT sd.salescode, COALESCE(SUM(ABS(COALESCE(sd.discountamount, 0))), 0) AS item_discount
                        FROM public.sales_detail sd
                       WHERE sd.tenantcode = @t
                       GROUP BY sd.salescode
                  ) sdisc ON sdisc.salescode = sm.salescode
                 WHERE COALESCE(sm.deleted, false) = false
                   AND sm.tenantcode = @t
                   AND sm.billdate >= @fromLocal AND sm.billdate < @toLocal
                   AND (@bh IS NULL OR {smBhExpr} = @bh)
                   AND (@cnt IS NULL OR {smCntExpr} = @cnt)
                   {smWhFilter}
                   AND (@uc IS NULL OR {smUserExpr} = @uc)";

            var salesRows = (await invDb.QueryAsync<SalesRow>(salesSql, p, commandTimeout: 120)).ToList();

            var dueRows = new List<DueRow>();
            if (hasDueTables)
            {
                string dueUserExpr = $"COALESCE({SafePosIntOrNull("m.usercode")}, {SafePosIntOrNull("sm.usercode")}, 0)";
                string dueCntExpr = $"COALESCE({SafePosIntOrNull("m.cntcode")}, {SafePosIntOrNull("sm.cntcode")}, 0)";
                string dueBhExpr = SafeInt("m.bh_code");
                string dueWhSelect = dcmHasWh
                    ? (smHasWh ? $"COALESCE({SafePosIntOrNull("m.warehousecode")}, {SafePosIntOrNull("sm.warehousecode")}, 0)" : SafeInt("m.warehousecode"))
                    : (smHasWh ? SafeInt("sm.warehousecode") : "0");
                string dueWhFilter = dcmHasWh || smHasWh
                    ? $"AND (@wh IS NULL OR {dueWhSelect} = @wh)"
                    : "AND (@wh IS NULL OR @wh = 0)";
                string dueCnttidSelect = dcmHasCnttid
                    ? "COALESCE(NULLIF(TRIM(m.cnttid::text), ''), '')"
                    : "''";

                string dueSql = $@"
                    SELECT d.salescode,
                           {dueUserExpr} AS usercode,
                           {dueWhSelect} AS warehousecode,
                           {dueCntExpr} AS cntcode,
                           {dueCnttidSelect} AS cnttid,
                           m.requestdate AS tx_time,
                           UPPER(COALESCE(NULLIF(TRIM(m.paymentmode), ''), 'CASH')) AS paymode,
                           COALESCE(d.collectedamount, 0)::float8 AS amount
                      FROM public.due_collection_detail d
                      JOIN public.due_collection_master m ON m.duecollectioncode = d.duecollectioncode
                      JOIN public.sales_master sm ON sm.salescode = d.salescode AND sm.tenantcode = d.tenantcode
                     WHERE COALESCE(m.deleted, false) = false
                       AND m.tenantcode = @t
                       AND m.requestdate >= @fromLocal AND m.requestdate < @toLocal
                       AND sm.billdate < @fromLocal
                       AND COALESCE(d.collectedamount, 0) > 0.004
                       AND (@bh IS NULL OR {dueBhExpr} = @bh)
                       AND (@cnt IS NULL OR {SafeInt("m.cntcode")} = @cnt)
                       {dueWhFilter}
                       AND (@uc IS NULL OR {dueUserExpr} = @uc)";

                dueRows = (await invDb.QueryAsync<DueRow>(dueSql, p, commandTimeout: 120)).ToList();
            }

            var returnRows = new List<ReturnRow>();
            if (hasReturnTable)
            {
                string retUserExpr = $"COALESCE({SafePosIntOrNull("r.usercode")}, {SafePosIntOrNull("sm.usercode")}, 0)";
                string retCntExpr = $"COALESCE({SafePosIntOrNull("r.cntcode")}, {SafePosIntOrNull("sm.cntcode")}, 0)";
                string retWhSelect = srmHasWh
                    ? (smHasWh ? $"COALESCE({SafePosIntOrNull("r.warehousecode")}, {SafePosIntOrNull("sm.warehousecode")}, 0)" : SafeInt("r.warehousecode"))
                    : (smHasWh ? SafeInt("sm.warehousecode") : "0");
                string retWhFilter = srmHasWh || smHasWh
                    ? $"AND (@wh IS NULL OR {retWhSelect} = @wh)"
                    : "AND (@wh IS NULL OR @wh = 0)";
                string retCnttidSelect = srmHasCnttid
                    ? "COALESCE(NULLIF(TRIM(r.cnttid::text), ''), '')"
                    : "''";
                string retDateCol = srmHasCreated ? "r.createddate" : "r.billdate";

                string retSql = $@"
                    SELECT r.salescode,
                           {retUserExpr} AS usercode,
                           {retWhSelect} AS warehousecode,
                           {retCntExpr} AS cntcode,
                           {retCnttidSelect} AS cnttid,
                           {retDateCol} AS tx_time,
                           UPPER(COALESCE(NULLIF(TRIM(r.paymentmode), ''), 'CASH')) AS paymode,
                           COALESCE(NULLIF(r.refundamount, 0), r.amount, 0)::float8 AS amount
                      FROM public.sales_return_master r
                      LEFT JOIN public.sales_master sm ON sm.salescode = r.salescode AND sm.tenantcode = r.tenantcode
                     WHERE COALESCE(r.deleted, false) = false
                       AND r.tenantcode = @t
                       AND {retDateCol} >= @fromLocal AND {retDateCol} < @toLocal
                       AND COALESCE(NULLIF(r.refundamount, 0), r.amount, 0) > 0.004
                       AND (@bh IS NULL OR {SafeInt("r.bh_code")} = @bh OR {smBhExpr} = @bh)
                       AND (@cnt IS NULL OR {SafeInt("r.cntcode")} = @cnt)
                       {retWhFilter}
                       AND (@uc IS NULL OR {retUserExpr} = @uc)";

                returnRows = (await invDb.QueryAsync<ReturnRow>(retSql, p, commandTimeout: 120)).ToList();
            }

            if (includeShifts)
            {
                AssignMissingShiftIds(salesRows, dueRows, returnRows, shiftMetas);

                if (!string.IsNullOrWhiteSpace(cnttid))
                {
                    salesRows = salesRows.Where(x => string.Equals(x.cnttid, cnttid, StringComparison.OrdinalIgnoreCase)).ToList();
                    dueRows = dueRows.Where(x => string.Equals(x.cnttid, cnttid, StringComparison.OrdinalIgnoreCase)).ToList();
                    returnRows = returnRows.Where(x => string.Equals(x.cnttid, cnttid, StringComparison.OrdinalIgnoreCase)).ToList();
                }

                var missingIds = salesRows.Select(x => x.cnttid)
                    .Concat(dueRows.Select(x => x.cnttid))
                    .Concat(returnRows.Select(x => x.cnttid))
                    .Where(id => !string.IsNullOrWhiteSpace(id) && shiftMetas.All(m => !string.Equals(m.cnttid, id, StringComparison.OrdinalIgnoreCase)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (missingIds.Length > 0)
                {
                    var extraMetas = await LoadShiftMetasByIdsAsync(tenantCode, missingIds);
                    shiftMetas.AddRange(extraMetas);
                }
            }

            var overallAgg = AggregateBucket(salesRows, dueRows, returnRows, pmMap, userNames, warehouseNames);
            baseRes.summary = overallAgg.summary;
            baseRes.paymode_wise = overallAgg.paymodes;
            baseRes.store_wise = overallAgg.stores;
            baseRes.bill_details = overallAgg.bills;
            baseRes.cash_details = overallAgg.cash;

            var shifts = new List<PharmacyShiftCollectionItem>();
            if (includeShifts)
            {
                var metaById = shiftMetas
                    .GroupBy(m => m.cnttid, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                var allShiftIds = salesRows.Select(x => x.cnttid ?? string.Empty)
                    .Concat(dueRows.Select(x => x.cnttid ?? string.Empty))
                    .Concat(returnRows.Select(x => x.cnttid ?? string.Empty))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var sid in allShiftIds)
                {
                    var sSales = salesRows.Where(x => string.Equals(x.cnttid ?? string.Empty, sid, StringComparison.OrdinalIgnoreCase)).ToList();
                    var sDue = dueRows.Where(x => string.Equals(x.cnttid ?? string.Empty, sid, StringComparison.OrdinalIgnoreCase)).ToList();
                    var sRet = returnRows.Where(x => string.Equals(x.cnttid ?? string.Empty, sid, StringComparison.OrdinalIgnoreCase)).ToList();
                    var agg = AggregateBucket(sSales, sDue, sRet, pmMap, userNames, warehouseNames);

                    metaById.TryGetValue(sid, out var meta);
                    shifts.Add(new PharmacyShiftCollectionItem
                    {
                        cnttid = string.IsNullOrEmpty(sid) ? "UNASSIGNED" : sid,
                        shiftsno = meta?.shiftsno ?? 0,
                        counterdate = meta?.counterdate,
                        shift_from = meta?.shift_from,
                        shift_to = meta?.shift_to,
                        shift_mode = meta?.shift_mode,
                        close_type = meta?.close_type,
                        bhcode = meta?.bhcode,
                        cntcode = meta?.cntcode,
                        counter_name = meta?.counter_name ?? string.Empty,
                        summary = agg.summary,
                        paymode_wise = agg.paymodes,
                        store_wise = agg.stores,
                        bill_details = agg.bills,
                        cash_details = agg.cash
                    });
                }

                shifts = shifts
                    .OrderBy(s => s.counterdate ?? DateTime.MaxValue)
                    .ThenBy(s => s.shiftsno)
                    .ThenBy(s => s.cnttid, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            return project(baseRes, shifts);
        }

        private static (
            PharmacyCollectionTotals summary,
            List<PharmacyPaymodeSummary> paymodes,
            List<PharmacyStoreCollectionItem> stores,
            List<PharmacyUserBillDetailItem> bills,
            List<PharmacyUserCashDetailItem> cash)
            AggregateBucket(
                List<SalesRow> salesRows,
                List<DueRow> dueRows,
                List<ReturnRow> returnRows,
                Dictionary<int, string> pmMap,
                Dictionary<int, string> userNames,
                Dictionary<int, string> warehouseNames)
        {
            string ResolveUser(int uc) => uc == 0 ? "Unknown" : (userNames.TryGetValue(uc, out var n) ? n : $"User #{uc}");
            string ResolveStore(int wh) => wh == 0 ? "Main Store" : (warehouseNames.TryGetValue(wh, out var n) ? n : $"Store #{wh}");

            string ResolvePmName(string? codeOrName, string fallback, out int? pmCodeOut)
            {
                pmCodeOut = null;
                if (string.IsNullOrWhiteSpace(codeOrName)) return fallback;
                string s = codeOrName.Trim().ToUpperInvariant();
                if (int.TryParse(s, out int pmCode))
                {
                    pmCodeOut = pmCode > 0 ? pmCode : null;
                    return pmCode > 0 && pmMap.TryGetValue(pmCode, out var n) && !string.IsNullOrWhiteSpace(n) ? n : fallback;
                }
                return s;
            }

            var billMap = new Dictionary<int, PharmacyUserBillDetailItem>();
            var cashMap = new Dictionary<int, PharmacyUserCashDetailItem>();
            var userPmMap = new Dictionary<int, Dictionary<string, PharmacyPaymodeSummary>>();
            var storeMap = new Dictionary<int, PharmacyStoreCollectionItem>();
            var storePmMap = new Dictionary<int, Dictionary<string, PharmacyPaymodeSummary>>();
            var totalPmMap = new Dictionary<string, PharmacyPaymodeSummary>(StringComparer.OrdinalIgnoreCase);

            PharmacyUserBillDetailItem GetBill(int uc)
            {
                if (!billMap.TryGetValue(uc, out var b))
                {
                    b = new PharmacyUserBillDetailItem { usercode = uc, user_name = ResolveUser(uc) };
                    billMap[uc] = b;
                }
                return b;
            }

            PharmacyUserCashDetailItem GetCash(int uc)
            {
                if (!cashMap.TryGetValue(uc, out var c))
                {
                    c = new PharmacyUserCashDetailItem { usercode = uc, user_name = ResolveUser(uc) };
                    cashMap[uc] = c;
                }
                return c;
            }

            PharmacyStoreCollectionItem GetStore(int wh)
            {
                if (!storeMap.TryGetValue(wh, out var s))
                {
                    s = new PharmacyStoreCollectionItem { warehousecode = wh, warehousename = ResolveStore(wh) };
                    storeMap[wh] = s;
                }
                return s;
            }

            static void AccumPaymode(Dictionary<string, PharmacyPaymodeSummary> map, string paymode, int? pmcode, string kind, double amt)
            {
                if (amt <= 0.004) return;
                if (!map.TryGetValue(paymode, out var pm))
                {
                    pm = new PharmacyPaymodeSummary { pmcode = pmcode, paymode = paymode };
                    map[paymode] = pm;
                }
                if (pm.pmcode == null && pmcode.HasValue) pm.pmcode = pmcode;
                pm.count++;
                if (kind == "TODAY_BILL") { pm.today_bill_amount += amt; pm.amount += amt; }
                else if (kind == "OLD_DUE") { pm.old_due_amount += amt; pm.amount += amt; }
                else if (kind == "SALES_RETURN") { pm.sales_return_amount += amt; pm.amount -= amt; }
            }

            void RecordPaymode(int uc, int wh, string paymode, int? pmcode, string kind, double amt)
            {
                if (amt <= 0.004) return;
                if (!userPmMap.TryGetValue(uc, out var upm))
                {
                    upm = new Dictionary<string, PharmacyPaymodeSummary>(StringComparer.OrdinalIgnoreCase);
                    userPmMap[uc] = upm;
                }
                AccumPaymode(upm, paymode, pmcode, kind, amt);

                if (!storePmMap.TryGetValue(wh, out var spm))
                {
                    spm = new Dictionary<string, PharmacyPaymodeSummary>(StringComparer.OrdinalIgnoreCase);
                    storePmMap[wh] = spm;
                }
                AccumPaymode(spm, paymode, pmcode, kind, amt);
                AccumPaymode(totalPmMap, paymode, pmcode, kind, amt);
            }

            foreach (var r in salesRows)
            {
                var b = GetBill(r.usercode);
                b.bill_count++;
                b.gross_amount += r.gross_amount;
                b.discount_amount += r.discount_amount;
                b.roundoff += r.roundoff;
                b.net_amount += r.net_amount;
                b.due_amount += r.due_amount;
                if (r.salestype.StartsWith("OP") || r.salestype.StartsWith("OUTPATIENT"))
                    b.op_balance += r.due_amount;
                else if (r.salestype.StartsWith("IP") || r.salestype.StartsWith("INPATIENT"))
                    b.ip_balance += r.due_amount;

                var st = GetStore(r.warehousecode);
                st.bill_count++;
                st.gross_amount += r.gross_amount;
                st.discount_amount += r.discount_amount;
                st.roundoff += r.roundoff;
                st.net_amount += r.net_amount;
                st.due_amount += r.due_amount;
                if (r.salestype.StartsWith("OP") || r.salestype.StartsWith("OUTPATIENT"))
                    st.op_balance += r.due_amount;
                else if (r.salestype.StartsWith("IP") || r.salestype.StartsWith("INPATIENT"))
                    st.ip_balance += r.due_amount;

                if (r.paid_amount > 0.004)
                {
                    var c = GetCash(r.usercode);
                    c.receipt_count++;
                    c.today_bill_collected += r.paid_amount;
                    st.today_bill_collected += r.paid_amount;

                    string raw = r.raw_paymode.Trim().ToUpperInvariant();
                    if (raw is "" or "CREDIT" or "DUE") raw = "CASH";

                    double a1 = r.pmc1_amt, a2 = r.pmc2_amt, a3 = r.pmc3_amt;
                    double pmcSum = a1 + a2 + a3;
                    int activeModes = (a1 > 0.004 ? 1 : 0) + (a2 > 0.004 ? 1 : 0) + (a3 > 0.004 ? 1 : 0);

                    if ((raw == "MIXED" || activeModes > 1) && pmcSum > 0.004)
                    {
                        if (a1 > 0.004) { var n = ResolvePmName(r.pmc1, "CASH", out var code); RecordPaymode(r.usercode, r.warehousecode, n, code, "TODAY_BILL", r.paid_amount * (a1 / pmcSum)); }
                        if (a2 > 0.004) { var n = ResolvePmName(r.pmc2, "CARD", out var code); RecordPaymode(r.usercode, r.warehousecode, n, code, "TODAY_BILL", r.paid_amount * (a2 / pmcSum)); }
                        if (a3 > 0.004) { var n = ResolvePmName(r.pmc3, "UPI", out var code); RecordPaymode(r.usercode, r.warehousecode, n, code, "TODAY_BILL", r.paid_amount * (a3 / pmcSum)); }
                    }
                    else if (pmcSum > 0.004 && activeModes == 1)
                    {
                        string pmRaw = a1 > 0.004 ? r.pmc1 : (a2 > 0.004 ? r.pmc2 : r.pmc3);
                        var n = ResolvePmName(pmRaw, raw, out var code);
                        RecordPaymode(r.usercode, r.warehousecode, n, code, "TODAY_BILL", r.paid_amount);
                    }
                    else
                    {
                        var n = ResolvePmName(raw, raw, out var code);
                        RecordPaymode(r.usercode, r.warehousecode, n, code, "TODAY_BILL", r.paid_amount);
                    }
                }
            }

            foreach (var d in dueRows)
            {
                var b = GetBill(d.usercode);
                b.old_due_collected += d.amount;

                var c = GetCash(d.usercode);
                c.receipt_count++;
                c.old_due_collected += d.amount;

                var st = GetStore(d.warehousecode);
                st.old_due_collected += d.amount;

                var n = ResolvePmName(d.paymode, "CASH", out var code);
                RecordPaymode(d.usercode, d.warehousecode, n, code, "OLD_DUE", d.amount);
            }

            foreach (var ret in returnRows)
            {
                var b = GetBill(ret.usercode);
                b.sales_return += ret.amount;

                var c = GetCash(ret.usercode);
                c.sales_return += ret.amount;

                var st = GetStore(ret.warehousecode);
                st.sales_return += ret.amount;

                var n = ResolvePmName(ret.paymode, "CASH", out var code);
                RecordPaymode(ret.usercode, ret.warehousecode, n, code, "SALES_RETURN", ret.amount);
            }

            static List<PharmacyPaymodeSummary> FinalizePaymodes(Dictionary<string, PharmacyPaymodeSummary> map) =>
                map.Values
                    .Select(x => new PharmacyPaymodeSummary
                    {
                        pmcode = x.pmcode,
                        paymode = x.paymode,
                        today_bill_amount = R(x.today_bill_amount),
                        old_due_amount = R(x.old_due_amount),
                        sales_return_amount = R(x.sales_return_amount),
                        amount = R(x.amount),
                        count = x.count
                    })
                    .OrderByDescending(x => x.amount)
                    .ToList();

            var bills = billMap.Values.Select(b =>
            {
                b.gross_amount = R(b.gross_amount);
                b.discount_amount = R(b.discount_amount);
                b.roundoff = R(b.roundoff);
                b.net_amount = R(b.net_amount);
                b.old_due_collected = R(b.old_due_collected);
                b.due_amount = R(b.due_amount);
                b.op_balance = R(b.op_balance);
                b.ip_balance = R(b.ip_balance);
                b.balance = R(b.due_amount);
                b.sales_return = R(b.sales_return);
                return b;
            }).OrderByDescending(b => b.net_amount).ToList();

            var cash = cashMap.Values.Select(c =>
            {
                c.today_bill_collected = R(c.today_bill_collected);
                c.old_due_collected = R(c.old_due_collected);
                c.total_collected = R(c.today_bill_collected + c.old_due_collected);
                if (billMap.TryGetValue(c.usercode, out var ub))
                {
                    c.op_balance = ub.op_balance;
                    c.ip_balance = ub.ip_balance;
                    c.balance = ub.balance;
                }
                c.sales_return = R(c.sales_return);
                c.net_cash_in = R(c.total_collected - c.sales_return);
                c.paymodes = userPmMap.TryGetValue(c.usercode, out var upm) ? FinalizePaymodes(upm) : new List<PharmacyPaymodeSummary>();
                return c;
            }).OrderByDescending(c => c.total_collected).ToList();

            var stores = storeMap.Values.Select(s =>
            {
                s.gross_amount = R(s.gross_amount);
                s.discount_amount = R(s.discount_amount);
                s.roundoff = R(s.roundoff);
                s.net_amount = R(s.net_amount);
                s.today_bill_collected = R(s.today_bill_collected);
                s.old_due_collected = R(s.old_due_collected);
                s.total_collected = R(s.today_bill_collected + s.old_due_collected);
                s.due_amount = R(s.due_amount);
                s.op_balance = R(s.op_balance);
                s.ip_balance = R(s.ip_balance);
                s.balance = R(s.due_amount);
                s.sales_return = R(s.sales_return);
                s.net_cash_in = R(s.total_collected - s.sales_return);
                s.paymodes = storePmMap.TryGetValue(s.warehousecode, out var spm) ? FinalizePaymodes(spm) : new List<PharmacyPaymodeSummary>();
                return s;
            }).OrderByDescending(s => s.net_amount).ToList();

            var summary = new PharmacyCollectionTotals
            {
                user_count = bills.Select(x => x.usercode).Union(cash.Select(x => x.usercode)).Distinct().Count(),
                store_count = stores.Count,
                bill_count = bills.Sum(x => x.bill_count),
                gross_amount = R(bills.Sum(x => x.gross_amount)),
                discount_amount = R(bills.Sum(x => x.discount_amount)),
                roundoff = R(bills.Sum(x => x.roundoff)),
                net_amount = R(bills.Sum(x => x.net_amount)),
                due_amount = R(bills.Sum(x => x.due_amount)),
                op_balance = R(bills.Sum(x => x.op_balance)),
                ip_balance = R(bills.Sum(x => x.ip_balance)),
                balance = R(bills.Sum(x => x.balance)),
                today_bill_collected = R(cash.Sum(x => x.today_bill_collected)),
                old_due_collected = R(cash.Sum(x => x.old_due_collected)),
                total_collected = R(cash.Sum(x => x.total_collected)),
                sales_return = R(cash.Sum(x => x.sales_return)),
                net_cash_in = R(cash.Sum(x => x.net_cash_in))
            };

            return (summary, FinalizePaymodes(totalPmMap), stores, bills, cash);
        }

        private static void AssignMissingShiftIds(
            List<SalesRow> salesRows,
            List<DueRow> dueRows,
            List<ReturnRow> returnRows,
            List<ShiftMetaRow> shiftMetas)
        {
            if (shiftMetas.Count == 0) return;

            string ResolveShift(int cntcode, DateTime txTime)
            {
                var txUtc = txTime.Kind == DateTimeKind.Utc
                    ? txTime
                    : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(txTime, DateTimeKind.Unspecified), Tz);

                var match = shiftMetas.FirstOrDefault(m =>
                    (cntcode <= 0 || m.cntcode == cntcode) &&
                    m.shift_from.HasValue &&
                    txUtc >= m.shift_from.Value &&
                    (!m.shift_to.HasValue || txUtc <= m.shift_to.Value));

                return match?.cnttid ?? string.Empty;
            }

            foreach (var r in salesRows.Where(x => string.IsNullOrWhiteSpace(x.cnttid)))
                r.cnttid = ResolveShift(r.cntcode, r.tx_time);

            foreach (var d in dueRows.Where(x => string.IsNullOrWhiteSpace(x.cnttid)))
                d.cnttid = ResolveShift(d.cntcode, d.tx_time);

            foreach (var ret in returnRows.Where(x => string.IsNullOrWhiteSpace(x.cnttid)))
                ret.cnttid = ResolveShift(ret.cntcode, ret.tx_time);
        }

        private async Task<Dictionary<int, string>> LoadPaymodeMapAsync(string tenantCode)
        {
            var map = new Dictionary<int, string>();
            try
            {
                await using var db = new NpgsqlConnection(_conn);
                var rows = await db.QueryAsync<(int pmcode, string name)>(@"
                    SELECT pmcode::int AS pmcode, UPPER(TRIM(name)) AS name
                      FROM public.paymode_master
                     WHERE (tenant_code = @t OR tenant_code IS NULL OR tenant_code IN ('0', ''))
                       AND COALESCE(deleted, false) = false
                       AND NULLIF(TRIM(name), '') IS NOT NULL",
                    new { t = tenantCode }, commandTimeout: 60);
                foreach (var pm in rows)
                {
                    if (!map.ContainsKey(pm.pmcode))
                        map[pm.pmcode] = pm.name;
                }
            }
            catch { }
            return map;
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

        private static async Task<Dictionary<int, string>> LoadWarehouseMapAsync(NpgsqlConnection invDb, string tenantCode)
        {
            var map = new Dictionary<int, string>();
            try
            {
                var rows = await invDb.QueryAsync<(int warehousecode, string warehousename)>(@"
                    SELECT (CASE WHEN TRIM(COALESCE(warehousecode::text, '')) ~ '^-?[0-9]+$' THEN TRIM(warehousecode::text)::int ELSE 0 END) AS warehousecode,
                           TRIM(warehousename) AS warehousename
                      FROM public.warehouse_master
                     WHERE tenantcode = @t
                       AND COALESCE(isdeleted, false) = false
                       AND NULLIF(TRIM(warehousename), '') IS NOT NULL",
                    new { t = tenantCode }, commandTimeout: 60);
                foreach (var w in rows)
                {
                    if (!map.ContainsKey(w.warehousecode))
                        map[w.warehousecode] = w.warehousename;
                }
            }
            catch { }
            return map;
        }

        private async Task<List<ShiftMetaRow>> LoadShiftMetasAsync(
            string tenantCode, DateTime fromUtc, DateTime toUtc, int? bhcode, int? cntcode, string? cnttid)
        {
            try
            {
                await using var db = new NpgsqlConnection(_conn);
                return (await db.QueryAsync<ShiftMetaRow>(@"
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
                       AND (@cnttid IS NULL OR ct.cnttid = @cnttid)
                       AND (@bh IS NULL OR ct.bhcode = @bh)
                       AND (@cnt IS NULL OR ct.cntcode = @cnt)
                       AND (@cnttid IS NOT NULL OR (ct.fromdate < @toUtc AND COALESCE(ct.todate, @toUtc) >= @fromUtc))",
                    new { t = tenantCode, fromUtc, toUtc, bh = bhcode, cnt = cntcode, cnttid }, commandTimeout: 60)).ToList();
            }
            catch { return new List<ShiftMetaRow>(); }
        }

        private async Task<List<ShiftMetaRow>> LoadShiftMetasByIdsAsync(string tenantCode, string[] shiftIds)
        {
            try
            {
                await using var db = new NpgsqlConnection(_conn);
                return (await db.QueryAsync<ShiftMetaRow>(@"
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
                    new { t = tenantCode, shiftIds }, commandTimeout: 60)).ToList();
            }
            catch { return new List<ShiftMetaRow>(); }
        }

        private static Task<bool> TableExistsAsync(NpgsqlConnection db, string tableName) =>
            db.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'public' AND table_name = @tableName)",
                new { tableName });

        private static Task<bool> ColumnExistsAsync(NpgsqlConnection db, string tableName, string columnName) =>
            db.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @tableName AND column_name = @columnName)",
                new { tableName, columnName });

        private sealed class SalesRow
        {
            public long salescode { get; set; }
            public int usercode { get; set; }
            public int warehousecode { get; set; }
            public int cntcode { get; set; }
            public string cnttid { get; set; } = string.Empty;
            public DateTime tx_time { get; set; }
            public string salestype { get; set; } = string.Empty;
            public string raw_paymode { get; set; } = string.Empty;
            public double gross_amount { get; set; }
            public double discount_amount { get; set; }
            public double roundoff { get; set; }
            public double net_amount { get; set; }
            public double paid_amount { get; set; }
            public double due_amount { get; set; }
            public string pmc1 { get; set; } = string.Empty;
            public string pmc2 { get; set; } = string.Empty;
            public string pmc3 { get; set; } = string.Empty;
            public double pmc1_amt { get; set; }
            public double pmc2_amt { get; set; }
            public double pmc3_amt { get; set; }
        }

        private sealed class DueRow
        {
            public long salescode { get; set; }
            public int usercode { get; set; }
            public int warehousecode { get; set; }
            public int cntcode { get; set; }
            public string cnttid { get; set; } = string.Empty;
            public DateTime tx_time { get; set; }
            public string paymode { get; set; } = string.Empty;
            public double amount { get; set; }
        }

        private sealed class ReturnRow
        {
            public long salescode { get; set; }
            public int usercode { get; set; }
            public int warehousecode { get; set; }
            public int cntcode { get; set; }
            public string cnttid { get; set; } = string.Empty;
            public DateTime tx_time { get; set; }
            public string paymode { get; set; } = string.Empty;
            public double amount { get; set; }
        }

        private sealed class ShiftMetaRow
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
