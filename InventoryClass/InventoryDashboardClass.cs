using Dapper;
using medico_backend.InventoryModel;
using Npgsql;
using System.Data;

namespace medico_backend.InventoryClass
{
    public class InventoryDashboardClass
    {
        private readonly string _inv_conn;
        private readonly string? _cust_conn;

        private static readonly TimeZoneInfo IstTz = GetIstTimeZone();

        public InventoryDashboardClass(IConfiguration configuration)
        {
            var env = configuration["Environment"] ?? "live";
            _inv_conn = configuration[$"Environments:{env}:ConnectionStrings:inventory_conn"]
                ?? configuration.GetConnectionString("inventory_conn")
                ?? configuration.GetConnectionString("conn")!;
            _cust_conn = configuration[$"Environments:{env}:ConnectionStrings:cust_conn"]
                ?? configuration.GetConnectionString("cust_conn");
        }

        private static TimeZoneInfo GetIstTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); } catch { }
            try { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); } catch { }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
        }

        private static (DateTime startDt, DateTime endExclDt, DateOnly startDo, DateOnly endDo) ResolveRange(
            DateTime? date, DateTime? fromDate, DateTime? toDate)
        {
            var todayIst = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, IstTz).Date;
            var s = (fromDate ?? date ?? todayIst).Date;
            var e = (toDate ?? date ?? s).Date;
            if (e < s) e = s;
            return (s, e.AddDays(1), DateOnly.FromDateTime(s), DateOnly.FromDateTime(e));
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
                Console.WriteLine($"[InventoryDashboard] LoadCustomerNamesAsync error: {ex.Message}");
            }

            return map;
        }

        public async Task<InventoryDashboardResponse> GetDashboardAsync(
            string tenantcode,
            DateTime? date = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            long? warehousecode = null)
        {
            var (startDt, endExclDt, startDo, endDo) = ResolveRange(date, fromDate, toDate);
            int spanDays = Math.Max(1, (endExclDt - startDt).Days);
            var prevStartDt = startDt.AddDays(-spanDays);
            var prevEndExclDt = startDt;
            long? wh = (warehousecode.HasValue && warehousecode.Value > 0) ? warehousecode.Value : null;

            var response = new InventoryDashboardResponse
            {
                date_from = startDo.ToString("yyyy-MM-dd"),
                date_to = endDo.ToString("yyyy-MM-dd"),
                warehousecode = wh
            };

            using IDbConnection db = new NpgsqlConnection(_inv_conn);

            // 1. Sales, Sales Return, Purchases, Purchase Return KPIs
            try
            {
                var salesKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(sm.netamount, 0)) FILTER (WHERE COALESCE(sm.billdate, sm.createddate) >= @startDt AND COALESCE(sm.billdate, sm.createddate) < @endExclDt), 0)::numeric AS cur_sales,
                        COALESCE(SUM(COALESCE(sm.netamount, 0)) FILTER (WHERE COALESCE(sm.billdate, sm.createddate) >= @prevStartDt AND COALESCE(sm.billdate, sm.createddate) < @prevEndExclDt), 0)::numeric AS prev_sales
                    FROM public.sales_master sm
                    WHERE COALESCE(sm.deleted, false) = false
                      AND sm.tenantcode = @tenantcode
                      AND COALESCE(sm.billdate, sm.createddate) >= @prevStartDt
                      AND COALESCE(sm.billdate, sm.createddate) < @endExclDt
                      AND (@wh IS NULL OR sm.warehousecode = @wh)",
                    new { tenantcode, startDt, endExclDt, prevStartDt, prevEndExclDt, wh });

                if (salesKpi != null)
                {
                    response.kpis.sales_today = Convert.ToDecimal(salesKpi.cur_sales ?? 0m);
                    response.kpis.yesterday_sales = Convert.ToDecimal(salesKpi.prev_sales ?? 0m);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] Sales KPI error: {ex.Message}"); }

            try
            {
                var srKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(srm.amount, 0)) FILTER (WHERE srm.createddate >= @startDt AND srm.createddate < @endExclDt), 0)::numeric AS cur_sr,
                        COALESCE(SUM(COALESCE(srm.amount, 0)) FILTER (WHERE srm.createddate >= @prevStartDt AND srm.createddate < @prevEndExclDt), 0)::numeric AS prev_sr
                    FROM public.sales_return_master srm
                    WHERE COALESCE(srm.deleted, false) = false
                      AND srm.tenantcode = @tenantcode
                      AND srm.createddate >= @prevStartDt
                      AND srm.createddate < @endExclDt
                      AND (@wh IS NULL OR srm.warehousecode = @wh)",
                    new { tenantcode, startDt, endExclDt, prevStartDt, prevEndExclDt, wh });

                if (srKpi != null)
                {
                    response.kpis.sales_return = Convert.ToDecimal(srKpi.cur_sr ?? 0m);
                    response.kpis.yesterday_sales_return = Convert.ToDecimal(srKpi.prev_sr ?? 0m);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] SalesReturn KPI error: {ex.Message}"); }

            try
            {
                var purKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*)::int AS purchase_count,
                        COALESCE(SUM(COALESCE(pm.netamount, 0)), 0)::numeric AS purchases_today
                    FROM public.purchase_master pm
                    WHERE COALESCE(pm.deleted, false) = false
                      AND COALESCE(pm.isdraft, false) = false
                      AND pm.tenantcode = @tenantcode
                      AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @startDt
                      AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) < @endExclDt
                      AND (@wh IS NULL OR pm.warehousecode = @wh)",
                    new { tenantcode, startDt, endExclDt, wh });

                if (purKpi != null)
                {
                    response.kpis.purchase_count = (int)(purKpi.purchase_count ?? 0);
                    response.kpis.purchases_today = Convert.ToDecimal(purKpi.purchases_today ?? 0m);
                }
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] Purchase KPI error: {ex.Message}"); }

            try
            {
                var prKpi = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COUNT(*)::int AS pr_count,
                        COALESCE(SUM(COALESCE(prm.amount, 0) + COALESCE(prm.taxamount, 0)), 0)::numeric AS pr_amt
                    FROM public.purchase_return_master prm
                    WHERE COALESCE(prm.deleted, false) = false
                      AND prm.tenantcode = @tenantcode
                      AND prm.createddate >= @startDt
                      AND prm.createddate < @endExclDt
                      AND (@wh IS NULL OR prm.warehousecode = @wh)",
                    new { tenantcode, startDt, endExclDt, wh });

                if (prKpi != null)
                {
                    response.kpis.purchase_return_count = (int)(prKpi.pr_count ?? 0);
                    response.kpis.purchase_return = Convert.ToDecimal(prKpi.pr_amt ?? 0m);
                    response.stock_alerts.purchase_return_items_count = response.kpis.purchase_return_count;
                }
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] PurchaseReturn KPI error: {ex.Message}"); }

            // 2. Item Master, Stock Alerts, Available Stock & Store-wise Stock Allocation
            try
            {
                int totalItems = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM public.item_master
                    WHERE tenantcode = @tenantcode
                      AND COALESCE(deleted, false) = false
                      AND COALESCE(isactive, true) = true",
                    new { tenantcode });

                response.kpis.total_items_master = totalItems;

                var todayDt = endDo.ToDateTime(TimeOnly.MinValue);
                var nearExpiryDt = todayDt.AddDays(30);

                var stkAgg = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        COALESCE(SUM(COALESCE(sm.closingstock, 0)) FILTER (WHERE COALESCE(sm.closingstock, 0) > 0), 0)::numeric AS avail_units,
                        COUNT(DISTINCT sm.itemcode) FILTER (WHERE COALESCE(sm.closingstock, 0) > 0)::int AS in_stock_items,
                        COUNT(*) FILTER (WHERE COALESCE(sm.closingstock, 0) > 0 AND sm.expirydate IS NOT NULL AND sm.expirydate::date < @todayDt::date)::int AS expired_cnt,
                        COUNT(*) FILTER (WHERE COALESCE(sm.closingstock, 0) > 0 AND sm.expirydate IS NOT NULL AND sm.expirydate::date >= @todayDt::date AND sm.expirydate::date <= @nearExpiryDt::date)::int AS near_exp_cnt,
                        COALESCE(SUM(COALESCE(sm.soldqty, 0)), 0)::numeric AS total_sold,
                        COALESCE(SUM(COALESCE(sm.openingstock, 0) + COALESCE(sm.purchasedqty, 0)), 0)::numeric AS total_handled
                    FROM public.stock_master sm
                    WHERE sm.tenantcode = @tenantcode
                      AND COALESCE(sm.deleted, false) = false
                      AND (@wh IS NULL OR sm.warehousecode = @wh)",
                    new { tenantcode, wh, todayDt, nearExpiryDt });

                if (stkAgg != null)
                {
                    decimal availUnits = Convert.ToDecimal(stkAgg.avail_units ?? 0m);
                    int inStockItems = (int)(stkAgg.in_stock_items ?? 0);
                    int expiredCnt = (int)(stkAgg.expired_cnt ?? 0);
                    int nearExpCnt = (int)(stkAgg.near_exp_cnt ?? 0);
                    decimal totalSold = Convert.ToDecimal(stkAgg.total_sold ?? 0m);
                    decimal totalHandled = Convert.ToDecimal(stkAgg.total_handled ?? 0m);

                    response.kpis.available_stock_units = availUnits;
                    response.kpis.in_stock_percent = totalItems > 0 ? Math.Round((decimal)inStockItems * 100m / totalItems, 1) : 0m;
                    response.kpis.expired_count = expiredCnt;
                    response.kpis.expired_and_near_expiry_count = expiredCnt + nearExpCnt;

                    response.stock_alerts.expired_items_count = expiredCnt;
                    response.stock_alerts.near_expiry_30_days_count = nearExpCnt;
                    response.stock_alerts.stock_turnover_percent = totalHandled > 0 ? Math.Round(totalSold * 100m / totalHandled, 1) : 0m;
                }

                int minStockCnt = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM (
                        SELECT im.itemcode, COALESCE(SUM(COALESCE(sm.closingstock, 0)), 0) AS qty, im.minstock
                        FROM public.item_master im
                        LEFT JOIN public.stock_master sm
                               ON sm.itemcode = im.itemcode
                              AND sm.tenantcode = im.tenantcode
                              AND COALESCE(sm.deleted, false) = false
                              AND (@wh IS NULL OR sm.warehousecode = @wh)
                        WHERE im.tenantcode = @tenantcode
                          AND COALESCE(im.deleted, false) = false
                          AND COALESCE(im.isactive, true) = true
                          AND COALESCE(im.minstock, 0) > 0
                        GROUP BY im.itemcode, im.minstock
                        HAVING COALESCE(SUM(COALESCE(sm.closingstock, 0)), 0) <= im.minstock
                    ) low",
                    new { tenantcode, wh });

                response.stock_alerts.minimum_stock_alert_count = minStockCnt;
                response.stock_alerts.critical_percent = totalItems > 0 ? Math.Round((decimal)minStockCnt * 100m / totalItems, 1) : 0m;

                var storeRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        COALESCE(sm.warehousecode, 0)::bigint AS warehousecode,
                        COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Unassigned Store') AS store_name,
                        COALESCE(SUM(COALESCE(sm.closingstock, 0) * COALESCE(sm.unitcost, 0)), 0)::numeric AS stock_value
                    FROM public.stock_master sm
                    LEFT JOIN public.warehouse_master wm
                           ON wm.warehousecode = sm.warehousecode
                          AND wm.tenantcode = sm.tenantcode
                          AND COALESCE(wm.isdeleted, false) = false
                    WHERE sm.tenantcode = @tenantcode
                      AND COALESCE(sm.deleted, false) = false
                      AND COALESCE(sm.closingstock, 0) > 0
                      AND (@wh IS NULL OR sm.warehousecode = @wh)
                    GROUP BY COALESCE(sm.warehousecode, 0), COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Unassigned Store')
                    ORDER BY stock_value DESC",
                    new { tenantcode, wh })).ToList();

                decimal totalStockVal = storeRows.Sum(r => Convert.ToDecimal(r.stock_value ?? 0m));
                response.store_stock_allocation = storeRows.Select(r =>
                {
                    decimal val = Convert.ToDecimal(r.stock_value ?? 0m);
                    return new InventoryStoreStockAllocationItem
                    {
                        warehousecode = (long)(r.warehousecode ?? 0L),
                        store_name = (string)(r.store_name ?? "Unassigned Store"),
                        stock_value = val,
                        percentage = totalStockVal > 0 ? Math.Round(val * 100m / totalStockVal, 1) : 0m
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] Stock/Alerts error: {ex.Message}"); }

            // 3. Issue & Receive Stock (Ward & Store Transfer)
            try
            {
                var issuedRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        stm.towarehousecode AS warehousecode,
                        COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Ward / Store') AS store_name,
                        COALESCE(SUM(COALESCE(std.transferqty, 0)), 0)::numeric AS units
                    FROM public.stock_transfer_master stm
                    INNER JOIN public.stock_transfer_detail std
                            ON std.transfercode = stm.transfercode AND std.tenantcode = stm.tenantcode
                    LEFT JOIN public.warehouse_master wm
                           ON wm.warehousecode = stm.towarehousecode AND wm.tenantcode = stm.tenantcode
                    WHERE stm.tenantcode = @tenantcode
                      AND stm.transferdate >= @startDt AND stm.transferdate < @endExclDt
                      AND (@wh IS NULL OR stm.fromwarehousecode = @wh OR stm.towarehousecode = @wh)
                    GROUP BY stm.towarehousecode, COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Ward / Store')
                    ORDER BY units DESC",
                    new { tenantcode, startDt, endExclDt, wh })).ToList();

                var receivedRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        stm.towarehousecode AS warehousecode,
                        COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Store') AS store_name,
                        COALESCE(SUM(COALESCE(std.receivedqty, 0)), 0)::numeric AS units
                    FROM public.stock_transfer_master stm
                    INNER JOIN public.stock_transfer_detail std
                            ON std.transfercode = stm.transfercode AND std.tenantcode = stm.tenantcode
                    LEFT JOIN public.warehouse_master wm
                           ON wm.warehousecode = stm.towarehousecode AND wm.tenantcode = stm.tenantcode
                    WHERE stm.tenantcode = @tenantcode
                      AND stm.transferdate >= @startDt AND stm.transferdate < @endExclDt
                      AND (@wh IS NULL OR stm.fromwarehousecode = @wh OR stm.towarehousecode = @wh)
                    GROUP BY stm.towarehousecode, COALESCE(NULLIF(TRIM(wm.warehousename), ''), 'Store')
                    HAVING COALESCE(SUM(COALESCE(std.receivedqty, 0)), 0) > 0
                    ORDER BY units DESC",
                    new { tenantcode, startDt, endExclDt, wh })).ToList();

                int pendingVerification = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*)::int
                    FROM public.stock_transfer_master stm
                    WHERE stm.tenantcode = @tenantcode
                      AND UPPER(COALESCE(stm.status, 'PENDING')) IN ('PENDING', 'DISPATCHED', 'PARTIAL')
                      AND (@wh IS NULL OR stm.fromwarehousecode = @wh OR stm.towarehousecode = @wh)",
                    new { tenantcode, wh });

                var issuedList = issuedRows.Select(r => new InventoryStoreTransferGroup
                {
                    warehousecode = r.warehousecode == null ? null : (long?)Convert.ToInt64(r.warehousecode),
                    store_name = (string)(r.store_name ?? "Ward / Store"),
                    units = Convert.ToDecimal(r.units ?? 0m)
                }).ToList();

                var receivedList = receivedRows.Select(r => new InventoryStoreTransferGroup
                {
                    warehousecode = r.warehousecode == null ? null : (long?)Convert.ToInt64(r.warehousecode),
                    store_name = (string)(r.store_name ?? "Store"),
                    units = Convert.ToDecimal(r.units ?? 0m)
                }).ToList();

                response.issue_receive_stock = new InventoryIssueReceiveSummary
                {
                    issued_total_units = issuedList.Sum(x => x.units),
                    issued_to_wards = issuedList,
                    received_total_units = receivedList.Sum(x => x.units),
                    received_by_stores = receivedList,
                    pending_verification_count = pendingVerification
                };
                response.stock_alerts.today_dispatched_units = response.issue_receive_stock.issued_total_units;
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] Issue/Receive error: {ex.Message}"); }

            // 4. Doctor Consumption (Patient-wise)
            try
            {
                var consRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        COALESCE(NULLIF(TRIM(cm.doctorname), ''), 'Doctor') AS doctor_name,
                        COALESCE(cm.custid, 0)::numeric AS custid,
                        COALESCE(im.itemname, cd.itemcode::text) AS item_name,
                        COALESCE(cd.consumedqty, 0)::numeric AS qty,
                        COALESCE(NULLIF(TRIM(cm.departmentname), ''), NULLIF(TRIM(wm.warehousename), ''), '-') AS ward_or_dept,
                        COALESCE(cd.stockvalue, 0)::numeric AS cost
                    FROM public.consumption_master cm
                    INNER JOIN public.consumption_detail cd
                            ON cd.consumptioncode = cm.consumptioncode AND cd.tenantcode = cm.tenantcode
                    LEFT JOIN public.item_master im
                           ON im.itemcode = cd.itemcode AND im.tenantcode = cm.tenantcode
                    LEFT JOIN public.warehouse_master wm
                           ON wm.warehousecode = cm.roomwarehousecode AND wm.tenantcode = cm.tenantcode
                    WHERE cm.tenantcode = @tenantcode
                      AND COALESCE(cm.deleted, false) = false
                      AND cm.consumptiondate >= @startDt AND cm.consumptiondate < @endExclDt
                      AND (@wh IS NULL OR cm.roomwarehousecode = @wh)
                    ORDER BY cm.consumptiondate DESC, cd.consumptiondetailcode DESC
                    LIMIT 20",
                    new { tenantcode, startDt, endExclDt, wh })).ToList();

                var consNames = await LoadCustomerNamesAsync(consRows.Select(r => (decimal)(r.custid ?? 0m)));
                response.doctor_consumption = consRows.Select(r =>
                {
                    decimal cid = (decimal)(r.custid ?? 0m);
                    return new InventoryDoctorConsumptionItem
                    {
                        doctor_name = (string)(r.doctor_name ?? "Doctor"),
                        patient_name = cid > 0 && consNames.TryGetValue((long)cid, out var nm) ? nm : "-",
                        item_name = (string)(r.item_name ?? ""),
                        qty = Convert.ToDecimal(r.qty ?? 0m),
                        ward_or_dept = (string)(r.ward_or_dept ?? "-"),
                        cost = Convert.ToDecimal(r.cost ?? 0m)
                    };
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] DoctorConsumption error: {ex.Message}"); }

            // 5. Stock Adjustment Log
            try
            {
                var adjRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        COALESCE(im.itemname, sal.itemcode::text) AS item_name,
                        COALESCE(sal.batchno, '-') AS batch_no,
                        COALESCE(sal.adjustedqty, 0)::numeric AS adjusted_qty,
                        COALESCE(sal.adjustmenttype, '') AS adjustment_type,
                        COALESCE(NULLIF(TRIM(sal.adjustmentreason), ''), sal.remarks, '-') AS reason,
                        sal.adjustmentdate AS date_time,
                        CASE WHEN COALESCE(sal.isactive, true) = true THEN 'Approved' ELSE 'Inactive' END AS status
                    FROM public.stock_adjustment_log sal
                    LEFT JOIN public.item_master im
                           ON im.itemcode = sal.itemcode AND im.tenantcode = sal.tenantcode
                    WHERE sal.tenantcode = @tenantcode
                      AND COALESCE(sal.deleted, false) = false
                      AND sal.adjustmentdate >= @startDt AND sal.adjustmentdate < @endExclDt
                      AND (@wh IS NULL OR sal.warehousecode = @wh)
                    ORDER BY sal.adjustmentdate DESC, sal.adjustmentlogcode DESC
                    LIMIT 20",
                    new { tenantcode, startDt, endExclDt, wh })).ToList();

                response.stock_adjustment_log = adjRows.Select(r => new InventoryStockAdjustmentItem
                {
                    item_name = (string)(r.item_name ?? ""),
                    batch_no = (string)(r.batch_no ?? "-"),
                    adjusted_qty = Convert.ToDecimal(r.adjusted_qty ?? 0m),
                    adjustment_type = (string)(r.adjustment_type ?? ""),
                    reason = (string)(r.reason ?? "-"),
                    date_time = (DateTime)r.date_time,
                    status = (string)(r.status ?? "Approved")
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] StockAdjustment error: {ex.Message}"); }

            // 6. Purchase Orders Pending vs Completed
            try
            {
                var poRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        po.ordercode,
                        COALESCE(po.orderno, '') AS orderno,
                        COALESCE(vm.vendorname, 'Vendor') AS vendor_name,
                        po.orderdate AS order_date,
                        COALESCE(po.grandtotal, 0)::numeric AS total_value,
                        COALESCE(po.status, 'PENDING') AS status,
                        CASE
                            WHEN UPPER(COALESCE(po.status, 'PENDING')) IN ('COMPLETED', 'CLOSED', 'CONVERTED', 'CANCELLED') THEN 0
                            ELSE GREATEST(0, (CURRENT_DATE - po.orderdate::date))::int
                        END AS overdue_days
                    FROM public.purchase_order_master po
                    LEFT JOIN public.vendor_master vm
                           ON vm.vendorcode = po.vendorcode AND vm.tenantcode = po.tenantcode
                    WHERE po.tenantcode = @tenantcode
                      AND COALESCE(po.deleted, false) = false
                    ORDER BY overdue_days DESC, po.orderdate DESC
                    LIMIT 20",
                    new { tenantcode })).ToList();

                response.purchase_orders = poRows.Select(r => new InventoryPurchaseOrderItem
                {
                    ordercode = (long)(r.ordercode ?? 0L),
                    orderno = (string)(r.orderno ?? ""),
                    vendor_name = (string)(r.vendor_name ?? "Vendor"),
                    order_date = (DateTime)r.order_date,
                    total_value = Convert.ToDecimal(r.total_value ?? 0m),
                    status = (string)(r.status ?? "PENDING"),
                    overdue_days = (int)(r.overdue_days ?? 0)
                }).ToList();
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] PurchaseOrders error: {ex.Message}"); }

            // 7. Sales vs Purchases & Returns Trend (4 weeks ending on endDo)
            try
            {
                var trendEnd = endExclDt;
                var trendStart = trendEnd.AddDays(-28);

                var trendRows = (await db.QueryAsync<dynamic>(@"
                    SELECT
                        LEAST(3, GREATEST(0, FLOOR(EXTRACT(EPOCH FROM ((@trendEnd - dt) - interval '1 second')) / (7 * 86400))::int)) AS rev_week,
                        COALESCE(SUM(sales), 0)::numeric AS sales,
                        COALESCE(SUM(purchases), 0)::numeric AS purchases,
                        COALESCE(SUM(returns), 0)::numeric AS returns
                    FROM (
                        SELECT COALESCE(billdate, createddate) AS dt, COALESCE(netamount, 0) AS sales, 0::numeric AS purchases, 0::numeric AS returns
                        FROM public.sales_master
                        WHERE COALESCE(deleted, false) = false AND tenantcode = @tenantcode
                          AND COALESCE(billdate, createddate) >= @trendStart AND COALESCE(billdate, createddate) < @trendEnd
                          AND (@wh IS NULL OR warehousecode = @wh)
                        UNION ALL
                        SELECT COALESCE(billdate, invoicedate, createddate) AS dt, 0::numeric AS sales, COALESCE(netamount, 0) AS purchases, 0::numeric AS returns
                        FROM public.purchase_master
                        WHERE COALESCE(deleted, false) = false AND COALESCE(isdraft, false) = false AND tenantcode = @tenantcode
                          AND COALESCE(billdate, invoicedate, createddate) >= @trendStart AND COALESCE(billdate, invoicedate, createddate) < @trendEnd
                          AND (@wh IS NULL OR warehousecode = @wh)
                        UNION ALL
                        SELECT createddate AS dt, 0::numeric AS sales, 0::numeric AS purchases, COALESCE(amount, 0) AS returns
                        FROM public.sales_return_master
                        WHERE COALESCE(deleted, false) = false AND tenantcode = @tenantcode
                          AND createddate >= @trendStart AND createddate < @trendEnd
                          AND (@wh IS NULL OR warehousecode = @wh)
                    ) t
                    GROUP BY rev_week",
                    new { tenantcode, wh, trendStart, trendEnd })).ToList();

                var weekMap = trendRows.ToDictionary(r => (int)(r.rev_week ?? 0), r => r);
                for (int w = 1; w <= 4; w++)
                {
                    int rev = 4 - w;
                    weekMap.TryGetValue(rev, out var row);
                    response.sales_purchase_return_trend.Add(new InventoryWeeklyTrendItem
                    {
                        label = $"Week {w}",
                        sales = row != null ? Convert.ToDecimal(row.sales ?? 0m) : 0m,
                        purchases = row != null ? Convert.ToDecimal(row.purchases ?? 0m) : 0m,
                        returns = row != null ? Convert.ToDecimal(row.returns ?? 0m) : 0m
                    });
                }
            }
            catch (Exception ex) { Console.WriteLine($"[InventoryDashboard] Trend error: {ex.Message}"); }

            return response;
        }
    }
}
