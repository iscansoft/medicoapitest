using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Dapper.Contrib.Extensions;
using medico_backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace medico_backend.Class
{
    // Estimates only. Never writes to bill, receipt, advance or unbilled tables.
    public class HmsEstimateClass
    {
        private readonly string _conn;
        private readonly HmsBillingClass _billingCls;
        private readonly ILogger<HmsEstimateClass> _logger;
        private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

        public HmsEstimateClass(IConfiguration cfg, HmsBillingClass billingCls, ILogger<HmsEstimateClass> logger)
        {
            _conn = cfg.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Database connection string 'conn' not found.");
            _billingCls = billingCls;
            _logger = logger;
        }

        private IDbConnection GetConnection() => new NpgsqlConnection(_conn);

        private static string ClientRequestId(long estimateid) => $"EST-{estimateid}";

        // ── 1. CREATE / UPDATE ──────────────────────────────────────────────
        public async Task<(string status, HmsEstimateMaster? data)> SaveEstimate(SaveHmsEstimateRequest req, string tenantCode)
        {
            var error = Validate(req);
            if (error != null) return (error, null);

            long id;
            using (var db = GetConnection())
            {
                db.Open();
                using var tx = db.BeginTransaction();
                try
                {
                    var now = DateTime.UtcNow;

                    if (req.ip_id.HasValue)
                    {
                        // The admission must belong to this tenant and this patient
                        var ipCustid = await db.QueryFirstOrDefaultAsync<decimal?>(
                            @"SELECT custid::numeric FROM ip_registration
                               WHERE ip_id = @ip_id AND tenant_code = @tenantCode
                                 AND COALESCE(isdeleted, false) = false",
                            new { req.ip_id, tenantCode }, tx);

                        if (ipCustid == null) return ("IP admission not found.", null);
                        if (req.custid.HasValue && req.custid != ipCustid)
                            return ("Patient does not match the IP admission.", null);
                        req.custid = ipCustid;
                    }

                    var unbilledRefIds = req.items
                        .Where(x => !string.IsNullOrWhiteSpace(x.item_ref_id))
                        .Select(x => x.item_ref_id!.Trim())
                        .Distinct()
                        .ToArray();

                    if (unbilledRefIds.Length > 0)
                    {
                        var alreadyUsed = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                            SELECT d.item_ref_id, m.estimatesnoprint
                            FROM estimate_bill_details d
                            INNER JOIN estimate_bill_master m
                                    ON m.estimateid = d.estimateid
                                   AND m.tenant_code = d.tenant_code
                            WHERE d.tenant_code = @tenantCode
                              AND d.deleted = false
                              AND m.deleted = false
                              AND m.status <> 'CANCELLED'
                              AND (@currentEstimateId::bigint IS NULL OR m.estimateid <> @currentEstimateId::bigint)
                              AND d.item_ref_id = ANY(@unbilledRefIds)
                              AND EXISTS (
                                  SELECT 1 FROM unbilledcharges u
                                  WHERE u.unbilledid = d.item_ref_id
                                    AND u.tenant_code = d.tenant_code
                              )
                            LIMIT 1;",
                            new
                            {
                                tenantCode,
                                currentEstimateId = req.estimateid,
                                unbilledRefIds
                            }, tx);

                        if (alreadyUsed != null)
                        {
                            return ($"Unbilled id '{alreadyUsed.item_ref_id}' is already used in estimate {alreadyUsed.estimatesnoprint}.", null);
                        }
                    }

                    HmsEstimateMaster m;
                    if (req.estimateid.HasValue)
                    {
                        var existing = await db.QueryFirstOrDefaultAsync<HmsEstimateMaster>(
                            @"SELECT * FROM estimate_bill_master
                               WHERE estimateid = @id AND tenant_code = @tenantCode AND deleted = false
                               FOR UPDATE",
                            new { id = req.estimateid.Value, tenantCode }, tx);

                        if (existing == null) return ("Estimate not found.", null);
                        if (existing.status != "ACTIVE") return ($"A {existing.status.ToLower()} estimate cannot be edited.", null);
                        m = existing;
                    }
                    else
                    {
                        // Own number series, so real bill numbers are never consumed
                        var local = TimeZoneInfo.ConvertTimeFromUtc(now, Tz);
                        int fy = local.Month >= 4 ? local.Year : local.Year - 1;

                        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))",
                            new { k = $"estimate|{tenantCode}|{fy}" }, tx);

                        int sno = await db.ExecuteScalarAsync<int>(
                            @"SELECT COALESCE(MAX(estimatesno), 0) + 1 FROM estimate_bill_master
                               WHERE tenant_code = @tenantCode AND finyear = @fy",
                            new { tenantCode, fy }, tx);

                        m = new HmsEstimateMaster
                        {
                            estimatesno = sno,
                            finyear = fy,
                            estimatesnoprint = $"EST/{sno:D4}/{fy % 100:D2}-{(fy + 1) % 100:D2}",
                            estimatedate = now,
                            status = "ACTIVE",
                            usercode = req.usercode,
                            computercode = req.computercode,
                            entereddate = now,
                            tenant_code = tenantCode
                        };
                    }

                    // Same header arithmetic as actual billing
                    double gross = req.items.Sum(x => x.amount ?? 0);
                    double itemDiscount = req.items.Sum(x => x.discount ?? 0);
                    double discount = (req.discountamount ?? 0) + (req.specialdiscount ?? 0) + (req.ourdiscount ?? 0);

                    m.custid = req.custid;
                    m.ip_id = req.ip_id;
                    m.name = req.patient_name!.Trim();
                    m.gender = req.gender;
                    m.ageyears = req.ageyears;
                    m.mobileno = req.mobileno;
                    m.dcode = req.dcode;
                    m.validupto = now.AddDays(req.validdays);
                    m.requestamount = gross;
                    m.discountper = req.discountper ?? 0;
                    m.discountamount = req.discountamount ?? 0;
                    m.specialdiscount = req.specialdiscount ?? 0;
                    m.ourdispercentage = req.ourdispercentage ?? 0;
                    m.ourdiscount = req.ourdiscount ?? 0;
                    m.referral_concession_reason = req.referral_concession_reason?.Trim();
                    m.totalamount = Math.Max(gross - discount - itemDiscount, 0);
                    m.remarks = req.remarks;
                    m.enteredbhcode = req.enteredbhcode;
                    m.ibsdate = now;

                    if (req.estimateid.HasValue)
                    {
                        await db.UpdateAsync(m, tx);
                        await db.ExecuteAsync(
                            @"UPDATE estimate_bill_details SET deleted = true, ibsdate = @now
                               WHERE estimateid = @estimateid AND tenant_code = @tenantCode AND deleted = false",
                            new { now, m.estimateid, tenantCode }, tx);
                    }
                    else
                    {
                        m.estimateid = await db.InsertAsync(m, tx);
                    }
                    id = m.estimateid;

                    int line = 1;
                    foreach (var x in req.items)
                    {
                        double net = (x.amount ?? 0) - (x.discount ?? 0);
                        await db.InsertAsync(new HmsEstimateDetail
                        {
                            estimateid = id,
                            testsno = line++,
                            tcode = x.tcode,
                            item_ref_id = x.item_ref_id,
                            chargetype = x.charge_type,
                            item_name = x.item_name,
                            qty = x.qty,
                            testrate = x.unit_rate,
                            testamount = x.amount,
                            discount = x.discount,
                            discountper = x.discount_per,
                            newamount = net,
                            gstper = x.gst_per,
                            gstamount = net * ((x.gst_per ?? 0) / 100.0),
                            ttid = x.ttid,
                            usercode = req.usercode,
                            computercode = req.computercode,
                            entereddate = now,
                            ibsdate = now,
                            tenant_code = tenantCode
                        }, tx);
                    }

                    tx.Commit();
                }
                catch (Exception ex)
                {
                    tx.Rollback();
                    _logger.LogError(ex, "SaveEstimate failed for tenant {tenant}", tenantCode);
                    return ("Estimate could not be saved.", null);
                }
            }

            var saved = await GetEstimate(id, tenantCode);
            if (saved != null)
            {
                await WriteEstimateLogAsync(
                    saved.estimateid,
                    saved.estimatesnoprint,
                    req.estimateid.HasValue ? "UPDATED" : "CREATED",
                    req.estimateid.HasValue ? "ACTIVE" : null,
                    saved.status,
                    null,
                    saved.totalamount,
                    req.remarks,
                    req.usercode,
                    tenantCode);
            }

            return ("SUCCESS", saved);
        }

        // ── 2. READ ─────────────────────────────────────────────────────────
        public async Task<HmsEstimateMaster?> GetEstimate(long estimateid, string tenantCode)
        {
            using var db = GetConnection();
            var m = await db.QueryFirstOrDefaultAsync<HmsEstimateMaster>(
                @"SELECT * FROM estimate_bill_master
                   WHERE estimateid = @estimateid AND tenant_code = @tenantCode AND deleted = false",
                new { estimateid, tenantCode });
            if (m == null) return null;

            m.items = (await db.QueryAsync<HmsEstimateDetail>(
                @"SELECT * FROM estimate_bill_details
                   WHERE estimateid = @estimateid AND tenant_code = @tenantCode AND deleted = false
                   ORDER BY testsno",
                new { estimateid, tenantCode })).ToList();

            // Read-only view of the existing IP advance (same balance rule as billing)
            if (m.custid.HasValue)
            {
                m.available_advance = await db.ExecuteScalarAsync<double>(
                    @"SELECT COALESCE(SUM(GREATEST(ra.receiptamount::float8 - COALESCE((
                                 SELECT SUM(u.receiptamount::float8) FROM receipt_advances u
                                  WHERE u.receiptguid = ra.receiptguid AND u.requestguid IS NOT NULL
                                    AND COALESCE(u.deleted, false) = false), 0), 0)), 0)::float8
                        FROM receipt_advances ra
                        JOIN receipt_master rm ON rm.receiptguid = ra.receiptguid
                       WHERE rm.custid = @custid AND rm.tenant_code = @tenantCode
                         AND rm.receipttype = 'ADVANCE'
                         AND COALESCE(rm.isdeleted, false) = false
                         AND COALESCE(ra.deleted, false) = false
                         AND ra.requestguid IS NULL",
                    new { custid = (int)m.custid.Value, tenantCode });
            }

            m.balance_payable = Math.Max(m.totalamount - m.available_advance, 0);
            m.is_expired = m.status == "ACTIVE" && m.validupto < DateTime.UtcNow;
            return m;
        }

        public async Task<(List<HmsEstimateMaster> data, int totalCount)> ListEstimates(
            HmsEstimateFilterRequest f, string tenantCode)
        {
            using var db = GetConnection();
            var p = new DynamicParameters();
            p.Add("t", tenantCode);
            var where = "WHERE tenant_code = @t AND deleted = false";

            DateTime ToUtc(DateTime d) => TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(d.Date, DateTimeKind.Unspecified), Tz);

            if (f.ip_id.HasValue) { where += " AND ip_id = @ip_id"; p.Add("ip_id", f.ip_id); }
            if (f.custid.HasValue) { where += " AND custid = @custid"; p.Add("custid", f.custid); }
            if (!string.IsNullOrWhiteSpace(f.status)) { where += " AND status = @status"; p.Add("status", f.status.ToUpper()); }
            if (f.fromdate.HasValue) { where += " AND estimatedate >= @from"; p.Add("from", ToUtc(f.fromdate.Value)); }
            if (f.todate.HasValue) { where += " AND estimatedate < @to"; p.Add("to", ToUtc(f.todate.Value.AddDays(1))); }
            if (!string.IsNullOrWhiteSpace(f.search))
            {
                where += " AND (name ILIKE @s OR estimatesnoprint ILIKE @s OR mobileno ILIKE @s)";
                p.Add("s", $"%{f.search.Trim()}%");
            }

            int total = await db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM estimate_bill_master {where}", p);

            p.Add("limit", f.pagesize);
            p.Add("offset", (Math.Max(f.page, 1) - 1) * f.pagesize);
            var rows = (await db.QueryAsync<HmsEstimateMaster>(
                $"SELECT * FROM estimate_bill_master {where} ORDER BY estimatedate DESC LIMIT @limit OFFSET @offset", p)).ToList();

            foreach (var r in rows)
                r.is_expired = r.status == "ACTIVE" && r.validupto < DateTime.UtcNow;

            return (rows, total);
        }

        // ── 3. CANCEL ───────────────────────────────────────────────────────
        public async Task<string> CancelEstimate(CancelHmsEstimateRequest req, string tenantCode)
        {
            using var db = GetConnection();
            int rows = await db.ExecuteAsync(
                @"UPDATE estimate_bill_master
                     SET status = 'CANCELLED', cancel_reason = @reason,
                         usercode = COALESCE(@usercode, usercode), ibsdate = @now
                   WHERE estimateid = @estimateid AND tenant_code = @tenantCode
                     AND deleted = false AND status = 'ACTIVE'",
                new { req.reason, req.usercode, now = DateTime.UtcNow, req.estimateid, tenantCode });

            if (rows == 1)
            {
                await WriteEstimateLogAsync(
                    req.estimateid,
                    null,
                    "CANCELLED",
                    "ACTIVE",
                    "CANCELLED",
                    null,
                    null,
                    req.reason,
                    req.usercode,
                    tenantCode);
                return "SUCCESS";
            }

            return "Only an active estimate can be cancelled.";
        }

        // ── 4. CONVERT (through the existing save-bill API) ─────────────────
        public async Task<(string status, CreateHmsBillRequest? data)> GetBillPayload(long estimateid, string tenantCode)
        {
            var e = await GetEstimate(estimateid, tenantCode);
            if (e == null) return ("Estimate not found.", null);
            if (e.status == "CANCELLED") return ("Cancelled estimate cannot be billed.", null);

            var refIds = e.items
                .Where(x => !string.IsNullOrWhiteSpace(x.item_ref_id))
                .Select(x => x.item_ref_id!.Trim())
                .Distinct()
                .ToArray();

            List<string> unbilledIds = new();
            if (refIds.Length > 0)
            {
                using var db = GetConnection();
                unbilledIds = (await db.QueryAsync<string>(
                    @"SELECT unbilledid
                        FROM unbilledcharges
                       WHERE unbilledid = ANY(@refIds)
                         AND tenant_code = @tenantCode
                         AND COALESCE(billedstatus, false) = false",
                    new { refIds, tenantCode })).ToList();
            }

            return ("SUCCESS", new CreateHmsBillRequest
            {
                client_request_id = ClientRequestId(e.estimateid),   // billing blocks a second bill for this id
                op_id = null,
                ip_id = e.ip_id,
                custid = e.custid,
                patient_name = e.name,
                gender = e.gender,
                ageyears = e.ageyears,
                mobileno = e.mobileno,
                dcode = e.dcode,
                discountper = e.discountper,
                discountamount = e.discountamount,
                specialdiscount = e.specialdiscount,
                ourdispercentage = e.ourdispercentage,
                ourdiscount = e.ourdiscount,
                referral_concession_reason = e.referral_concession_reason,
                paidamount = 0,
                unbilled_charge_ids = unbilledIds,
                items = e.items.Select(x => new HmsBillLineItemDto
                {
                    sno = x.testsno,
                    charge_type = x.chargetype ?? "INVESTIGATION",
                    item_name = x.item_name,
                    tcode = x.tcode,
                    item_ref_id = x.item_ref_id,
                    unit_rate = x.testrate,
                    amount = x.testamount,
                    qty = x.qty,
                    discount = x.discount,
                    discount_per = x.discountper,
                    gst_per = x.gstper,
                    ttid = x.ttid
                }).ToList()
            });
        }

        public async Task<(string status, HmsBillResponse? bill)> MarkConverted(ConvertHmsEstimateRequest req, string tenantCode)
        {
            if (req == null || req.estimateid <= 0)
                return ("Valid estimateid is required.", null);

            HmsBillResponse? createdBill = null;

            if (string.IsNullOrWhiteSpace(req.requestguid))
            {
                if (!req.enteredbhcode.HasValue || req.enteredbhcode.Value <= 0)
                    return ("enteredbhcode (branch code) is required.", null);
                if (!req.cntcode.HasValue || req.cntcode.Value <= 0)
                    return ("cntcode (counter code) is required.", null);

                var (payloadStatus, billPayload) = await GetBillPayload(req.estimateid, tenantCode);
                if (payloadStatus != "SUCCESS" || billPayload == null)
                    return (payloadStatus, null);

                billPayload.enteredbhcode = req.enteredbhcode;
                billPayload.cntcode = req.cntcode;
                billPayload.usercode = req.usercode;
                billPayload.paidamount = req.paidamount ?? 0;
                billPayload.collection_type = string.IsNullOrWhiteSpace(req.collection_type) ? "CASH" : req.collection_type;
                billPayload.iscashbill = req.iscashbill ?? true;
                billPayload.iscreditbill = req.iscreditbill ?? false;
                if (req.unbilled_charge_ids != null && req.unbilled_charge_ids.Count > 0)
                {
                    billPayload.unbilled_charge_ids = (billPayload.unbilled_charge_ids ?? new List<string>())
                        .Concat(req.unbilled_charge_ids.Where(id => !string.IsNullOrWhiteSpace(id)))
                        .Distinct()
                        .ToList();
                }

                var (saveStatus, billData) = await _billingCls.SaveBill(billPayload, tenantCode);
                if (!string.Equals(saveStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase) || billData == null)
                    return (saveStatus, null);

                createdBill = billData;
                req.requestguid = billData.requestguid ?? string.Empty;
            }

            using var db = GetConnection();

            // The bill must exist for this tenant and must have been raised from this estimate
            int rows = await db.ExecuteAsync(
                @"UPDATE estimate_bill_master e
                     SET status = 'CONVERTED', requestguid = @requestguid,
                         usercode = COALESCE(@usercode, e.usercode), ibsdate = @now
                   WHERE e.estimateid = @estimateid AND e.tenant_code = @tenantCode
                     AND e.deleted = false AND e.status <> 'CANCELLED'
                     AND EXISTS (SELECT 1 FROM lab_request_master l
                                  WHERE l.requestguid = @requestguid AND l.tenant_code = @tenantCode
                                    AND l.card_refno = @ref
                                    AND COALESCE(l.isdeleted, false) = false)",
                new
                {
                    req.requestguid,
                    req.usercode,
                    now = DateTime.UtcNow,
                    req.estimateid,
                    tenantCode,
                    @ref = ClientRequestId(req.estimateid)
                });

            if (rows == 1)
            {
                await WriteEstimateLogAsync(
                    req.estimateid,
                    null,
                    "CONVERTED",
                    "ACTIVE",
                    "CONVERTED",
                    req.requestguid,
                    createdBill?.net_amount,
                    null,
                    req.usercode,
                    tenantCode);
                return ("SUCCESS", createdBill);
            }

            return ("No matching bill found for this estimate.", null);
        }

        private static async Task EnsureEstimateLogTableAsync(IDbConnection db)
        {
            await db.ExecuteAsync(@"
                CREATE TABLE IF NOT EXISTS estimate_bill_log (
                    logid BIGSERIAL PRIMARY KEY,
                    estimateid BIGINT NOT NULL,
                    estimatesnoprint VARCHAR(50),
                    action VARCHAR(30) NOT NULL,
                    old_status VARCHAR(30),
                    new_status VARCHAR(30),
                    requestguid VARCHAR(100),
                    totalamount DOUBLE PRECISION,
                    remarks TEXT,
                    usercode INT,
                    tenant_code VARCHAR(50) NOT NULL,
                    logged_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
                );
                CREATE INDEX IF NOT EXISTS idx_estimate_bill_log_est_tenant
                    ON estimate_bill_log (tenant_code, estimateid, logged_at DESC);");
        }

        private async Task WriteEstimateLogAsync(
            long estimateid,
            string? estimatesnoprint,
            string action,
            string? oldStatus,
            string? newStatus,
            string? requestguid,
            double? totalamount,
            string? remarks,
            int? usercode,
            string tenantCode)
        {
            try
            {
                using var db = GetConnection();
                await EnsureEstimateLogTableAsync(db);

                if (string.IsNullOrWhiteSpace(estimatesnoprint))
                {
                    estimatesnoprint = await db.QueryFirstOrDefaultAsync<string?>(
                        @"SELECT estimatesnoprint FROM estimate_bill_master
                           WHERE estimateid = @estimateid AND tenant_code = @tenantCode
                           LIMIT 1",
                        new { estimateid, tenantCode });
                }

                await db.ExecuteAsync(@"
                    INSERT INTO estimate_bill_log
                        (estimateid, estimatesnoprint, action, old_status, new_status, requestguid, totalamount, remarks, usercode, tenant_code, logged_at)
                    VALUES
                        (@estimateid, @estimatesnoprint, @action, @oldStatus, @newStatus, @requestguid, @totalamount, @remarks, @usercode, @tenantCode, @now);",
                    new
                    {
                        estimateid,
                        estimatesnoprint,
                        action,
                        oldStatus,
                        newStatus,
                        requestguid,
                        totalamount,
                        remarks,
                        usercode,
                        tenantCode,
                        now = DateTime.UtcNow
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write estimate log for estimateid={estimateid}", estimateid);
            }
        }

        public async Task<List<HmsEstimateLogRow>> GetEstimateLogs(
            string tenantCode,
            long? estimateid = null,
            string? action = null,
            DateTime? from_date = null,
            DateTime? to_date = null)
        {
            using var db = GetConnection();
            await EnsureEstimateLogTableAsync(db);

            DateTime? fromUtc = from_date.HasValue
                ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(from_date.Value.Date, DateTimeKind.Unspecified), Tz)
                : null;
            DateTime? toUtcExcl = to_date.HasValue
                ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(to_date.Value.Date.AddDays(1), DateTimeKind.Unspecified), Tz)
                : null;
            string? act = string.IsNullOrWhiteSpace(action) ? null : action.Trim().ToUpperInvariant();

            var rows = await db.QueryAsync<HmsEstimateLogRow>(@"
                SELECT logid, estimateid, estimatesnoprint, action, old_status, new_status,
                       requestguid, totalamount, remarks, usercode, tenant_code, logged_at
                FROM estimate_bill_log
                WHERE tenant_code = @tenantCode
                  AND (@estimateid::bigint IS NULL OR estimateid = @estimateid::bigint)
                  AND (@act::text IS NULL OR action = @act::text)
                  AND (@fromUtc::timestamptz IS NULL OR logged_at >= @fromUtc::timestamptz)
                  AND (@toUtcExcl::timestamptz IS NULL OR logged_at < @toUtcExcl::timestamptz)
                ORDER BY logged_at DESC, logid DESC;",
                new { tenantCode, estimateid, act, fromUtc, toUtcExcl });

            return rows.ToList();
        }

        private static string? Validate(SaveHmsEstimateRequest r)
        {
            if (string.IsNullOrWhiteSpace(r.patient_name)) return "Patient name is required.";
            if (r.items == null || r.items.Count == 0) return "At least one line item is required.";
            if (r.items.Any(x => string.IsNullOrWhiteSpace(x.item_name) && !x.tcode.HasValue))
                return "Each item must have either item_name or tcode.";
            if (r.items.Any(x => (x.amount ?? 0) < 0)) return "Item amount cannot be negative.";
            if (r.validdays < 1) return "validdays must be at least 1.";
            if (((r.ourdiscount ?? 0) > 0 || (r.ourdispercentage ?? 0) > 0)
                && string.IsNullOrWhiteSpace(r.referral_concession_reason))
                return "Referral concession reason is required.";
            return null;
        }
    }
}