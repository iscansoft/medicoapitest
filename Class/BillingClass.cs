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
    public class HmsBillingClass
    {
        private readonly string _conn;
        private readonly string _custConn;
        private readonly string? _inventoryConn;
        private readonly ILogger<HmsBillingClass> _logger;
        private readonly UnbilledChargesClass _unbilledCls;   // ADD
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _hasSalesMasterCache = new();

        public HmsBillingClass(IConfiguration cfg, ILogger<HmsBillingClass> logger, UnbilledChargesClass unbilledCls)
        {
            _conn = cfg.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Database connection string 'conn' not found.");
            var env = cfg["Environment"] ?? "live";
            _custConn = cfg[$"Environments:{env}:ConnectionStrings:cust_conn"] ?? cfg.GetConnectionString("cust_conn")!;
            _logger = logger;
            _unbilledCls = unbilledCls;
            _inventoryConn = cfg.GetConnectionString("inventory_conn");
        }

        private IDbConnection GetConnection() => new NpgsqlConnection(_conn);

        // ════════════════════════════════════════════════════════════════════════
        //  1. SAVE / CREATE / UPDATE BILLS
        // ════════════════════════════════════════════════════════════════════════

        public async Task<(string status, HmsBillResponse? data)> SaveBill(CreateHmsBillRequest req, string tenantCode)
        {
            var validationErr = ValidateBillRequest(req);
            if (validationErr != null) return (validationErr, null);

            return string.IsNullOrEmpty(req.requestguid)
                ? await CreateBill(req, tenantCode)
                : await UpdateBill(req.requestguid, req, tenantCode);
        }

        private async Task<(string status, HmsBillResponse? data)> CreateBill(CreateHmsBillRequest req, string tenantCode)
        {
            _logger.LogInformation(">>>>>> RESOLVED TENANT CODE: [{tenant}]", tenantCode);
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            string requestGuid;

            try
            {
                // Verify/Retrieve Active Counter Timing
                var currentShift = await db.QueryFirstOrDefaultAsync<HmsCounterTiming>(
                    @"SELECT * FROM counter_timing 
              WHERE bhcode = @bhcode AND cntcode = @cntcode AND todate IS NULL
                AND (planned_to IS NULL OR planned_to > @now)
                AND tenant_code = @tenantCode 
              LIMIT 1", new { bhcode = req.enteredbhcode, cntcode = req.cntcode, tenantCode, now = DateTime.UtcNow }, tx);

                if (currentShift == null)
                    return ("Selected billing counter shift session is not open.", null);

                // Advisory lock per tenant + patient/visit to prevent concurrent duplicate bill generation
                string lockKey = $"bill|{tenantCode}|{req.op_id}|{req.ip_id}|{req.custid}";
                await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", new { k = lockKey }, tx);

                double lineGrossTotal = req.items.Sum(x => (x.amount ?? 0));
                double aggregateDiscount = (req.discountamount ?? 0) + (req.specialdiscount ?? 0) + (req.ourdiscount ?? 0);
                double calculativeNetAmount = lineGrossTotal - aggregateDiscount;
                if (calculativeNetAmount < 0) calculativeNetAmount = 0;

                // Duplicate Check BEFORE GetNextNumber so no bill sequence is consumed on double-click
                var duplicateBillGuid = await db.QueryFirstOrDefaultAsync<string>(@"
                    SELECT requestguid 
                    FROM lab_request_master 
                    WHERE tenant_code = @tenantCode 
                      AND isdeleted = false AND deleted = false
                      AND (
                            (@clientReqId IS NOT NULL AND card_refno = @clientReqId)
                            OR
                            (@clientReqId IS NULL 
                             AND custid = @custid 
                             AND COALESCE(opvisitid, '') = COALESCE(@op_id, '')
                             AND ABS(requestamount - @grossAmt) < 0.01 
                             AND ABS(totalamount - @netAmt) < 0.01
                             AND requestdatetime >= @duplicateWindow)
                          )
                    LIMIT 1",
                    new
                    {
                        tenantCode,
                        clientReqId = string.IsNullOrWhiteSpace(req.client_request_id) ? null : req.client_request_id.Trim(),
                        custid = req.custid,
                        op_id = req.op_id,
                        grossAmt = lineGrossTotal,
                        netAmt = calculativeNetAmount,
                        duplicateWindow = DateTime.UtcNow.AddSeconds(-10)
                    }, tx);

                if (!string.IsNullOrEmpty(duplicateBillGuid))
                {
                    tx.Rollback();
                    _logger.LogInformation("Duplicate bill detected for patient {custid} (guid: {guid}, client_request_id: {reqId}). Returning existing bill idempotently.", req.custid, duplicateBillGuid, req.client_request_id);
                    try
                    {
                        var existingBill = await FetchBillRecordByGuid(duplicateBillGuid, tenantCode);
                        return ("SUCCESS", existingBill);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Duplicate bill {guid} detected but FetchBillRecordByGuid failed.", duplicateBillGuid);
                        return ("SUCCESS_FETCH_FAILED", null);
                    }
                }

                bool advanceOnly = string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase);
                double realPaid = advanceOnly ? 0 : (req.paidamount ?? 0) - (req.advanceamount ?? 0);

                var cPay = await ResolveBillPaymodes(
                    db, tx, tenantCode,
                    req.pmc1, req.pmc2, req.pmc3,
                    req.pmc1_amount, req.pmc2_amount, req.pmc3_amount,
                    req.pmcode, req.collection_type, realPaid);
                if (cPay.error != null) { tx.Rollback(); return (cPay.error, null); }
                var codes = cPay.codes;
                decimal? resolvedPmcode = cPay.singlePmcode;

                // Generate Bill sequence and barcode numbers (as per LIMS backend sequence engine)
                var billNumInfo = await GetNextNumber(db, tx, tenantCode, req.enteredbhcode, req.cntcode, DateTime.UtcNow, isSampleNo: true);

                requestGuid = Guid.NewGuid().ToString();

                var masterRecord = new HmsLabRequestMaster
                {
                    requestguid = requestGuid,
                    requestsno = billNumInfo.sno,
                    requestsnoprint = billNumInfo.snoprint,
                    requestbarcode = billNumInfo.barcode,
                    requestconvertedbarcode = billNumInfo.barcode,
                    requestdatetime = DateTime.UtcNow,
                    requesteddatetime = DateTime.UtcNow,
                    entereddate = DateTime.UtcNow,
                    ibsdate = DateTime.UtcNow,
                    bncode = billNumInfo.used_bncode,
                    cntcode = req.cntcode,
                    cnttid = currentShift.cnttid,
                    custid = req.custid,
                    name = req.patient_name,
                    gender = req.gender,
                    dateofbirth = req.dateofbirth,
                    ageyears = req.ageyears,
                    agemonths = req.agemonths,
                    agedays = req.agedays,
                    mobileno = req.mobileno,
                    address = req.address,
                    areacode = req.areacode,
                    dcode = req.dcode,
                    consultantdcode = req.consultantdcode,
                    ftcode = req.ftcode,
                    pmcode = resolvedPmcode,
                    ctcode = req.ctcode,
                    ricode = req.ricode,
                    requestamount = lineGrossTotal,
                    discountper = req.discountper,
                    discountamount = req.discountamount,
                    specialdiscount = req.specialdiscount,
                    ourdispercentage = req.ourdispercentage,
                    ourdiscount = req.ourdiscount,
                    referral_concession_reason = ((req.ourdiscount ?? 0) > 0 || (req.ourdispercentage ?? 0) > 0)
                        ? req.referral_concession_reason?.Trim() : null,
                    totalamount = calculativeNetAmount,
                    paidamount = req.paidamount ?? 0,
                    paidviareceipt = 0,
                    pmc1 = codes[0],
                    pmc2 = codes[1],
                    pmc3 = codes[2],
                    pmc1_amount = req.pmc1_amount ?? 0,
                    pmc2_amount = req.pmc2_amount ?? 0,
                    pmc3_amount = req.pmc3_amount ?? 0,
                    iscashbill = req.iscashbill,
                    iscreditbill = req.iscreditbill,
                    isinvestigation = true,
                    requeststatus = true,
                    resultstatus = false,
                    deleted = false,
                    isdeleted = false,
                    isverified = false,
                    isinsurancepatient = req.isinsurancepatient,
                    policyno = req.policyno,
                    authorisationno = req.authorisationno,
                    concessionreason = req.concessionreason,
                    card_refno = !string.IsNullOrWhiteSpace(req.client_request_id) ? req.client_request_id : req.card_refno,
                    bank_app = req.bank_app,
                    bill_category = "HMS",
                    sheet_id = req.sheet_id,
                    opvisitid = req.op_id,
                    ip_id = req.ip_id,
                    enteredbhcode = req.enteredbhcode,
                    usercode = req.usercode,
                    computercode = req.computercode,
                    tenant_code = tenantCode
                };

                await db.InsertAsync(masterRecord, tx);

                // Insert Items
                int itemIndex = 1;
                foreach (var line in req.items)
                {
                    var detailRow = new HmsLabRequestDetail
                    {
                        requestdetailsid = Guid.NewGuid().ToString(),
                        requestguid = requestGuid,
                        testsno = itemIndex++,
                        tcode = line.tcode,
                        chargetype = line.charge_type,
                        item_name = line.item_name,
                        item_ref_id = line.item_ref_id,
                        testrate = line.unit_rate,
                        standardprice = line.unit_rate,
                        testamount = line.amount,
                        discount = line.discount,
                        discountper = line.discount_per,
                        newamount = (line.amount ?? 0) - (line.discount ?? 0),
                        gstper = line.gst_per,
                        gstamount = ((line.amount ?? 0) - (line.discount ?? 0)) * ((line.gst_per ?? 0) / 100.0),
                        qty = line.qty,
                        ttid = line.ttid,
                        resultstatus = false,
                        requeststatus = true,
                        isdeleted = false,
                        tenant_code = tenantCode
                    };
                    await db.InsertAsync(detailRow, tx);
                }

                // If immediate payment is recorded, log receipts
                double advToUse = (req.advanceamount ?? 0) > 0.001
                    ? req.advanceamount.Value
                    : (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase) ? (req.paidamount ?? 0) : 0);

                double realMoneyPaid = Math.Max(0, (req.paidamount ?? 0) - advToUse);
                if (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase))
                {
                    realMoneyPaid = 0;
                }

                if (realMoneyPaid > 0)
                {
                    string? receiptPaymentRef = !string.IsNullOrWhiteSpace(req.client_request_id) ? req.client_request_id : req.card_refno;
                    string createCollectionType = cPay.allocations.Count > 1 ? "MIXED" : req.collection_type;
                    await GenerateReceiptLog(db, tx, masterRecord, realMoneyPaid, createCollectionType, tenantCode, receiptPaymentRef, req.bank_app, cPay.allocations);
                }

                // If advance is chosen, deduct from patient advance deposits (FIFO)
                if (advToUse > 0.001 && masterRecord.custid.HasValue)
                {
                    double used = await SyncBillAdvanceUsage(
                        db, tx, requestGuid, masterRecord.custid, advToUse,
                        masterRecord.usercode, masterRecord.computercode,
                        masterRecord.enteredbhcode, (int?)masterRecord.cntcode, tenantCode,
                        masterRecord.requestdatetime ?? masterRecord.entereddate);
                    masterRecord.advanceamount = used;
                }

                // If billing from unbilled charges, mark them billed in the same tx
                if (req.unbilled_charge_ids != null && req.unbilled_charge_ids.Any())
                {
                    await db.ExecuteAsync(
                        @"UPDATE unbilledcharges
                  SET billedstatus   = true,
                      billno         = @billno,
                      billid         = @billid,
                      billeddate     = @now,
                      billedquantity = quantity,
                      billedamount   = amount
                  WHERE unbilledid = ANY(@ids) AND tenant_code = @tenantCode",
                        new
                        {
                            billno = billNumInfo.snoprint,
                            billid = requestGuid,
                            now = DateTime.UtcNow,
                            ids = req.unbilled_charge_ids.ToArray(),
                            tenantCode
                        }, tx);
                }

                // ── Everything above is validated and staged. Commit now. ──────────────
                tx.Commit();
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "Failed to create HMS billing record transaction entry context.");
                return ($"Internal transaction error: {ex.Message}", null);
            }

            // ── Transaction has committed successfully at this point. The bill, its ──
            // items, its sequence number, and any receipt are durably saved no matter
            // what happens below. A failure here must NEVER be reported as a write
            // failure, or the caller will believe (and may retry) something that
            // already succeeded — which is what causes "skipped" sequence numbers.
            try
            {
                var result = await FetchBillRecordByGuid(requestGuid, tenantCode);
                return ("SUCCESS", result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Bill {guid} committed successfully but post-commit fetch failed.", requestGuid);
                return ("SUCCESS_FETCH_FAILED", null);
            }
        }

        private async Task<(string status, HmsBillResponse? data)> UpdateBill(string requestGuid, CreateHmsBillRequest req, string tenantCode)
        {
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var existingMaster = await db.QueryFirstOrDefaultAsync<HmsLabRequestMaster>(
                    "SELECT * FROM lab_request_master WHERE requestguid = @requestGuid AND tenant_code = @tenantCode FOR UPDATE",
                    new { requestGuid, tenantCode }, tx);

                if (existingMaster == null) return ("Target billing record profile update vector not located.", null);
                if (existingMaster.isdeleted == true || existingMaster.deleted == true) return ("Modification criteria locked against deleted profiles.", null);

                double lineGrossTotal = req.items.Sum(x => (x.amount ?? 0));
                double aggregateDiscount = (req.discountamount ?? 0) + (req.specialdiscount ?? 0) + (req.ourdiscount ?? 0);
                double calculativeNetAmount = lineGrossTotal - aggregateDiscount;
                if (calculativeNetAmount < 0) calculativeNetAmount = 0;

                existingMaster.custid = req.custid;
                existingMaster.opvisitid = req.op_id;
                existingMaster.ip_id = req.ip_id ?? existingMaster.ip_id;
                existingMaster.name = req.patient_name;
                existingMaster.gender = req.gender;
                existingMaster.dateofbirth = req.dateofbirth;
                existingMaster.ageyears = req.ageyears;
                existingMaster.agemonths = req.agemonths;
                existingMaster.agedays = req.agedays;
                existingMaster.mobileno = req.mobileno;
                existingMaster.address = req.address;
                existingMaster.areacode = req.areacode;
                existingMaster.dcode = req.dcode;
                existingMaster.consultantdcode = req.consultantdcode;
                existingMaster.ftcode = req.ftcode;
                existingMaster.pmcode = req.pmcode;
                existingMaster.ctcode = req.ctcode;
                existingMaster.ricode = req.ricode;
                existingMaster.requestamount = lineGrossTotal;
                existingMaster.discountper = req.discountper;
                existingMaster.discountamount = req.discountamount;
                existingMaster.specialdiscount = req.specialdiscount;
                existingMaster.ourdispercentage = req.ourdispercentage;
                existingMaster.ourdiscount = req.ourdiscount;
                existingMaster.totalamount = calculativeNetAmount;
                existingMaster.pmc1 = req.pmc1 ?? 0;
                existingMaster.pmc2 = req.pmc2 ?? 0;
                existingMaster.pmc3 = req.pmc3 ?? 0;
                existingMaster.pmc1_amount = req.pmc1_amount ?? 0;
                existingMaster.pmc2_amount = req.pmc2_amount ?? 0;
                existingMaster.pmc3_amount = req.pmc3_amount ?? 0;
                existingMaster.iscashbill = req.iscashbill;
                existingMaster.iscreditbill = req.iscreditbill;
                existingMaster.isinsurancepatient = req.isinsurancepatient;
                existingMaster.policyno = req.policyno;
                existingMaster.authorisationno = req.authorisationno;
                existingMaster.concessionreason = req.concessionreason;
                existingMaster.referral_concession_reason =
                    ((req.ourdiscount ?? 0) > 0 || (req.ourdispercentage ?? 0) > 0)
                        ? req.referral_concession_reason?.Trim() : null;
                existingMaster.card_refno = req.card_refno;
                existingMaster.bank_app = req.bank_app;
                existingMaster.alteredbhcode = req.enteredbhcode;

                double advToUse = (req.advanceamount ?? 0) > 0.001
                    ? req.advanceamount.Value
                    : (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase) ? (req.paidamount ?? 0) : 0);

                if (advToUse > 0.001 || (existingMaster.advanceamount ?? 0) > 0.001)
                {
                    var custid = req.custid ?? existingMaster.custid;
                    double used = await SyncBillAdvanceUsage(
                        db, tx, requestGuid, custid, advToUse,
                        existingMaster.usercode, existingMaster.computercode,
                        existingMaster.enteredbhcode, (int?)existingMaster.cntcode, tenantCode,
                        existingMaster.requestdatetime ?? existingMaster.entereddate);
                    existingMaster.advanceamount = used;
                    if ((req.paidamount ?? 0) < used)
                    {
                        existingMaster.paidamount = used;
                    }
                    else if (req.paidamount.HasValue)
                    {
                        existingMaster.paidamount = req.paidamount.Value;
                    }

                    // ── Re-align non-advance collection rows when advance is used ──
                    double remainingRealPaid = Math.Max(0, (existingMaster.paidamount ?? 0) - used);
                    if (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase) || used >= (existingMaster.paidamount ?? 0))
                    {
                        remainingRealPaid = 0;
                    }

                    if (remainingRealPaid <= 0.001)
                    {
                        await db.ExecuteAsync(@"
                            UPDATE public.balancecollectionby
                            SET deleted = true
                            WHERE request_guid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                              AND COALESCE(deleted, false) = false;",
                            new { requestGuid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_details
                            SET deleted = true
                            WHERE requestguid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND COALESCE(deleted, false) = false
                              AND receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_master
                                  WHERE tenant_code = @tenantCode
                                    AND receipttype <> 'ADVANCE'
                                    AND COALESCE(isdeleted, false) = false
                              );",
                            new { requestGuid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_master rm
                            SET isdeleted = true, deleted = true
                            WHERE rm.tenant_code = @tenantCode
                              AND rm.receipttype <> 'ADVANCE'
                              AND COALESCE(rm.isdeleted, false) = false
                              AND rm.receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_details
                                  WHERE requestguid = @requestGuid AND tenant_code = @tenantCode)
                              AND NOT EXISTS (
                                  SELECT 1 FROM public.receipt_details rd
                                  WHERE rd.receiptguid = rm.receiptguid
                                    AND rd.tenant_code = rm.tenant_code
                                    AND COALESCE(rd.deleted, false) = false
                              );",
                            new { requestGuid, tenantCode }, tx);
                    }
                    else
                    {
                        await db.ExecuteAsync(@"
                            UPDATE public.balancecollectionby
                            SET collectedamount = @remainingRealPaid
                            WHERE request_guid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                              AND COALESCE(deleted, false) = false;",
                            new { remainingRealPaid, requestGuid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_details
                            SET receiptamount = @remainingRealPaid
                            WHERE requestguid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND COALESCE(deleted, false) = false
                              AND receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_master
                                  WHERE tenant_code = @tenantCode
                                    AND receipttype <> 'ADVANCE'
                                    AND COALESCE(isdeleted, false) = false
                              );",
                            new { remainingRealPaid, requestGuid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_master rm
                            SET amountpaid = @remainingRealPaid
                            WHERE rm.tenant_code = @tenantCode
                              AND rm.receipttype <> 'ADVANCE'
                              AND COALESCE(rm.isdeleted, false) = false
                              AND rm.receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_details
                                  WHERE requestguid = @requestGuid
                                    AND tenant_code = @tenantCode
                                    AND COALESCE(deleted, false) = false
                              );",
                            new { remainingRealPaid, requestGuid, tenantCode }, tx);
                    }
                }
                else if (req.paidamount.HasValue)
                {
                    existingMaster.paidamount = req.paidamount.Value;
                }

                bool uAdvanceOnly = string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase);
                double uRealPaid = uAdvanceOnly ? 0 : Math.Max(0, (existingMaster.paidamount ?? 0) - (existingMaster.advanceamount ?? 0));
                var uPay = await ResolveBillPaymodes(
                    db, tx, tenantCode,
                    req.pmc1, req.pmc2, req.pmc3,
                    req.pmc1_amount, req.pmc2_amount, req.pmc3_amount,
                    req.pmcode, req.collection_type, uRealPaid);
                if (uPay.error != null) { tx.Rollback(); return (uPay.error, null); }
                existingMaster.pmc1 = uPay.codes[0];
                existingMaster.pmc2 = uPay.codes[1];
                existingMaster.pmc3 = uPay.codes[2];
                if (uPay.singlePmcode.HasValue) existingMaster.pmcode = uPay.singlePmcode;

                if (existingMaster.pmcode.HasValue && existingMaster.pmcode.Value > 0)
                {
                    await db.ExecuteAsync(@"
                        UPDATE public.balancecollectionby
                        SET pmcode = @pmcode
                        WHERE request_guid = @requestGuid
                          AND tenant_code = @tenantCode
                          AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                          AND COALESCE(deleted, false) = false;",
                        new { pmcode = existingMaster.pmcode.Value, requestGuid, tenantCode }, tx);

                    await db.ExecuteAsync(@"
                        UPDATE public.receipt_master
                        SET pmcode = @pmcode
                        WHERE tenant_code = @tenantCode
                          AND receipttype <> 'ADVANCE'
                          AND COALESCE(isdeleted, false) = false
                          AND receiptguid IN (
                              SELECT receiptguid FROM public.receipt_details
                              WHERE requestguid = @requestGuid
                                AND tenant_code = @tenantCode
                                AND COALESCE(deleted, false) = false
                          );",
                        new { pmcode = existingMaster.pmcode.Value, requestGuid, tenantCode }, tx);
                }

                if (!await db.UpdateAsync(existingMaster, tx))
                    throw new InvalidOperationException("Bill header update affected 0 rows.");

                // Re-align detail lines
                await db.ExecuteAsync("DELETE FROM lab_request_details WHERE requestguid = @requestGuid AND tenant_code = @tenantCode", new { requestGuid, tenantCode }, tx);

                int itemIndex = 1;
                foreach (var line in req.items)
                {
                    var detailRow = new HmsLabRequestDetail
                    {
                        requestdetailsid = Guid.NewGuid().ToString(),
                        requestguid = requestGuid,
                        testsno = itemIndex++,
                        tcode = line.tcode,
                        chargetype = line.charge_type,
                        item_name = line.item_name,
                        item_ref_id = line.item_ref_id,
                        testrate = line.unit_rate,
                        standardprice = line.unit_rate,
                        testamount = line.amount,
                        discount = line.discount,
                        discountper = line.discount_per,
                        newamount = (line.amount ?? 0) - (line.discount ?? 0),
                        gstper = line.gst_per,
                        gstamount = ((line.amount ?? 0) - (line.discount ?? 0)) * ((line.gst_per ?? 0) / 100.0),
                        qty = line.qty,
                        ttid = line.ttid,
                        resultstatus = false,
                        requeststatus = true,
                        isdeleted = false,
                        tenant_code = tenantCode
                    };
                    await db.InsertAsync(detailRow, tx);
                }

                tx.Commit();
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "Failed executing structural content update over hms billing profile.");
                return ($"Update action transaction failure: {ex.Message}", null);
            }

            try
            {
                var result = await FetchBillRecordByGuid(requestGuid, tenantCode);
                return ("SUCCESS", result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Bill {guid} update committed successfully but post-commit fetch failed.", requestGuid);
                return ("SUCCESS_FETCH_FAILED", null);
            }
        }

        private async Task<double> SyncBillAdvanceUsage(
            IDbConnection db, IDbTransaction tx,
            string requestGuid, decimal? custid, double targetAdvanceAmount,
            int? usercode, int? computercode, int? enteredbhcode, int? cntcode,
            string tenantCode, DateTime? billDate = null)
        {
            // 1. Release any existing advance usage for this bill so balances are restored before re-applying
            await db.ExecuteAsync(
                @"UPDATE receipt_advances
                     SET deleted = true
                   WHERE requestguid = @requestGuid
                     AND tenant_code = @tenantCode
                     AND COALESCE(deleted, false) = false",
                new { requestGuid, tenantCode }, tx);

            await db.ExecuteAsync(
                @"UPDATE balancecollectionby
                     SET deleted = true
                   WHERE request_guid = @requestGuid
                     AND tenant_code = @tenantCode
                     AND UPPER(COALESCE(collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                     AND COALESCE(deleted, false) = false",
                new { requestGuid, tenantCode }, tx);

            if (targetAdvanceAmount <= 0.001 || !custid.HasValue || custid.Value <= 0)
            {
                await db.ExecuteAsync(
                    @"UPDATE lab_request_master
                         SET advanceamount = 0
                       WHERE requestguid = @requestGuid
                         AND tenant_code = @tenantCode",
                    new { requestGuid, tenantCode }, tx);
                return 0;
            }

            // 2. Query available advance deposits for this customer in FIFO order
            var deposits = (await db.QueryAsync<dynamic>(
                @"SELECT ra.receiptadvanceid, ra.receiptguid, ra.receiptamount::float8 AS receiptamount,
                         COALESCE((SELECT SUM(u.receiptamount::float8)
                                     FROM receipt_advances u
                                    WHERE u.receiptguid = ra.receiptguid
                                      AND u.requestguid IS NOT NULL
                                      AND COALESCE(u.deleted, false) = false), 0)::float8 AS used_amount
                    FROM receipt_advances ra
                   INNER JOIN receipt_master rm ON ra.receiptguid = rm.receiptguid
                   WHERE rm.custid = @custid
                     AND rm.tenant_code = @tenantCode
                     AND rm.receipttype = 'ADVANCE'
                     AND COALESCE(rm.isdeleted, false) = false
                     AND COALESCE(ra.deleted, false) = false
                     AND ra.requestguid IS NULL
                   ORDER BY ra.entereddate ASC, ra.receiptadvanceid ASC",
                new { custid = (int)custid.Value, tenantCode }, tx)).ToList();

            double remaining = Math.Round(targetAdvanceAmount, 2);
            double totalActuallyUsed = 0;
            var now = billDate ?? DateTime.UtcNow;

            foreach (var dep in deposits)
            {
                if (remaining <= 0.001) break;

                double available = Math.Round(Convert.ToDouble(dep.receiptamount) - Convert.ToDouble(dep.used_amount), 2);
                if (available <= 0.001) continue;

                double debit = Math.Round(Math.Min(available, remaining), 2);

                // A. Insert usage row into receipt_advances
                await db.ExecuteAsync(
                    @"INSERT INTO receipt_advances (
                          receiptadvanceid, receiptguid, requestguid, receiptamount,
                          deleted, tenant_code, usercode, computercode, entereddate, ibsdate
                      ) VALUES (
                          @id, @rg, @req, @amt,
                          false, @t, @uc, @cc, @dt, @dt
                      )",
                    new
                    {
                        id = Guid.NewGuid().ToString(),
                        rg = (string)dep.receiptguid,
                        req = requestGuid,
                        amt = debit,
                        t = tenantCode,
                        uc = usercode,
                        cc = computercode,
                        dt = now
                    }, tx);

                // B. Insert collection row into balancecollectionby
                await db.ExecuteAsync(
                    @"INSERT INTO balancecollectionby (
                          balancecollectionbyid, bhcode,
                          collected_date, collection_type, receipt_guid, request_guid,
                          collectedamount, deleted, usercode, computercode,
                          entereddate, ibsdate, cntcode, tenant_code
                      ) VALUES (
                          @id, @bh,
                          @dt, 'ADVANCE', @rg, @req,
                          @amt, false, @uc, @cc,
                          @dt, @dt, @cnt, @t
                      )",
                    new
                    {
                        id = Guid.NewGuid().ToString(),
                        bh = enteredbhcode,
                        dt = now,
                        rg = (string)dep.receiptguid,
                        req = requestGuid,
                        amt = debit,
                        uc = usercode,
                        cc = computercode,
                        cnt = cntcode,
                        t = tenantCode
                    }, tx);

                remaining = Math.Round(remaining - debit, 2);
                totalActuallyUsed = Math.Round(totalActuallyUsed + debit, 2);
            }

            // 3. Update lab_request_master with the exact advance adjusted
            await db.ExecuteAsync(
                @"UPDATE lab_request_master
                     SET advanceamount = @adv
                   WHERE requestguid = @requestGuid
                     AND tenant_code = @tenantCode",
                new { adv = totalActuallyUsed, requestGuid, tenantCode }, tx);

            return totalActuallyUsed;
        }

        // ────────────────────────────────────────────────────────────────────────
        // SEQUENCE ENGINE (as per LIMS Backend)
        // ────────────────────────────────────────────────────────────────────────
        private const long ReceiptSeqOffset = 1_000_000_000L;

        private static decimal SeqKey(decimal bncode, bool isSampleNo) =>
            isSampleNo ? bncode : bncode + ReceiptSeqOffset;

        private static bool? _hasBillNoMappingTable = null;

        private static async Task<bool> CheckBillNoMappingExists(IDbConnection db, IDbTransaction tx)
        {
            if (_hasBillNoMappingTable.HasValue)
                return _hasBillNoMappingTable.Value;

            try
            {
                bool exists = await db.ExecuteScalarAsync<bool>(
                    "SELECT (to_regclass('billno_mapping') IS NOT NULL);", transaction: tx);
                _hasBillNoMappingTable = exists;
                return exists;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<HmsBillNoMaster> ResolveConfig(
            IDbConnection db, IDbTransaction tx,
            string tenantCode, int? bhcode, decimal? cntcode, bool isSampleNo)
        {
            string flag = isSampleNo ? "issampleno = true" : "isreceiptno = true";
            HmsBillNoMaster? cfg = null;

            if (await CheckBillNoMappingExists(db, tx))
            {
                var npgsqlTx = tx as Npgsql.NpgsqlTransaction;
                const string savepointName = "sp_resolve_mapping_probe";
                if (npgsqlTx != null)
                    await npgsqlTx.SaveAsync(savepointName);

                try
                {
                    cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>($@"
                        SELECT bm.*
                        FROM billno_master bm
                        INNER JOIN billno_mapping map
                                ON map.bncode = bm.bncode AND map.tenant_code = bm.tenant_code
                        WHERE bm.tenant_code = @t
                          AND bm.{flag}
                          AND bm.deleted  = false
                          AND map.deleted = false
                          AND map.tenant_code = @t
                          AND (map.bhcode  = @bh OR (map.bhcode  IS NULL AND @bh IS NULL))
                          AND (map.cntcode = @cn OR (map.cntcode IS NULL AND @cn IS NULL))
                        ORDER BY
                            CASE
                                WHEN map.bhcode IS NOT NULL AND map.cntcode IS NOT NULL THEN 1
                                WHEN map.bhcode IS NOT NULL AND map.cntcode IS NULL     THEN 2
                                WHEN map.bhcode IS NULL     AND map.cntcode IS NULL     THEN 3
                                ELSE 4
                            END, bm.orderno
                        LIMIT 1 FOR UPDATE",
                        new { t = tenantCode, bh = bhcode, cn = cntcode }, tx);

                    if (npgsqlTx != null)
                        await npgsqlTx.ReleaseAsync(savepointName);
                }
                catch
                {
                    if (npgsqlTx != null)
                        await npgsqlTx.RollbackAsync(savepointName);
                    cfg = null;
                }
            }

            cfg ??= await ResolveConfigLegacy(db, tx, tenantCode, bhcode, cntcode, isSampleNo);

            if (cfg == null && !isSampleNo)
            {
                // Fall back to yearly receipt config if no specific receipt config was mapped/found
                cfg = await GetOrCreateYearlyReceiptConfig(db, tx, tenantCode, bhcode, (int?)cntcode);
            }

            if (cfg == null)
                throw new InvalidOperationException(
                    $"No billno_master configuration found for " +
                    $"{(isSampleNo ? "issampleno" : "isreceiptno")}. " +
                    $"tenant={tenantCode} bhcode={bhcode} cntcode={cntcode}.");
            return cfg;
        }

        private static async Task<HmsBillNoMaster?> ResolveConfigLegacy(
            IDbConnection db, IDbTransaction tx,
            string tenantCode, int? bhcode, decimal? cntcode, bool isSampleNo)
        {
            string flag = isSampleNo ? "issampleno=true" : "isreceiptno=true";
            HmsBillNoMaster? cfg = null;

            if (bhcode.HasValue && cntcode.HasValue)
                cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    $@"SELECT * FROM billno_master
                       WHERE tenant_code=@t AND {flag} AND deleted=false
                         AND (allbranch IS NULL OR allbranch=false)
                         AND (allcounter IS NULL OR allcounter=false)
                         AND bhcode=@bh AND cntcode=@cn
                       LIMIT 1 FOR UPDATE",
                    new { t = tenantCode, bh = bhcode.Value, cn = cntcode.Value }, tx);

            if (cfg == null && bhcode.HasValue)
                cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    $@"SELECT * FROM billno_master
                       WHERE tenant_code=@t AND {flag} AND deleted=false
                         AND (allbranch IS NULL OR allbranch=false)
                         AND allcounter=true AND bhcode=@bh
                       LIMIT 1 FOR UPDATE",
                    new { t = tenantCode, bh = bhcode.Value }, tx);

            if (cfg == null && bhcode.HasValue)
                cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    $@"SELECT * FROM billno_master
                       WHERE tenant_code=@t AND {flag} AND deleted=false
                         AND (allbranch IS NULL OR allbranch=false)
                         AND bhcode=@bh
                       ORDER BY orderno LIMIT 1 FOR UPDATE",
                    new { t = tenantCode, bh = bhcode.Value }, tx);

            cfg ??= await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                $@"SELECT * FROM billno_master
                   WHERE tenant_code=@t AND {flag} AND deleted=false AND allbranch=true
                   LIMIT 1 FOR UPDATE",
                new { t = tenantCode }, tx);

            cfg ??= await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                $@"SELECT * FROM billno_master
                   WHERE tenant_code=@t AND {flag} AND deleted=false
                   ORDER BY isdefault DESC NULLS LAST, entereddate DESC
                   LIMIT 1 FOR UPDATE",
                new { t = tenantCode }, tx);

            return cfg;
        }

        private static async Task<HmsBillNoSequence> GetOrCreateSeq(
            IDbConnection db, IDbTransaction tx,
            decimal bncode, int? bhcode, decimal? cntcode, string tenantCode, bool isSampleNo)
        {
            decimal key = SeqKey(bncode, isSampleNo);

            var row = await db.QueryFirstOrDefaultAsync<HmsBillNoSequence>(
                @"SELECT * FROM billno_sequence
          WHERE bncode = @bn AND tenant_code = @t
            AND (bhcode  = @bh  OR (bhcode  IS NULL AND @bh  IS NULL))
            AND (cntcode = @cn  OR (cntcode IS NULL AND @cn  IS NULL))
          FOR UPDATE",
                new { bn = key, t = tenantCode, bh = bhcode, cn = cntcode }, tx);

            if (row != null) return row;

            var newRow = new HmsBillNoSequence
            {
                bncode = key,
                bhcode = bhcode,
                cntcode = cntcode,
                orderno = 0,
                last_used_date = null,
                tenant_code = tenantCode
            };
            newRow.seq_id = await db.InsertAsync(newRow, tx);
            return newRow;
        }

        private async Task<HmsNumberResult> GetNextNumber(
            IDbConnection db, IDbTransaction tx,
            string tenantCode, int? bhcode, decimal? cntcode,
            DateTime billingTime, bool isSampleNo)
        {
            // 0. Serialize numbering per tenant + kind until COMMIT/ROLLBACK
            await db.ExecuteAsync(
                "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))",
                new { k = $"{tenantCode}|{(isSampleNo ? "S" : "R")}" }, tx);

            var cfg = await ResolveConfig(db, tx, tenantCode, bhcode, cntcode, isSampleNo);
            int? seqBh = cfg.allbranch == true ? (int?)null : bhcode;
            decimal? seqCnt = (cfg.allbranch == true || cfg.allcounter == true) ? (decimal?)null : cntcode;

            var seq = await GetOrCreateSeq(db, tx, cfg.bncode, seqBh, seqCnt, tenantCode, isSampleNo);
            var today = billingTime.Date;
            int next = ComputeNext(cfg, seq, today);

            string sn = cfg.shortname ?? tenantCode[..Math.Min(3, tenantCode.Length)].ToUpper();
            string period = BuildPeriod(cfg, today);
            string prefix = cfg.allbranch == true ? sn
                          : cfg.allcounter == true ? $"{sn}{bhcode}"
                          : $"{sn}{bhcode}-{cntcode}";

            // 1. Never hand out a number that already exists (self-heals if the counter is behind)
            string snoprint;
            for (int i = 0; ; i++)
            {
                snoprint = $"{prefix}/{next:D3}/{period}";

                bool taken = isSampleNo
                    ? await db.ExecuteScalarAsync<bool>(
                        @"SELECT EXISTS(SELECT 1 FROM lab_request_master
                                WHERE tenant_code=@t AND requestsnoprint=@s)",
                        new { t = tenantCode, s = snoprint }, tx)
                    : await db.ExecuteScalarAsync<bool>(
                        @"SELECT EXISTS(SELECT 1 FROM receipt_master
                                WHERE tenant_code=@t AND receiptsnoprint=@s)",
                        new { t = tenantCode, s = snoprint }, tx);

                if (!taken) break;
                if (i >= 100) throw new InvalidOperationException($"Cannot allocate a unique number for {snoprint}");
                next++;
            }

            string barcode = $"{sn}{bhcode}{cntcode}{today:yyyyMMdd}{next:D5}";

            object dateParam = (seq.last_used_date is string) ? (object)today.ToString("dd-MM-yyyy") : today;
            await db.ExecuteAsync(
                "UPDATE billno_sequence SET orderno=@o, last_used_date=@d WHERE seq_id=@id",
                new { o = next, d = dateParam, id = seq.seq_id }, tx);

            return new HmsNumberResult
            {
                sno = next,
                snoprint = snoprint,
                barcode = barcode,
                used_bncode = cfg.bncode,
                cfg = cfg
            };
        }

        private static int ComputeNext(HmsBillNoMaster cfg, HmsBillNoSequence seq, DateTime today)
        {
            int current = seq.orderno;
            var last = seq.LastUsedDateTime;
            if (last == null) return cfg.orderno > 0 ? cfg.orderno : 1;
            var lastDate = last.Value.Date;
            if (cfg.restartdaily == true && lastDate < today) current = 0;
            else if (cfg.restartmonthly == true && (lastDate.Year != today.Year || lastDate.Month != today.Month)) current = 0;
            else if (cfg.restartfinancialyear == true && FY(lastDate) != FY(today)) current = 0;
            else if (cfg.restartcalendaryear == true && lastDate.Year != today.Year) current = 0;
            return current + 1;
        }

        private static int FY(DateTime d) => d.Month >= 4 ? d.Year : d.Year - 1;

        // Backward compatibility wrappers
        private static async Task<HmsBillNoMaster?> ResolveBillNoConfig(
            IDbConnection db, IDbTransaction tx, string tenantCode,
            int? bhcode, int? cntcode, bool isReceipt)
        {
            try
            {
                return await ResolveConfig(db, tx, tenantCode, bhcode, cntcode, !isReceipt);
            }
            catch
            {
                return null;
            }
        }

        private static async Task<HmsBillNoMaster?> ResolveBillNoConfigLegacy(
            IDbConnection db, IDbTransaction tx, string tenantCode,
            int? bhcode, int? cntcode, bool isReceipt)
        {
            return await ResolveConfigLegacy(db, tx, tenantCode, bhcode, cntcode, !isReceipt);
        }

        private async Task<HmsNumberResult> GetNextSequenceNumber(
            IDbConnection db, IDbTransaction tx, decimal engineCode,
            int branchReference, int counterReference, string tenantCode)
        {
            return await GetNextNumber(db, tx, tenantCode, branchReference, counterReference, DateTime.UtcNow, isSampleNo: true);
        }

        // ────────────────────────────────────────────────────────────────────────
        // ────────────────────────────────────────────────────────────────────────
        // GetOrCreateYearlyReceiptConfig — resolves or creates a yearly restart
        // receipt configuration for receipt numbers when isreceiptno = false or
        // when no custom receipt configuration is found.
        // ────────────────────────────────────────────────────────────────────────
        private static async Task<HmsBillNoMaster> GetOrCreateYearlyReceiptConfig(
            IDbConnection db, IDbTransaction tx, string tenantCode, int? bhcode, int? cntcode)
        {
            // 1. Check if an existing receipt config with yearly restart exists
            HmsBillNoMaster? cfg = null;

            if (bhcode.HasValue && cntcode.HasValue)
                cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    @"SELECT * FROM billno_master
               WHERE tenant_code=@t AND isreceiptno = true AND deleted=false
                 AND (allbranch IS NULL OR allbranch=false)
                 AND (allcounter IS NULL OR allcounter=false)
                 AND bhcode=@bh AND cntcode=@cn
                 AND (restartcalendaryear = true OR restartfinancialyear = true)
               ORDER BY isdefault DESC NULLS LAST, entereddate DESC
               LIMIT 1 FOR UPDATE",
                    new { t = tenantCode, bh = bhcode.Value, cn = cntcode.Value }, tx);

            if (cfg == null && bhcode.HasValue)
                cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    @"SELECT * FROM billno_master
               WHERE tenant_code=@t AND isreceiptno = true AND deleted=false
                 AND (allbranch IS NULL OR allbranch=false) AND allcounter=true AND bhcode=@bh
                 AND (restartcalendaryear = true OR restartfinancialyear = true)
               ORDER BY isdefault DESC NULLS LAST, entereddate DESC
               LIMIT 1 FOR UPDATE",
                    new { t = tenantCode, bh = bhcode.Value }, tx);

            cfg ??= await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                @"SELECT * FROM billno_master
           WHERE tenant_code=@t AND isreceiptno = true AND deleted=false
             AND allbranch=true AND allcounter=true
             AND (restartcalendaryear = true OR restartfinancialyear = true)
           ORDER BY isdefault DESC NULLS LAST, entereddate DESC
           LIMIT 1 FOR UPDATE",
                new { t = tenantCode }, tx);

            if (cfg != null) return cfg;

            // 2. If no yearly receipt config exists, check if ANY global receipt config exists for this tenant
            cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                @"SELECT * FROM billno_master
           WHERE tenant_code=@t AND isreceiptno = true AND deleted=false
             AND allbranch=true AND allcounter=true
           ORDER BY isdefault DESC NULLS LAST, entereddate DESC
           LIMIT 1 FOR UPDATE",
                new { t = tenantCode }, tx);

            if (cfg != null) return cfg;

            // 3. Otherwise, create a default global yearly restart receipt config for this tenant
            string lockKey = $"create_yearly_rcp_cfg|{tenantCode}";
            await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext(@lockKey))", new { lockKey }, tx);

            cfg = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                @"SELECT * FROM billno_master
           WHERE tenant_code=@t AND isreceiptno = true AND deleted=false
             AND allbranch=true AND allcounter=true
           LIMIT 1 FOR UPDATE",
                new { t = tenantCode }, tx);

            if (cfg != null) return cfg;

            decimal nextCode = await db.ExecuteScalarAsync<decimal>(
                @"SELECT COALESCE(MAX(bncode), 0) + 1 FROM billno_master WHERE tenant_code = @t",
                new { t = tenantCode }, tx);

            cfg = new HmsBillNoMaster
            {
                bncode = nextCode,
                orderno = 1,
                name = "Default Yearly Receipt Series",
                shortname = "RCP",
                isdefault = true,
                allbranch = true,
                allcounter = true,
                restartcalendaryear = true,
                restartfinancialyear = false,
                restartmonthly = false,
                restartdaily = false,
                issampleno = false,
                isreceiptno = true,
                deleted = false,
                tenant_code = tenantCode,
                usercode = 0,
                computercode = 0,
                entereddate = DateTime.UtcNow,
                ibsdate = DateTime.UtcNow
            };

            await db.InsertAsync(cfg, tx);
            return cfg;
        }

        // ────────────────────────────────────────────────────────────────────────
        // GenerateReceiptLog — creates the receipt_master / receipt_details /
        // balancecollectionby rows for a payment against a bill.
        //
        // Business rules:
        //   • Receipt Number and Sample Number follow SEPARATE series.
        //   • isreceiptno = true  → follows configuration (resolves custom receipt
        //     numbering config if available and advances its sequence).
        //   • isreceiptno = false → follows separate yearly restart series.
        //   • issampleno = true   → always follows configuration.
        // ────────────────────────────────────────────────────────────────────────
        private async Task<HmsReceiptInserted> GenerateReceiptLog(
            IDbConnection db, IDbTransaction tx,
            HmsLabRequestMaster master, double amount,
            string collectionType, string tenantCode,
            string? paymentReference = null, string? bankName = null,
            IReadOnlyList<(double code, string name, double amt)>? allocations = null)
        {
            var now = DateTime.UtcNow;
            var receiptNumInfo = await GetNextNumber(
                db, tx, tenantCode,
                master.enteredbhcode, master.cntcode,
                now, isSampleNo: false);

            string receiptGuid = Guid.NewGuid().ToString();

            var receiptMaster = new HmsReceiptMaster
            {
                receiptguid = receiptGuid,
                receiptdate = now,
                receiptsno = receiptNumInfo.sno,
                receiptsnoprint = receiptNumInfo.snoprint,
                receiptbarcode = receiptNumInfo.barcode,
                receiptcovertedbarcode = receiptNumInfo.barcode,
                cntcode = master.cntcode,
                cnttid = master.cnttid,
                tmcode = master.tmcode,
                pmcode = (allocations != null && allocations.Count == 1) ? (decimal)allocations[0].code : master.pmcode,
                ctcode = master.ctcode,
                bankname = bankName,
                paymentreference = paymentReference,
                amountpaid = amount,
                amountadjusted = 0,
                amounttotal = amount,
                deleted = false,
                isdeleted = false,
                isbill = true,
                ispatient = true,
                isrefund = false,
                isrefferal = false,
                ismonthly = false,
                receipttype = collectionType,
                custid = master.custid.HasValue ? (int?)master.custid.Value : null,
                opvisitid = master.opvisitid,
                enteredbhcode = master.enteredbhcode,
                usercode = master.usercode,
                computercode = master.computercode,
                entereddate = now,
                ibsdate = now,
                tenant_code = tenantCode
            };
            await db.InsertAsync(receiptMaster, tx);

            var rowsToWrite = (allocations != null && allocations.Count > 0)
                ? allocations
                : new List<(double code, string name, double amt)>
                {
                    ((double)(master.pmcode ?? 0), collectionType, amount)
                };

            foreach (var row in rowsToWrite)
            {
                var receiptDetail = new HmsReceiptDetail
                {
                    receiptdetailsid = Guid.NewGuid().ToString(),
                    receiptguid = receiptGuid,
                    requestguid = master.requestguid,
                    receiptamount = row.amt,
                    discount_amount = 0,
                    refund_amount = 0,
                    deleted = false,
                    usercode = master.usercode,
                    computercode = master.computercode,
                    entereddate = now,
                    ibsdate = now,
                    tenant_code = tenantCode
                };
                await db.InsertAsync(receiptDetail, tx);

                var balanceCollection = new HmsBalanceCollectionBy
                {
                    balancecollectionbyid = Guid.NewGuid().ToString(),
                    bhcode = master.enteredbhcode,
                    collected_date = now,
                    collection_type = !string.IsNullOrWhiteSpace(row.name) ? row.name : collectionType,
                    receipt_guid = receiptGuid,
                    request_guid = master.requestguid,
                    collectedamount = row.amt,
                    tmcode = master.tmcode,
                    cntcode = master.cntcode,
                    cnttid = master.cnttid,
                    ctcode = master.ctcode,
                    pmcode = row.code > 0 ? (decimal?)row.code : master.pmcode,
                    deleted = false,
                    usercode = master.usercode,
                    computercode = master.computercode,
                    entereddate = now,
                    ibsdate = now,
                    tenant_code = tenantCode
                };
                await db.InsertAsync(balanceCollection, tx);
            }

            return new HmsReceiptInserted
            {
                guid = receiptGuid,
                barcode = receiptNumInfo.barcode,
                snoprint = receiptNumInfo.snoprint
            };
        }

        private static async Task<Dictionary<decimal, string>> LoadPaymodes(
            IDbConnection db, IDbTransaction? tx, string tenantCode)
        {
            // The tenant's own row wins over a global row with the same code
            var rows = await db.QueryAsync<(decimal pmcode, string name)>(@"
                SELECT DISTINCT ON (pmcode) pmcode::numeric, UPPER(TRIM(name))
                  FROM paymode_master
                 WHERE (tenant_code = @tenantCode OR tenant_code IS NULL OR tenant_code IN ('0',''))
                   AND COALESCE(deleted, false) = false
                   AND NULLIF(TRIM(name), '') IS NOT NULL
                 ORDER BY pmcode, (tenant_code = @tenantCode) DESC NULLS LAST",
                new { tenantCode }, tx);
            return rows.ToDictionary(r => r.pmcode, r => r.name);
        }

        private static double? FindPmcode(Dictionary<decimal, string> modes, double? code, string? name)
        {
            if (code > 0)
                return modes.ContainsKey((decimal)code.Value) ? code : null;

            var hits = modes.Where(m => string.Equals(m.Value, name?.Trim(), StringComparison.OrdinalIgnoreCase))
                            .Take(2).ToList();
            return hits.Count == 1 ? (double)hits[0].Key : null;   // never guess
        }

        private static async Task<(string? error, double[] codes, decimal? singlePmcode, List<(double code, string name, double amt)> allocations)>
            ResolveBillPaymodes(
                IDbConnection db, IDbTransaction tx, string tenantCode,
                double? reqPmc1, double? reqPmc2, double? reqPmc3,
                double? reqPmc1Amt, double? reqPmc2Amt, double? reqPmc3Amt,
                decimal? reqPmcode, string? collectionType, double realPaid)
        {
            var slots = new[]
            {
                (code: reqPmc1, amt: reqPmc1Amt ?? 0),
                (code: reqPmc2, amt: reqPmc2Amt ?? 0),
                (code: reqPmc3, amt: reqPmc3Amt ?? 0)
            };
            var codes = new double[3];
            decimal? singlePmcode = null;
            var allocations = new List<(double code, string name, double amt)>();

            double splitTotal = slots.Sum(s => s.amt);
            if (splitTotal > 0.01 && (realPaid <= 0.001 || Math.Abs(splitTotal - realPaid) > 0.01))
                return ($"Payment split mismatch: {splitTotal} does not equal {realPaid}.", codes, null, allocations);

            if (realPaid > 0.001)
            {
                var modes = await LoadPaymodes(db, tx, tenantCode);
                int used = slots.Count(s => s.amt > 0.01);

                for (int i = 0; i < 3; i++)
                {
                    if (slots[i].amt <= 0.01) continue;
                    var given = slots[i].code > 0 ? slots[i].code : (used == 1 ? (double?)reqPmcode : null);
                    var code = FindPmcode(modes, given, used == 1 ? collectionType : null);
                    if (code == null)
                        return ("Paymode is missing or not configured for this tenant.", codes, null, allocations);

                    codes[i] = code.Value;
                    allocations.Add((code.Value, modes[(decimal)code.Value], slots[i].amt));
                }

                if (used <= 1)
                {
                    var single = FindPmcode(modes, used == 1 ? codes.Max() : (double?)reqPmcode, collectionType);
                    if (single == null)
                        return ("Paymode is missing or not configured for this tenant.", codes, null, allocations);

                    singlePmcode = (decimal)single.Value;
                    if (used == 0)
                        allocations.Add((single.Value, modes[(decimal)single.Value], realPaid));
                }
            }

            return (null, codes, singlePmcode, allocations);
        }

        // ════════════════════════════════════════════════════════════════════════
        //  3. POST BALANCE PAYMENT SETTLEMENT
        // ════════════════════════════════════════════════════════════════════════

        public async Task<(string status, HmsBillResponse? data)> AddPayment(AddHmsPaymentRequest req, string tenantCode)
        {
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var masterBill = await db.QueryFirstOrDefaultAsync<HmsLabRequestMaster>(
                    "SELECT * FROM lab_request_master WHERE requestguid = @requestguid AND tenant_code = @tenantCode FOR UPDATE",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                if (masterBill == null) return ("Target invoice reference for allocation entry context is missing.", null);

                // ── Resolve the cash/card/upi split ──────────────────────────────
                double pmc1Amt = req.pmc1_amount ?? 0;
                double pmc2Amt = req.pmc2_amount ?? 0;
                double pmc3Amt = req.pmc3_amount ?? 0;
                double splitTotal = pmc1Amt + pmc2Amt + pmc3Amt;

                var modes = await LoadPaymodes(db, tx, tenantCode);

                if (splitTotal > 0.01 && Math.Abs(splitTotal - req.amount) > 0.01)
                    return ($"Payment split mismatch: {splitTotal} does not equal {req.amount}.", null);

                var parts = splitTotal > 0.01
                    ? new[] { (code: (double?)req.pmc1, amt: pmc1Amt), (code: (double?)req.pmc2, amt: pmc2Amt), (code: (double?)req.pmc3, amt: pmc3Amt) }
                        .Where(x => x.amt > 0.01).ToArray()
                    : new[] { (code: (double?)req.pmcode ?? req.pmc1, amt: req.amount) };

                string effectiveCollectionType = parts.Length > 1 ? "MIXED" : req.collection_type;
                var incomingAllocations = new List<(double code, string name, double amt)>();

                foreach (var part in parts)
                {
                    // Name matching is only safe for a single-mode payment
                    var code = FindPmcode(modes, part.code, parts.Length == 1 ? req.collection_type : null);
                    if (code == null)
                        return ("Paymode is missing or not configured for this tenant.", null);
                    if (part.amt > 0.01) incomingAllocations.Add((code.Value, modes[(decimal)code.Value], part.amt));
                }

                // ── Duplicate Check (Idempotency) ──────────────────────────────
                var duplicateReceiptGuid = await db.QueryFirstOrDefaultAsync<string>(@"
                    SELECT rm.receiptguid
                    FROM receipt_master rm
                    JOIN receipt_details rd ON rd.receiptguid = rm.receiptguid AND rd.tenant_code = rm.tenant_code
                    WHERE rm.tenant_code = @tenantCode
                      AND rd.requestguid = @requestguid
                      AND (
                            (@clientReqId IS NOT NULL AND rm.paymentreference = @clientReqId)
                            OR
                            (@clientReqId IS NULL
                             AND ABS(rm.amountpaid - @amount) < 0.01
                             AND rm.receipttype = @receiptType
                             AND rm.receiptdate >= @duplicateWindow)
                          )
                    LIMIT 1",
                    new
                    {
                        tenantCode,
                        requestguid = req.requestguid,
                        clientReqId = string.IsNullOrWhiteSpace(req.client_request_id) ? null : req.client_request_id.Trim(),
                        amount = req.amount,
                        receiptType = effectiveCollectionType,
                        duplicateWindow = DateTime.UtcNow.AddSeconds(-10)
                    }, tx);

                if (!string.IsNullOrEmpty(duplicateReceiptGuid))
                {
                    tx.Rollback();
                    _logger.LogInformation("Duplicate payment detected for bill {guid} (client_request_id: {reqId}). Returning existing bill idempotently.", req.requestguid, req.client_request_id);
                    try
                    {
                        var existingBill = await FetchBillRecordByGuid(req.requestguid, tenantCode);
                        return ("SUCCESS", existingBill);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Duplicate payment detected for bill {guid} but FetchBillRecordByGuid failed.", req.requestguid);
                        return ("SUCCESS_FETCH_FAILED", null);
                    }
                }

                // ── Verify remaining balance against locked row ────────────────
                double netLimit = masterBill.totalamount ?? 0;
                double existingSettled = masterBill.paidamount ?? 0;
                double pendingResidual = netLimit - existingSettled;

                if (req.amount <= 0 || req.amount > (pendingResidual + 0.01))
                    return ($"Payment amount conflict. Pending amount balance remaining: {pendingResidual}", null);

                var slotCodes = new double[]
                {
                    masterBill.pmc1 ?? 0,
                    masterBill.pmc2 ?? 0,
                    masterBill.pmc3 ?? 0
                };
                var slotAmounts = new double[]
                {
                    masterBill.pmc1_amount ?? 0,
                    masterBill.pmc2_amount ?? 0,
                    masterBill.pmc3_amount ?? 0
                };

                foreach (var (code, _, amt) in incomingAllocations)
                {
                    int matchIdx = -1;
                    int emptyIdx = -1;

                    for (int i = 0; i < 3; i++)
                    {
                        if (slotCodes[i] > 0 && Math.Abs(slotCodes[i] - code) < 0.001)
                        {
                            matchIdx = i;
                            break;
                        }
                        if (emptyIdx == -1 && slotCodes[i] <= 0 && slotAmounts[i] <= 0.004)
                        {
                            emptyIdx = i;
                        }
                    }

                    if (matchIdx >= 0)
                    {
                        slotAmounts[matchIdx] += amt;
                    }
                    else if (emptyIdx >= 0)
                    {
                        slotCodes[emptyIdx] = code;
                        slotAmounts[emptyIdx] = amt;
                    }
                    else
                    {
                        tx.Rollback();
                        return ($"Cannot allocate paymode {code}: all 3 paymode slots on this bill are already occupied by other paymodes.", null);
                    }
                }

                masterBill.paidamount = existingSettled + req.amount;
                masterBill.paidviareceipt = 0;
                masterBill.pmc1 = slotCodes[0];
                masterBill.pmc2 = slotCodes[1];
                masterBill.pmc3 = slotCodes[2];
                masterBill.pmc1_amount = slotAmounts[0];
                masterBill.pmc2_amount = slotAmounts[1];
                masterBill.pmc3_amount = slotAmounts[2];

                if (incomingAllocations.Count == 1)
                    masterBill.pmcode = (decimal)incomingAllocations[0].code;

                await db.UpdateAsync(masterBill, tx);

                if (req.usercode.HasValue && req.usercode.Value > 0)
                    masterBill.usercode = req.usercode.Value;
                if (req.enteredbhcode.HasValue && req.enteredbhcode.Value > 0)
                    masterBill.enteredbhcode = req.enteredbhcode.Value;
                if (req.cntcode.HasValue && req.cntcode.Value > 0)
                    masterBill.cntcode = req.cntcode.Value;
                if (req.computercode.HasValue && req.computercode.Value > 0)
                    masterBill.computercode = req.computercode.Value;

                string? paymentRef = !string.IsNullOrWhiteSpace(req.client_request_id) ? req.client_request_id : req.reference_no;
                await GenerateReceiptLog(db, tx, masterBill, req.amount, effectiveCollectionType, tenantCode, paymentRef, req.bank_name, incomingAllocations);

                tx.Commit();
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "Error processing incoming ledger collection context over allocation parameters.");
                return ($"Ledger posting error context: {ex.Message}", null);
            }

            try
            {
                var response = await FetchBillRecordByGuid(req.requestguid, tenantCode);
                return ("SUCCESS", response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Payment for bill {guid} committed successfully but post-commit fetch failed.", req.requestguid);
                return ("SUCCESS_FETCH_FAILED", null);
            }
        }
        // ════════════════════════════════════════════════════════════════════════
        //  4. BILL CANCELLATION
        // ════════════════════════════════════════════════════════════════════════

        public async Task<string> CancelBill(CancelHmsBillRequest req, string tenantCode)
        {
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var masterRecord = await db.QueryFirstOrDefaultAsync<HmsLabRequestMaster>(
                    "SELECT * FROM lab_request_master WHERE requestguid = @requestguid AND tenant_code = @tenantCode FOR UPDATE",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                if (masterRecord == null) return "Billing file master reference layout profile not found.";
                if (masterRecord.isdeleted == true) return "Target asset index context profile state already registers cancelled indicators.";

                bool hasCancelReasonCol = await db.ExecuteScalarAsync<bool>(
                    @"SELECT EXISTS (
                        SELECT 1 FROM information_schema.columns 
                        WHERE table_name = 'lab_request_master' AND column_name = 'cancel_reason'
                    )", null, tx);

                if (hasCancelReasonCol)
                {
                    await db.ExecuteAsync(
                        @"UPDATE lab_request_master 
                          SET isdeleted = true, 
                              deleted = true, 
                              concessionreason = CONCAT(@reason, ' | Cancelled Context'),
                              cancel_reason = @reason,
                              usercode = COALESCE(@usercode, usercode)
                          WHERE requestguid = @requestguid AND tenant_code = @tenantCode",
                        new { requestguid = req.requestguid, reason = req.reason, usercode = req.usercode, tenantCode }, tx);
                }
                else
                {
                    await db.ExecuteAsync(
                        @"UPDATE lab_request_master 
                          SET isdeleted = true, 
                              deleted = true, 
                              concessionreason = CONCAT(@reason, ' | Cancelled Context'),
                              usercode = COALESCE(@usercode, usercode)
                          WHERE requestguid = @requestguid AND tenant_code = @tenantCode",
                        new { requestguid = req.requestguid, reason = req.reason, usercode = req.usercode, tenantCode }, tx);
                }

                await db.ExecuteAsync(
                    "UPDATE lab_request_details SET isdeleted = true WHERE requestguid = @requestguid AND tenant_code = @tenantCode",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                // Release advance usage so patient gets their advance back
                await db.ExecuteAsync(
                    @"UPDATE receipt_advances 
                         SET deleted = true 
                       WHERE requestguid = @requestguid 
                         AND tenant_code = @tenantCode",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                await db.ExecuteAsync(
                    @"UPDATE receipt_master SET isdeleted = true, deleted = true WHERE receiptguid IN (
                        SELECT receiptguid FROM receipt_details WHERE requestguid = @requestguid AND tenant_code = @tenantCode
                    )", new { requestguid = req.requestguid, tenantCode }, tx);

                await db.ExecuteAsync(
                    "UPDATE receipt_details SET deleted = true WHERE requestguid = @requestguid AND tenant_code = @tenantCode",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                await db.ExecuteAsync(
                    "UPDATE balancecollectionby SET deleted = true WHERE request_guid = @requestguid AND tenant_code = @tenantCode",
                    new { requestguid = req.requestguid, tenantCode }, tx);

                tx.Commit();
                return "SUCCESS";
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "Structural operational state execution context rollback occurred handling cancellations.");
                return $"Structural cancellation action framework context failure mapping: {ex.Message}";
            }
        }

        public async Task<List<dynamic>> GetCancelledBillsList(
            string tenantCode,
            DateTime? fromdate = null,
            DateTime? todate = null,
            int? bhcode = null,
            int? cntcode = null,
            string? search = null)
        {
            await using var db = new NpgsqlConnection(_conn);

            bool hasCancelReasonCol = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_name = 'lab_request_master' AND column_name = 'cancel_reason'
                )");

            string cancelReasonExpr = hasCancelReasonCol
                ? "COALESCE(NULLIF(TRIM(lrm.cancel_reason), ''), NULLIF(TRIM(lrm.concessionreason), ''), '')"
                : "COALESCE(NULLIF(TRIM(lrm.concessionreason), ''), '')";

            DateTime? fromUtc = fromdate.HasValue
                ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromdate.Value.Date, DateTimeKind.Unspecified), Tz)
                : null;
            DateTime? toUtc = todate.HasValue
                ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(todate.Value.Date.AddDays(1), DateTimeKind.Unspecified), Tz)
                : null;

            var where = new List<string>
            {
                "lrm.tenant_code = @tenantCode",
                "(COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true)",
                "(lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))"
            };

            if (fromUtc.HasValue)
                where.Add("COALESCE(lrm.requestdatetime, lrm.entereddate) >= @fromUtc");
            if (toUtc.HasValue)
                where.Add("COALESCE(lrm.requestdatetime, lrm.entereddate) < @toUtc");
            if (bhcode.HasValue && bhcode.Value > 0)
                where.Add("lrm.enteredbhcode = @bhcode");
            if (cntcode.HasValue && cntcode.Value > 0)
                where.Add("lrm.cntcode = @cntcode");
            if (!string.IsNullOrWhiteSpace(search))
                where.Add("(lrm.requestsnoprint ILIKE @like OR lrm.name ILIKE @like OR lrm.mobileno ILIKE @like)");

            string sql = $@"
                SELECT lrm.requestguid::text AS requestguid,
                       lrm.requestsnoprint AS bill_no,
                       COALESCE(lrm.requestdatetime, lrm.entereddate) AS bill_date,
                       lrm.custid,
                       COALESCE(lrm.name, '') AS patient_name,
                       COALESCE(lrm.mobileno, '') AS mobileno,
                       COALESCE(lrm.requestamount, 0)::float8 AS gross_amount,
                       (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0))::float8 AS discount_amount,
                       COALESCE(lrm.totalamount, 0)::float8 AS net_amount,
                       COALESCE(lrm.paidamount, 0)::float8 AS paid_amount,
                       {cancelReasonExpr} AS cancel_reason,
                       lrm.enteredbhcode,
                       lrm.cntcode,
                       lrm.usercode,
                       COALESCE(lrm.bill_category, 'HMS') AS bill_category
                  FROM lab_request_master lrm
                 WHERE {string.Join(" AND ", where)}
                 ORDER BY COALESCE(lrm.requestdatetime, lrm.entereddate) DESC
                 LIMIT 500";

            var rows = (await db.QueryAsync<dynamic>(sql, new
            {
                tenantCode,
                fromUtc,
                toUtc,
                bhcode,
                cntcode,
                like = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%"
            })).ToList();

            if (rows.Count == 0) return rows;

            var userMap = new Dictionary<int, string>();
            try
            {
                var users = await db.QueryAsync<(int user_code, string name)>(@"
                    SELECT user_code::int AS user_code, TRIM(name) AS name
                      FROM mastertenant.user_master
                     WHERE tenant_code = @tenantCode
                       AND COALESCE(deleted, false) = false
                       AND NULLIF(TRIM(name), '') IS NOT NULL",
                    new { tenantCode });
                foreach (var u in users)
                {
                    if (!userMap.ContainsKey(u.user_code))
                        userMap[u.user_code] = u.name;
                }
            }
            catch { }

            foreach (var r in rows)
            {
                var dict = (IDictionary<string, object?>)r;
                int uc = dict.TryGetValue("usercode", out var uv) && uv != null ? Convert.ToInt32(uv) : 0;
                dict["user_name"] = uc > 0 && userMap.TryGetValue(uc, out var uname) ? uname : (uc == 0 ? "Unknown" : $"User #{uc}");
            }

            return rows;
        }

        // ════════════════════════════════════════════════════════════════════════
        //  5. COUNTER SEED SESSIONS MANAGEMENT
        // ════════════════════════════════════════════════════════════════════════

        public async Task<(string status, HmsCounterTimingDto? session)> OpenCounterShift(HmsCounterTiming req, string tenantCode)
        {
            using var db = GetConnection();
            var now = DateTime.UtcNow;

            // 1. Close any expired-but-unswept shift for this counter, so it never blocks a new one
            await db.ExecuteAsync(
                @"UPDATE counter_timing SET todate = planned_to, close_type = 'AUTO'
          WHERE bhcode=@bhcode AND cntcode=@cntcode AND tenant_code=@tenantCode
            AND todate IS NULL AND planned_to IS NOT NULL AND planned_to <= @now",
                new { bhcode = req.bhcode, cntcode = req.cntcode, tenantCode, now });

            // 2. Is a live shift still open?
            var running = await db.QueryFirstOrDefaultAsync<HmsCounterTiming>(
                @"SELECT * FROM counter_timing
          WHERE bhcode=@bhcode AND cntcode=@cntcode AND todate IS NULL AND tenant_code=@tenantCode LIMIT 1",
                new { bhcode = req.bhcode, cntcode = req.cntcode, tenantCode });
            if (running != null)
                return ("An active shift counter is currently operational for this target interface window.", null);

            // 3. Default counterdate BEFORE using it
            var counterDate = req.counterdate?.Date ?? TimeZoneInfo.ConvertTimeFromUtc(now, Tz).Date;

            int shiftNo = await db.ExecuteScalarAsync<int>(
                @"SELECT COALESCE(MAX(shiftsno), 0) + 1 FROM counter_timing
          WHERE bhcode=@bhcode AND cntcode=@cntcode AND counterdate=@counterDate::date AND tenant_code=@tenantCode",
                new { bhcode = req.bhcode, cntcode = req.cntcode, counterDate, tenantCode });

            // 4. Read the lab setting
            var setting = await db.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT shift_timing_mode, shift_end_time FROM lab_settings
          WHERE tenant_code=@tenantCode AND deleted=false
            AND (bh_code=@bh OR bh_code=0 OR bh_code IS NULL)
          ORDER BY (bh_code=@bh) DESC NULLS LAST LIMIT 1",
                new { bh = req.bhcode, tenantCode });

            string mode = ((string?)setting?.shift_timing_mode ?? "VARIABLE").ToUpper();

            // 5. Fill everything, then insert ONCE
            req.cnttid = Guid.NewGuid().ToString();
            req.shiftsno = shiftNo;
            req.counterdate = counterDate;
            req.fromdate = now;
            req.todate = null;
            req.shift_mode = mode;
            req.planned_to = ComputePlannedEndUtc(now, mode, (string?)setting?.shift_end_time);
            req.close_type = null;
            req.tenant_code = tenantCode;

            await db.InsertAsync(req);

            var mapped = await EvaluateShiftProfiling(req.cnttid, tenantCode);
            return ("SUCCESS", mapped);
        }

        public async Task<string> CloseCounterShift(CloseCounterRequest req, string tenantCode)
        {
            using var db = GetConnection();
            var shift = await db.QueryFirstOrDefaultAsync<HmsCounterTiming>(
                "SELECT * FROM counter_timing WHERE cnttid=@cnttid AND tenant_code=@tenantCode",
                new { cnttid = req.cnttid, tenantCode });

            if (shift == null) return "Shift not found.";
            if (shift.todate != null) return "SUCCESS";               // already closed (auto or manual): treat as done

            var now = DateTime.UtcNow;

            // Planned time reached (1-minute tolerance for client clock drift) -> close AT the planned time
            if (shift.planned_to != null && now >= shift.planned_to.Value.AddSeconds(-60))
            {
                await db.ExecuteAsync(
                    "UPDATE counter_timing SET todate=@t, close_type='AUTO' WHERE cnttid=@id AND tenant_code=@tenantCode AND todate IS NULL",
                    new { t = shift.planned_to, id = shift.cnttid, tenantCode });
                return "SUCCESS";
            }

            if (shift.shift_mode == "FIXED")
                return "This is a fixed-timing shift. It will close automatically at the scheduled time.";

            // VARIABLE, before midnight: take the moment they click End Shift
            await db.ExecuteAsync(
                "UPDATE counter_timing SET todate=@now, close_type='MANUAL' WHERE cnttid=@id AND tenant_code=@tenantCode AND todate IS NULL",
                new { now, id = shift.cnttid, tenantCode });
            return "SUCCESS";
        }

        // ════════════════════════════════════════════════════════════════════════
        //  6. READ DATA QUERIES & ANALYTICAL COMPILATIONS
        // ════════════════════════════════════════════════════════════════════════

        public async Task<HmsBillResponse?> FetchBillRecordByGuid(string requestGuid, string tenantCode)
        {
            using var db = GetConnection();
            var master = await db.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT rm.*, bm.name as countername, dm.name as doctor_name 
                  FROM lab_request_master rm 
                  LEFT JOIN billno_master bm ON rm.bncode = bm.bncode AND rm.tenant_code = bm.tenant_code
                  LEFT JOIN LATERAL (
                      SELECT d.name
                      FROM doctor_master d
                      WHERE d.dcode = rm.dcode
                        AND d.tenant_code = rm.tenant_code
                        AND COALESCE(d.deleted, false) = false
                      LIMIT 1
                  ) dm ON true
                  WHERE rm.requestguid = @requestGuid AND rm.tenant_code = @tenantCode", new { requestGuid, tenantCode });

            if (master == null) return null;

            var items = await db.QueryAsync<HmsBillLineResponse>(
                @"SELECT requestdetailsid, chargetype as charge_type, item_name, tcode, item_ref_id, 
                         testrate as unit_rate, testamount as amount, discount, discountper as discount_per, newamount as final_amount, qty, gstper as gst_per, gstamount as gst_amount
                  FROM lab_request_details 
                  WHERE requestguid = @requestGuid AND tenant_code = @tenantCode ORDER BY testsno ASC", new { requestGuid, tenantCode });

            var receiptProfile = await db.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT r.receiptguid, r.receiptsnoprint, r.receiptbarcode 
                  FROM receipt_details d
                  INNER JOIN receipt_master r ON d.receiptguid = r.receiptguid
                  WHERE d.requestguid = @requestGuid AND r.isdeleted = false AND r.tenant_code = @tenantCode LIMIT 1", new { requestGuid, tenantCode });

            double totalInvoiceLimit = (double)(master.totalamount ?? 0.0);
            double recognizedCollections = (double)(master.paidamount ?? 0.0);
            double computedDifference = totalInvoiceLimit - recognizedCollections;

            return new HmsBillResponse
            {
                requestguid = master.requestguid,
                op_id = master.opvisitid,
                ip_id = master.ip_id,
                bill_no = master.requestsnoprint,
                barcode = master.requestbarcode,
                bill_date = master.requestdatetime,
                custid = master.custid,
                patient_name = master.name,
                gender = master.gender,
                dateofbirth = master.dateofbirth,
                mobileno = master.mobileno,
                ageyears = master.ageyears,
                dcode = (int?)master.dcode,
                doctor_name = (string?)master.doctor_name,
                enteredbhcode = master.enteredbhcode,
                cntcode = (int?)master.cntcode,
                cnttid = master.cnttid,
                tmcode = master.tmcode,
                gross_amount = master.requestamount,
                discount_amount = (double)(master.discountamount ?? 0.0) + (double)(master.specialdiscount ?? 0.0) + (double)(master.ourdiscount ?? 0.0),
                general_concession_per = master.discountper,
                general_concession_amount = master.discountamount,
                referral_concession_per = master.ourdispercentage,
                referral_concession_amount = master.ourdiscount,
                referral_concession_reason = master.referral_concession_reason,
                tax_amount = master.taxamount,
                net_amount = totalInvoiceLimit,
                paid_amount = recognizedCollections,
                balance_amount = computedDifference < 0.01 ? 0.0 : computedDifference,
                is_settled = (computedDifference <= 0.05),
                pmc1 = master.pmc1,
                pmc2 = master.pmc2,
                pmc3 = master.pmc3,
                pmc1_amount = master.pmc1_amount,
                pmc2_amount = master.pmc2_amount,
                pmc3_amount = master.pmc3_amount,
                counter_name = master.countername,
                receiptguid = receiptProfile?.receiptguid,
                receipt_no = receiptProfile?.receiptsnoprint,
                receipt_barcode = receiptProfile?.receiptbarcode,
                advance_amount = (double?)(master.advanceamount ?? 0.0),
                cancel_reason = master is IDictionary<string, object> dict && dict.TryGetValue("cancel_reason", out var crVal) ? crVal?.ToString() : null,
                items = items.ToList()
            };
        }

        public async Task<(List<HmsBillSummary> data, int totalCount)> QueryPaginatedBillsList(HmsBillFilterRequest filter, string tenantCode)
        {
            using var db = GetConnection();
            var parameters = new DynamicParameters();
            parameters.Add("tenantCode", tenantCode);

            string queryConditions = "WHERE m.bill_category = 'HMS' AND m.tenant_code = @tenantCode ";

            if (filter.is_cancelled != true)
            {
                queryConditions += " AND COALESCE(m.isdeleted, false) = false AND COALESCE(m.deleted, false) = false ";
            }

            if (filter.bhcode.HasValue)
            {
                queryConditions += " AND m.enteredbhcode = @bhcode ";
                parameters.Add("bhcode", filter.bhcode);
            }
            if (filter.cntcode.HasValue)
            {
                queryConditions += " AND m.cntcode = @cntcode ";
                parameters.Add("cntcode", filter.cntcode);
            }
            if (filter.fromdate.HasValue)
            {
                DateTime fromUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(filter.fromdate.Value.Date, DateTimeKind.Unspecified), Tz);
                queryConditions += " AND m.requestdatetime >= @fromdate ";
                parameters.Add("fromdate", fromUtc);
            }
            if (filter.todate.HasValue)
            {
                DateTime toUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(filter.todate.Value.Date.AddDays(1), DateTimeKind.Unspecified), Tz);
                queryConditions += " AND m.requestdatetime < @todate ";
                parameters.Add("todate", toUtc);
            }
            if (filter.custid.HasValue)
            {
                queryConditions += " AND m.custid = @custid ";
                parameters.Add("custid", filter.custid);
            }
            if (filter.pendingonly == true)
            {
                queryConditions += " AND (m.totalamount - m.paidamount) > 0.05 ";
            }
            if (!string.IsNullOrEmpty(filter.search))
            {
                queryConditions += " AND (m.name ILIKE @searchTerm OR m.requestsnoprint ILIKE @searchTerm OR m.mobileno ILIKE @searchTerm) ";
                parameters.Add("searchTerm", $"%{filter.search}%");
            }
            if (filter.ip_id.HasValue)
            {
                queryConditions += " AND m.ip_id = @ip_id ";
                parameters.Add("ip_id", filter.ip_id);
            }
            string totalSumQuery = $"SELECT COUNT(*) FROM lab_request_master m {queryConditions}";
            int aggregatedCount = await db.ExecuteScalarAsync<int>(totalSumQuery, parameters);

            int rowsOffset = (filter.page - 1) * filter.pagesize;
            parameters.Add("limit", filter.pagesize);
            parameters.Add("offset", rowsOffset);

            string structuralFetchQuery = $@"
    SELECT m.requestguid, m.ip_id, m.requestsnoprint as bill_no, m.name as patient_name, m.mobileno, 
           m.requestdatetime as bill_date, m.requestamount as gross_amount, 
           (COALESCE(m.discountamount,0) + COALESCE(m.specialdiscount,0)) as discount_amount,
           m.totalamount as net_amount, m.paidamount as paid_amount, 
           m.enteredbhcode, m.cntcode,
           m.opvisitid, m.dateofbirth, m.dcode, dm.name as doctor_name, m.usercode,
           (COALESCE(m.isdeleted, false) = true OR COALESCE(m.deleted, false) = true) AS is_cancelled,
           m.cancel_reason,
           CASE 
             WHEN m.ip_id IS NOT NULL THEN 'IP' 
             WHEN m.opvisitid IS NOT NULL THEN 'OP' 
             ELSE 'LAB' 
           END as type
    FROM lab_request_master m
    LEFT JOIN LATERAL (
        SELECT d.name
        FROM doctor_master d
        WHERE d.dcode = m.dcode
          AND d.tenant_code = m.tenant_code
          AND COALESCE(d.deleted, false) = false
        LIMIT 1
    ) dm ON true
    {queryConditions}
    ORDER BY m.requestdatetime DESC 
    LIMIT @limit OFFSET @offset";

            var dataRows = await db.QueryAsync<HmsBillSummary>(structuralFetchQuery, parameters);
            var listings = dataRows.Select(x => {
                double computedDiff = (x.net_amount ?? 0) - (x.paid_amount ?? 0);
                x.balance_amount = computedDiff < 0.01 ? 0 : computedDiff;
                x.is_settled = (computedDiff <= 0.05);
                return x;
            }).ToList();

            return (listings, aggregatedCount);
        }

        public async Task<(List<HmsBillSummary> data, int totalCount)> QueryOpIpPaginatedBillsList(
            HmsOpIpBillFilterRequest filter, string tenantCode)
        {
            using var db = GetConnection();
            var parameters = new DynamicParameters();
            parameters.Add("tenantCode", tenantCode);

            string queryConditions = "WHERE m.bill_category = 'HMS' AND m.tenant_code = @tenantCode ";

            if (filter.is_cancelled != true)
            {
                queryConditions += " AND COALESCE(m.isdeleted, false) = false AND COALESCE(m.deleted, false) = false ";
            }

            string? normalizedType = string.IsNullOrWhiteSpace(filter.bill_type)
                ? null
                : filter.bill_type.Trim().ToUpperInvariant();

            if (normalizedType == "OP")
            {
                queryConditions += " AND m.ip_id IS NULL AND m.opvisitid IS NOT NULL AND TRIM(m.opvisitid) <> '' ";
            }
            else if (normalizedType == "IP")
            {
                queryConditions += " AND m.ip_id IS NOT NULL ";
            }
            else
            {
                queryConditions += " AND (m.ip_id IS NOT NULL OR (m.opvisitid IS NOT NULL AND TRIM(m.opvisitid) <> '')) ";
            }

            if (filter.bhcode.HasValue)
            {
                queryConditions += " AND m.enteredbhcode = @bhcode ";
                parameters.Add("bhcode", filter.bhcode);
            }
            if (filter.cntcode.HasValue)
            {
                queryConditions += " AND m.cntcode = @cntcode ";
                parameters.Add("cntcode", filter.cntcode);
            }
            if (filter.fromdate.HasValue)
            {
                DateTime fromUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(filter.fromdate.Value.Date, DateTimeKind.Unspecified), Tz);
                queryConditions += " AND m.requestdatetime >= @fromdate ";
                parameters.Add("fromdate", fromUtc);
            }
            if (filter.todate.HasValue)
            {
                DateTime toUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(filter.todate.Value.Date.AddDays(1), DateTimeKind.Unspecified), Tz);
                queryConditions += " AND m.requestdatetime < @todate ";
                parameters.Add("todate", toUtc);
            }
            if (filter.custid.HasValue)
            {
                queryConditions += " AND m.custid = @custid ";
                parameters.Add("custid", filter.custid);
            }
            if (filter.pendingonly == true)
            {
                queryConditions += " AND (m.totalamount - m.paidamount) > 0.05 ";
            }
            if (!string.IsNullOrEmpty(filter.search))
            {
                queryConditions += " AND (m.name ILIKE @searchTerm OR m.requestsnoprint ILIKE @searchTerm OR m.mobileno ILIKE @searchTerm) ";
                parameters.Add("searchTerm", $"%{filter.search}%");
            }
            if (filter.ip_id.HasValue)
            {
                queryConditions += " AND m.ip_id = @ip_id ";
                parameters.Add("ip_id", filter.ip_id);
            }

            string totalSumQuery = $"SELECT COUNT(*) FROM lab_request_master m {queryConditions}";
            int aggregatedCount = await db.ExecuteScalarAsync<int>(totalSumQuery, parameters);

            int rowsOffset = (filter.page - 1) * filter.pagesize;
            parameters.Add("limit", filter.pagesize);
            parameters.Add("offset", rowsOffset);

            string structuralFetchQuery = $@"
    SELECT m.requestguid, m.ip_id, m.requestsnoprint as bill_no, m.name as patient_name, m.mobileno, 
           m.requestdatetime as bill_date, m.requestamount as gross_amount, 
           (COALESCE(m.discountamount,0) + COALESCE(m.specialdiscount,0)) as discount_amount,
           m.totalamount as net_amount, m.paidamount as paid_amount, 
           m.enteredbhcode, m.cntcode,
           m.opvisitid, m.dateofbirth, m.dcode, dm.name as doctor_name, m.usercode,
           (COALESCE(m.isdeleted, false) = true OR COALESCE(m.deleted, false) = true) AS is_cancelled,
           m.cancel_reason,
           CASE 
             WHEN m.ip_id IS NOT NULL THEN 'IP' 
             WHEN m.opvisitid IS NOT NULL THEN 'OP' 
             ELSE 'LAB' 
           END as type
    FROM lab_request_master m
    LEFT JOIN LATERAL (
        SELECT d.name
        FROM doctor_master d
        WHERE d.dcode = m.dcode
          AND d.tenant_code = m.tenant_code
          AND COALESCE(d.deleted, false) = false
        LIMIT 1
    ) dm ON true
    {queryConditions}
    ORDER BY m.requestdatetime DESC 
    LIMIT @limit OFFSET @offset";

            var dataRows = await db.QueryAsync<HmsBillSummary>(structuralFetchQuery, parameters);
            var listings = dataRows.Select(x => {
                double computedDiff = (x.net_amount ?? 0) - (x.paid_amount ?? 0);
                x.balance_amount = computedDiff < 0.01 ? 0 : computedDiff;
                x.is_settled = (computedDiff <= 0.05);
                return x;
            }).ToList();

            return (listings, aggregatedCount);
        }

        public async Task<HmsCounterTimingDto?> EvaluateShiftProfiling(string sessionId, string tenantCode)
        {
            using var db = GetConnection();
            return await db.QueryFirstOrDefaultAsync<HmsCounterTimingDto>(
                @"SELECT c.*, b.name as counter_name,
                         CASE WHEN c.todate IS NULL THEN true ELSE false END as is_open,
                         CASE WHEN c.todate IS NOT NULL THEN true ELSE false END as is_closed
                  FROM counter_timing c
                  LEFT JOIN billno_master b ON c.cntcode = b.cntcode AND c.tenant_code = b.tenant_code
                  WHERE c.cnttid = @sessionId AND c.tenant_code = @tenantCode LIMIT 1", new { sessionId, tenantCode });
        }

        public async Task<List<HmsDailyCollectionDto>> ExtractDailyCollectionSummaryReport(int branchCode, DateTime reportingDay, string tenantCode)
        {
            using var db = GetConnection();
            string compilationRawQuery = @"
                SELECT 
                    @reportingDay::DATE as date,
                    m.enteredbhcode as bhcode,
                    m.cntcode,
                    bm.name as counter_name,
                    COUNT(m.requestguid)::INT as total_bills,
                    SUM(COALESCE(m.requestamount, 0))::DOUBLE PRECISION as gross_amount,
                    SUM(COALESCE(m.discountamount, 0) + COALESCE(m.specialdiscount, 0))::DOUBLE PRECISION as discount_amount,
                    SUM(COALESCE(m.totalamount, 0))::DOUBLE PRECISION as net_amount,
                    SUM(COALESCE(m.pmc1, 0))::DOUBLE PRECISION as collected_cash,
                    SUM(COALESCE(m.pmc2, 0))::DOUBLE PRECISION as collected_card,
                    SUM(COALESCE(m.pmc3, 0))::DOUBLE PRECISION as collected_upi,
                    SUM(COALESCE(m.paidamount, 0))::DOUBLE PRECISION as total_collected
                FROM lab_request_master m
                LEFT JOIN billno_master bm ON m.cntcode = bm.cntcode AND m.tenant_code = bm.tenant_code
                WHERE m.enteredbhcode = @branchCode 
                  AND m.requestdatetime::DATE = @reportingDay::DATE 
                  AND m.isdeleted = false 
                  AND m.bill_category = 'HMS'
                  AND m.tenant_code = @tenantCode
                GROUP BY m.enteredbhcode, m.cntcode, bm.name";

            var summaryList = await db.QueryAsync<HmsDailyCollectionDto>(compilationRawQuery, new { branchCode, reportingDay = reportingDay.Date, tenantCode });
            return summaryList.Select(x => {
                double diff = x.net_amount - x.total_collected;
                x.pending_amount = diff < 0.01 ? 0 : diff;
                return x;
            }).ToList();
        }

        // ════════════════════════════════════════════════════════════════════════
        //  7. RESTART-FLAG HELPERS
        // ════════════════════════════════════════════════════════════════════════

        // put this in HmsBillingClass, call it right before InsertAsync/UpdateAsync
        private static void EnforceSingleRestartMode(HmsBillNoMaster row)
        {
            // Precedence order mirrors ShouldResetSequence: daily > monthly > FY > CY
            if (row.restartdaily == true)
            {
                row.restartmonthly = false;
                row.restartfinancialyear = false;
                row.restartcalendaryear = false;
            }
            else if (row.restartmonthly == true)
            {
                row.restartdaily = false;
                row.restartfinancialyear = false;
                row.restartcalendaryear = false;
            }
            else if (row.restartfinancialyear == true)
            {
                row.restartdaily = false;
                row.restartmonthly = false;
                row.restartcalendaryear = false;
            }
            else if (row.restartcalendaryear == true)
            {
                row.restartdaily = false;
                row.restartmonthly = false;
                row.restartfinancialyear = false;
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // EnforceBillNoBusinessRules — normalizes a billno_master row before save.
        // Sample-number rows AND receipt-number rows are treated identically here:
        // the admin's chosen scope (branch/counter/global) and restart method
        // (daily/monthly/FY/CY) are both respected as configured — we only make
        // sure a single restart flag is active at a time.
        // ────────────────────────────────────────────────────────────────────────
        private static void EnforceBillNoBusinessRules(HmsBillNoMaster row)
        {
            EnforceSingleRestartMode(row);
        }

        /// <summary>
        /// Decides whether the running sequence should restart, based on which restart* flag
        /// is configured on billno_master and the gap between last_used_date and "today".
        /// Precedence when more than one flag is set: daily > monthly > financial year > calendar year.
        /// </summary>
        private static bool ShouldResetSequence(DateTime? lastUsedDate, DateTime today, HmsBillNoMaster master)
        {
            if (lastUsedDate == null) return false;
            var last = lastUsedDate.Value.Date;

            if (master.restartdaily == true)
                return last != today;

            if (master.restartmonthly == true)
                return last.Year != today.Year || last.Month != today.Month;

            if (master.restartfinancialyear == true)
                return FinancialYearOf(last) != FinancialYearOf(today);

            if (master.restartcalendaryear == true)
                return last.Year != today.Year;

            return false; // no restart policy set -> sequence runs indefinitely, as it does today
        }

        private const int FY_START_MONTH = 4; // assumes April–March FY (India); change if different

        private static int FinancialYearOf(DateTime date)
            => date.Month >= FY_START_MONTH ? date.Year : date.Year - 1;

        private static string BuildPeriod(HmsBillNoMaster cfg, DateTime today)
        {
            if (cfg.restartfinancialyear == true)
            { int fy = FinancialYearOf(today); return $"{fy % 100:D2}-{(fy + 1) % 100:D2}"; }
            if (cfg.restartdaily == true) return today.ToString("dd/MM/yyyy");
            if (cfg.restartmonthly == true) return today.ToString("MM/yyyy");
            return today.Year.ToString();
        }

        private string? ValidateBillRequest(CreateHmsBillRequest requestPayload)
        {
            if (requestPayload == null) return "Missing structural parameter body array context contents.";
            if (string.IsNullOrEmpty(requestPayload.patient_name)) return "Patient nomenclature descriptor context must contain value parameters.";
            if (requestPayload.items == null || !requestPayload.items.Any()) return "Invoice payload does not define child operational data line line-items.";

            foreach (var element in requestPayload.items)
            {
                if (string.IsNullOrEmpty(element.item_name) && !element.tcode.HasValue)
                    return "Item descriptions require alternate literal content names when code master markers are unavailable.";
                if ((element.amount ?? 0) < 0) return "Line calculation properties cannot process negative evaluation values.";
            }

            if (((requestPayload.ourdiscount ?? 0) > 0 || (requestPayload.ourdispercentage ?? 0) > 0)
                && string.IsNullOrWhiteSpace(requestPayload.referral_concession_reason))
                return "Referral concession reason is required (who approved it and why).";

            return null;
        }
        // ════════════════════════════════════════════════════════════════════════
        //  8. BILLNO MASTER CONFIGURATION (Bill / Receipt / Sample number setup)
        // ════════════════════════════════════════════════════════════════════════

        public async Task<(string status, BillNoMasterResponse? data)> CreateBillNoConfig(
            CreateBillNoMasterRequest req, string tenantCode)
        {
            if (string.IsNullOrWhiteSpace(req.name))
                return ("Configuration name is required.", null);
            if (string.IsNullOrWhiteSpace(req.shortname))
                return ("Short code (prefix, e.g. 'BILL', 'RCP') is required.", null);
            if (req.shortname.Length > 10)
                return ("Short code must be 10 characters or fewer.", null);

            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                // Guard against duplicate "type" configs for the same scope when isdefault=true.
                // Only one default bill-number config and one default receipt-number config
                // should exist per tenant (mirrors how CreateBill/GenerateReceiptLog pick "LIMIT 1").
                if (req.isdefault)
                {
                    var clashing = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                        @"SELECT * FROM billno_master
                   WHERE tenant_code = @t AND deleted = false
                     AND isreceiptno = @isrcpt AND issampleno = @issample
                     AND isdefault = true
                   LIMIT 1",
                        new { t = tenantCode, isrcpt = req.isreceiptno, issample = req.issampleno }, tx);

                    if (clashing != null)
                        return ($"A default configuration of this type already exists: '{clashing.name}' " +
                                $"(bncode={clashing.bncode}). Update or delete it first, or set isdefault=false.", null);
                }

                await db.ExecuteAsync(
   "SELECT pg_advisory_xact_lock(hashtext(@t))",
   new { t = tenantCode }, tx);

                // Safe MAX after lock acquired
                decimal nextCode = await db.ExecuteScalarAsync<decimal>(
                    @"SELECT COALESCE(MAX(bncode), 0) + 1 FROM billno_master WHERE tenant_code = @t",
                    new { t = tenantCode }, tx);

                var row = new HmsBillNoMaster
                {
                    bncode = nextCode,
                    orderno = req.orderno,
                    name = req.name,
                    shortname = req.shortname.ToUpper(),
                    bhcode = req.bhcode,
                    cntcode = req.cntcode,
                    isdefault = req.isdefault,
                    allbranch = req.allbranch,
                    allcounter = req.allcounter,
                    restartfinancialyear = req.restartfinancialyear,
                    restartcalendaryear = req.restartcalendaryear,
                    restartmonthly = req.restartmonthly,
                    restartdaily = req.restartdaily,
                    issampleno = req.issampleno,
                    isreceiptno = req.isreceiptno,
                    deleted = false,
                    tenant_code = tenantCode,
                    usercode = req.usercode ?? 0,
                    computercode = req.computercode ?? 0,
                    entereddate = DateTime.UtcNow,
                    ibsdate = DateTime.UtcNow
                };

                // Enforces: receipt configs => allbranch+allcounter+restartcalendaryear;
                // bill/sample configs => single active restart flag as configured.
                EnforceBillNoBusinessRules(row);

                await db.InsertAsync(row, tx);
                tx.Commit();

                return ("SUCCESS", MapToResponse(row, 0));
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "CreateBillNoConfig failed.");
                return ($"Transaction error: {ex.Message}", null);
            }
        }

        public async Task<(string status, BillNoMasterResponse? data)> UpdateBillNoConfig(
            UpdateBillNoMasterRequest req, string tenantCode)
        {
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var existing = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                    "SELECT * FROM billno_master WHERE bncode = @bn AND tenant_code = @t",
                    new { bn = req.bncode, t = tenantCode }, tx);

                if (existing == null) return ("Configuration not found.", null);
                if (existing.deleted) return ("Cannot update a deleted configuration. Restore it first.", null);

                if (req.name != null) existing.name = req.name;
                if (req.shortname != null) existing.shortname = req.shortname.ToUpper();
                if (req.orderno.HasValue) existing.orderno = req.orderno.Value;
                if (req.bhcode.HasValue) existing.bhcode = req.bhcode;
                if (req.cntcode.HasValue) existing.cntcode = req.cntcode;
                if (req.isdefault.HasValue) existing.isdefault = req.isdefault;
                if (req.allbranch.HasValue) existing.allbranch = req.allbranch;
                if (req.allcounter.HasValue) existing.allcounter = req.allcounter;
                if (req.restartfinancialyear.HasValue) existing.restartfinancialyear = req.restartfinancialyear;
                if (req.restartcalendaryear.HasValue) existing.restartcalendaryear = req.restartcalendaryear;
                if (req.restartmonthly.HasValue) existing.restartmonthly = req.restartmonthly;
                if (req.restartdaily.HasValue) existing.restartdaily = req.restartdaily;
                if (req.issampleno.HasValue) existing.issampleno = req.issampleno;
                if (req.isreceiptno.HasValue) existing.isreceiptno = req.isreceiptno;

                // Enforces: receipt configs => allbranch+allcounter+restartcalendaryear;
                // bill/sample configs => single active restart flag as configured.
                EnforceBillNoBusinessRules(existing);

                // Re-check default clash if isdefault is being turned on
                if (existing.isdefault == true)
                {
                    var clashing = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                        @"SELECT * FROM billno_master
                   WHERE tenant_code = @t AND deleted = false AND bncode <> @bn
                     AND isreceiptno = @isrcpt AND issampleno = @issample
                     AND isdefault = true
                   LIMIT 1",
                        new { t = tenantCode, bn = existing.bncode, isrcpt = existing.isreceiptno, issample = existing.issampleno }, tx);

                    if (clashing != null)
                        return ($"Another default configuration of this type already exists: '{clashing.name}'.", null);
                }

                await db.UpdateAsync(existing, tx);
                tx.Commit();

                int inUse = await CountSequenceRows(existing.bncode, tenantCode);
                return ("SUCCESS", MapToResponse(existing, inUse));
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "UpdateBillNoConfig failed for bncode={bn}", req.bncode);
                return ($"Transaction error: {ex.Message}", null);
            }
        }

        public async Task<string> DeleteBillNoConfig(DeleteBillNoMasterRequest req, string tenantCode)
        {
            using var db = GetConnection();

            var existing = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                "SELECT * FROM billno_master WHERE bncode = @bn AND tenant_code = @t",
                new { bn = req.bncode, t = tenantCode });

            if (existing == null) return "Configuration not found.";
            if (existing.deleted) return "Configuration is already deleted.";

            // Warn rather than block — sequence rows just stop advancing for this config once it's soft-deleted.
            // Bills already created referencing this bncode are unaffected (they keep their own bncode value).
            await db.ExecuteAsync(
                "UPDATE billno_master SET deleted = true WHERE bncode = @bn AND tenant_code = @t",
                new { bn = req.bncode, t = tenantCode });

            return "SUCCESS";
        }

        public async Task<(string status, BillNoMasterResponse? data)> RestoreBillNoConfig(
            decimal bncode, string tenantCode)
        {
            using var db = GetConnection();

            var existing = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                "SELECT * FROM billno_master WHERE bncode = @bn AND tenant_code = @t",
                new { bn = bncode, t = tenantCode });

            if (existing == null) return ("Configuration not found.", null);
            if (!existing.deleted) return ("Configuration is not deleted.", null);

            await db.ExecuteAsync(
                "UPDATE billno_master SET deleted = false WHERE bncode = @bn AND tenant_code = @t",
                new { bn = bncode, t = tenantCode });

            existing.deleted = false;
            int inUse = await CountSequenceRows(bncode, tenantCode);
            return ("SUCCESS", MapToResponse(existing, inUse));
        }

        public async Task<BillNoMasterResponse?> GetBillNoConfigByCode(decimal bncode, string tenantCode)
        {
            using var db = GetConnection();
            var row = await db.QueryFirstOrDefaultAsync<HmsBillNoMaster>(
                "SELECT * FROM billno_master WHERE bncode = @bn AND tenant_code = @t",
                new { bn = bncode, t = tenantCode });

            if (row == null) return null;
            int inUse = await CountSequenceRows(bncode, tenantCode);
            return MapToResponse(row, inUse);
        }

        public async Task<(List<BillNoMasterResponse> data, int totalCount)> GetBillNoConfigList(
            BillNoMasterFilterRequest filter, string tenantCode)
        {
            using var db = GetConnection();
            var p = new DynamicParameters();
            p.Add("t", tenantCode);

            string where = "WHERE tenant_code = @t ";

            if (filter.includeDeleted != true)
                where += " AND deleted = false ";
            if (filter.isreceiptno.HasValue)
            {
                where += " AND isreceiptno = @isrcpt ";
                p.Add("isrcpt", filter.isreceiptno);
            }
            if (filter.issampleno.HasValue)
            {
                where += " AND issampleno = @issample ";
                p.Add("issample", filter.issampleno);
            }
            if (!string.IsNullOrEmpty(filter.search))
            {
                where += " AND (name ILIKE @s OR shortname ILIKE @s) ";
                p.Add("s", $"%{filter.search}%");
            }

            int total = await db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM billno_master {where}", p);

            int offset = (filter.page - 1) * filter.pagesize;
            p.Add("limit", filter.pagesize);
            p.Add("offset", offset);

            var rows = (await db.QueryAsync<HmsBillNoMaster>(
                $@"SELECT * FROM billno_master {where}
           ORDER BY isreceiptno ASC, issampleno ASC, bncode ASC
           LIMIT @limit OFFSET @offset", p)).ToList();

            var results = new List<BillNoMasterResponse>();
            foreach (var row in rows)
            {
                int inUse = await CountSequenceRows(row.bncode, tenantCode);
                results.Add(MapToResponse(row, inUse));
            }

            return (results, total);
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        private async Task<int> CountSequenceRows(decimal bncode, string tenantCode)
        {
            using var db = GetConnection();
            return await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM billno_sequence WHERE bncode = @bn AND tenant_code = @t",
                new { bn = bncode, t = tenantCode });
        }

        private BillNoMasterResponse MapToResponse(HmsBillNoMaster row, int inUse) => new()
        {
            bncode = row.bncode,
            name = row.name,
            shortname = row.shortname,
            orderno = row.orderno,
            bhcode = row.bhcode,
            cntcode = row.cntcode,
            isdefault = row.isdefault,
            allbranch = row.allbranch,
            allcounter = row.allcounter,
            restartfinancialyear = row.restartfinancialyear,
            restartcalendaryear = row.restartcalendaryear,
            restartmonthly = row.restartmonthly,
            restartdaily = row.restartdaily,
            issampleno = row.issampleno,
            isreceiptno = row.isreceiptno,
            deleted = row.deleted,
            tenant_code = row.tenant_code,
            entereddate = row.entereddate,
            sequence_rows_in_use = inUse
        };
        // ════════════════════════════════════════════════════════════════════════
        //  9. DEDICATED BILL UPDATE
        // ════════════════════════════════════════════════════════════════════════

        public async Task<(string status, UpdateHmsBillResponse? data)> UpdateBillDedicated(
    UpdateHmsBillRequest req, string tenantCode)
        {
            // ── Validations ───────────────────────────────────────────────────
            if (string.IsNullOrWhiteSpace(req.requestguid))
                return ("requestguid is required for update.", null);
            if (string.IsNullOrWhiteSpace(req.patient_name))
                return ("Patient name is required.", null);
            if (req.items == null || !req.items.Any())
                return ("At least one line item is required.", null);

            foreach (var item in req.items)
            {
                if (string.IsNullOrWhiteSpace(item.item_name) && !item.tcode.HasValue)
                    return ("Each item must have either item_name or tcode.", null);
                if ((item.amount ?? 0) < 0)
                    return ("Item amount cannot be negative.", null);
            }

            if (((req.ourdiscount ?? 0) > 0 || (req.ourdispercentage ?? 0) > 0)
                && string.IsNullOrWhiteSpace(req.referral_concession_reason))
                return ("Referral concession reason is required (who approved it and why).", null);

            bool wantsAdvanceRevert = req.revert_all_advance == true || (req.revert_advance_amount ?? 0) > 0.01;
            HmsAdvanceRevertResult? revertResult = null;

            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                // ── Fetch existing bill (lock row) ────────────────────────────
                var existing = await db.QueryFirstOrDefaultAsync<HmsLabRequestMaster>(
                    @"SELECT * FROM lab_request_master
               WHERE requestguid = @rg AND tenant_code = @t
               FOR UPDATE",
                    new { rg = req.requestguid, t = tenantCode }, tx);

                if (existing == null)
                    return ("Bill not found.", null);
                if (existing.isdeleted == true || existing.deleted == true)
                    return ("Cannot update a cancelled bill.", null);

                // ── Recalculate amounts ───────────────────────────────────────
                double lineGrossTotal = req.items.Sum(x => x.amount ?? 0);
                double aggregateDiscount = (req.discountamount ?? 0) + (req.specialdiscount ?? 0) + (req.ourdiscount ?? 0);
                double netAmount = Math.Max(lineGrossTotal - aggregateDiscount, 0);

                // ── Apply changes to master ───────────────────────────────────
                existing.custid = req.custid ?? existing.custid;
                existing.name = req.patient_name ?? existing.name;
                existing.gender = req.gender ?? existing.gender;
                existing.dateofbirth = req.dateofbirth ?? existing.dateofbirth;
                existing.ageyears = req.ageyears ?? existing.ageyears;
                existing.agemonths = req.agemonths ?? existing.agemonths;
                existing.agedays = req.agedays ?? existing.agedays;
                existing.mobileno = req.mobileno ?? existing.mobileno;
                existing.address = req.address ?? existing.address;
                existing.areacode = req.areacode ?? existing.areacode;
                existing.dcode = req.dcode ?? existing.dcode;
                existing.consultantdcode = req.consultantdcode ?? existing.consultantdcode;
                existing.ftcode = req.ftcode ?? existing.ftcode;
                existing.pmcode = req.pmcode ?? existing.pmcode;
                existing.ctcode = req.ctcode ?? existing.ctcode;
                existing.ricode = req.ricode ?? existing.ricode;

                // ── Money / concession fields: the edit form is authoritative (null => 0) ──
                bool hasReferral = (req.ourdiscount ?? 0) > 0 || (req.ourdispercentage ?? 0) > 0;

                existing.discountper       = req.discountper ?? 0;
                existing.discountamount    = req.discountamount ?? 0;
                existing.specialdiscount   = req.specialdiscount ?? 0;
                existing.ourdispercentage  = req.ourdispercentage ?? 0;
                existing.ourdiscount       = req.ourdiscount ?? 0;
                existing.referral_concession_reason = hasReferral ? req.referral_concession_reason?.Trim() : null;

                existing.pmc1 = req.pmc1 ?? existing.pmc1;
                existing.pmc2 = req.pmc2 ?? existing.pmc2;
                existing.pmc3 = req.pmc3 ?? existing.pmc3;
                existing.pmc1_amount = req.pmc1_amount ?? existing.pmc1_amount;
                existing.pmc2_amount = req.pmc2_amount ?? existing.pmc2_amount;
                existing.pmc3_amount = req.pmc3_amount ?? existing.pmc3_amount;
                existing.iscashbill = req.iscashbill ?? existing.iscashbill;
                existing.iscreditbill = req.iscreditbill ?? existing.iscreditbill;
                existing.isinsurancepatient = req.isinsurancepatient ?? existing.isinsurancepatient;
                existing.policyno = req.policyno ?? existing.policyno;
                existing.authorisationno = req.authorisationno ?? existing.authorisationno;
                existing.concessionreason = req.concessionreason ?? existing.concessionreason;
                existing.card_refno = req.card_refno ?? existing.card_refno;
                existing.bank_app = req.bank_app ?? existing.bank_app;
                existing.sheet_id = req.sheet_id ?? existing.sheet_id;
                existing.opvisitid = req.op_id ?? existing.opvisitid;
                existing.ip_id = req.ip_id ?? existing.ip_id;
                existing.alteredbhcode = req.enteredbhcode ?? existing.alteredbhcode;
                existing.requestamount = lineGrossTotal;
                existing.totalamount = netAmount;

                double advToUse = (req.advanceamount ?? 0) > 0.001
                    ? req.advanceamount.Value
                    : (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase) ? (req.paidamount ?? 0) : 0);

                if (advToUse > 0.001 || (existing.advanceamount ?? 0) > 0.001)
                {
                    var custid = req.custid ?? existing.custid;
                    double used = await SyncBillAdvanceUsage(
                        db, tx, req.requestguid, custid, advToUse,
                        existing.usercode, existing.computercode,
                        existing.enteredbhcode, (int?)existing.cntcode, tenantCode,
                        existing.requestdatetime ?? existing.entereddate);
                    existing.advanceamount = used;
                    if ((req.paidamount ?? 0) < used)
                    {
                        existing.paidamount = used;
                    }
                    else if (req.paidamount.HasValue)
                    {
                        existing.paidamount = req.paidamount.Value;
                    }

                    // ── Re-align non-advance collection rows when advance is used ──
                    double remainingRealPaid = Math.Max(0, (existing.paidamount ?? 0) - used);
                    if (string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase) || used >= (existing.paidamount ?? 0))
                    {
                        remainingRealPaid = 0;
                    }

                    if (remainingRealPaid <= 0.001)
                    {
                        await db.ExecuteAsync(@"
                            UPDATE public.balancecollectionby
                            SET deleted = true
                            WHERE request_guid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                              AND COALESCE(deleted, false) = false;",
                            new { requestGuid = req.requestguid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_details
                            SET deleted = true
                            WHERE requestguid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND COALESCE(deleted, false) = false
                              AND receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_master
                                  WHERE tenant_code = @tenantCode
                                    AND receipttype <> 'ADVANCE'
                                    AND COALESCE(isdeleted, false) = false
                              );",
                            new { requestGuid = req.requestguid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_master rm
                            SET isdeleted = true, deleted = true
                            WHERE rm.tenant_code = @tenantCode
                              AND rm.receipttype <> 'ADVANCE'
                              AND COALESCE(rm.isdeleted, false) = false
                              AND rm.receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_details
                                  WHERE requestguid = @requestGuid AND tenant_code = @tenantCode)
                              AND NOT EXISTS (
                                  SELECT 1 FROM public.receipt_details rd
                                  WHERE rd.receiptguid = rm.receiptguid
                                    AND rd.tenant_code = rm.tenant_code
                                    AND COALESCE(rd.deleted, false) = false
                              );",
                            new { requestGuid = req.requestguid, tenantCode }, tx);
                    }
                    else
                    {
                        await db.ExecuteAsync(@"
                            UPDATE public.balancecollectionby
                            SET collectedamount = @remainingRealPaid
                            WHERE request_guid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                              AND COALESCE(deleted, false) = false;",
                            new { remainingRealPaid, requestGuid = req.requestguid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_details
                            SET receiptamount = @remainingRealPaid
                            WHERE requestguid = @requestGuid
                              AND tenant_code = @tenantCode
                              AND COALESCE(deleted, false) = false
                              AND receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_master
                                  WHERE tenant_code = @tenantCode
                                    AND receipttype <> 'ADVANCE'
                                    AND COALESCE(isdeleted, false) = false
                              );",
                            new { remainingRealPaid, requestGuid = req.requestguid, tenantCode }, tx);

                        await db.ExecuteAsync(@"
                            UPDATE public.receipt_master rm
                            SET amountpaid = @remainingRealPaid
                            WHERE rm.tenant_code = @tenantCode
                              AND rm.receipttype <> 'ADVANCE'
                              AND COALESCE(rm.isdeleted, false) = false
                              AND rm.receiptguid IN (
                                  SELECT receiptguid FROM public.receipt_details
                                  WHERE requestguid = @requestGuid
                                    AND tenant_code = @tenantCode
                                    AND COALESCE(deleted, false) = false
                              );",
                            new { remainingRealPaid, requestGuid = req.requestguid, tenantCode }, tx);
                    }
                }
                else if (req.paidamount.HasValue)
                {
                    existing.paidamount = req.paidamount.Value;
                }

                bool dAdvanceOnly = string.Equals(req.collection_type, "ADVANCE", StringComparison.OrdinalIgnoreCase);
                double dRealPaid = dAdvanceOnly ? 0 : Math.Max(0, (existing.paidamount ?? 0) - (existing.advanceamount ?? 0));
                var dPay = await ResolveBillPaymodes(
                    db, tx, tenantCode,
                    existing.pmc1, existing.pmc2, existing.pmc3,
                    existing.pmc1_amount, existing.pmc2_amount, existing.pmc3_amount,
                    existing.pmcode, req.collection_type, dRealPaid);
                if (dPay.error != null) { tx.Rollback(); return (dPay.error, null); }
                existing.pmc1 = dPay.codes[0];
                existing.pmc2 = dPay.codes[1];
                existing.pmc3 = dPay.codes[2];
                if (dPay.singlePmcode.HasValue) existing.pmcode = dPay.singlePmcode;

                if (existing.pmcode.HasValue && existing.pmcode.Value > 0)
                {
                    await db.ExecuteAsync(@"
                        UPDATE public.balancecollectionby
                        SET pmcode = @pmcode
                        WHERE request_guid = @requestGuid
                          AND tenant_code = @tenantCode
                          AND UPPER(COALESCE(collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')
                          AND COALESCE(deleted, false) = false;",
                        new { pmcode = existing.pmcode.Value, requestGuid = req.requestguid, tenantCode }, tx);

                    await db.ExecuteAsync(@"
                        UPDATE public.receipt_master
                        SET pmcode = @pmcode
                        WHERE tenant_code = @tenantCode
                          AND receipttype <> 'ADVANCE'
                          AND COALESCE(isdeleted, false) = false
                          AND receiptguid IN (
                              SELECT receiptguid FROM public.receipt_details
                              WHERE requestguid = @requestGuid
                                AND tenant_code = @tenantCode
                                AND COALESCE(deleted, false) = false
                          );",
                        new { pmcode = existing.pmcode.Value, requestGuid = req.requestguid, tenantCode }, tx);
                }

                bool headerUpdated = await db.UpdateAsync(existing, tx);
                if (!headerUpdated)
                    throw new InvalidOperationException(
                        $"Bill header update affected 0 rows for requestguid={req.requestguid}.");

                // ── Delete old detail lines and re-insert ─────────────────────
                await db.ExecuteAsync(
                    @"DELETE FROM lab_request_details
               WHERE requestguid = @rg AND tenant_code = @t",
                    new { rg = req.requestguid, t = tenantCode }, tx);

                int sno = 1;
                foreach (var line in req.items)
                {
                    await db.InsertAsync(new HmsLabRequestDetail
                    {
                        requestdetailsid = Guid.NewGuid().ToString(),
                        requestguid = req.requestguid,
                        testsno = sno++,
                        tcode = line.tcode,
                        chargetype = line.charge_type,
                        item_name = line.item_name,
                        item_ref_id = line.item_ref_id,
                        testrate = line.unit_rate,
                        standardprice = line.unit_rate,
                        testamount = line.amount,
                        discount = line.discount,
                        discountper = line.discount_per,
                        newamount = (line.amount ?? 0) - (line.discount ?? 0),
                        gstper = line.gst_per,
                        gstamount = ((line.amount ?? 0) - (line.discount ?? 0))
                                           * ((line.gst_per ?? 0) / 100.0),
                        qty = line.qty,
                        ttid = line.ttid,
                        resultstatus = false,
                        requeststatus = true,
                        isdeleted = false,
                        tenant_code = tenantCode
                    }, tx);
                }

                // ── OPTIONAL: revert wrongly-used advance into a paymode ──────
                // Same transaction: bill edit + advance revert commit or fail together.
                // pmc1/2/3 on the bill are NOT touched here (the request controls them,
                // exactly as in a normal bill edit) — only paidviareceipt is bumped.
                if (wantsAdvanceRevert)
                {
                    var (revErr, revRes) = await HmsAdvanceRevertHelper.RevertUsedAdvanceToPaymode(
                        db, tx, req.requestguid, tenantCode,
                        new HmsAdvanceRevertInput
                        {
                            amount = req.revert_all_advance == true ? null : req.revert_advance_amount,
                            pmcode = req.revert_pmcode ?? 0,
                            reference_no = req.revert_reference_no,
                            bank_name = req.revert_bank_name,
                            card_no = req.revert_card_no,
                            cheque_date = req.revert_cheque_date,
                            enteredbhcode = req.enteredbhcode,
                            cntcode = req.cntcode,
                            usercode = req.usercode,
                            computercode = req.computercode,
                            reason = req.revert_reason
                        },
                        updatePmcOnBill: false);

                    if (revErr != null)
                        return (revErr, null);   // tx disposed un-committed => full rollback

                    revertResult = revRes;
                }

                tx.Commit();
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "UpdateBillDedicated failed for requestguid={rg}", req.requestguid);
                return ($"Transaction error: {ex.Message}", null);
            }

            // ── Fetch and return updated bill (commit already succeeded) ──────────
            try
            {
                var updated = await FetchBillRecordByGuid(req.requestguid, tenantCode);

                return ("SUCCESS", new UpdateHmsBillResponse
                {
                    requestguid = updated?.requestguid ?? req.requestguid,
                    op_id = updated?.op_id,
                    ip_id = updated?.ip_id,
                    bill_no = updated?.bill_no,
                    barcode = updated?.barcode,
                    bill_date = updated?.bill_date,
                    custid = updated?.custid,
                    patient_name = updated?.patient_name,
                    gender = updated?.gender,
                    mobileno = updated?.mobileno,
                    ageyears = updated?.ageyears,
                    enteredbhcode = updated?.enteredbhcode,
                    cntcode = updated?.cntcode,
                    gross_amount = updated?.gross_amount,
                    discount_amount = updated?.discount_amount,
                    general_concession_per = updated?.general_concession_per,
                    general_concession_amount = updated?.general_concession_amount,
                    referral_concession_per = updated?.referral_concession_per,
                    referral_concession_amount = updated?.referral_concession_amount,
                    referral_concession_reason = updated?.referral_concession_reason,
                    net_amount = updated?.net_amount,
                    paid_amount = updated?.paid_amount,
                    balance_amount = updated?.balance_amount,
                    is_settled = updated?.is_settled ?? false,
                    message = revertResult != null
                        ? $"Bill updated. Advance {revertResult.reverted_amount:F2} reverted to wallet and collected via {revertResult.paymode}."
                        : "Bill updated successfully.",
                    advance_reverted_amount = revertResult?.reverted_amount,
                    revert_receipt_guid = revertResult?.receipt_guid,
                    revert_receipt_no = revertResult?.receipt_no,
                    advance_balance_after = revertResult?.advance_balance_after,
                    items = updated?.items ?? new()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "UpdateBillDedicated for {rg} committed successfully but post-commit fetch failed.", req.requestguid);
                return ("SUCCESS_FETCH_FAILED", new UpdateHmsBillResponse
                {
                    requestguid = req.requestguid,
                    advance_reverted_amount = revertResult?.reverted_amount,
                    revert_receipt_no = revertResult?.receipt_no,
                    message = "Bill updated successfully, but the response could not be reloaded. Please refresh."
                });
            }
        }
        public async Task<HmsCounterTimingDto?> GetActiveShiftByBranchCounter(int bhcode, int cntcode, string tenantCode)
        {
            using var db = GetConnection();
            return await db.QueryFirstOrDefaultAsync<HmsCounterTimingDto>(
                @"SELECT c.*, b.name as counter_name,
                 CASE WHEN c.todate IS NULL THEN true ELSE false END as is_open,
                 CASE WHEN c.todate IS NOT NULL THEN true ELSE false END as is_closed
          FROM counter_timing c
          LEFT JOIN billno_master b ON c.cntcode = b.cntcode AND c.tenant_code = b.tenant_code
          WHERE c.bhcode = @bhcode AND c.cntcode = @cntcode AND c.todate IS NULL
            AND (c.planned_to IS NULL OR c.planned_to > @now)
            AND c.tenant_code = @tenantCode
          LIMIT 1", new { bhcode, cntcode, tenantCode, now = DateTime.UtcNow });
        }
        // ════════════════════════════════════════════════════════════════════════
        //  AUTO-BILL AN OP VISIT — pulls all pending unbilled charges for the
        //  visit (consultation + any additional SERVICE/DRESSING items) and
        //  raises a single bill from them via the normal SaveBill/CreateBill path.
        //  Used by ComboRegistration when auto_route_billing_after_register = true.
        // ════════════════════════════════════════════════════════════════════════
        public async Task<(string status, HmsBillResponse? data)> AutoBillOpVisit(
    string op_id, decimal custid, int dcode,
    int? enteredbhcode, int? cntcode, string tenantCode,
    List<string>? onlyChargeIds = null, int? usercode = null)
        {
            try
            {
                // 1. Pull everything still pending for this visit
                var pendingAll = await _unbilledCls.GetUnbilledByVisit(op_id, null, tenantCode);

                if (pendingAll == null || !pendingAll.Any())
                    return ("No unbilled charges found for this OP visit.", null);

                // 1b. If specific charge ids were given, bill ONLY those (e.g. just the
                // newly added services) and leave everything else (lab, etc.) unbilled.
                var pending = onlyChargeIds == null
                    ? pendingAll.ToList()
                    : pendingAll
                        .Where(u => !string.IsNullOrWhiteSpace(u.unbilledid)
                                    && onlyChargeIds.Contains(u.unbilledid!))
                        .ToList();

                if (!pending.Any())
                    return ("No matching unbilled charges found to bill for this OP visit.", null);

                using var db = GetConnection();

                // 2. Patient + doctor display info for the bill header
                using var custDbHeader = new NpgsqlConnection(_custConn);
                var patient = await custDbHeader.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT name, initial, mobile, gender, dateofbirth, ageyears, agemonths, agedays
      FROM customer_master
      WHERE custid = @custid AND deleted = false",
                    new { custid });

                string? custName = ((string?)patient?.name)?.Trim();
                string? custInitial = ((string?)patient?.initial)?.Trim();
                string fullPatientName = !string.IsNullOrWhiteSpace(custName)
                    ? (!string.IsNullOrWhiteSpace(custInitial) ? $"{custName} {custInitial}" : custName)
                    : (!string.IsNullOrWhiteSpace(custInitial) ? custInitial : "Unknown");

                // 3. Map pending unbilled rows -> bill line items
                int sno = 1;
                var items = pending.Select(u => new HmsBillLineItemDto
                {
                    sno = sno++,
                    charge_type = string.IsNullOrWhiteSpace(u.entrytype) ? "CONSULTATION" : u.entrytype!,
                    item_name = u.particulars,
                    tcode = u.tcode.HasValue ? (decimal?)u.tcode.Value : null,
                    unit_rate = u.rate,
                    amount = u.amount,
                    qty = u.quantity ?? 1,
                    discount = u.discount,
                    gst_per = 0
                }).ToList();

                var billReq = new CreateHmsBillRequest
                {
                    op_id = op_id,
                    custid = custid,
                    patient_name = fullPatientName,
                    gender = (string?)patient?.gender,
                    dateofbirth = patient?.dateofbirth?.ToString(),
                    ageyears = patient?.ageyears?.ToString(),
                    agemonths = patient?.agemonths?.ToString(),
                    agedays = patient?.agedays?.ToString(),
                    mobileno = (string?)patient?.mobile,
                    dcode = dcode,
                    enteredbhcode = enteredbhcode,
                    cntcode = cntcode,
                    usercode = usercode,
                    iscashbill = true,
                    iscreditbill = false,
                    collection_type = "CASH",
                    paidamount = 0,
                    items = items,
                    unbilled_charge_ids = pending
                        .Where(u => !string.IsNullOrWhiteSpace(u.unbilledid))
                        .Select(u => u.unbilledid!)
                        .ToList()
                };

                // 4. Reuse the existing create-bill pipeline (numbering, receipt, tx, etc.)
                return await SaveBill(billReq, tenantCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AutoBillOpVisit failed for op_id={op_id}", op_id);
                return ($"AutoBillOpVisit error: {ex.Message}", null);
            }
        }
        private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

        private static DateTime ComputePlannedEndUtc(DateTime startUtc, string? mode, string? endTime)
        {
            var startLocal = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(startUtc, DateTimeKind.Utc), Tz);
            var midnight = startLocal.Date.AddDays(1);
            var endLocal = midnight;   // default: midnight (Variable, or Fixed with no valid time)

            if (string.Equals(mode, "FIXED", StringComparison.OrdinalIgnoreCase)
                && TimeSpan.TryParse(endTime, out var t))
            {
                var configured = startLocal.Date + t;
                if (configured > startLocal && configured < midnight) endLocal = configured;
            }
            return TimeZoneInfo.ConvertTimeToUtc(endLocal, Tz);
        }
        // ════════════════════════════════════════════════════════════════════════
        //  AUTO-BILL BY OP ID — standalone trigger. Looks up custid/dcode from
        //  op_registration, then reuses AutoBillOpVisit (same flow as
        //  ComboRegistration). Does NOT check any lab_settings flag.
        // ════════════════════════════════════════════════════════════════════════
        public async Task<(string status, HmsBillResponse? data)> AutoBillOpByOpId(
            AutoBillOpRequest req, string tenantCode)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.op_id) || !Guid.TryParse(req.op_id, out var opGuid))
                return ("A valid op_id is required.", null);

            if (!req.enteredbhcode.HasValue || !req.cntcode.HasValue)
                return ("enteredbhcode and cntcode are required to bill into a cash counter.", null);

            try
            {
                using var db = GetConnection();

                var op = await db.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT op_id, custid, dcode, visit_status
              FROM op_registration
              WHERE op_id = @op_id AND tenant_code = @tenantCode AND isdeleted = false",
                    new { op_id = opGuid, tenantCode });

                if (op == null)
                    return ("OP Registration not found.", null);

                string visitStatus = (string?)op.visit_status ?? "";
                if (visitStatus == "CANCELLED" || visitStatus == "TRANSFERRED" || visitStatus == "RESCHEDULED")
                    return ($"Cannot bill a {visitStatus.ToLower()} visit.", null);

                // Same pipeline ComboRegistration uses (pending unbilled -> bill -> mark billed)
                return await AutoBillOpVisit(
                    opGuid.ToString(),
                    (decimal)op.custid,
                    (int)op.dcode,
                    req.enteredbhcode,
                    req.cntcode,
                    tenantCode,
                    usercode: req.usercode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AutoBillOpByOpId failed for op_id={op_id}", req.op_id);
                return ($"AutoBillOpByOpId error: {ex.Message}", null);
            }
        }
        public static class HmsOpCategories
        {
            public const string Consultation = "CONSULTATION";
            public const string VisitingConsultation = "VISITING CONSULTATION";
            public const string Dressing = "DRESSING";
            public const string Observation = "OBSERVATION";
            public const string Service = "SERVICE";
            public const string Physio = "PHYSIO";
            public const string Lab = "LAB";
            public const string Scan = "SCAN";
            public const string Ecg = "ECG";
            public const string Echo = "ECHO";
            public const string Other = "OTHER";
            public const string Ip = "IP";
            public const string Pharmacy = "PHARMACY";
            public const string SalesReturn = "SALES RETURN";

            // Display order in the report
            public static readonly string[] Order =
            {
                Consultation, VisitingConsultation, Dressing, Observation, Service, Physio, Lab, Scan, Ecg, Echo, Other, Ip, Pharmacy, SalesReturn
            };

            // Shown only when at least one item exists
            public static readonly HashSet<string> Optional = new() { VisitingConsultation, Other, SalesReturn };

            // Items from an IP bill that belong to these departments are reported under the
            // department; every other IP item stays in IP.
            public static readonly HashSet<string> IpSplit = new() { Physio, Lab, Scan, Ecg, Echo };
        }
        public async Task<HmsPayModeCollectionResponse> GetPayModeCollectionReport(
     DateTime fromdate, DateTime todate, int? bhcode, int? cntcode, string tenantCode)
        {
            using var db = GetConnection();

            var p = new DynamicParameters();
            p.Add("t", tenantCode);
            p.Add("from", fromdate.Date);
            p.Add("to", todate.Date.AddDays(1));   // exclusive upper bound

            string extra = "";
            string extraRm = "";
            if (bhcode.HasValue) { extra += " AND bcb.bhcode = @bh "; extraRm += " AND rm.enteredbhcode = @bh "; p.Add("bh", bhcode.Value); }
            if (cntcode.HasValue) { extra += " AND bcb.cntcode = @cnt "; extraRm += " AND rm.cntcode = @cnt "; p.Add("cnt", cntcode.Value); }

            // Money-in rows only. ADVANCE usage rows are excluded (already counted at deposit time).
            var details = (await db.QueryAsync<HmsPayModeSourceRow>($@"
        SELECT
            CASE WHEN rm.receipttype = 'DUE'     THEN 'DUE'
                 WHEN rm.receipttype = 'ADVANCE' THEN 'ADVANCE'
                 ELSE 'BILL' END                                              AS source,
            UPPER(COALESCE(NULLIF(bcb.collection_type, ''), 'UNSPECIFIED'))   AS paymode,
            COUNT(DISTINCT bcb.receipt_guid)::int                             AS receipt_count,
            COUNT(DISTINCT bcb.request_guid)::int                             AS bill_count,
            COALESCE(SUM(bcb.collectedamount), 0)::double precision           AS total_collected
        FROM balancecollectionby bcb
        INNER JOIN receipt_master rm
                ON rm.receiptguid = bcb.receipt_guid
               AND rm.tenant_code = bcb.tenant_code
        LEFT JOIN lab_request_master m
               ON m.requestguid = bcb.request_guid
              AND m.tenant_code = bcb.tenant_code
        WHERE bcb.tenant_code = @t
          AND COALESCE(bcb.deleted, false)  = false
          AND COALESCE(rm.isdeleted, false) = false
          AND COALESCE(rm.deleted, false)   = false
          AND UPPER(COALESCE(bcb.collection_type, '')) <> 'ADVANCE'
          AND (bcb.request_guid IS NULL
               OR (m.bill_category = 'HMS'
                   AND COALESCE(m.isdeleted, false) = false
                   AND COALESCE(m.deleted, false)   = false))
          AND (bcb.request_guid IS NULL
               OR m.requestguid IS NULL
               OR COALESCE(m.advanceamount, 0) < COALESCE(m.paidamount, 0)
               OR COALESCE(m.advanceamount, 0) <= 0.001)
          AND COALESCE(bcb.collected_date, bcb.entereddate) >= @from
          AND COALESCE(bcb.collected_date, bcb.entereddate) <  @to
          {extra}
        GROUP BY 1, 2
        ORDER BY 2, 1", p)).ToList();

            // Advance refunds (no balancecollectionby row is written for refunds)
            double refunded = await db.ExecuteScalarAsync<double>($@"
        SELECT COALESCE(SUM(rm.amountpaid), 0)::double precision
        FROM receipt_master rm
        WHERE rm.tenant_code = @t
          AND rm.receipttype = 'ADVANCE_REFUND'
          AND COALESCE(rm.isdeleted, false) = false
          AND rm.receiptdate >= @from AND rm.receiptdate < @to
          {extraRm}", p);

            var byPaymode = details
                .GroupBy(d => d.paymode)
                .Select(g => new HmsPayModeTotalRow
                {
                    paymode = g.Key,
                    bill_amount = Math.Round(g.Where(x => x.source == "BILL").Sum(x => x.total_collected), 2),
                    due_amount = Math.Round(g.Where(x => x.source == "DUE").Sum(x => x.total_collected), 2),
                    advance_amount = Math.Round(g.Where(x => x.source == "ADVANCE").Sum(x => x.total_collected), 2),
                    total = Math.Round(g.Sum(x => x.total_collected), 2)
                })
                .OrderByDescending(x => x.total)
                .ToList();

            double bill = byPaymode.Sum(x => x.bill_amount);
            double due = byPaymode.Sum(x => x.due_amount);
            double adv = byPaymode.Sum(x => x.advance_amount);
            double grand = Math.Round(bill + due + adv, 2);

            return new HmsPayModeCollectionResponse
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                bill_total = Math.Round(bill, 2),
                due_total = Math.Round(due, 2),
                advance_total = Math.Round(adv, 2),
                grand_total = grand,
                advance_refunded = Math.Round(refunded, 2),
                net_total = Math.Round(grand - refunded, 2),
                by_paymode = byPaymode,
                details = details
            };
        }
        public async Task<HmsOpCategoryCollectionResponse> GetOpCategoryCollectionReport(
            DateTime fromdate, DateTime todate, int? bhcode, int? cntcode, int? dcode, string tenantCode)
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
                throw new ArgumentException("tenant_code is required.", nameof(tenantCode));

            using var db = GetConnection();

            var p = new DynamicParameters();
            p.Add("t", tenantCode);

            // Bill-date window: IST day boundaries converted to UTC (bills are stored with DateTime.UtcNow)
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(fromdate.Date, DateTimeKind.Unspecified), Tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(todate.Date.AddDays(1), DateTimeKind.Unspecified), Tz);
            p.Add("fromUtc", fromUtc);
            p.Add("toUtc", toUtc);
            var fromLocal = fromdate.Date;
            var toLocal = todate.Date.AddDays(1);
            p.Add("fromLocal", fromLocal);
            p.Add("toLocal", toLocal);

            string extra = "";
            if (bhcode.HasValue) { extra += " AND lrm.enteredbhcode = @bh "; p.Add("bh", bhcode.Value); }
            if (cntcode.HasValue) { extra += " AND lrm.cntcode = @cnt "; p.Add("cnt", cntcode.Value); }
            if (dcode.HasValue) { extra += " AND (op.dcode = @dcode OR lrm.dcode = @dcode OR lrm.consultantdcode = @dcode) "; p.Add("dcode", dcode.Value); }

            string sql = $@"
    WITH base AS (
        SELECT
            COALESCE(op.op_id::text, 'BILL-' || lrm.requestguid) AS op_id,
            COALESCE(op.op_no, 'NO VISIT')                   AS op_no,
            op.token_no,
            COALESCE(op.visit_date::timestamp, lrm.requestdatetime::timestamp) AS visit_date,
            lrm.name                                         AS patient_name,
            lrm.custid                                       AS custid,
            lrm.requestguid                                  AS requestguid,
            lrm.requestsnoprint                              AS bill_no,
            COALESCE(lrm.totalamount, 0)                     AS bill_total,
            COALESCE(lrm.paidamount, 0)                      AS bill_paid,
            COALESCE(lrm.advanceamount, 0)                   AS bill_advance,
            UPPER(COALESCE(lrd.chargetype, ''))              AS chargetype,
            COALESCE(NULLIF(lrd.item_name, ''), tm.name, '') AS item_name,
            COALESCE(tm.name, '')                            AS test_name,
            COALESCE(lrm.requestamount, 0)                   AS bill_gross,
            (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0)) AS bill_discount,
            COALESCE(lrd.discount, 0)                        AS line_discount,
            GREATEST(
                COALESCE(lrd.testamount, 0),
                COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
            )                                                AS line_gross,
            COALESCE(lrd.newamount, lrd.testamount, 0)       AS line_net,
            COALESCE(gm.name, '')                            AS groupname,
            COALESCE(gm.isscan, false)                       AS isscan,
            COALESCE(gm.islab, false)                        AS islab,
            svc.service_id,
            svc.service_name,
            COALESCE(op.is_dressing, false)                  AS op_is_dressing,
            op.service_id                                    AS op_service_id,
            COALESCE(op.visit_type, '')                      AS op_visit_type,
            COALESCE(lrd.tcode, tm.tcode)                    AS tcode,
            COALESCE(
                lrm.ip_id IS NOT NULL
                OR lrm.sheet_id ILIKE '%IP%'
                OR lrm.opvisitid ILIKE '%IP%'
                OR UPPER(COALESCE(lrm.billtype,'')) LIKE '%IP%'
                OR UPPER(COALESCE(lrm.bill_category,'')) = 'IP'
                OR EXISTS (
                    SELECT 1 FROM ip_registration i
                    WHERE (LOWER(i.tenant_code) = LOWER(lrm.tenant_code) OR i.tenant_code IS NULL OR i.tenant_code = '0' OR i.tenant_code = '')
                      AND COALESCE(i.isdeleted, false) = false
                      AND (
                          i.ip_no = lrm.sheet_id 
                          OR i.ip_no = lrm.opvisitid 
                          OR i.ip_id::text = lrm.sheet_id 
                          OR i.ip_id::text = lrm.opvisitid 
                          OR (lrm.ip_id IS NOT NULL AND (i.ip_id = lrm.ip_id OR i.ip_id::text = lrm.ip_id::text OR i.ip_no = lrm.ip_id::text))
                          OR LOWER(TRIM(i.ip_no)) = LOWER(TRIM(COALESCE(lrm.sheet_id, '')))
                          OR LOWER(TRIM(i.ip_no)) = LOWER(TRIM(COALESCE(lrm.opvisitid, '')))
                          OR (
                              lrm.custid IS NOT NULL AND lrm.custid > 0 AND i.custid = lrm.custid
                              AND DATE(COALESCE(lrm.requestdatetime, lrm.entereddate)) >= (DATE(i.admitdate) - 1)
                              AND (i.dischargedate IS NULL OR DATE(COALESCE(lrm.requestdatetime, lrm.entereddate)) <= (DATE(i.dischargedate) + 1))
                          )
                      )
                ),
                false)                                       AS is_ip_bill,
            SUM(COALESCE(lrd.newamount, lrd.testamount, 0))
                OVER (PARTITION BY lrm.requestguid)          AS bill_lines_total,
            SUM(COALESCE(lrd.discount, 0))
                OVER (PARTITION BY lrm.requestguid)          AS bill_lines_discount_sum,
            SUM(GREATEST(
                COALESCE(lrd.testamount, 0),
                COALESCE(lrd.newamount, 0) + COALESCE(lrd.discount, 0),
                (COALESCE(lrd.testrate, 0) * COALESCE(lrd.qty, 1))
            ))  OVER (PARTITION BY lrm.requestguid)          AS bill_lines_gross_sum
        FROM lab_request_master lrm
        LEFT JOIN op_registration op
                ON op.op_id::text   = COALESCE(NULLIF(lrm.opvisitid, ''), NULLIF(lrm.sheet_id, ''))
               AND op.tenant_code   = lrm.tenant_code
               AND COALESCE(op.isdeleted, false) = false
        INNER JOIN lab_request_details lrd
                ON lrd.requestguid  = lrm.requestguid
               AND COALESCE(lrd.isdeleted, false) = false
        LEFT JOIN test_master tm
                ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code
        LEFT JOIN group_master gm
                ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code
        LEFT JOIN service_type_master svc
                ON svc.tenant_code = lrm.tenant_code
               AND COALESCE(svc.deleted, false) = false
               AND LOWER(svc.service_name) = LOWER(COALESCE(NULLIF(lrd.item_name, ''), tm.name, ''))
        WHERE lrm.tenant_code = @t
          AND (lrm.bill_category = 'HMS' OR lrm.bill_category = 'IP' OR lrm.bill_category IS NULL OR lrm.ip_id IS NOT NULL OR lrm.sheet_id ILIKE '%IP%' OR lrm.opvisitid ILIKE '%IP%')
          AND COALESCE(lrm.isdeleted, false) = false
          AND COALESCE(lrm.deleted, false)   = false
          AND ((lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc)
               OR (lrm.requestdatetime >= @fromLocal AND lrm.requestdatetime < @toLocal))
          {extra}
    ),
    cat AS (
        SELECT b.*,
            CASE
                -- FOR IP BILLS: only LAB, SCAN, ECG, ECHO, PHYSIO split out; EVERYTHING ELSE stays IP!
                WHEN b.is_ip_bill AND (
                    b.islab OR b.chargetype = 'LAB' OR LOWER(b.groupname) ~ 'routine|culture|lab|pathology|biochem|hemat'
                ) THEN 'LAB'

                WHEN b.is_ip_bill AND (
                    (b.isscan OR b.chargetype = 'SCAN' OR LOWER(b.groupname) ~ 'x-?ray|radio|scan|usg|ultrasound|\m(ct|mri)\M')
                    AND LOWER(TRIM(b.item_name)) NOT LIKE '%consult%'
                    AND LOWER(TRIM(b.test_name)) NOT LIKE '%consult%'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE 'dr.%'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE 'dr %'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE '%doctor%'
                    AND LOWER(TRIM(b.test_name)) NOT LIKE '%doctor%'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE '%visiting%'
                    AND LOWER(TRIM(b.test_name)) NOT LIKE '%visiting%'
                ) THEN 'SCAN'

                WHEN b.is_ip_bill AND (
                    b.chargetype = 'ECG' OR LOWER(b.groupname) ~ 'ecg|electrocardio' OR LOWER(TRIM(b.item_name)) ~ 'ecg|electrocardio'
                ) THEN 'ECG'

                WHEN b.is_ip_bill AND (
                    UPPER(COALESCE(b.chargetype, '')) LIKE '%ECHO%' OR LOWER(b.groupname) ~ 'echo|doppler' OR LOWER(TRIM(b.item_name)) ~ 'echo|doppler'
                ) THEN 'ECHO'

                WHEN b.is_ip_bill AND (
                    b.chargetype IN ('PHYSIO', 'PHYSIOTHERAPY', 'FISHO') OR LOWER(b.groupname) ~ 'physio|fisho' OR LOWER(TRIM(b.item_name)) ~ '^(physio|fisho)'
                ) THEN 'PHYSIO'

                -- All other items of IP bill belong to IP!
                WHEN b.is_ip_bill THEN 'IP'

                -- FOR OP BILLS:
                -- VISITING CONSULTATION: visiting consultation only (separate from regular consultation)
                WHEN b.chargetype = 'VISITING CONSULTATION'
                     OR LOWER(TRIM(b.item_name)) LIKE '%visiting%'
                     OR LOWER(TRIM(b.test_name)) LIKE '%visiting%'                      THEN 'VISITING CONSULTATION'

                -- CONSULTATION: name consultation only (evaluated before Scan, Service, Lab etc.)
                WHEN b.chargetype = 'CONSULTATION'
                     OR b.chargetype LIKE '%CONSULT%'
                     OR LOWER(TRIM(b.item_name)) LIKE '%consultation%'
                     OR LOWER(TRIM(b.test_name)) LIKE '%consultation%'
                     OR LOWER(TRIM(b.item_name)) LIKE 'dr.%'
                     OR LOWER(TRIM(b.item_name)) LIKE 'dr %'                            THEN 'CONSULTATION'

                -- OBSERVATION: chargetype OBS*, or item name that STARTS with observation
                WHEN b.chargetype LIKE 'OBS%'
                     OR LOWER(TRIM(b.item_name)) LIKE 'observation%'
                     OR LOWER(TRIM(b.item_name)) = 'obs'                                THEN 'OBSERVATION'

                -- DRESSING: name dressing only
                WHEN b.chargetype LIKE 'DRESS%'
                     OR LOWER(TRIM(b.item_name)) ~ '\mdress'
                     OR LOWER(TRIM(b.test_name)) ~ '\mdress'                            THEN 'DRESSING'

                -- PHYSIO: chargetype, group, or item name that STARTS with the word
                WHEN b.chargetype IN ('PHYSIO', 'PHYSIOTHERAPY', 'FISHO')
                     OR LOWER(b.groupname) ~ 'physio|fisho'
                     OR LOWER(TRIM(b.item_name)) ~ '^(physio|fisho)'                    THEN 'PHYSIO'

                -- ECG: chargetype, group, or item/test name containing ecg
                WHEN b.chargetype = 'ECG'
                     OR LOWER(b.groupname) ~ 'ecg|electrocardio'
                     OR LOWER(TRIM(b.item_name)) ~ 'ecg|electrocardio'
                     OR LOWER(TRIM(b.test_name)) ~ 'ecg|electrocardio'                  THEN 'ECG'

                -- ECHO: chargetype, group, or item/test name containing echo or doppler
                WHEN UPPER(COALESCE(b.chargetype, '')) LIKE '%ECHO%'
                     OR LOWER(b.groupname) ~ 'echo|doppler'
                     OR LOWER(TRIM(b.item_name)) ~ 'echo|doppler'
                     OR LOWER(TRIM(b.test_name)) ~ 'echo|doppler'                       THEN 'ECHO'

                -- SCAN: isscan flag, chargetype or group only (excluding doctor consultations)
                WHEN (
                    b.isscan
                    OR b.chargetype = 'SCAN'
                    OR LOWER(b.groupname) ~ 'x-?ray|radio|scan|usg|ultrasound|\m(ct|mri)\M'
                ) AND (
                    LOWER(TRIM(b.item_name)) NOT LIKE '%consult%'
                    AND LOWER(TRIM(b.test_name)) NOT LIKE '%consult%'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE 'dr.%'
                    AND LOWER(TRIM(b.item_name)) NOT LIKE 'dr %'
                )                                                                       THEN 'SCAN'

                -- SERVICE: matched in service_type_master OR chargetype SERVICE
                WHEN b.service_id IS NOT NULL
                     OR b.chargetype = 'SERVICE'
                     OR LOWER(TRIM(b.item_name)) LIKE 'service%'                        THEN 'SERVICE'

                -- LAB: islab flag, or chargetype LAB, or test_master item (tcode > 0)
                WHEN b.islab
                     OR b.chargetype = 'LAB'
                     OR b.tcode > 0                                                     THEN 'LAB'

                -- Fallback to OTHER
                ELSE 'OTHER'
            END AS category
        FROM base b
    )
    SELECT
        op_id,
        op_no,
        token_no,
        visit_date,
        patient_name,
        custid,
        requestguid,
        bill_no,
        is_ip_bill,
        service_id,
        service_name,
        item_name,
        category,
        bill_total,
        bill_paid,
        bill_advance,
        CASE
            WHEN bill_lines_gross_sum > 0
                THEN line_gross - (bill_discount * (line_gross / bill_lines_gross_sum))
            WHEN bill_lines_total > 0
                THEN line_net - (bill_discount * (line_net / bill_lines_total))
            ELSE line_net
        END AS net,
        CASE
            WHEN bill_lines_gross_sum > 0
                THEN bill_discount * (line_gross / bill_lines_gross_sum)
            WHEN bill_lines_total > 0
                THEN bill_discount * (line_net / bill_lines_total)
            ELSE line_discount
        END AS discount,
        CASE
            WHEN bill_total > 0 AND bill_lines_gross_sum > 0
                THEN (line_gross - (bill_discount * (line_gross / bill_lines_gross_sum))) / bill_total
            WHEN bill_total > 0 AND bill_lines_total > 0
                THEN (line_net - (bill_discount * (line_net / bill_lines_total))) / bill_total
            WHEN bill_total > 0
                THEN line_net / bill_total
            ELSE 0
        END AS ratio
    FROM cat
    ORDER BY visit_date, op_no";

            var lines = (await db.QueryAsync<HmsOpCategoryLine>(sql, p, commandTimeout: 60)).ToList();

            var billGuids = lines.Select(l => l.requestguid).Distinct().ToArray();
            var dbPaymodes = (await db.QueryAsync<(decimal pmcode, string name)>(@"
                SELECT pmcode, UPPER(TRIM(name)) AS name
                FROM public.paymode_master
                WHERE (tenant_code = @t OR tenant_code IS NULL OR tenant_code = '0' OR tenant_code = '')
                  AND COALESCE(deleted, false) = false",
                new { t = tenantCode })).ToList();

            decimal? ResolvePmcode(string pmName, decimal? currentPmcode = null)
            {
                if (currentPmcode.HasValue && currentPmcode.Value > 0) return currentPmcode.Value;
                if (string.IsNullOrWhiteSpace(pmName)) return null;
                var clean = pmName.Trim().ToUpperInvariant();
                var exact = dbPaymodes.FirstOrDefault(x => x.name.Equals(clean, StringComparison.OrdinalIgnoreCase));
                if (exact.pmcode > 0) return exact.pmcode;
                var partial = dbPaymodes.FirstOrDefault(x => clean.Contains(x.name) || x.name.Contains(clean));
                if (partial.pmcode > 0) return partial.pmcode;
                if (clean == "CASH") return 1;
                if (clean.Contains("UPI") || clean.Contains("GPAY") || clean.Contains("PHONEPE") || clean.Contains("PAYTM"))
                {
                    var upi = dbPaymodes.FirstOrDefault(x => x.name.Contains("UPI") || x.name.Contains("GPAY") || x.name.Contains("ONLINE"));
                    if (upi.pmcode > 0) return upi.pmcode;
                }
                return null;
            }

            var payRows = billGuids.Length == 0
                ? new List<HmsOpBillPayRow>()
                : (await db.QueryAsync<HmsOpBillPayRow>(@"
            SELECT
                bcb.request_guid AS requestguid,
                CASE WHEN UPPER(COALESCE(bcb.collection_type, '')) = 'ADVANCE'
                     THEN 'ADVANCE ADJUSTED'
                     ELSE UPPER(COALESCE(NULLIF(TRIM(pm.name), ''),
                                         NULLIF(TRIM(bcb.collection_type), ''),
                                         'UNSPECIFIED')) END AS paymode,
                MAX(CASE WHEN UPPER(COALESCE(bcb.collection_type, '')) = 'ADVANCE'
                         THEN NULL ELSE bcb.pmcode END)      AS pmcode,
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
                    new { t = tenantCode, guids = billGuids })).ToList();

            // Separate real-money payments from advance usage for each bill
            var realPayRows = payRows.Where(x => x.paymode != "ADVANCE ADJUSTED").ToList();
            var advPayRows = payRows.Where(x => x.paymode == "ADVANCE ADJUSTED").ToList();

            var payByBillReal = realPayRows.ToLookup(x => x.requestguid);
            var advByBill = advPayRows.GroupBy(x => x.requestguid).ToDictionary(g => g.Key, g => g.Sum(x => x.amount));
            var billKnownReal = realPayRows.GroupBy(x => x.requestguid).ToDictionary(g => g.Key, g => g.Sum(x => x.amount));

            // Extract master advance and paid directly from the lines query (saves a database roundtrip)
            var billMasterInfo = lines
                .GroupBy(l => l.requestguid)
                .ToDictionary(g => g.Key, g => (advanceamount: g.First().bill_advance, paidamount: g.First().bill_paid));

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

            double R(double v) => Math.Round(v, 2);

            // Update lines with real paid and advance adjusted:
            foreach (var l in lines)
            {
                double realPaid = billRealPaid.TryGetValue(l.requestguid, out var rp) ? rp : 0;
                double advAdj = billAdvAdjusted.TryGetValue(l.requestguid, out var aa) ? aa : 0;

                l.paid = R(realPaid * l.ratio);
                l.advance_adjusted = R(advAdj * l.ratio);
            }

            IEnumerable<(string paymode, decimal? pmcode, double amount, string requestguid)> Split(HmsOpCategoryLine l)
            {
                double paidReal = billRealPaid.TryGetValue(l.requestguid, out var pt) ? pt : 0;
                double known = billKnownReal.TryGetValue(l.requestguid, out var k) ? k : 0;
                double scale = (known > paidReal + 0.01 && known > 0) ? paidReal / known : 1.0;

                if (paidReal > 0.004)
                {
                    foreach (var pr in payByBillReal[l.requestguid])
                    {
                        double pAmt = pr.amount * scale * l.ratio;
                        if (pAmt > 0.004)
                            yield return (pr.paymode, pr.pmcode, pAmt, l.requestguid);
                    }

                    double unspecified = paidReal - known * scale;
                    if (unspecified > 0.01)
                        yield return ("UNSPECIFIED", null, unspecified * l.ratio, l.requestguid);
                }

                if (l.advance_adjusted > 0.004)
                    yield return ("ADVANCE", null, l.advance_adjusted, l.requestguid);
            }

            List<HmsOpPaymodeAmount> Agg(IEnumerable<HmsOpCategoryLine> src) =>
                src.SelectMany(Split)
                   .GroupBy(x => x.paymode)
                   .Select(g =>
                   {
                       var amt = R(g.Sum(x => x.amount));
                       var bCount = g.Select(x => x.requestguid).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count();
                       if (bCount == 0 && amt > 0.004) bCount = 1;
                       return new HmsOpPaymodeAmount
                       {
                           paymode = g.Key,
                           pmcode = ResolvePmcode(g.Key, g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue)),
                           amount = amt,
                           bill_count = bCount
                       };
                   })
                   .Where(x => x.amount > 0.004)
                   .OrderByDescending(x => x.amount)
                   .ToList();

            // ── IP Category Row ────
            var ipCategoryRow = new HmsOpCategoryAmountRow { category = HmsOpCategories.Ip };
            var ipPaymodes = new List<HmsOpPaymodeAmount>();
            double ipAdvanceUsed = 0;
            double ipAdvanceRefunded = 0;
            double ipTotalCollected = 0;
            double ipAdvanceCollected = 0;
            double ipCashCollected = 0;
            double ipUpiCollected = 0;
            double ipOtherCollected = 0;
            double ipRealPaid = 0;
            string[] ipGuids = lines.Where(l => l.is_ip_bill).Select(l => l.requestguid).Distinct().ToArray();

            var ipLines = lines.Where(l => l.category == HmsOpCategories.Ip).ToList();
            double billedIpNet = R(ipLines.Sum(x => x.net));
            double billedIpDiscount = R(Math.Abs(ipLines.Sum(x => x.discount)));
            double billedIpGross = R(billedIpNet + billedIpDiscount);
            double billedIpPaid = R(ipLines.Sum(x => x.paid));
            double billedIpAdvAdj = R(ipLines.Sum(x => x.advance_adjusted));
            int billedIpVisits = ipLines.Select(x => x.op_id).Distinct().Count();
            int billedIpBills = ipLines.Select(x => x.requestguid).Distinct().Count();
            int billedIpItems = ipLines.Count;
            var ipAggPaymodes = Agg(ipLines);

            try
            {
                string ipRefundExtra = "";
                var ipRefParams = new DynamicParameters();
                ipRefParams.Add("t", tenantCode);
                ipRefParams.Add("fromUtc", fromUtc);
                ipRefParams.Add("toUtc", toUtc);
                ipRefParams.Add("fromLocal", fromLocal);
                ipRefParams.Add("toLocal", toLocal);
                if (bhcode.HasValue) { ipRefundExtra += " AND rm.enteredbhcode = @bh "; ipRefParams.Add("bh", bhcode.Value); }
                if (cntcode.HasValue) { ipRefundExtra += " AND (rm.cntcode = @cnt OR rm.cntcode IS NULL) "; ipRefParams.Add("cnt", cntcode.Value); }

                string refSql = $@"
                    SELECT COALESCE(SUM(rm.amountpaid), 0)::float8 AS refund_amount
                    FROM receipt_master rm
                    WHERE rm.tenant_code = @t
                      AND (rm.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm.isrefund, false) = true)
                      AND COALESCE(rm.isdeleted, false) = false
                      AND COALESCE(rm.deleted, false) = false
                      AND (
                          (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                          OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                      )
                      AND (
                          rm.opvisitid ILIKE '%IP%' 
                          OR EXISTS (
                              SELECT 1 FROM ip_registration ipr 
                              WHERE (LOWER(ipr.tenant_code) = LOWER(@t) OR ipr.tenant_code IS NULL OR ipr.tenant_code = '0' OR ipr.tenant_code = '')
                                AND (ipr.ip_no = rm.opvisitid OR ipr.ip_id::text = rm.opvisitid)
                          )
                      )
                      {ipRefundExtra};";
                var refRes = await db.QueryFirstOrDefaultAsync<dynamic>(refSql, ipRefParams);
                if (refRes != null)
                {
                    ipAdvanceRefunded = R(Convert.ToDouble(refRes.refund_amount ?? 0));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to compute IP refund for tenant {Tenant}: {Message}", tenantCode, ex.Message);
            }

            ipAdvanceUsed = R(billedIpAdvAdj);
            ipRealPaid = R(billedIpPaid);
            ipTotalCollected = R(ipRealPaid + ipAdvanceUsed);
            ipAdvanceCollected = ipAdvanceUsed;
            ipCashCollected = R(ipAggPaymodes.Where(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));
            ipUpiCollected = R(ipAggPaymodes.Where(x => x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));
            ipOtherCollected = R(ipAggPaymodes.Where(x => !x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase) && !x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));

            double ipNet = billedIpNet;
            double ipGross = billedIpGross;
            double ipDiscount = billedIpDiscount;
            double ipDue = R(Math.Max(ipNet - ipTotalCollected, 0));

            ipCategoryRow.visit_count = billedIpVisits;
            ipCategoryRow.bill_count = billedIpBills;
            ipCategoryRow.item_count = billedIpItems;
            ipCategoryRow.gross_amount = ipGross;
            ipCategoryRow.gross = ipGross;
            ipCategoryRow.discount_amount = ipDiscount;
            ipCategoryRow.discount = ipDiscount;
            ipCategoryRow.net_amount = ipNet;
            ipCategoryRow.net = ipNet;
            ipCategoryRow.collected_amount = ipTotalCollected;
            ipCategoryRow.collected = ipTotalCollected;
            ipCategoryRow.total_collected = ipTotalCollected;
            ipCategoryRow.advance_adjusted = ipAdvanceUsed;
            ipCategoryRow.advance_amount = ipAdvanceUsed;
            ipCategoryRow.cash_amount = ipCashCollected;
            ipCategoryRow.upi_amount = ipUpiCollected;
            ipCategoryRow.other_amount = ipOtherCollected;
            ipCategoryRow.refund_amount = ipAdvanceRefunded;
            ipCategoryRow.due_amount = ipDue;
            ipCategoryRow.due = ipDue;
            ipCategoryRow.paymodes = ipAggPaymodes;
            ipPaymodes = ipAggPaymodes;

            
            var pharmCategoryRow = new HmsOpCategoryAmountRow { category = HmsOpCategories.Pharmacy };
            var oldPharmDueClearedRows = new List<HmsOldDueClearedBillRow>();
            var salesReturnBills = new List<HmsSalesReturnDetail>();
            var salesReturnByPaymode = new List<HmsOpPaymodeAmount>();
            double totalSalesReturn = 0;

            var userMap = new Dictionary<long, string>();
            try
            {
                var userRows = await db.QueryAsync<(long user_code, string name)>(
                    "SELECT user_code, name FROM mastertenant.user_master WHERE tenant_code = @t AND COALESCE(deleted, false) = false",
                    new { t = tenantCode });
                userMap = userRows.ToDictionary(u => (long)u.user_code, u => u.name);
            }
            catch { }

            try
            {
                var connStringsToTry = new List<string>();
                if (!string.IsNullOrWhiteSpace(_inventoryConn))
                {
                    try
                    {
                        var b = new NpgsqlConnectionStringBuilder(_inventoryConn) { Timeout = 2, CommandTimeout = 3 };
                        connStringsToTry.Add(b.ConnectionString);
                    }
                    catch { connStringsToTry.Add(_inventoryConn); }
                }
                if (!string.IsNullOrWhiteSpace(_conn) && !connStringsToTry.Contains(_conn))
                {
                    connStringsToTry.Add(_conn);
                }

                foreach (var connStr in connStringsToTry)
                {
                    try
                    {
                        if (!_hasSalesMasterCache.TryGetValue(connStr, out bool hasSalesMaster))
                        {
                            IDbConnection checkDb = (connStr == _conn) ? db : new NpgsqlConnection(connStr);
                            bool checkDbCreated = (connStr != _conn);
                            try
                            {
                                if (checkDbCreated) checkDb.Open();
                                hasSalesMaster = await checkDb.ExecuteScalarAsync<bool>(@"
                                    SELECT EXISTS (
                                        SELECT 1 FROM information_schema.tables 
                                        WHERE table_schema = 'public' AND table_name = 'sales_master'
                                    )");
                                _hasSalesMasterCache[connStr] = hasSalesMaster;
                            }
                            finally
                            {
                                if (checkDbCreated) checkDb.Dispose();
                            }
                        }
                        if (!hasSalesMaster) continue;

                        IDbConnection invDb = (connStr == _conn) ? db : new NpgsqlConnection(connStr);
                        bool invDbCreated = (connStr != _conn);
                        try
                        {
                            if (invDbCreated) invDb.Open();

                            var pharmParams = new DynamicParameters();
                            pharmParams.Add("t", tenantCode);
                            pharmParams.Add("fromdate", DateTime.SpecifyKind(fromdate.Date, DateTimeKind.Unspecified));
                            pharmParams.Add("todate", DateTime.SpecifyKind(todate.Date.AddDays(1), DateTimeKind.Unspecified));
                            pharmParams.Add("fromDateOnly", DateTime.SpecifyKind(fromdate.Date, DateTimeKind.Unspecified));
                            pharmParams.Add("toDateOnly", DateTime.SpecifyKind(todate.Date, DateTimeKind.Unspecified));
                            pharmParams.Add("fromUtc", DateTime.SpecifyKind(fromUtc, DateTimeKind.Unspecified));
                            pharmParams.Add("toUtc", DateTime.SpecifyKind(toUtc, DateTimeKind.Unspecified));

                            string pharmExtra = "";
                            string returnExtra = "";
                            if (bhcode.HasValue)
                            {
                                pharmExtra += " AND (sm.bh_code = @bh OR sm.branchcode = @bh::text OR sm.branchcode = @bhStr) ";
                                returnExtra += " AND (r.bh_code = @bh OR sm.bh_code = @bh OR sm.branchcode = @bh::text OR sm.branchcode = @bhStr) ";
                                pharmParams.Add("bh", bhcode.Value);
                                pharmParams.Add("bhStr", bhcode.Value.ToString());
                            }

                            // Use ABS on discountamount so discount is always strictly positive
                            string sqlPharmacy = $@"
                            SELECT 
                                COUNT(DISTINCT sm.salescode) AS bill_count,
                                COUNT(DISTINCT COALESCE(NULLIF(sm.patientid, ''), NULLIF(sm.customercode::text, ''), sm.salescode::text)) AS visit_count,
                                COALESCE(SUM(COALESCE(sm.grossamount, sm.netamount + ABS(COALESCE(sm.discountamount, 0)))), 0)::float8 AS gross,
                                COALESCE(SUM(ABS(COALESCE(sm.discountamount, 0))), 0)::float8 AS discount,
                                COALESCE(SUM(COALESCE(sm.netamount, 0)), 0)::float8 AS net,
                                COALESCE(SUM(
                                    CASE 
                                        WHEN UPPER(COALESCE(sm.paymentstatus, '')) IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                          OR UPPER(COALESCE(sm.paymentmode, '')) IN ('CREDIT', 'DUE') 
                                        THEN (
                                            CASE 
                                                WHEN COALESCE(sm.collectedamount, 0) > 0 AND sm.collectedamount < sm.netamount 
                                                THEN sm.collectedamount 
                                                ELSE 0 
                                            END
                                        )
                                        WHEN COALESCE(sm.collectedamount, 0) > 0 THEN sm.collectedamount 
                                        WHEN UPPER(COALESCE(sm.paymentstatus, 'PAID')) NOT IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                         AND UPPER(COALESCE(sm.paymentmode, '')) NOT IN ('CREDIT', 'DUE') THEN COALESCE(sm.netamount, 0) 
                                        ELSE 0 
                                    END
                                ), 0)::float8 AS paid,
                                COALESCE(SUM(
                                    CASE 
                                        WHEN UPPER(COALESCE(sm.paymentstatus, '')) = 'PAID' THEN 0
                                        WHEN UPPER(COALESCE(sm.paymentstatus, '')) IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID', 'PARTIAL') 
                                          OR UPPER(COALESCE(sm.paymentmode, '')) IN ('CREDIT', 'DUE') 
                                        THEN GREATEST(COALESCE(sm.netamount, 0) - COALESCE(sm.collectedamount, 0) - COALESCE(sm.paidviarecipt, 0), 0)
                                        WHEN COALESCE(sm.collectedamount, 0) > 0 AND sm.collectedamount < sm.netamount 
                                        THEN GREATEST(COALESCE(sm.netamount, 0) - sm.collectedamount - COALESCE(sm.paidviarecipt, 0), 0)
                                        ELSE 0 
                                    END
                                ), 0)::float8 AS due
                            FROM public.sales_master sm
                            WHERE COALESCE(sm.deleted, false) = false
                              AND (
                                  sm.tenantcode = @t 
                                  OR TRIM(sm.tenantcode) = TRIM(@t) 
                                  OR TRIM(LEADING '0' FROM sm.tenantcode) = TRIM(LEADING '0' FROM @t)
                              )
                              AND (
                                  (sm.billdate >= @fromdate AND sm.billdate < @todate)
                                  OR (COALESCE(sm.billdate, sm.createddate) >= @fromUtc AND COALESCE(sm.billdate, sm.createddate) < @toUtc)
                              )
                              {pharmExtra}";

                            var pharmRes = await invDb.QueryFirstOrDefaultAsync<dynamic>(sqlPharmacy, pharmParams);

                            // ── Pharmacy Due Collections (Today's Bills & Old Bills) ──
                            double pharmTodayDueCollected = 0;
                            double pharmOldDueCollected = 0;
                            var todayDuePaymodeMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                            try
                            {
                                bool hasDueTables = await invDb.ExecuteScalarAsync<bool>(@"
                                    SELECT EXISTS (
                                        SELECT 1 FROM information_schema.tables 
                                        WHERE table_schema = 'public' AND table_name = 'due_collection_master'
                                    ) AND EXISTS (
                                        SELECT 1 FROM information_schema.tables 
                                        WHERE table_schema = 'public' AND table_name = 'due_collection_detail'
                                    )");

                                if (hasDueTables)
                                {
                                    string dueExtra = "";
                                    if (bhcode.HasValue)
                                    {
                                        dueExtra += " AND (m.bh_code = @bh OR m.branchcode = @bh::text OR m.branchcode = @bhStr OR sm.bh_code = @bh OR sm.branchcode = @bh::text OR sm.branchcode = @bhStr) ";
                                    }

                                    string sqlPharmDue = $@"
                                        SELECT 
                                            d.duecollectiondetailcode,
                                            d.duecollectioncode,
                                            d.salescode,
                                            COALESCE(NULLIF(d.billno, ''), sm.billno, sm.invoiceno, d.salescode::text) AS bill_no,
                                            COALESCE(d.billdate, sm.billdate, sm.createddate) AS bill_date,
                                            COALESCE(d.billamount, sm.netamount, 0)::float8 AS bill_total,
                                            COALESCE(d.collectedamount, 0)::float8 AS amount_cleared,
                                            UPPER(COALESCE(NULLIF(TRIM(m.paymentmode), ''), 'CASH')) AS paymode,
                                            m.requestno,
                                            m.requestdate AS cleared_date,
                                            COALESCE(NULLIF(m.patientid, ''), sm.patientid, '') AS patientid,
                                            COALESCE(NULLIF(m.patientname, ''), sm.patientname, '') AS patient_name,
                                            COALESCE(NULLIF(m.mobileno, ''), sm.mobileno, '') AS mobileno,
                                            m.referenceno AS reference_no,
                                            m.remarks,
                                            m.usercode,
                                            m.cntcode,
                                            m.bh_code
                                        FROM public.due_collection_detail d
                                        JOIN public.due_collection_master m ON m.duecollectioncode = d.duecollectioncode
                                        LEFT JOIN public.sales_master sm 
                                               ON sm.salescode = d.salescode 
                                              AND (sm.tenantcode = d.tenantcode OR TRIM(sm.tenantcode) = TRIM(d.tenantcode) OR TRIM(LEADING '0' FROM sm.tenantcode) = TRIM(LEADING '0' FROM d.tenantcode))
                                        WHERE COALESCE(m.deleted, false) = false
                                          AND (m.tenantcode = @t OR TRIM(m.tenantcode) = TRIM(@t) OR TRIM(LEADING '0' FROM m.tenantcode) = TRIM(LEADING '0' FROM @t))
                                          AND (
                                              (m.requestdate >= @fromdate AND m.requestdate < @todate)
                                              OR (COALESCE(m.requestdate, m.createddate) >= @fromUtc AND COALESCE(m.requestdate, m.createddate) < @toUtc)
                                              OR (m.requestdate::date >= @fromDateOnly::date AND m.requestdate::date <= @toDateOnly::date)
                                          )
                                          AND COALESCE(d.collectedamount, 0) > 0.004
                                          {dueExtra}
                                        ORDER BY m.requestdate DESC;";

                                    var rawDueRows = (await invDb.QueryAsync<dynamic>(sqlPharmDue, pharmParams)).ToList();
                                    foreach (var row in rawDueRows)
                                    {
                                        DateTime? bDate = row.bill_date;
                                        double amtCleared = Convert.ToDouble(row.amount_cleared ?? 0);
                                        if (amtCleared <= 0.004) continue;
                                        string pMode = ((string)(row.paymode ?? "CASH")).Trim().ToUpper();

                                        bool isTodayBill = bDate.HasValue && (
                                            bDate.Value.Date >= fromdate.Date 
                                            || (bDate.Value >= fromUtc && bDate.Value < toUtc) 
                                            || (bDate.Value >= fromLocal && bDate.Value < toLocal)
                                        );

                                        if (isTodayBill)
                                        {
                                            // Today's bill collected today -> goes to bill amount (collected_amount)
                                            pharmTodayDueCollected += amtCleared;
                                            if (!todayDuePaymodeMap.ContainsKey(pMode))
                                                todayDuePaymodeMap[pMode] = 0;
                                            todayDuePaymodeMap[pMode] += amtCleared;
                                        }
                                        else
                                        {
                                            // Old bill collected today alone -> goes to due amount (due_amount)
                                            pharmOldDueCollected += amtCleared;

                                            long? ucode = row.usercode != null ? Convert.ToInt64(row.usercode) : null;
                                            string? uName = null;
                                            if (ucode.HasValue && userMap.TryGetValue(ucode.Value, out var foundUName))
                                                uName = foundUName;
                                            else if (ucode.HasValue && ucode.Value > 0)
                                                uName = $"User #{ucode.Value}";

                                            DateTime? clrDate = row.cleared_date;

                                            oldPharmDueClearedRows.Add(new HmsOldDueClearedBillRow
                                            {
                                                receipt_guid = row.duecollectioncode?.ToString() ?? "",
                                                receipt_no = row.requestno?.ToString() ?? $"DUE-{row.duecollectioncode}",
                                                receipt_date = clrDate,
                                                cleared_date = clrDate,
                                                due_cleared_date = clrDate,
                                                receipt_date_str = clrDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                cleared_date_str = clrDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                due_cleared_date_str = clrDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                requestguid = row.salescode?.ToString() ?? "",
                                                bill_no = row.bill_no?.ToString(),
                                                bill_date = bDate,
                                                billed_date = bDate,
                                                bill_date_str = bDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                billed_date_str = bDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                patient_name = row.patient_name?.ToString(),
                                                mobileno = row.mobileno?.ToString(),
                                                bill_total = R(Convert.ToDouble(row.bill_total ?? 0)),
                                                amount_cleared = R(amtCleared),
                                                paymode = pMode,
                                                pmcode = ResolvePmcode(pMode, null),
                                                reference_no = row.reference_no?.ToString(),
                                                usercode = ucode != null ? (int)ucode.Value : null,
                                                user_name = uName
                                            });
                                        }
                                    }
                                }
                            }
                            catch (Exception exDue)
                            {
                                _logger.LogWarning(exDue, "Failed to query pharmacy due_collection_master: {Msg}", exDue.Message);
                            }

                            if ((pharmRes != null && (pharmRes.bill_count > 0 || pharmRes.net > 0)) || pharmOldDueCollected > 0.004)
                            {
                                int pharmItemsCount = 0;
                                try
                                {
                                    string sqlPharmItems = $@"
                                    SELECT COUNT(1)
                                    FROM public.sales_detail sd
                                    INNER JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode = sd.tenantcode
                                    WHERE COALESCE(sm.deleted, false) = false
                                      AND (
                                          sm.tenantcode = @t 
                                          OR TRIM(sm.tenantcode) = TRIM(@t) 
                                          OR TRIM(LEADING '0' FROM sm.tenantcode) = TRIM(LEADING '0' FROM @t)
                                      )
                                      AND (
                                          (sm.billdate >= @fromdate AND sm.billdate < @todate)
                                          OR (COALESCE(sm.billdate, sm.createddate) >= @fromUtc AND COALESCE(sm.billdate, sm.createddate) < @toUtc)
                                      )
                                      {pharmExtra}";
                                    pharmItemsCount = await invDb.ExecuteScalarAsync<int>(sqlPharmItems, pharmParams);
                                }
                                catch { }

                                var pharmPaymodes = new List<HmsOpPaymodeAmount>();
                                try
                                {
                                    string sqlPharmPay = $@"
                                    SELECT 
                                        UPPER(COALESCE(NULLIF(TRIM(sm.paymentmode), ''), 'CASH')) AS paymode,
                                        COALESCE(SUM(
                                            CASE 
                                                WHEN UPPER(COALESCE(sm.paymentstatus, '')) IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                                  OR UPPER(COALESCE(sm.paymentmode, '')) IN ('CREDIT', 'DUE') 
                                                THEN (
                                                    CASE 
                                                        WHEN COALESCE(sm.collectedamount, 0) > 0 AND sm.collectedamount < sm.netamount 
                                                        THEN sm.collectedamount 
                                                        ELSE 0 
                                                    END
                                                )
                                                WHEN COALESCE(sm.collectedamount, 0) > 0 THEN sm.collectedamount 
                                                WHEN UPPER(COALESCE(sm.paymentstatus, 'PAID')) NOT IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                                 AND UPPER(COALESCE(sm.paymentmode, '')) NOT IN ('CREDIT', 'DUE') THEN COALESCE(sm.netamount, 0) 
                                                ELSE 0 
                                            END
                                        ), 0)::float8 AS amount,
                                        COUNT(DISTINCT sm.salescode)::int AS bill_count
                                    FROM public.sales_master sm
                                    WHERE COALESCE(sm.deleted, false) = false
                                      AND UPPER(COALESCE(sm.paymentmode, '')) NOT IN ('CREDIT', 'DUE')
                                      AND (
                                          sm.tenantcode = @t 
                                          OR TRIM(sm.tenantcode) = TRIM(@t) 
                                          OR TRIM(LEADING '0' FROM sm.tenantcode) = TRIM(LEADING '0' FROM @t)
                                      )
                                      AND (
                                          (sm.billdate >= @fromdate AND sm.billdate < @todate)
                                          OR (COALESCE(sm.billdate, sm.createddate) >= @fromUtc AND COALESCE(sm.billdate, sm.createddate) < @toUtc)
                                      )
                                      {pharmExtra}
                                    GROUP BY 1
                                    HAVING COALESCE(SUM(
                                        CASE 
                                            WHEN UPPER(COALESCE(sm.paymentstatus, '')) IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                              OR UPPER(COALESCE(sm.paymentmode, '')) IN ('CREDIT', 'DUE') 
                                            THEN (
                                                CASE 
                                                    WHEN COALESCE(sm.collectedamount, 0) > 0 AND sm.collectedamount < sm.netamount 
                                                    THEN sm.collectedamount 
                                                    ELSE 0 
                                                END
                                            )
                                            WHEN COALESCE(sm.collectedamount, 0) > 0 THEN sm.collectedamount 
                                            WHEN UPPER(COALESCE(sm.paymentstatus, 'PAID')) NOT IN ('CREDIT', 'DUE', 'PENDING', 'UNPAID') 
                                             AND UPPER(COALESCE(sm.paymentmode, '')) NOT IN ('CREDIT', 'DUE') THEN COALESCE(sm.netamount, 0) 
                                            ELSE 0 
                                        END
                                    ), 0) > 0.004";

                                    pharmPaymodes = (await invDb.QueryAsync<HmsOpPaymodeAmount>(sqlPharmPay, pharmParams)).ToList();
                                    foreach (var pMode in pharmPaymodes)
                                    {
                                        if (pMode.bill_count == 0 && pMode.amount > 0.004) pMode.bill_count = 1;
                                        pMode.pmcode = ResolvePmcode(pMode.paymode, pMode.pmcode);
                                    }
                                }
                                catch { }

                                // If sales_master already returned paymodes, they are the source of truth for today's bill collections.
                                // Only if pharmPaymodes is empty but todayDuePaymodeMap has entries, use todayDuePaymodeMap.
                                // Merge todayDuePaymodeMap into pharmPaymodes if any
                                if (todayDuePaymodeMap.Any())
                                {
                                    foreach (var kvp in todayDuePaymodeMap)
                                    {
                                        var existing = pharmPaymodes.FirstOrDefault(x => x.paymode.Equals(kvp.Key, StringComparison.OrdinalIgnoreCase));
                                        if (existing != null)
                                        {
                                            existing.amount = R(existing.amount + kvp.Value);
                                            existing.bill_count += 1;
                                        }
                                        else
                                        {
                                            pharmPaymodes.Add(new HmsOpPaymodeAmount
                                            {
                                                paymode = kvp.Key.ToUpper(),
                                                pmcode = ResolvePmcode(kvp.Key, null),
                                                amount = R(kvp.Value),
                                                bill_count = 1
                                            });
                                        }
                                    }
                                }

                                int bCount = (int)(pharmRes?.bill_count ?? 0);
                                int vCount = (int)(pharmRes?.visit_count ?? 0);
                                double gAmt = Math.Abs((double)(pharmRes?.gross ?? 0));
                                double dAmt = Math.Abs((double)(pharmRes?.discount ?? 0));
                                double nAmt = Math.Abs((double)(pharmRes?.net ?? 0));
                                double todayDue = Math.Abs((double)(pharmRes?.due ?? 0));
                                double pAmt = (double)(pharmRes?.paid ?? 0);
                                if (pharmTodayDueCollected > 0.004)
                                {
                                    pAmt += pharmTodayDueCollected;
                                    todayDue = Math.Max(0, todayDue - pharmTodayDueCollected);
                                }

                                if (dAmt == 0 && gAmt > nAmt) dAmt = gAmt - nAmt;
                                if (gAmt < nAmt + dAmt) gAmt = nAmt + dAmt;
                                dAmt = Math.Abs(dAmt);

                                if (nAmt > 0 && pAmt == 0 && todayDue == 0 && pharmTodayDueCollected == 0) pAmt = nAmt;

                                // Remaining unpaid due on today's bills
                                double todayUnpaidDue = Math.Max(0, nAmt - pAmt);
                                if (todayDue > 0.004 && todayDue < todayUnpaidDue)
                                {
                                    todayUnpaidDue = todayDue;
                                }
                                if (todayDue == 0 && pharmTodayDueCollected > 0.004)
                                {
                                    todayUnpaidDue = 0;
                                }

                                if (pAmt > nAmt && nAmt > 0) pAmt = nAmt;

                                // Prompt 5: if today bill was collected today it need to show in bill amount,
                                // old bills amount if collected today alone show in due amount
                                double dueAmt = pharmOldDueCollected > 0.004 ? pharmOldDueCollected : todayUnpaidDue;

                                // Scale paymodes if their sum exceeds pAmt
                                double paySum = pharmPaymodes.Sum(x => x.amount);
                                if (paySum > pAmt + 0.01 && paySum > 0 && pAmt > 0)
                                {
                                    double scale = pAmt / paySum;
                                    foreach (var pm in pharmPaymodes)
                                    {
                                        pm.amount = R(pm.amount * scale);
                                    }
                                }

                                if (!pharmPaymodes.Any() && pAmt > 0.004)
                                {
                                    pharmPaymodes.Add(new HmsOpPaymodeAmount
                                    {
                                        paymode = "CASH",
                                        pmcode = 1,
                                        amount = R(pAmt),
                                        bill_count = Math.Max(1, bCount)
                                    });
                                }

                                if (bCount == 0 && pharmOldDueCollected > 0.004)
                                {
                                    bCount = oldPharmDueClearedRows.Count;
                                    vCount = oldPharmDueClearedRows.Count;
                                }

                                pharmCategoryRow.visit_count = vCount > 0 ? vCount : bCount;
                                pharmCategoryRow.bill_count = bCount;
                                pharmCategoryRow.item_count = pharmItemsCount > 0 ? pharmItemsCount : bCount;
                                pharmCategoryRow.gross_amount = R(gAmt);
                                pharmCategoryRow.gross = R(gAmt);
                                pharmCategoryRow.discount_amount = R(dAmt);
                                pharmCategoryRow.discount = R(dAmt);
                                pharmCategoryRow.net_amount = R(nAmt);
                                pharmCategoryRow.net = R(nAmt);
                                pharmCategoryRow.collected_amount = R(pAmt);
                                pharmCategoryRow.collected = R(pAmt);
                                pharmCategoryRow.total_collected = R(pAmt);
                                pharmCategoryRow.advance_adjusted = 0;
                                pharmCategoryRow.due_amount = R(dueAmt);
                                pharmCategoryRow.due = R(dueAmt);
                                pharmCategoryRow.paymodes = pharmPaymodes;
                                pharmCategoryRow.cash_amount = R(pharmPaymodes.Where(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));
                                pharmCategoryRow.upi_amount = R(pharmPaymodes.Where(x => x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));
                                pharmCategoryRow.other_amount = R(pharmPaymodes.Where(x => !x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount));
                            }

                            // ── Sales Return Query ──────────────────────────────
                            string sqlSalesReturns = $@"
                                SELECT 
                                    r.salesreturncode,
                                    r.salescode,
                                    COALESCE(sm.billno, sm.invoiceno, r.salescode::text) AS bill_no,
                                    r.createddate AS return_date,
                                    COALESCE(sm.patientid, sm.customercode::text, r.customercode::text) AS patient_id,
                                    COALESCE(sm.patientname, '') AS patient_name,
                                    sm.mobileno,
                                    COALESCE(r.amount, 0)::float8 AS amount,
                                    COALESCE(NULLIF(r.refundamount, 0), r.amount, 0)::float8 AS refund_amount,
                                    UPPER(COALESCE(NULLIF(TRIM(r.paymentmode), ''), 'CASH')) AS paymode,
                                    r.referenceno AS reference_no,
                                    r.remarks AS remarks,
                                    r.usercode
                                FROM public.sales_return_master r
                                LEFT JOIN public.sales_master sm 
                                       ON sm.salescode = r.salescode 
                                      AND (sm.tenantcode = r.tenantcode OR TRIM(sm.tenantcode) = TRIM(r.tenantcode) OR TRIM(LEADING '0' FROM sm.tenantcode) = TRIM(LEADING '0' FROM r.tenantcode))
                                WHERE COALESCE(r.deleted, false) = false
                                  AND (r.tenantcode = @t OR TRIM(r.tenantcode) = TRIM(@t) OR TRIM(LEADING '0' FROM r.tenantcode) = TRIM(LEADING '0' FROM @t))
                                  AND r.createddate::date >= @fromDateOnly::date
                                  AND r.createddate::date <= @toDateOnly::date
                                  {returnExtra}
                                ORDER BY r.createddate DESC;";

                            try
                            {
                                var rawRetRows = (await invDb.QueryAsync<dynamic>(sqlSalesReturns, pharmParams)).ToList();
                                if (rawRetRows.Count > 0)
                                {
                                    foreach (var row in rawRetRows)
                                    {
                                        DateTime? retDate = row.return_date;
                                        double refAmt = Convert.ToDouble(row.refund_amount ?? 0);
                                        double origAmt = Convert.ToDouble(row.amount ?? 0);
                                        double finalAmt = refAmt > 0 ? refAmt : origAmt;
                                        string pMode = ((string)(row.paymode ?? "CASH")).Trim().ToUpper();
                                        long? ucode = row.usercode != null ? Convert.ToInt64(row.usercode) : null;
                                        string? uName = null;
                                        if (ucode.HasValue && userMap.TryGetValue(ucode.Value, out var foundUName))
                                            uName = foundUName;
                                        else if (ucode.HasValue && ucode.Value > 0)
                                            uName = $"User #{ucode.Value}";

                                        salesReturnBills.Add(new HmsSalesReturnDetail
                                        {
                                            salesreturncode = Convert.ToInt64(row.salesreturncode ?? 0),
                                            return_no = $"SR-{row.salesreturncode}",
                                            bill_no = row.bill_no?.ToString(),
                                            salescode = row.salescode != null ? Convert.ToInt64(row.salescode) : null,
                                            return_date = retDate,
                                            return_date_str = retDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                            patient_id = row.patient_id?.ToString(),
                                            patient_name = row.patient_name?.ToString(),
                                            mobileno = row.mobileno?.ToString(),
                                            amount = R(finalAmt),
                                            refund_amount = R(finalAmt),
                                            paymode = pMode,
                                            pmcode = ResolvePmcode(pMode, null),
                                            reference_no = row.reference_no?.ToString(),
                                            remarks = row.remarks?.ToString(),
                                            reason = row.remarks?.ToString(),
                                            usercode = ucode != null ? (int)ucode.Value : null,
                                            user_name = uName
                                        });
                                    }

                                    salesReturnByPaymode = salesReturnBills
                                        .GroupBy(r => (string)(r.paymode ?? "CASH"), StringComparer.OrdinalIgnoreCase)
                                        .Select(g =>
                                        {
                                            var amt = R(g.Sum(x => x.refund_amount));
                                            var bCount = g.Select(x => x.salescode.HasValue ? x.salescode.Value.ToString() : x.return_no).Distinct().Count();
                                            if (bCount == 0 && amt > 0.004) bCount = 1;
                                            return new HmsOpPaymodeAmount
                                            {
                                                paymode = g.Key.ToUpper(),
                                                pmcode = ResolvePmcode(g.Key, g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue)),
                                                amount = amt,
                                                bill_count = bCount
                                            };
                                        })
                                        .Where(x => x.amount > 0.004)
                                        .OrderByDescending(x => x.amount)
                                        .ToList();

                                    totalSalesReturn = R(salesReturnByPaymode.Sum(x => x.amount));
                                    pharmCategoryRow.refund_amount = totalSalesReturn;
                                }
                            }
                            catch (Exception exRet)
                            {
                                _logger.LogWarning(exRet, "Failed to query sales_return_master: {Msg}", exRet.Message);
                            }

                            // If sales returns were not found in this DB, try any other connection specifically for sales_return_master
                            if (salesReturnBills.Count == 0)
                            {
                                foreach (var otherConn in connStringsToTry.Where(c => c != connStr))
                                {
                                    try
                                    {
                                        IDbConnection otherDb = (otherConn == _conn) ? db : new NpgsqlConnection(otherConn);
                                        bool otherDbCreated = (otherConn != _conn);
                                        try
                                        {
                                            if (otherDbCreated) otherDb.Open();
                                            bool hasRet = await otherDb.ExecuteScalarAsync<bool>(@"
                                                SELECT EXISTS (
                                                    SELECT 1 FROM information_schema.tables 
                                                    WHERE table_schema = 'public' AND table_name = 'sales_return_master'
                                                )");
                                            if (!hasRet) continue;

                                            var otherRetRows = (await otherDb.QueryAsync<dynamic>(sqlSalesReturns, pharmParams)).ToList();
                                            if (otherRetRows.Count > 0)
                                            {
                                                foreach (var row in otherRetRows)
                                                {
                                                    DateTime? retDate = row.return_date;
                                                    double refAmt = Convert.ToDouble(row.refund_amount ?? 0);
                                                    double origAmt = Convert.ToDouble(row.amount ?? 0);
                                                    double finalAmt = refAmt > 0 ? refAmt : origAmt;
                                                    string pMode = ((string)(row.paymode ?? "CASH")).Trim().ToUpper();
                                                    long? ucode = row.usercode != null ? Convert.ToInt64(row.usercode) : null;
                                                    string? uName = null;
                                                    if (ucode.HasValue && userMap.TryGetValue(ucode.Value, out var foundUName))
                                                        uName = foundUName;
                                                    else if (ucode.HasValue && ucode.Value > 0)
                                                        uName = $"User #{ucode.Value}";

                                                    salesReturnBills.Add(new HmsSalesReturnDetail
                                                    {
                                                        salesreturncode = Convert.ToInt64(row.salesreturncode ?? 0),
                                                        return_no = $"SR-{row.salesreturncode}",
                                                        bill_no = row.bill_no?.ToString(),
                                                        salescode = row.salescode != null ? Convert.ToInt64(row.salescode) : null,
                                                        return_date = retDate,
                                                        return_date_str = retDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                                                        patient_id = row.patient_id?.ToString(),
                                                        patient_name = row.patient_name?.ToString(),
                                                        mobileno = row.mobileno?.ToString(),
                                                        amount = R(finalAmt),
                                                        refund_amount = R(finalAmt),
                                                        paymode = pMode,
                                                        pmcode = ResolvePmcode(pMode, null),
                                                        reference_no = row.reference_no?.ToString(),
                                                        remarks = row.remarks?.ToString(),
                                                        reason = row.remarks?.ToString(),
                                                        usercode = ucode != null ? (int)ucode.Value : null,
                                                        user_name = uName
                                                    });
                                                }

                                                salesReturnByPaymode = salesReturnBills
                                                    .GroupBy(r => (string)(r.paymode ?? "CASH"), StringComparer.OrdinalIgnoreCase)
                                                    .Select(g =>
                                                    {
                                                        var amt = R(g.Sum(x => x.refund_amount));
                                                        var bCount = g.Select(x => x.salescode.HasValue ? x.salescode.Value.ToString() : x.return_no).Distinct().Count();
                                                        if (bCount == 0 && amt > 0.004) bCount = 1;
                                                        return new HmsOpPaymodeAmount
                                                        {
                                                            paymode = g.Key.ToUpper(),
                                                            pmcode = ResolvePmcode(g.Key, g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue)),
                                                            amount = amt,
                                                            bill_count = bCount
                                                        };
                                                    })
                                                    .Where(x => x.amount > 0.004)
                                                    .OrderByDescending(x => x.amount)
                                                    .ToList();

                                                totalSalesReturn = R(salesReturnByPaymode.Sum(x => x.amount));
                                                pharmCategoryRow.refund_amount = totalSalesReturn;
                                                break;
                                            }
                                        }
                                        finally
                                        {
                                            if (otherDbCreated) otherDb.Dispose();
                                        }
                                    }
                                    catch { }
                                }
                            }

                            if ((pharmRes != null && (pharmRes.bill_count > 0 || pharmRes.net > 0)) || salesReturnBills.Count > 0 || oldPharmDueClearedRows.Count > 0)
                            {
                                break;
                            }
                        }
                        finally
                        {
                            if (invDbCreated) invDb.Dispose();
                        }
                    }
                    catch (Exception exConn)
                    {
                        _logger.LogWarning(exConn, "Attempt to query pharmacy from connection failed: {Msg}", exConn.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to compute Pharmacy category row for tenant {Tenant}", tenantCode);
            }

            // ── Sales Return Category Row (Separate Category Row) ─────────
            var salesReturnCategoryRow = new HmsOpCategoryAmountRow
            {
                category = HmsOpCategories.SalesReturn,
                visit_count = salesReturnBills.Select(x => !string.IsNullOrEmpty(x.patient_id) ? x.patient_id : (!string.IsNullOrEmpty(x.mobileno) ? x.mobileno : x.return_no)).Distinct().Count(),
                bill_count = salesReturnBills.Select(x => !string.IsNullOrEmpty(x.bill_no) ? x.bill_no : x.return_no).Distinct().Count(),
                item_count = salesReturnBills.Count,
                gross_amount = totalSalesReturn,
                gross = totalSalesReturn,
                discount_amount = 0,
                discount = 0,
                net_amount = totalSalesReturn,
                net = totalSalesReturn,
                collected_amount = 0,
                collected = 0,
                total_collected = 0,
                refund_amount = totalSalesReturn,
                advance_adjusted = 0,
                advance_amount = 0,
                due_amount = 0,
                due = 0,
                cash_amount = R(salesReturnByPaymode.Where(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount)),
                upi_amount = R(salesReturnByPaymode.Where(x => x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount)),
                other_amount = R(salesReturnByPaymode.Where(x => !x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount)),
                paymodes = salesReturnByPaymode
            };

            // ── Category summary (All breakdown categories including IP & Pharmacy) 
            var order = HmsOpCategories.Order;
            var optional = HmsOpCategories.Optional;

            var categories = order
                .Select(c =>
                {
                    if (c == HmsOpCategories.Ip)
                        return ipCategoryRow;
                    if (c == HmsOpCategories.Pharmacy)
                        return pharmCategoryRow;
                    if (c == HmsOpCategories.SalesReturn)
                        return salesReturnCategoryRow;

                    var g = lines.Where(l => l.category == c).ToList();
                    double net = g.Sum(x => x.net), paid = g.Sum(x => x.paid), advAdj = g.Sum(x => x.advance_adjusted), discount = Math.Abs(g.Sum(x => x.discount));
                    double gross = net + discount;
                    double due = Math.Max(net - paid - advAdj, 0);
                    var cPaymodes = Agg(g);
                    double cCash = cPaymodes.Where(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    double cUpi = cPaymodes.Where(x => x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    double cOther = cPaymodes.Where(x => !x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    return new HmsOpCategoryAmountRow
                    {
                        category = c,
                        visit_count = g.Select(x => x.op_id).Distinct().Count(),
                        bill_count = g.Select(x => x.requestguid).Distinct().Count(),
                        item_count = g.Count,
                        gross_amount = R(gross),
                        gross = R(gross),
                        discount_amount = R(discount),
                        discount = R(discount),
                        net_amount = R(net),
                        net = R(net),
                        collected_amount = R(paid + advAdj),
                        collected = R(paid + advAdj),
                        total_collected = R(paid + advAdj),
                        advance_adjusted = R(advAdj),
                        advance_amount = R(advAdj),
                        cash_amount = R(cCash),
                        upi_amount = R(cUpi),
                        other_amount = R(cOther),
                        due_amount = R(due),
                        due = R(due),
                        paymodes = cPaymodes
                    };
                })
                .Where(r => !optional.Contains(r.category) || r.item_count > 0 || r.net_amount > 0 || r.refund_amount > 0)
                .ToList();

            var services = lines
                .Where(l => l.category == "SERVICE")
                .GroupBy(l => new { l.service_id, name = l.service_name ?? l.item_name ?? "Service" })
                .Select(g =>
                {
                    double net = g.Sum(x => x.net), paid = g.Sum(x => x.paid), advAdj = g.Sum(x => x.advance_adjusted), discount = Math.Abs(g.Sum(x => x.discount));
                    double gross = net + discount;
                    double due = Math.Max(net - paid - advAdj, 0);
                    var sPaymodes = Agg(g);
                    double sCash = sPaymodes.Where(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    double sUpi = sPaymodes.Where(x => x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) || x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    double sOther = sPaymodes.Where(x => !x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("UPI", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("GPAY", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PHONEPE", StringComparison.OrdinalIgnoreCase) && !x.paymode.Contains("PAYTM", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount);
                    return new HmsOpServiceAmountRow
                    {
                        service_id = g.Key.service_id ?? g.Select(x => x.service_id).FirstOrDefault(x => x.HasValue),
                        service_name = g.Key.name,
                        visit_count = g.Select(x => x.op_id).Distinct().Count(),
                        item_count = g.Count(),
                        tokens = string.Join(", ", g.Select(x => x.token_no)
                                                    .Where(x => !string.IsNullOrWhiteSpace(x))
                                                    .Distinct().Take(50)),
                        gross_amount = R(gross),
                        gross = R(gross),
                        discount_amount = R(discount),
                        discount = R(discount),
                        net_amount = R(net),
                        net = R(net),
                        collected_amount = R(paid + advAdj),
                        collected = R(paid + advAdj),
                        total_collected = R(paid + advAdj),
                        advance_adjusted = R(advAdj),
                        advance_amount = R(advAdj),
                        cash_amount = R(sCash),
                        upi_amount = R(sUpi),
                        other_amount = R(sOther),
                        due_amount = R(due),
                        due = R(due),
                        paymodes = sPaymodes
                    };
                })
                .OrderByDescending(s => s.net_amount)
                .ToList();

            var visits = lines
                .Where(l => !l.is_ip_bill)
                .GroupBy(l => l.op_id)
                .Select(g =>
                {
                    var first = g.First();
                    var row = new HmsOpVisitCategoryRow
                    {
                        op_id = g.Key,
                        op_no = first.op_no,
                        token_no = first.token_no,
                        visit_date = first.visit_date,
                        custid = first.custid,
                        patient_name = first.patient_name,
                        bill_nos = string.Join(", ", g.Select(x => x.bill_no).Where(x => x != null).Distinct())
                    };
                    foreach (var c in order)
                    {
                        var cl = g.Where(x => x.category == c).ToList();
                        if (cl.Count == 0 && optional.Contains(c)) continue;
                        row.net_by_category[c] = R(cl.Sum(x => x.net));
                        row.collected_by_category[c] = R(cl.Sum(x => x.paid));
                    }
                    foreach (var pm in Agg(g)) row.collected_by_paymode[pm.paymode] = pm.amount;
                    row.discount_amount = R(Math.Abs(g.Sum(x => x.discount)));
                    row.discount = row.discount_amount;
                    row.net_amount = R(g.Sum(x => x.net));
                    row.net = row.net_amount;
                    row.gross_amount = R(row.net_amount + row.discount_amount);
                    row.gross = row.gross_amount;
                    row.collected_amount = R(g.Sum(x => x.paid));
                    row.collected = row.collected_amount;
                    row.advance_adjusted = R(g.Sum(x => x.advance_adjusted));
                    row.due_amount = R(Math.Max(row.net_amount - row.collected_amount - row.advance_adjusted, 0));
                    row.due = row.due_amount;
                    return row;
                })
                .OrderBy(v => v.visit_date).ThenBy(v => v.op_no)
                .ToList();

            // Combined paymodes across OP, IP (real cash/upi/card), and Pharmacy for cash drawer closing
            var allPaymodes = Agg(lines);
            var combinedPaymodes = allPaymodes
                .Where(x => !x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase))
                .Concat(pharmCategoryRow.paymodes.Where(x => !x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase)))
                .GroupBy(p => p.paymode, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var amt = R(g.Sum(x => x.amount));
                    var bCount = g.Sum(x => x.bill_count);
                    if (bCount == 0 && amt > 0.004) bCount = 1;
                    return new HmsOpPaymodeAmount
                    {
                        paymode = g.Key.ToUpper(),
                        pmcode = ResolvePmcode(g.Key, g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue)),
                        amount = amt,
                        bill_count = bCount
                    };
                })
                .Where(x => x.amount > 0.004)
                .OrderByDescending(x => x.amount)
                .ToList();

            double totalGross = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.gross_amount);
            double totalDiscount = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.discount_amount);
            double totalNet = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.net_amount);
            double totalCollected = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.collected_amount);
            double totalDue = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.due_amount);
            double totalAdvanceAdjusted = R(categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.advance_adjusted));

            // ── Combined Batch: Advance Summary + Old Due Cleared + Cancelled Bills (1 Roundtrip) ─────
            string advExtraRm = "";
            string advExtraBcb = "";
            if (bhcode.HasValue) { advExtraRm += " AND rm.enteredbhcode = @bh "; advExtraBcb += " AND bcb.bhcode = @bh "; }
            if (cntcode.HasValue) { advExtraRm += " AND rm.cntcode = @cnt "; advExtraBcb += " AND (bcb.cntcode = @cnt OR bcb.cntcode IS NULL) "; }

            string dueExtraBcb = "";
            if (bhcode.HasValue) { dueExtraBcb += " AND (bcb.bhcode = @bh OR rm.enteredbhcode = @bh OR lrm.enteredbhcode = @bh) "; }
            if (cntcode.HasValue) { dueExtraBcb += " AND (bcb.cntcode = @cnt OR bcb.cntcode IS NULL OR rm.cntcode = @cnt) "; }
            if (dcode.HasValue) { dueExtraBcb += " AND lrm.dcode = @dcode "; }

            string dueExtraRm = "";
            if (bhcode.HasValue) { dueExtraRm += " AND (rm.enteredbhcode = @bh OR lrm.enteredbhcode = @bh) "; }
            if (cntcode.HasValue) { dueExtraRm += " AND rm.cntcode = @cnt "; }
            if (dcode.HasValue) { dueExtraRm += " AND lrm.dcode = @dcode "; }

            string dueExtraAdv = "";
            if (bhcode.HasValue) { dueExtraAdv += " AND (bcb.bhcode = @bh OR lrm.enteredbhcode = @bh) "; }
            if (cntcode.HasValue) { dueExtraAdv += " AND (bcb.cntcode = @cnt OR bcb.cntcode IS NULL OR rm_due.cntcode = @cnt) "; }
            if (dcode.HasValue) { dueExtraAdv += " AND lrm.dcode = @dcode "; }

            string cancelExtra = "";
            if (bhcode.HasValue) { cancelExtra += " AND (lrm.enteredbhcode = @bh OR lrm.alteredbhcode = @bh) "; }
            if (cntcode.HasValue) { cancelExtra += " AND lrm.cntcode = @cnt "; }
            if (dcode.HasValue) { cancelExtra += " AND lrm.dcode = @dcode "; }

            string sqlCombinedFinal = $@"
                -- 1. Advance deposits collected today
                SELECT 
                    UPPER(COALESCE(
                        NULLIF(TRIM(pm.name), ''), 
                        NULLIF(TRIM(bcb.collection_type), ''),
                        'CASH'
                    )) AS paymode,
                    rm.pmcode,
                    COALESCE(SUM(rm.amountpaid), 0)::float8 AS amount
                FROM receipt_master rm
                LEFT JOIN paymode_master pm 
                       ON pm.pmcode = rm.pmcode 
                      AND pm.tenant_code = rm.tenant_code 
                      AND COALESCE(pm.deleted, false) = false
                LEFT JOIN LATERAL (
                    SELECT collection_type 
                    FROM balancecollectionby 
                    WHERE receipt_guid = rm.receiptguid 
                      AND tenant_code = rm.tenant_code 
                      AND COALESCE(deleted, false) = false 
                    LIMIT 1
                ) bcb ON true
                WHERE rm.tenant_code = @t
                  AND rm.receipttype = 'ADVANCE'
                  AND COALESCE(rm.isdeleted, false) = false
                  AND COALESCE(rm.deleted, false) = false
                  AND (
                      (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                      OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                  )
                  {advExtraRm}
                GROUP BY 1, 2
                ORDER BY amount DESC;

                -- 2. Advance used today across all bills
                SELECT COALESCE(SUM(bcb.collectedamount), 0)::float8
                FROM balancecollectionby bcb
                INNER JOIN lab_request_master lrm_check 
                        ON (lrm_check.requestguid::text = bcb.request_guid 
                            OR lrm_check.sheet_id = bcb.request_guid 
                            OR lrm_check.opvisitid = bcb.request_guid 
                            OR (lrm_check.ip_id IS NOT NULL AND lrm_check.ip_id::text = bcb.request_guid) 
                            OR lrm_check.requestsnoprint = bcb.request_guid)
                       AND lrm_check.tenant_code = bcb.tenant_code
                       AND COALESCE(lrm_check.isdeleted, false) = false
                       AND COALESCE(lrm_check.deleted, false) = false
                WHERE bcb.tenant_code = @t
                  AND COALESCE(bcb.deleted, false) = false
                  AND UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                  AND NOT EXISTS (
                      SELECT 1 FROM receipt_master rm_ref
                      WHERE (rm_ref.receiptguid = bcb.receipt_guid OR rm_ref.receiptguid::text = bcb.request_guid)
                        AND (rm_ref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm_ref.isrefund, false) = true)
                  )
                  AND (
                      (bcb.collected_date >= @fromUtc AND bcb.collected_date < @toUtc)
                      OR (bcb.collected_date >= @fromLocal AND bcb.collected_date < @toLocal)
                      OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromUtc AND bcb.entereddate < @toUtc)
                      OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromLocal AND bcb.entereddate < @toLocal)
                  )
                  {advExtraBcb};

                -- 3. Advance refunded today
                SELECT COALESCE(SUM(rm.amountpaid), 0)::float8
                FROM receipt_master rm
                WHERE rm.tenant_code = @t
                  AND rm.receipttype = 'ADVANCE_REFUND'
                  AND COALESCE(rm.isdeleted, false) = false
                  AND COALESCE(rm.deleted, false) = false
                  AND (
                      (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                      OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                  )
                  {advExtraRm};

                -- 4. Old Due Cleared Today
                WITH due_from_rm AS (
                    SELECT
                        rm.receiptguid,
                        rm.receiptsnoprint AS receipt_no,
                        rm.receiptdate AS receipt_date,
                        rm.receiptdate AS cleared_date,
                        rm.receiptdate AS due_cleared_date,
                        COALESCE(lrm.requestguid, rd.requestguid, '') AS requestguid,
                        lrm.requestsnoprint AS bill_no,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS bill_date,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS billed_date,
                        COALESCE(lrm.custid, rm.custid) AS custid,
                        COALESCE(lrm.name, '') AS patient_name,
                        lrm.mobileno,
                        COALESCE(lrm.totalamount, 0)::float8 AS bill_total,
                        COALESCE(rd.receiptamount, rm.amountpaid, 0)::float8 AS amount_cleared,
                        UPPER(COALESCE(NULLIF(TRIM(pm.name), ''), 'CASH')) AS paymode,
                        rm.pmcode,
                        rm.paymentreference AS reference_no,
                        dm.name AS doctor_name,
                        cnt.name AS counter_name,
                        um.name AS user_name
                    FROM receipt_master rm
                    LEFT JOIN receipt_details rd 
                           ON rd.receiptguid = rm.receiptguid 
                          AND rd.tenant_code = rm.tenant_code 
                          AND COALESCE(rd.deleted, false) = false
                    LEFT JOIN lab_request_master lrm 
                           ON lrm.requestguid::text = rd.requestguid::text 
                          AND lrm.tenant_code = rm.tenant_code
                    LEFT JOIN paymode_master pm 
                           ON pm.pmcode = rm.pmcode 
                          AND pm.tenant_code = rm.tenant_code 
                          AND COALESCE(pm.deleted, false) = false
                    LEFT JOIN doctor_master dm 
                           ON dm.dcode = lrm.dcode 
                          AND dm.tenant_code = lrm.tenant_code
                    LEFT JOIN counter_master cnt 
                           ON cnt.cntcode = rm.cntcode 
                          AND cnt.tenant_code = rm.tenant_code
                    LEFT JOIN mastertenant.user_master um 
                           ON um.user_code = rm.usercode
                    WHERE rm.tenant_code = @t
                      AND rm.receipttype = 'DUE'
                      AND COALESCE(rm.isdeleted, false) = false
                      AND COALESCE(rm.deleted, false) = false
                      AND (
                          (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                          OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                      )
                      AND COALESCE(rd.receiptamount, rm.amountpaid, 0) > 0.004
                      AND (
                          COALESCE(lrm.requestdatetime, lrm.entereddate) IS NULL 
                          OR (
                              COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc 
                              AND COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromLocal
                          )
                      )
                      {dueExtraRm}
                ),
                due_from_adv AS (
                    SELECT
                        COALESCE(rm_due.receiptguid, bcb.receipt_guid, '') AS receiptguid,
                        COALESCE(rm_due.receiptsnoprint, dep_rm.receiptsnoprint, '') AS receipt_no,
                        COALESCE(rm_due.receiptdate, bcb.collected_date, bcb.entereddate) AS receipt_date,
                        COALESCE(bcb.collected_date, bcb.entereddate, rm_due.receiptdate) AS cleared_date,
                        COALESCE(bcb.collected_date, bcb.entereddate, rm_due.receiptdate) AS due_cleared_date,
                        lrm.requestguid::text AS requestguid,
                        lrm.requestsnoprint AS bill_no,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS bill_date,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS billed_date,
                        COALESCE(lrm.custid, dep_rm.custid) AS custid,
                        COALESCE(lrm.name, '') AS patient_name,
                        lrm.mobileno,
                        COALESCE(lrm.totalamount, 0)::float8 AS bill_total,
                        bcb.collectedamount::float8 AS amount_cleared,
                        'ADVANCE' AS paymode,
                        NULL::numeric AS pmcode,
                        COALESCE(rm_due.paymentreference, dep_rm.paymentreference) AS reference_no,
                        dm.name AS doctor_name,
                        cnt.name AS counter_name,
                        um.name AS user_name
                    FROM balancecollectionby bcb
                    INNER JOIN lab_request_master lrm 
                            ON lrm.requestguid::text = bcb.request_guid
                           AND lrm.tenant_code = bcb.tenant_code
                    LEFT JOIN LATERAL (
                        SELECT rm_d.receiptguid, rm_d.receiptsnoprint, rm_d.receiptdate, rm_d.paymentreference,
                               rm_d.cntcode, rm_d.usercode
                        FROM receipt_details rd_d
                        INNER JOIN receipt_master rm_d 
                                ON rm_d.receiptguid = rd_d.receiptguid 
                               AND rm_d.tenant_code = rd_d.tenant_code
                        WHERE rd_d.requestguid::text = lrm.requestguid::text
                          AND rm_d.tenant_code = bcb.tenant_code
                          AND rm_d.receipttype = 'DUE'
                          AND COALESCE(rm_d.isdeleted, false) = false
                          AND COALESCE(rm_d.deleted, false) = false
                          AND (
                              (rm_d.receiptdate >= @fromUtc AND rm_d.receiptdate < @toUtc)
                              OR (rm_d.receiptdate >= @fromLocal AND rm_d.receiptdate < @toLocal)
                          )
                        ORDER BY rm_d.receiptdate DESC
                        LIMIT 1
                    ) rm_due ON true
                    LEFT JOIN receipt_master dep_rm 
                           ON dep_rm.receiptguid = bcb.receipt_guid
                          AND dep_rm.tenant_code = bcb.tenant_code
                    LEFT JOIN doctor_master dm 
                           ON dm.dcode = lrm.dcode 
                          AND dm.tenant_code = lrm.tenant_code
                    LEFT JOIN counter_master cnt 
                           ON cnt.cntcode = COALESCE(rm_due.cntcode, bcb.cntcode)
                          AND cnt.tenant_code = bcb.tenant_code
                    LEFT JOIN mastertenant.user_master um 
                           ON um.user_code = COALESCE(rm_due.usercode, bcb.usercode)
                    WHERE bcb.tenant_code = @t
                      AND COALESCE(bcb.deleted, false) = false
                      AND COALESCE(bcb.collectedamount, 0) > 0.004
                      AND UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                      AND rm_due.receiptguid IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM receipt_master rm_ref
                          WHERE (rm_ref.receiptguid = bcb.receipt_guid OR rm_ref.receiptguid::text = bcb.request_guid)
                            AND (rm_ref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm_ref.isrefund, false) = true)
                      )
                      AND (
                          (bcb.collected_date >= @fromUtc AND bcb.collected_date < @toUtc)
                          OR (bcb.collected_date >= @fromLocal AND bcb.collected_date < @toLocal)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromUtc AND bcb.entereddate < @toUtc)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromLocal AND bcb.entereddate < @toLocal)
                      )
                      AND (
                          COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc 
                          AND COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromLocal
                      )
                      {dueExtraAdv}
                ),
                due_from_bcb_other AS (
                    SELECT
                        COALESCE(rm.receiptguid, bcb.receipt_guid, '') AS receiptguid,
                        COALESCE(rm.receiptsnoprint, '') AS receipt_no,
                        COALESCE(rm.receiptdate, bcb.collected_date, bcb.entereddate) AS receipt_date,
                        COALESCE(bcb.collected_date, bcb.entereddate, rm.receiptdate) AS cleared_date,
                        COALESCE(bcb.collected_date, bcb.entereddate, rm.receiptdate) AS due_cleared_date,
                        lrm.requestguid::text AS requestguid,
                        lrm.requestsnoprint AS bill_no,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS bill_date,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS billed_date,
                        COALESCE(lrm.custid, rm.custid) AS custid,
                        COALESCE(lrm.name, '') AS patient_name,
                        lrm.mobileno,
                        COALESCE(lrm.totalamount, 0)::float8 AS bill_total,
                        bcb.collectedamount::float8 AS amount_cleared,
                        UPPER(COALESCE(
                            NULLIF(TRIM(pm.name), ''), 
                            NULLIF(TRIM(bcb.collection_type), ''),
                            'CASH'
                        )) AS paymode,
                        COALESCE(bcb.pmcode, rm.pmcode) AS pmcode,
                        rm.paymentreference AS reference_no,
                        dm.name AS doctor_name,
                        cnt.name AS counter_name,
                        um.name AS user_name
                    FROM balancecollectionby bcb
                    INNER JOIN lab_request_master lrm 
                            ON lrm.requestguid::text = bcb.request_guid
                           AND lrm.tenant_code = bcb.tenant_code
                    LEFT JOIN receipt_master rm 
                           ON rm.receiptguid = bcb.receipt_guid
                          AND rm.tenant_code = bcb.tenant_code
                          AND COALESCE(rm.isdeleted, false) = false
                          AND COALESCE(rm.deleted, false) = false
                    LEFT JOIN paymode_master pm 
                           ON pm.pmcode = COALESCE(bcb.pmcode, rm.pmcode)
                          AND pm.tenant_code = bcb.tenant_code 
                          AND COALESCE(pm.deleted, false) = false
                    LEFT JOIN doctor_master dm 
                           ON dm.dcode = lrm.dcode 
                          AND dm.tenant_code = lrm.tenant_code
                    LEFT JOIN counter_master cnt 
                           ON cnt.cntcode = COALESCE(bcb.cntcode, rm.cntcode)
                          AND cnt.tenant_code = bcb.tenant_code
                    LEFT JOIN mastertenant.user_master um 
                           ON um.user_code = COALESCE(bcb.usercode, rm.usercode)
                    WHERE bcb.tenant_code = @t
                      AND COALESCE(bcb.deleted, false) = false
                      AND COALESCE(bcb.collectedamount, 0) > 0.004
                      AND (UPPER(COALESCE(bcb.collection_type, '')) = 'DUE' OR UPPER(COALESCE(rm.receipttype, '')) = 'DUE')
                      AND NOT EXISTS (
                          SELECT 1 FROM receipt_master rm_ref
                          WHERE (rm_ref.receiptguid = bcb.receipt_guid OR rm_ref.receiptguid::text = bcb.request_guid)
                            AND (rm_ref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm_ref.isrefund, false) = true)
                      )
                      AND (
                          (bcb.collected_date >= @fromUtc AND bcb.collected_date < @toUtc)
                          OR (bcb.collected_date >= @fromLocal AND bcb.collected_date < @toLocal)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromUtc AND bcb.entereddate < @toUtc)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromLocal AND bcb.entereddate < @toLocal)
                      )
                      AND (
                          COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromUtc 
                          AND COALESCE(lrm.requestdatetime, lrm.entereddate) < @fromLocal
                      )
                      AND (rm.receiptguid IS NULL OR rm.receiptguid NOT IN (SELECT receiptguid FROM due_from_rm WHERE receiptguid <> ''))
                      {dueExtraBcb}
                )
                SELECT * FROM due_from_rm
                UNION ALL
                SELECT * FROM due_from_adv
                UNION ALL
                SELECT * FROM due_from_bcb_other
                ORDER BY cleared_date DESC NULLS LAST, bill_date DESC NULLS LAST;

                -- 5. Cancelled Bills
                SELECT 
                    lrm.requestguid,
                    lrm.requestsnoprint AS bill_no,
                    lrm.requestdatetime AS bill_date,
                    lrm.custid,
                    lrm.name AS patient_name,
                    lrm.mobileno,
                    COALESCE(lrm.totalamount, lrm.requestamount, 0)::float8 AS total_amount,
                    COALESCE(lrm.requestamount, lrm.totalamount, 0)::float8 AS gross_amount,
                    (COALESCE(lrm.discountamount, 0) + COALESCE(lrm.specialdiscount, 0) + COALESCE(lrm.ourdiscount, 0))::float8 AS discount_amount,
                    dm.name AS doctor_name,
                    lrm.concessionreason AS cancellation_reason,
                    um.name AS cancelled_by
                FROM lab_request_master lrm
                LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode AND dm.tenant_code = lrm.tenant_code
                LEFT JOIN mastertenant.user_master um ON um.user_code = lrm.usercode
                WHERE lrm.tenant_code = @t
                  AND (COALESCE(lrm.isdeleted, false) = true OR COALESCE(lrm.deleted, false) = true)
                  AND COALESCE(lrm.bill_category, 'HMS') = 'HMS'
                  AND ((lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc)
               OR (lrm.requestdatetime >= @fromLocal AND lrm.requestdatetime < @toLocal))
                  {cancelExtra}
                ORDER BY lrm.requestdatetime DESC;

                -- 6. Advance Collected Bills
                SELECT 
                    rm.receiptguid AS receipt_guid,
                    rm.receiptsnoprint AS receipt_no,
                    rm.receiptdate AS receipt_date,
                    rm.custid,
                    COALESCE(lrm.name, '') AS patient_name,
                    COALESCE(lrm.mobileno, '') AS mobileno,
                    COALESCE(rm.amountpaid, 0)::float8 AS amount,
                    UPPER(COALESCE(
                        NULLIF(TRIM(pm.name), ''), 
                        NULLIF(TRIM(bcb.collection_type), ''),
                        'CASH'
                    )) AS paymode,
                    rm.pmcode,
                    rm.paymentreference AS reference_no,
                    cnt.name AS counter_name,
                    um.name AS user_name,
                    COALESCE(rm.opvisitid, '') AS op_or_ip_id
                FROM receipt_master rm
                LEFT JOIN paymode_master pm 
                       ON pm.pmcode = rm.pmcode 
                      AND pm.tenant_code = rm.tenant_code 
                      AND COALESCE(pm.deleted, false) = false
                LEFT JOIN LATERAL (
                    SELECT collection_type 
                    FROM balancecollectionby 
                    WHERE receipt_guid = rm.receiptguid 
                      AND tenant_code = rm.tenant_code 
                      AND COALESCE(deleted, false) = false 
                    LIMIT 1
                ) bcb ON true
                LEFT JOIN counter_master cnt 
                       ON cnt.cntcode = rm.cntcode 
                      AND cnt.tenant_code = rm.tenant_code
                LEFT JOIN mastertenant.user_master um 
                       ON um.user_code = rm.usercode
                LEFT JOIN LATERAL (
                    SELECT l.name, l.mobileno
                    FROM lab_request_master l
                    WHERE l.custid = rm.custid AND l.tenant_code = rm.tenant_code
                      AND COALESCE(l.isdeleted, false) = false
                    ORDER BY l.requestdatetime DESC
                    LIMIT 1
                ) lrm ON true
                WHERE rm.tenant_code = @t
                  AND rm.receipttype = 'ADVANCE'
                  AND COALESCE(rm.isdeleted, false) = false
                  AND COALESCE(rm.deleted, false) = false
                  AND (
                      (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                      OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                  )
                  {advExtraRm}
                ORDER BY rm.receiptdate DESC;

                -- 7. Advance Used Bills
                WITH adv_used_bcb AS (
                    SELECT
                        bcb.request_guid AS requestguid,
                        bcb.collectedamount::float8 AS advance_used,
                        COALESCE(bcb.collected_date, bcb.entereddate) AS used_date,
                        bcb.cntcode,
                        bcb.usercode
                    FROM balancecollectionby bcb
                    INNER JOIN lab_request_master lrm_check 
                            ON (lrm_check.requestguid::text = bcb.request_guid 
                                OR lrm_check.sheet_id = bcb.request_guid 
                                OR lrm_check.opvisitid = bcb.request_guid 
                                OR (lrm_check.ip_id IS NOT NULL AND lrm_check.ip_id::text = bcb.request_guid) 
                                OR lrm_check.requestsnoprint = bcb.request_guid)
                           AND lrm_check.tenant_code = bcb.tenant_code
                           AND COALESCE(lrm_check.isdeleted, false) = false
                           AND COALESCE(lrm_check.deleted, false) = false
                    WHERE bcb.tenant_code = @t
                      AND COALESCE(bcb.deleted, false) = false
                      AND COALESCE(bcb.collectedamount, 0) > 0.004
                      AND UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')
                      AND NOT EXISTS (
                          SELECT 1 FROM receipt_master rm_ref
                          WHERE (rm_ref.receiptguid = bcb.receipt_guid OR rm_ref.receiptguid::text = bcb.request_guid)
                            AND (rm_ref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm_ref.isrefund, false) = true)
                      )
                      AND (
                          (bcb.collected_date >= @fromUtc AND bcb.collected_date < @toUtc)
                          OR (bcb.collected_date >= @fromLocal AND bcb.collected_date < @toLocal)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromUtc AND bcb.entereddate < @toUtc)
                          OR (bcb.collected_date IS NULL AND bcb.entereddate >= @fromLocal AND bcb.entereddate < @toLocal)
                      )
                      {advExtraBcb}
                ),
                adv_used_ra AS (
                    SELECT
                        ra.requestguid::text AS requestguid,
                        ra.receiptamount::float8 AS advance_used,
                        ra.entereddate AS used_date,
                        NULL::numeric AS cntcode,
                        ra.usercode
                    FROM receipt_advances ra
                    INNER JOIN lab_request_master lrm_check 
                            ON (lrm_check.requestguid::text = ra.requestguid::text 
                                OR lrm_check.sheet_id = ra.requestguid::text 
                                OR lrm_check.opvisitid = ra.requestguid::text 
                                OR (lrm_check.ip_id IS NOT NULL AND lrm_check.ip_id::text = ra.requestguid::text) 
                                OR lrm_check.requestsnoprint = ra.requestguid::text)
                           AND lrm_check.tenant_code = ra.tenant_code
                           AND COALESCE(lrm_check.isdeleted, false) = false
                           AND COALESCE(lrm_check.deleted, false) = false
                    WHERE ra.tenant_code = @t
                      AND COALESCE(ra.deleted, false) = false
                      AND COALESCE(ra.receiptamount, 0) > 0.004
                      AND ra.requestguid IS NOT NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM receipt_master rm_ref
                          WHERE rm_ref.receiptguid::text = ra.requestguid::text
                            AND (rm_ref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rm_ref.isrefund, false) = true)
                      )
                      AND (
                          (ra.entereddate >= @fromUtc AND ra.entereddate < @toUtc)
                          OR (ra.entereddate >= @fromLocal AND ra.entereddate < @toLocal)
                      )
                      AND ra.requestguid::text NOT IN (SELECT requestguid FROM adv_used_bcb WHERE requestguid IS NOT NULL)
                ),
                adv_used_lrm AS (
                    SELECT
                        lrm.requestguid::text AS requestguid,
                        lrm.advanceamount::float8 AS advance_used,
                        COALESCE(lrm.requestdatetime, lrm.entereddate) AS used_date,
                        lrm.cntcode,
                        lrm.usercode
                    FROM lab_request_master lrm
                    WHERE lrm.tenant_code = @t
                      AND COALESCE(lrm.isdeleted, false) = false
                      AND COALESCE(lrm.deleted, false) = false
                      AND COALESCE(lrm.advanceamount, 0) > 0.004
                      AND (
                          (lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc)
                          OR (lrm.requestdatetime >= @fromLocal AND lrm.requestdatetime < @toLocal)
                      )
                      AND lrm.requestguid::text NOT IN (SELECT requestguid FROM adv_used_bcb WHERE requestguid IS NOT NULL)
                      AND lrm.requestguid::text NOT IN (SELECT requestguid FROM adv_used_ra WHERE requestguid IS NOT NULL)
                      {cancelExtra}
                ),
                all_adv_used_raw AS (
                    SELECT * FROM adv_used_bcb
                    UNION ALL
                    SELECT * FROM adv_used_ra
                    UNION ALL
                    SELECT * FROM adv_used_lrm
                ),
                adv_used_grouped AS (
                    SELECT 
                        requestguid,
                        SUM(advance_used)::float8 AS advance_used,
                        MAX(used_date) AS used_date,
                        MAX(cntcode) AS cntcode,
                        MAX(usercode) AS usercode
                    FROM all_adv_used_raw
                    WHERE requestguid IS NOT NULL AND requestguid <> ''
                    GROUP BY requestguid
                )
                SELECT 
                    aug.requestguid,
                    lrm.requestsnoprint AS bill_no,
                    COALESCE(lrm.requestdatetime, lrm.entereddate) AS bill_date,
                    COALESCE(lrm.requestdatetime, lrm.entereddate) AS billed_date,
                    aug.used_date,
                    lrm.custid,
                    COALESCE(lrm.name, '') AS patient_name,
                    COALESCE(lrm.mobileno, '') AS mobileno,
                    COALESCE(lrm.totalamount, 0)::float8 AS bill_total,
                    aug.advance_used,
                    dm.name AS doctor_name,
                    cnt.name AS counter_name,
                    um.name AS user_name,
                    COALESCE(lrm.bill_category, 'HMS') AS bill_category
                FROM adv_used_grouped aug
                INNER JOIN lab_request_master lrm 
                       ON (lrm.requestguid::text = aug.requestguid 
                           OR (lrm.sheet_id IS NOT NULL AND lrm.sheet_id = aug.requestguid)
                           OR (lrm.opvisitid IS NOT NULL AND lrm.opvisitid = aug.requestguid)
                           OR (lrm.ip_id IS NOT NULL AND lrm.ip_id::text = aug.requestguid)
                           OR (lrm.requestsnoprint IS NOT NULL AND lrm.requestsnoprint = aug.requestguid))
                      AND lrm.tenant_code = @t
                      AND COALESCE(lrm.isdeleted, false) = false
                      AND COALESCE(lrm.deleted, false) = false
                LEFT JOIN doctor_master dm 
                       ON dm.dcode = lrm.dcode 
                      AND dm.tenant_code = lrm.tenant_code
                LEFT JOIN counter_master cnt 
                       ON cnt.cntcode = COALESCE(aug.cntcode, lrm.cntcode) 
                      AND cnt.tenant_code = @t
                LEFT JOIN mastertenant.user_master um 
                       ON um.user_code = COALESCE(aug.usercode, lrm.usercode)
                ORDER BY aug.used_date DESC NULLS LAST, lrm.requestdatetime DESC NULLS LAST;

                -- 8. Advance Refunded Bills
                SELECT 
                    rm.receiptguid AS receipt_guid,
                    rm.receiptsnoprint AS receipt_no,
                    rm.receiptdate AS refund_date,
                    rm.custid,
                    COALESCE(lrm.name, '') AS patient_name,
                    COALESCE(lrm.mobileno, '') AS mobileno,
                    COALESCE(rm.amountpaid, 0)::float8 AS amount,
                    UPPER(COALESCE(
                        NULLIF(TRIM(pm.name), ''), 
                        'CASH'
                    )) AS paymode,
                    rm.pmcode,
                    rm.paymentreference AS reference_no,
                    rm.paymentreference AS reason,
                    cnt.name AS counter_name,
                    um.name AS user_name,
                    COALESCE(rm.opvisitid, '') AS op_or_ip_id
                FROM receipt_master rm
                LEFT JOIN paymode_master pm 
                       ON pm.pmcode = rm.pmcode 
                      AND pm.tenant_code = rm.tenant_code 
                      AND COALESCE(pm.deleted, false) = false
                LEFT JOIN counter_master cnt 
                       ON cnt.cntcode = rm.cntcode 
                      AND cnt.tenant_code = rm.tenant_code
                LEFT JOIN mastertenant.user_master um 
                       ON um.user_code = rm.usercode
                LEFT JOIN LATERAL (
                    SELECT l.name, l.mobileno
                    FROM lab_request_master l
                    WHERE l.custid = rm.custid AND l.tenant_code = rm.tenant_code
                      AND COALESCE(l.isdeleted, false) = false
                    ORDER BY l.requestdatetime DESC
                    LIMIT 1
                ) lrm ON true
                WHERE rm.tenant_code = @t
                  AND rm.receipttype = 'ADVANCE_REFUND'
                  AND COALESCE(rm.isdeleted, false) = false
                  AND COALESCE(rm.deleted, false) = false
                  AND (
                      (rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc)
                      OR (rm.receiptdate >= @fromLocal AND rm.receiptdate < @toLocal)
                  )
                  {advExtraRm}
                ORDER BY rm.receiptdate DESC;";

            var multiFinalParams = new DynamicParameters();
            multiFinalParams.Add("t", tenantCode);
            multiFinalParams.Add("fromUtc", fromUtc);
            multiFinalParams.Add("toUtc", toUtc);
            multiFinalParams.Add("fromLocal", fromLocal);
            multiFinalParams.Add("toLocal", toLocal);
            if (bhcode.HasValue) multiFinalParams.Add("bh", bhcode.Value);
            if (cntcode.HasValue) multiFinalParams.Add("cnt", cntcode.Value);
            if (dcode.HasValue) multiFinalParams.Add("dcode", dcode.Value);

            using var multiFinal = await db.QueryMultipleAsync(sqlCombinedFinal, multiFinalParams);
            var advCollectedPaymodes = (await multiFinal.ReadAsync<HmsOpPaymodeAmount>()).ToList();
            double advanceUsed = R(await multiFinal.ReadFirstOrDefaultAsync<double>());
            double advanceRefunded = R(await multiFinal.ReadFirstOrDefaultAsync<double>());
            var dueClearedBills = (await multiFinal.ReadAsync<HmsOldDueClearedBillRow>()).ToList();
            var cancelledBills = (await multiFinal.ReadAsync<HmsCancelledBillSummaryRow>()).ToList();
            var advanceCollectedBills = (await multiFinal.ReadAsync<HmsAdvanceCollectedDetail>()).ToList();
            var advanceUsedBills = (await multiFinal.ReadAsync<HmsAdvanceUsedDetail>()).ToList();
            var advanceRefundedBills = (await multiFinal.ReadAsync<HmsAdvanceRefundedDetail>()).ToList();

            var advCustIds = advanceCollectedBills.Where(x => x.custid.HasValue).Select(x => (long)x.custid!.Value)
                .Concat(advanceUsedBills.Where(x => x.custid.HasValue).Select(x => (long)x.custid!.Value))
                .Concat(advanceRefundedBills.Where(x => x.custid.HasValue).Select(x => (long)x.custid!.Value))
                .Distinct().ToArray();
            if (advCustIds.Length > 0)
            {
                using var custDbAdv = new NpgsqlConnection(_custConn);
                var custRows = await custDbAdv.QueryAsync<(long custid, string? patient_name, string? mobileno)>(@"
                    SELECT cm.custid::bigint,
                           COALESCE(NULLIF(TRIM(CONCAT(cm.initial, ' ', cm.name)), ''), NULLIF(cm.name, ''), '') AS patient_name,
                           COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS mobileno
                    FROM customer_master cm
                    WHERE cm.custid = ANY(@advCustIds)",
                    new { advCustIds });
                var custMap = custRows.ToDictionary(x => x.custid);

                foreach (var x in advanceCollectedBills)
                {
                    if (x.custid.HasValue && custMap.TryGetValue((long)x.custid.Value, out var c))
                    {
                        if (!string.IsNullOrWhiteSpace(c.patient_name)) x.patient_name = c.patient_name;
                        if (!string.IsNullOrWhiteSpace(c.mobileno)) x.mobileno = c.mobileno;
                    }
                }
                foreach (var x in advanceUsedBills)
                {
                    if (x.custid.HasValue && custMap.TryGetValue((long)x.custid.Value, out var c))
                    {
                        if (!string.IsNullOrWhiteSpace(c.patient_name)) x.patient_name = c.patient_name;
                        if (!string.IsNullOrWhiteSpace(c.mobileno)) x.mobileno = c.mobileno;
                    }
                }
                foreach (var x in advanceRefundedBills)
                {
                    if (x.custid.HasValue && custMap.TryGetValue((long)x.custid.Value, out var c))
                    {
                        if (!string.IsNullOrWhiteSpace(c.patient_name)) x.patient_name = c.patient_name;
                        if (!string.IsNullOrWhiteSpace(c.mobileno)) x.mobileno = c.mobileno;
                    }
                }
            }

            // Format dates and ensure billed_date / due_cleared_date are consistently set
            foreach (var b in dueClearedBills)
            {
                if (!b.billed_date.HasValue && b.bill_date.HasValue) b.billed_date = b.bill_date;
                if (!b.bill_date.HasValue && b.billed_date.HasValue) b.bill_date = b.billed_date;
                if (!b.due_cleared_date.HasValue && b.cleared_date.HasValue) b.due_cleared_date = b.cleared_date;
                if (!b.cleared_date.HasValue && b.due_cleared_date.HasValue) b.cleared_date = b.due_cleared_date;

                b.bill_date_str = b.bill_date?.ToString("yyyy-MM-dd HH:mm:ss");
                b.billed_date_str = b.billed_date?.ToString("yyyy-MM-dd HH:mm:ss");
                b.cleared_date_str = b.cleared_date?.ToString("yyyy-MM-dd HH:mm:ss");
                b.due_cleared_date_str = b.due_cleared_date?.ToString("yyyy-MM-dd HH:mm:ss");
                b.receipt_date_str = b.receipt_date?.ToString("yyyy-MM-dd HH:mm:ss");
            }

            // Exclude today's date bills (bills billed within fromdate filter window).
            // Only keep old billed due cleared (bill date strictly before fromdate.Date).
            var todayGuids = new HashSet<string>(lines.Select(l => l.requestguid).Concat(ipGuids), StringComparer.OrdinalIgnoreCase);
            var allDueBills = dueClearedBills;
            var todayDueBills = allDueBills
                .Where(b =>
                {
                    if (!string.IsNullOrEmpty(b.requestguid) && todayGuids.Contains(b.requestguid))
                        return true;
                    var bDate = b.billed_date ?? b.bill_date;
                    return bDate.HasValue && (bDate.Value.Date >= fromdate.Date || bDate.Value >= fromUtc || bDate.Value >= fromLocal);
                })
                .ToList();

            dueClearedBills = allDueBills
                .Where(b =>
                {
                    if (!string.IsNullOrEmpty(b.requestguid) && todayGuids.Contains(b.requestguid))
                        return false;
                    var bDate = b.billed_date ?? b.bill_date;
                    if (bDate.HasValue && (bDate.Value.Date >= fromdate.Date || bDate.Value >= fromUtc || bDate.Value >= fromLocal))
                        return false;
                    return true;
                })
                .ToList();

            if (oldPharmDueClearedRows.Count > 0)
            {
                var existingDueKeys = new HashSet<string>(
                    dueClearedBills.Select(x => $"{x.receipt_no}_{x.bill_no}_{x.amount_cleared}"), 
                    StringComparer.OrdinalIgnoreCase);

                foreach (var pDue in oldPharmDueClearedRows)
                {
                    string key = $"{pDue.receipt_no}_{pDue.bill_no}_{pDue.amount_cleared}";
                    if (!existingDueKeys.Contains(key))
                    {
                        existingDueKeys.Add(key);
                        dueClearedBills.Add(pDue);
                    }
                }
            }

            foreach (var d in advanceCollectedBills)
            {
                d.receipt_date_str = d.receipt_date?.ToString("yyyy-MM-dd HH:mm:ss");
            }

            // Supplement advanceUsedBills with any advance adjusted from lines (OP/Pharmacy) if not already present
            var existingAdvGuids = new HashSet<string>(advanceUsedBills.Select(x => x.requestguid), StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Where(x => x.advance_adjusted > 0.01))
            {
                if (!string.IsNullOrEmpty(l.requestguid) && !existingAdvGuids.Contains(l.requestguid))
                {
                    existingAdvGuids.Add(l.requestguid);
                    advanceUsedBills.Add(new HmsAdvanceUsedDetail
                    {
                        requestguid = l.requestguid,
                        bill_no = l.bill_no,
                        bill_date = l.visit_date,
                        billed_date = l.visit_date,
                        used_date = l.visit_date,
                        custid = l.custid,
                        patient_name = l.patient_name,
                        bill_total = l.gross,
                        advance_used = l.advance_adjusted,
                        bill_category = l.category
                    });
                }
            }

            foreach (var d in advanceUsedBills)
            {
                if (!d.billed_date.HasValue && d.bill_date.HasValue) d.billed_date = d.bill_date;
                if (!d.bill_date.HasValue && d.billed_date.HasValue) d.bill_date = d.billed_date;
                d.bill_date_str = d.bill_date?.ToString("yyyy-MM-dd HH:mm:ss");
                d.billed_date_str = d.billed_date?.ToString("yyyy-MM-dd HH:mm:ss");
                d.used_date_str = d.used_date?.ToString("yyyy-MM-dd HH:mm:ss");
            }

            foreach (var d in advanceRefundedBills)
            {
                d.refund_date_str = d.refund_date?.ToString("yyyy-MM-dd HH:mm:ss");
            }

            double advanceCollected = R(advCollectedPaymodes.Sum(x => x.amount));
            if (advanceCollected < 0.01 && advanceCollectedBills.Any())
            {
                advanceCollected = R(advanceCollectedBills.Sum(x => x.amount));
            }

            if (!advCollectedPaymodes.Any() && advanceCollectedBills.Any())
            {
                advCollectedPaymodes = advanceCollectedBills
                    .GroupBy(x => x.paymode, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new HmsOpPaymodeAmount
                    {
                        paymode = g.Key,
                        pmcode = g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue),
                        amount = R(g.Sum(x => x.amount)),
                        bill_count = g.Select(x => x.receipt_guid).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count()
                    })
                    .OrderByDescending(x => x.amount)
                    .ToList();
            }

            double totalAdvUsedBills = R(advanceUsedBills.Sum(x => x.advance_used));
            advanceUsed = totalAdvUsedBills;

            double totalAdvRefundedBills = R(advanceRefundedBills.Sum(x => x.amount));
            if (advanceRefunded < totalAdvRefundedBills) advanceRefunded = totalAdvRefundedBills;

            var advUsedPaymodes = new List<HmsOpPaymodeAmount>
            {
                new HmsOpPaymodeAmount
                {
                    paymode = "ADVANCE",
                    pmcode = null,
                    amount = advanceUsed,
                    bill_count = advanceUsedBills.Select(x => x.requestguid).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count()
                }
            };

            var advRefundedPaymodes = advanceRefundedBills
                .GroupBy(x => x.paymode, StringComparer.OrdinalIgnoreCase)
                .Select(g => new HmsOpPaymodeAmount
                {
                    paymode = g.Key,
                    pmcode = g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue),
                    amount = R(g.Sum(x => x.amount)),
                    bill_count = g.Select(x => x.receipt_guid).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count()
                })
                .OrderByDescending(x => x.amount)
                .ToList();

            if (!advRefundedPaymodes.Any() && advanceRefunded > 0.01)
            {
                advRefundedPaymodes.Add(new HmsOpPaymodeAmount
                {
                    paymode = "CASH",
                    pmcode = 1,
                    amount = advanceRefunded,
                    bill_count = advanceRefundedBills.Any() ? advanceRefundedBills.Select(x => x.receipt_guid).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count() : 1
                });
            }

            // Only adjust IP advance if there are actual IP bills that used advance:
            var ipAdvUsedBills = advanceUsedBills.Where(b =>
                ipGuids.Contains(b.requestguid)
                || (b.bill_category != null && b.bill_category.Equals("IP", StringComparison.OrdinalIgnoreCase))
            ).ToList();

            double ipAdvUsedFromBills = R(ipAdvUsedBills.Sum(b => b.advance_used));
            double ipAdvUsedOnLines = ipLines.Sum(x => x.advance_adjusted);
            double remainingIpAdvUsed = Math.Max(ipAdvUsedFromBills - ipAdvUsedOnLines, 0);

            if (remainingIpAdvUsed > 0.01)
            {
                ipCategoryRow.advance_adjusted = R(ipCategoryRow.advance_adjusted + remainingIpAdvUsed);
                ipCategoryRow.advance_amount = ipCategoryRow.advance_adjusted;
                ipCategoryRow.total_collected = R(ipCategoryRow.cash_amount + ipCategoryRow.upi_amount + ipCategoryRow.other_amount + ipCategoryRow.advance_adjusted);
                ipCategoryRow.collected_amount = ipCategoryRow.total_collected;
                ipCategoryRow.collected = ipCategoryRow.total_collected;
                ipCategoryRow.due_amount = R(Math.Max(ipCategoryRow.net_amount - ipCategoryRow.total_collected, 0));
                ipCategoryRow.due = ipCategoryRow.due_amount;

                var advPaymodeRow = ipCategoryRow.paymodes.FirstOrDefault(x => x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase));
                if (advPaymodeRow != null)
                {
                    advPaymodeRow.amount = ipCategoryRow.advance_adjusted;
                }
                else
                {
                    ipCategoryRow.paymodes.Add(new HmsOpPaymodeAmount
                    {
                        paymode = "ADVANCE",
                        amount = ipCategoryRow.advance_adjusted,
                        bill_count = ipAdvUsedBills.Select(x => x.requestguid).Distinct().Count()
                    });
                }

                // Recalculate category totals to reflect IP advance adjustment
                totalGross = categories.Sum(c => c.gross_amount);
                totalDiscount = categories.Sum(c => c.discount_amount);
                totalNet = categories.Sum(c => c.net_amount);
                totalCollected = categories.Sum(c => c.collected_amount);
                totalDue = categories.Sum(c => c.due_amount);
                totalAdvanceAdjusted = R(categories.Sum(c => c.advance_adjusted));
            }

            if (ipCategoryRow.advance_amount > 0.004 && !ipPaymodes.Any(x => x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase)))
            {
                ipPaymodes.Add(new HmsOpPaymodeAmount
                {
                    paymode = "ADVANCE",
                    amount = ipCategoryRow.advance_amount,
                    bill_count = Math.Max(1, ipCategoryRow.bill_count)
                });
            }
            if (ipCategoryRow.cash_amount > 0.004 && !ipPaymodes.Any(x => x.paymode.Equals("CASH", StringComparison.OrdinalIgnoreCase)))
            {
                ipPaymodes.Add(new HmsOpPaymodeAmount
                {
                    paymode = "CASH",
                    pmcode = 1,
                    amount = ipCategoryRow.cash_amount,
                    bill_count = Math.Max(1, ipCategoryRow.bill_count)
                });
            }
            if (ipCategoryRow.upi_amount > 0.004 && !ipPaymodes.Any(x => x.paymode.Equals("UPI", StringComparison.OrdinalIgnoreCase)))
            {
                ipPaymodes.Add(new HmsOpPaymodeAmount
                {
                    paymode = "UPI",
                    amount = ipCategoryRow.upi_amount,
                    bill_count = Math.Max(1, ipCategoryRow.bill_count)
                });
            }

            ipCategoryRow.paymodes = ipPaymodes
                .GroupBy(x => x.paymode, StringComparer.OrdinalIgnoreCase)
                .Select(g => new HmsOpPaymodeAmount
                {
                    paymode = g.Key.ToUpper(),
                    pmcode = g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue),
                    amount = R(g.Sum(x => x.amount)),
                    bill_count = g.Sum(x => x.bill_count)
                })
                .OrderByDescending(x => x.amount)
                .ToList();

            if (ipCategoryRow.bill_count == 0 && (ipCategoryRow.net_amount > 0.01 || ipCategoryRow.collected_amount > 0.01 || ipCategoryRow.advance_amount > 0.01 || ipCategoryRow.due_amount > 0.01))
            {
                ipCategoryRow.bill_count = Math.Max(1, ipCategoryRow.paymodes.Sum(x => x.bill_count));
                if (ipCategoryRow.visit_count == 0) ipCategoryRow.visit_count = ipCategoryRow.bill_count;
                if (ipCategoryRow.item_count == 0) ipCategoryRow.item_count = ipCategoryRow.bill_count;
            }

            totalGross = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.gross_amount);
            totalDiscount = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.discount_amount);
            totalNet = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.net_amount);
            totalCollected = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.collected_amount);
            totalDue = categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.due_amount);
            totalAdvanceAdjusted = R(categories.Where(c => c.category != HmsOpCategories.SalesReturn).Sum(c => c.advance_adjusted));

            double ipBilledAmount = ipCategoryRow.net_amount > 0 ? ipCategoryRow.net_amount : (ipCategoryRow.gross_amount > 0 ? ipCategoryRow.gross_amount : ipTotalCollected);
            int ipBillCount = ipCategoryRow.bill_count > 0 ? ipCategoryRow.bill_count : ipPaymodes.Sum(x => x.bill_count);

            var dueClearedByPaymode = dueClearedBills
                .GroupBy(x => x.paymode, StringComparer.OrdinalIgnoreCase)
                .Select(g => new HmsOpPaymodeAmount
                {
                    paymode = g.Key,
                    pmcode = g.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue),
                    amount = R(g.Sum(x => x.amount_cleared)),
                    bill_count = g.Select(x => !string.IsNullOrEmpty(x.requestguid) ? x.requestguid : x.receipt_no).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count()
                })
                .OrderByDescending(x => x.amount)
                .ToList();

            var dueClearedByDate = dueClearedBills
                .Where(b => b.bill_date.HasValue || b.billed_date.HasValue)
                .GroupBy(b => (b.billed_date ?? b.bill_date)!.Value.Date)
                .Select(g => new HmsOldDueClearedDateSummary
                {
                    bill_date = g.Key,
                    billed_date = g.Key,
                    bill_date_str = g.Key.ToString("yyyy-MM-dd"),
                    billed_date_str = g.Key.ToString("yyyy-MM-dd"),
                    bill_count = g.Select(x => !string.IsNullOrEmpty(x.requestguid) ? x.requestguid : x.receipt_no).Distinct().Count(),
                    total_cleared = R(g.Sum(x => x.amount_cleared)),
                    paymodes = g.GroupBy(x => x.paymode, StringComparer.OrdinalIgnoreCase)
                                .Select(pg => new HmsOpPaymodeAmount
                                {
                                    paymode = pg.Key,
                                    pmcode = pg.Select(x => x.pmcode).FirstOrDefault(x => x.HasValue),
                                    amount = R(pg.Sum(x => x.amount_cleared))
                                })
                                .OrderByDescending(x => x.amount)
                                .ToList()
                })
                .OrderBy(d => d.bill_date)
                .ToList();

            double totalDueCleared = R(dueClearedBills.Sum(x => x.amount_cleared));
            int cancelledBillCount = cancelledBills.Count;
            double cancelledBillTotalAmount = R(cancelledBills.Sum(x => x.total_amount));

            // ── Net Counter Collection (Cash Closing Total) ───────────────────────
            double realDueCleared = dueClearedBills.Where(x => !x.paymode.Equals("ADVANCE", StringComparison.OrdinalIgnoreCase)).Sum(x => x.amount_cleared);
            double netCounterCollection = R(totalCollected - totalAdvanceAdjusted + realDueCleared + advanceCollected - advanceRefunded - totalSalesReturn);

            return new HmsOpCategoryCollectionResponse
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                dcode = dcode,
                total_visits = visits.Count,
                total_gross = R(totalGross),
                total_discount = R(totalDiscount),
                total_net = R(totalNet),
                total_collected = R(totalCollected),
                total_due = R(totalDue),
                total_ip_cost = ipBilledAmount,
                total_ip_amount = ipBilledAmount,
                total_bill_amount = ipBilledAmount,
                ip_billed_amount = ipBilledAmount,
                ip_bill_count = ipBillCount,
                ip_billed_count = ipBillCount,
                ip_advance_used = ipCategoryRow.advance_adjusted,
                ip_total_collected = ipCategoryRow.total_collected,
                ip_advance_collected = ipCategoryRow.advance_adjusted,
                ip_cash_collected = ipCategoryRow.cash_amount,
                ip_upi_collected = ipCategoryRow.upi_amount,
                ip_other_collected = ipCategoryRow.other_amount,
                ip_advance_refunded = ipAdvanceRefunded,
                total_amount_refunded = advanceRefunded,
                ip_paymodes = ipPaymodes,
                total_pharmacy_cost = pharmCategoryRow.net_amount,

                // Advance summary
                advance_collected = advanceCollected,
                total_advance_collected = advanceCollected,
                advance_used = advanceUsed,
                total_advance_used = advanceUsed,
                advance_refunded = advanceRefunded,
                total_advance_refunded = advanceRefunded,
                total_advance_adjusted = totalAdvanceAdjusted,
                advance_collected_by_paymode = advCollectedPaymodes,
                advance_used_by_paymode = advUsedPaymodes,
                advance_refunded_by_paymode = advRefundedPaymodes,
                advance_collected_bills = advanceCollectedBills,
                advance_used_bills = advanceUsedBills,
                advance_refunded_bills = advanceRefundedBills,

                // Old due cleared
                total_due_cleared = totalDueCleared,
                due_cleared_today = totalDueCleared,
                due_cleared_by_paymode = dueClearedByPaymode,
                due_cleared_by_bill_date = dueClearedByDate,
                due_cleared_bills = dueClearedBills,
                today_bills_due_cleared = R(todayDueBills.Sum(x => x.amount_cleared)),
                today_bills_due_cleared_count = todayDueBills.Select(x => !string.IsNullOrEmpty(x.requestguid) ? x.requestguid : x.receipt_no).Where(x => !string.IsNullOrEmpty(x)).Distinct().Count(),
                today_due_cleared_bills = todayDueBills,

                // Cancelled bills
                cancelled_bill_count = cancelledBillCount,
                cancelled_bill_total_amount = cancelledBillTotalAmount,
                cancelled_bills = cancelledBills,

                // ── Pharmacy Sales Returns ─────────────────────────────────────
                total_sales_return_amount = totalSalesReturn,
                sales_return_amount = totalSalesReturn,
                total_sales_refunded = totalSalesReturn,
                sales_return_by_paymode = salesReturnByPaymode,
                sales_return_bills = salesReturnBills,
                sales_return_category = salesReturnCategoryRow,

                // Net Counter Cash Closing
                net_counter_collection = netCounterCollection,

                paymode_totals = combinedPaymodes,
                categories = categories,
                services = services,
                visits = visits
            };
        }

        // ═══════════════════════════════════════════════════════════════════════
        //  12. SIMPLE COLLECTION REPORT  (OP / IP / PHARMACY + shift + user wise)
        // ═══════════════════════════════════════════════════════════════════════

        private const string DeptCase = @"CASE WHEN lrm.ip_id IS NOT NULL THEN 'IP' ELSE 'OP' END";

        private const string HospBillWhere = @"
                lrm.tenant_code = @t
            AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
            AND (@bh   IS NULL OR lrm.enteredbhcode = @bh)
            AND (@cnt  IS NULL OR lrm.cntcode = @cnt)
            AND (@dcode IS NULL OR lrm.dcode = @dcode)";

        private static double Rnd(double v) => Math.Round(v, 2);

        private static DynamicParameters CollParams(DateTime from, DateTime to, int? bh, int? cnt, int? dcode, string t)
        {
            var p = new DynamicParameters();
            p.Add("t", t, DbType.String);
            p.Add("fromUtc", TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(from.Date, DateTimeKind.Unspecified), Tz));
            p.Add("toUtc", TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(to.Date.AddDays(1), DateTimeKind.Unspecified), Tz));
            p.Add("fromLocal", DateTime.SpecifyKind(from.Date, DateTimeKind.Unspecified));
            p.Add("toLocal", DateTime.SpecifyKind(to.Date.AddDays(1), DateTimeKind.Unspecified));
            p.Add("bh", bh, DbType.Int32);
            p.Add("bhStr", bh?.ToString(), DbType.String);
            p.Add("cnt", cnt, DbType.Int32);
            p.Add("dcode", dcode, DbType.Int32);
            return p;
        }

        // 1) OP / IP / LAB: one row per op_id / ip_id.  net = collected + advance_used + due  (always)
        private async Task<List<HmsVisitRow>> GetHospitalVisits(DynamicParameters p)
        {
            using var db = GetConnection();
            return (await db.QueryAsync<HmsVisitRow>($@"
                SELECT {DeptCase} AS dept,
                       COALESCE(lrm.ip_id::text, NULLIF(lrm.opvisitid,''), lrm.requestguid::text) AS visit_id,
                       MAX(lrm.custid)   AS custid,
                       MAX(lrm.name)     AS patient_name,
                       MAX(lrm.mobileno) AS mobileno,
                       COUNT(*)::int     AS bill_count,
                       string_agg(lrm.requestsnoprint, ', ') AS bill_nos,
                       COALESCE(SUM(lrm.requestamount),0)::float8 AS gross_amount,
                       COALESCE(SUM(COALESCE(lrm.discountamount,0)+COALESCE(lrm.specialdiscount,0)+COALESCE(lrm.ourdiscount,0)),0)::float8 AS discount_amount,
                       COALESCE(SUM(lrm.totalamount),0)::float8   AS net_amount,
                       COALESCE(SUM(LEAST(GREATEST(0, COALESCE(lrm.advanceamount,0) - fp.future_adv), GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid))),0)::float8 AS advance_used,
                       COALESCE(SUM(GREATEST(GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid) - LEAST(GREATEST(0, COALESCE(lrm.advanceamount,0) - fp.future_adv), GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid)), 0)),0)::float8 AS collected_amount,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount,0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid), 0)),0)::float8 AS due_amount
                  FROM lab_request_master lrm
                  LEFT JOIN LATERAL (
                      SELECT COALESCE(SUM(bcb.collectedamount), 0)::float8 AS future_paid,
                             COALESCE(SUM(CASE WHEN UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED')
                                               THEN bcb.collectedamount ELSE 0 END), 0)::float8 AS future_adv
                        FROM balancecollectionby bcb
                       WHERE bcb.request_guid = lrm.requestguid::text
                         AND bcb.tenant_code = lrm.tenant_code
                         AND COALESCE(bcb.deleted,false) = false
                         AND COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc
                  ) fp ON true
                 WHERE {HospBillWhere}
                   AND COALESCE(lrm.isdeleted,false) = false AND COALESCE(lrm.deleted,false) = false
                   AND lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc
                 GROUP BY 1, 2
                 ORDER BY 1, MIN(lrm.requestdatetime)", p)).ToList();
        }

        // 2) Hospital money ledger (paymode wise): bill collection, old-due collection, advance used
        private async Task<List<HmsLedgerRow>> GetHospitalLedger(DynamicParameters p)
        {
            using var db = GetConnection();
            return (await db.QueryAsync<HmsLedgerRow>($@"
                WITH base AS (
                    SELECT {DeptCase} AS dept,
                           CASE WHEN UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED') THEN 'ADVANCE_USED'
                                WHEN lrm.requestdatetime < @fromUtc THEN 'DUE'
                                ELSE 'BILL' END AS source,
                           CASE WHEN UPPER(COALESCE(bcb.collection_type,'')) IN ('ADVANCE','ADVANCE ADJUSTED') THEN 'ADVANCE'
                                ELSE UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')) END AS raw_paymode,
                           COALESCE(bcb.collectedamount, 0)::float8 AS collectedamount,
                           COALESCE(lrm.pmc1_amount, 0)::float8 AS pmc1_amt,
                           COALESCE(lrm.pmc2_amount, 0)::float8 AS pmc2_amt,
                           COALESCE(lrm.pmc3_amount, 0)::float8 AS pmc3_amt,
                           UPPER(COALESCE(NULLIF(TRIM(pm1.name),''), 'CASH')) AS pmc1_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm2.name),''), 'CARD')) AS pmc2_name,
                           UPPER(COALESCE(NULLIF(TRIM(pm3.name),''), 'UPI'))  AS pmc3_name,
                           bcb.request_guid
                      FROM balancecollectionby bcb
                      JOIN lab_request_master lrm
                        ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code
                      LEFT JOIN receipt_master rm
                        ON rm.receiptguid = bcb.receipt_guid AND rm.tenant_code = bcb.tenant_code AND COALESCE(rm.isdeleted,false) = false
                      LEFT JOIN paymode_master pm
                        ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted,false) = false
                      LEFT JOIN paymode_master pm1
                        ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0','')) AND COALESCE(pm1.deleted,false) = false
                      LEFT JOIN paymode_master pm2
                        ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0','')) AND COALESCE(pm2.deleted,false) = false
                      LEFT JOIN paymode_master pm3
                        ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0','')) AND COALESCE(pm3.deleted,false) = false
                     WHERE bcb.tenant_code = @t
                       AND COALESCE(bcb.deleted,false) = false
                       AND COALESCE(bcb.collectedamount,0) > 0.004
                       AND COALESCE(lrm.isdeleted,false) = false AND COALESCE(lrm.deleted,false) = false
                       AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
                       AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc
                       AND COALESCE(bcb.collected_date, bcb.entereddate) <  @toUtc
                       AND (@bh    IS NULL OR bcb.bhcode  = @bh)
                       AND (@cnt   IS NULL OR bcb.cntcode = @cnt)
                       AND (@dcode IS NULL OR lrm.dcode   = @dcode)
                )
                SELECT b.dept,
                       b.source,
                       split.paymode,
                       COALESCE(SUM(split.amt), 0)::float8 AS amount,
                       COUNT(DISTINCT b.request_guid)::int AS bill_count
                  FROM base b
                  CROSS JOIN LATERAL (
                      SELECT b.pmc1_name AS paymode, b.collectedamount * (b.pmc1_amt / (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt)) AS amt
                       WHERE (b.raw_paymode = 'MIXED' OR ((b.pmc1_amt > 0.004)::int + (b.pmc2_amt > 0.004)::int + (b.pmc3_amt > 0.004)::int) > 1)
                         AND b.source <> 'ADVANCE_USED'
                         AND (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt) > 0.004 AND b.pmc1_amt > 0.004
                      UNION ALL
                      SELECT b.pmc2_name AS paymode, b.collectedamount * (b.pmc2_amt / (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt)) AS amt
                       WHERE (b.raw_paymode = 'MIXED' OR ((b.pmc1_amt > 0.004)::int + (b.pmc2_amt > 0.004)::int + (b.pmc3_amt > 0.004)::int) > 1)
                         AND b.source <> 'ADVANCE_USED'
                         AND (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt) > 0.004 AND b.pmc2_amt > 0.004
                      UNION ALL
                      SELECT b.pmc3_name AS paymode, b.collectedamount * (b.pmc3_amt / (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt)) AS amt
                       WHERE (b.raw_paymode = 'MIXED' OR ((b.pmc1_amt > 0.004)::int + (b.pmc2_amt > 0.004)::int + (b.pmc3_amt > 0.004)::int) > 1)
                         AND b.source <> 'ADVANCE_USED'
                         AND (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt) > 0.004 AND b.pmc3_amt > 0.004
                      UNION ALL
                      SELECT b.raw_paymode AS paymode, b.collectedamount AS amt
                       WHERE NOT ((b.raw_paymode = 'MIXED' OR ((b.pmc1_amt > 0.004)::int + (b.pmc2_amt > 0.004)::int + (b.pmc3_amt > 0.004)::int) > 1)
                         AND b.source <> 'ADVANCE_USED'
                         AND (b.pmc1_amt + b.pmc2_amt + b.pmc3_amt) > 0.004)
                  ) split
                 GROUP BY 1, 2, 3", p)).ToList();
        }

        // 3) Advance deposits and refunds
        private async Task<List<HmsLedgerRow>> GetAdvanceLedger(DynamicParameters p)
        {
            using var db = GetConnection();
            return (await db.QueryAsync<HmsLedgerRow>(@"
                SELECT CASE WHEN COALESCE(rm.opvisitid,'') ILIKE '%OP%' THEN 'OP' ELSE 'IP' END AS dept,
                       CASE WHEN rm.receipttype = 'ADVANCE' THEN 'ADVANCE_DEPOSIT' ELSE 'ADVANCE_REFUND' END AS source,
                       UPPER(COALESCE(NULLIF(TRIM(pm.name),''), bcb.collection_type, 'CASH')) AS paymode,
                       COALESCE(SUM(rm.amountpaid),0)::float8 AS amount,
                       COUNT(*)::int AS bill_count
                  FROM receipt_master rm
                  LEFT JOIN paymode_master pm
                    ON pm.pmcode = rm.pmcode AND pm.tenant_code = rm.tenant_code AND COALESCE(pm.deleted,false) = false
                  LEFT JOIN LATERAL (
                        SELECT b.collection_type FROM balancecollectionby b
                         WHERE b.receipt_guid = rm.receiptguid AND COALESCE(b.deleted,false) = false LIMIT 1) bcb ON true
                 WHERE rm.tenant_code = @t
                   AND rm.receipttype IN ('ADVANCE','ADVANCE_REFUND')
                   AND COALESCE(rm.isdeleted,false) = false AND COALESCE(rm.deleted,false) = false
                   AND rm.receiptdate >= @fromUtc AND rm.receiptdate < @toUtc
                   AND (@bh  IS NULL OR rm.enteredbhcode = @bh)
                   AND (@cnt IS NULL OR rm.cntcode = @cnt)
                 GROUP BY 1, 2, 3", p)).ToList();
        }

        // 4) Overall outstanding due (from inception up to todate) — matches Due Collection for hospital
        private async Task<List<HmsOutstandingRow>> GetHospitalOutstanding(DynamicParameters p)
        {
            using var db = GetConnection();
            return (await db.QueryAsync<HmsOutstandingRow>($@"
                SELECT {DeptCase} AS dept,
                       COUNT(*)::int AS bill_count,
                       COALESCE(SUM(GREATEST(COALESCE(lrm.totalamount,0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid), 0)),0)::float8 AS amount
                  FROM lab_request_master lrm
                  LEFT JOIN LATERAL (
                      SELECT COALESCE(SUM(bcb.collectedamount), 0)::float8 AS future_paid
                        FROM balancecollectionby bcb
                       WHERE bcb.request_guid = lrm.requestguid::text
                         AND bcb.tenant_code = lrm.tenant_code
                         AND COALESCE(bcb.deleted,false) = false
                         AND COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc
                  ) fp ON true
                 WHERE lrm.tenant_code = @t
                   AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))
                   AND (@bh IS NULL OR lrm.enteredbhcode = @bh)
                   AND COALESCE(lrm.isdeleted,false) = false AND COALESCE(lrm.deleted,false) = false
                   AND lrm.requestdatetime < @toUtc
                   AND (COALESCE(lrm.totalamount,0) - GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - fp.future_paid)) > 0.05
                 GROUP BY 1", p)).ToList();
        }

        // 5) Cancelled bills
        private async Task<List<HmsCancelledRow>> GetCancelledBills(DynamicParameters p)
        {
            using var db = GetConnection();
            return (await db.QueryAsync<HmsCancelledRow>($@"
                SELECT lrm.requestguid::text AS requestguid, lrm.requestsnoprint AS bill_no,
                       lrm.requestdatetime AS bill_date, {DeptCase} AS dept,
                       lrm.name AS patient_name, lrm.mobileno,
                       COALESCE(lrm.totalamount, lrm.requestamount, 0)::float8 AS amount,
                       lrm.concessionreason AS reason,
                       lrm.usercode::bigint AS billed_by_usercode
                  FROM lab_request_master lrm
                 WHERE {HospBillWhere}
                   AND (COALESCE(lrm.isdeleted,false) = true OR COALESCE(lrm.deleted,false) = true)
                   AND lrm.requestdatetime >= @fromUtc AND lrm.requestdatetime < @toUtc
                 ORDER BY lrm.requestdatetime DESC", p)).ToList();
        }

        // 6) Pharmacy.  ONE rule per bill:  paid + due = net  (paid is capped at net)
        //    - bills of the period       -> paid / due from the bill itself (sales_master)
        //    - due_collection            -> only for bills dated BEFORE fromdate (old due)
        //    - sales_return              -> in the period
        private async Task<(HmsDeptSummaryRow summary, List<HmsLedgerRow> ledger, HmsOutstandingRow outstanding)>
            GetPharmacyData(DynamicParameters p)
        {
            var summary = new HmsDeptSummaryRow { dept = "PHARMACY" };
            var ledger = new List<HmsLedgerRow>();
            var outstanding = new HmsOutstandingRow { dept = "PHARMACY" };

            string connStr = !string.IsNullOrWhiteSpace(_inventoryConn) ? _inventoryConn! : _conn;
            try
            {
                using var db = new NpgsqlConnection(connStr);
                await db.OpenAsync();

                if (!await db.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema='public' AND table_name='sales_master')"))
                    return (summary, ledger, outstanding);

                bool hasDueTables = await db.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema='public' AND table_name='due_collection_detail') " +
                    "AND EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema='public' AND table_name='due_collection_master')");

                string futureDueJoin = hasDueTables
                    ? @"LEFT JOIN (
                            SELECT d.salescode, SUM(d.collectedamount) AS future_due
                              FROM public.due_collection_detail d
                              JOIN public.due_collection_master m ON m.duecollectioncode = d.duecollectioncode
                             WHERE COALESCE(m.deleted,false) = false
                               AND m.tenantcode = @t
                               AND m.requestdate >= @toLocal
                             GROUP BY d.salescode
                        ) fd ON fd.salescode = sm.salescode"
                    : "";
                string futureDueExpr = hasDueTables ? "COALESCE(fd.future_due, 0)" : "0";

                // only these statuses are really "unpaid"; any other status = fully paid (subtract any due collected after @toLocal)
                const string OpenStatus = "UPPER(COALESCE(sm.paymentstatus,'')) IN ('DUE','PARTIAL','PENDING','UNPAID','CREDIT')";
                string PaidExpr = $@"GREATEST(0, (CASE WHEN UPPER(COALESCE(sm.paymentstatus,'')) IN ('DUE','PARTIAL','PENDING','UNPAID','CREDIT')
                                                THEN LEAST(COALESCE(sm.netamount,0), COALESCE(sm.collectedamount,0) + COALESCE(sm.paidviarecipt,0))
                                                ELSE COALESCE(sm.netamount,0) END) - {futureDueExpr})";
                string DueExpr = "(COALESCE(sm.netamount,0) - " + PaidExpr + ")";

                // summary (bills of the period) — exact bill amounts without rounding off, plus roundoff separately
                var s = await db.QueryFirstOrDefaultAsync<HmsDeptSummaryRow>($@"
                    SELECT COUNT(*)::int AS bill_count,
                           COUNT(DISTINCT COALESCE(NULLIF(sm.patientid,''), sm.salescode::text))::int AS visit_count,
                           COALESCE(SUM(COALESCE(sm.grossamount, sm.netamount + ABS(COALESCE(sm.discountamount,0)))),0)::float8 AS gross_amount,
                           COALESCE(SUM(ABS(COALESCE(sm.discountamount,0)) + COALESCE(sdisc.item_discount,0)),0)::float8 AS discount_amount,
                           COALESCE(SUM(COALESCE(sm.roundoff,0)),0)::float8 AS roundoff,
                           COALESCE(SUM(sm.netamount),0)::float8 AS net_amount,
                           COALESCE(SUM({PaidExpr}),0)::float8   AS collected_amount,
                           COALESCE(SUM({DueExpr}),0)::float8    AS due_amount
                      FROM public.sales_master sm
                      {futureDueJoin}
                      LEFT JOIN (
                          SELECT sd.salescode, COALESCE(SUM(ABS(COALESCE(sd.discountamount,0))),0) AS item_discount
                            FROM public.sales_detail sd
                           WHERE sd.tenantcode = @t
                           GROUP BY sd.salescode
                      ) sdisc ON sdisc.salescode = sm.salescode
                     WHERE COALESCE(sm.deleted,false) = false AND sm.tenantcode = @t
                       AND sm.billdate >= @fromLocal AND sm.billdate < @toLocal
                       AND (@bh IS NULL OR sm.bh_code = @bh) AND (@cnt IS NULL OR sm.cntcode = @cnt)", p);
                if (s != null) { s.dept = "PHARMACY"; summary = s; }

                // Load paymode_master lookup from main DB so pmc1/pmc2/pmc3 resolve to exact paymode names
                var pmMap = new Dictionary<int, string>();
                try
                {
                    using var mainDb = GetConnection();
                    var pms = await mainDb.QueryAsync<(int pmcode, string name)>(@"
                        SELECT pmcode::int AS pmcode, UPPER(TRIM(name)) AS name
                          FROM public.paymode_master
                         WHERE (tenant_code = @t OR tenant_code IS NULL OR tenant_code IN ('0',''))
                           AND COALESCE(deleted,false) = false
                           AND NULLIF(TRIM(name),'') IS NOT NULL", p);
                    foreach (var pm in pms)
                        pmMap[pm.pmcode] = pm.name;
                }
                catch { /* fallback to defaults if paymode_master unreachable */ }

                string ResolvePm(string? codeOrName, string fallback)
                {
                    if (string.IsNullOrWhiteSpace(codeOrName)) return fallback;
                    string s = codeOrName.Trim().ToUpperInvariant();
                    if (int.TryParse(s, out int pmCode))
                        return pmCode > 0 && pmMap.TryGetValue(pmCode, out var n) && !string.IsNullOrWhiteSpace(n) ? n : fallback;
                    return s;
                }

                // Bills of the period -> resolve pmc1/pmc2/pmc3 against paymode_master
                var billPayRows = (await db.QueryAsync<dynamic>($@"
                    SELECT CASE WHEN UPPER(COALESCE(sm.paymentmode,'')) IN ('','CREDIT','DUE') THEN 'CASH'
                                ELSE UPPER(TRIM(sm.paymentmode)) END AS raw_paymode,
                           ({PaidExpr})::float8 AS paid_amt,
                           COALESCE(sm.pmc1::text,'') AS pmc1,
                           COALESCE(sm.pmc2::text,'') AS pmc2,
                           COALESCE(sm.pmc3::text,'') AS pmc3,
                           COALESCE(sm.pmc1_amount,0)::float8 AS pmc1_amt,
                           COALESCE(sm.pmc2_amount,0)::float8 AS pmc2_amt,
                           COALESCE(sm.pmc3_amount,0)::float8 AS pmc3_amt
                      FROM public.sales_master sm
                      {futureDueJoin}
                     WHERE COALESCE(sm.deleted,false) = false AND sm.tenantcode = @t
                       AND sm.billdate >= @fromLocal AND sm.billdate < @toLocal
                       AND (@bh IS NULL OR sm.bh_code = @bh) AND (@cnt IS NULL OR sm.cntcode = @cnt)", p)).ToList();

                var pharmBillMap = new Dictionary<string, (double amt, int cnt)>(StringComparer.OrdinalIgnoreCase);
                void AddBillPm(string pmName, double amt, int cntInc)
                {
                    if (amt <= 0.004) return;
                    if (pharmBillMap.TryGetValue(pmName, out var cur))
                        pharmBillMap[pmName] = (cur.amt + amt, cur.cnt + cntInc);
                    else
                        pharmBillMap[pmName] = (amt, cntInc);
                }

                foreach (var r in billPayRows)
                {
                    string raw = (string)r.raw_paymode;
                    double paid = (double)r.paid_amt;
                    if (paid <= 0.004) continue;

                    string pmc1 = (string)(r.pmc1 ?? ""), pmc2 = (string)(r.pmc2 ?? ""), pmc3 = (string)(r.pmc3 ?? "");
                    double a1 = (double)r.pmc1_amt, a2 = (double)r.pmc2_amt, a3 = (double)r.pmc3_amt;
                    double pmcSum = a1 + a2 + a3;
                    int activeModes = (a1 > 0.004 ? 1 : 0) + (a2 > 0.004 ? 1 : 0) + (a3 > 0.004 ? 1 : 0);

                    if ((raw == "MIXED" || activeModes > 1) && pmcSum > 0.004)
                    {
                        if (a1 > 0.004) AddBillPm(ResolvePm(pmc1, "CASH"), paid * (a1 / pmcSum), 1);
                        if (a2 > 0.004) AddBillPm(ResolvePm(pmc2, "CARD"), paid * (a2 / pmcSum), 1);
                        if (a3 > 0.004) AddBillPm(ResolvePm(pmc3, "UPI"), paid * (a3 / pmcSum), 1);
                    }
                    else if (pmcSum > 0.004 && activeModes == 1)
                    {
                        if (a1 > 0.004) AddBillPm(ResolvePm(pmc1, raw), paid, 1);
                        else if (a2 > 0.004) AddBillPm(ResolvePm(pmc2, raw), paid, 1);
                        else AddBillPm(ResolvePm(pmc3, raw), paid, 1);
                    }
                    else
                    {
                        AddBillPm(raw, paid, 1);
                    }
                }

                foreach (var kv in pharmBillMap)
                {
                    ledger.Add(new HmsLedgerRow
                    {
                        dept = "PHARMACY",
                        source = "BILL",
                        paymode = kv.Key,
                        amount = kv.Value.amt,
                        bill_count = kv.Value.cnt
                    });
                }

                var otherLedger = (await db.QueryAsync<HmsLedgerRow>($@"
                    SELECT * FROM (
                        -- OLD dues collected in the period (bill dated before fromdate)
                        SELECT 'PHARMACY' AS dept, 'DUE' AS source,
                               UPPER(COALESCE(NULLIF(TRIM(m.paymentmode),''),'CASH')) AS paymode,
                               COALESCE(SUM(d.collectedamount),0)::float8 AS amount, COUNT(DISTINCT d.salescode)::int AS bill_count
                          FROM public.due_collection_detail d
                          JOIN public.due_collection_master m ON m.duecollectioncode = d.duecollectioncode
                          JOIN public.sales_master sm ON sm.salescode = d.salescode AND sm.tenantcode = d.tenantcode
                         WHERE COALESCE(m.deleted,false) = false AND m.tenantcode = @t
                           AND m.requestdate >= @fromLocal AND m.requestdate < @toLocal
                           AND sm.billdate < @fromLocal
                           AND (@bh IS NULL OR m.bh_code = @bh) AND (@cnt IS NULL OR m.cntcode = @cnt)
                         GROUP BY 3

                        UNION ALL

                        SELECT 'PHARMACY', 'SALES_RETURN',
                               UPPER(COALESCE(NULLIF(TRIM(r.paymentmode),''),'CASH')),
                               COALESCE(SUM(COALESCE(NULLIF(r.refundamount,0), r.amount, 0)),0)::float8,
                               COUNT(DISTINCT r.salescode)::int
                          FROM public.sales_return_master r
                          LEFT JOIN public.sales_master sm ON sm.salescode = r.salescode AND sm.tenantcode = r.tenantcode
                         WHERE COALESCE(r.deleted,false) = false AND r.tenantcode = @t
                           AND r.createddate >= @fromLocal AND r.createddate < @toLocal
                           AND (@bh  IS NULL OR r.bh_code = @bh OR sm.bh_code = @bh)
                           AND (@cnt IS NULL OR r.cntcode = @cnt)
                         GROUP BY 3
                    ) x WHERE x.amount > 0.004", p)).ToList();

                ledger.AddRange(otherLedger);

                // overall outstanding (from inception up to todate, only really-unpaid statuses as of @toLocal)
                var o = await db.QueryFirstOrDefaultAsync<HmsOutstandingRow>($@"
                    SELECT 'PHARMACY' AS dept, COUNT(*)::int AS bill_count,
                           COALESCE(SUM({DueExpr}),0)::float8 AS amount
                      FROM public.sales_master sm
                      {futureDueJoin}
                     WHERE COALESCE(sm.deleted,false) = false AND sm.tenantcode = @t
                       AND ({OpenStatus} OR {futureDueExpr} > 0.004)
                       AND (@bh IS NULL OR sm.bh_code = @bh)
                       AND sm.billdate < @toLocal
                       AND ({DueExpr}) > 0.05", p);
                if (o != null) outstanding = o;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Pharmacy collection data failed: {Msg}", ex.Message);
            }
            return (summary, ledger, outstanding);
        }

        // ── helpers that turn ledger rows into user rows ──
        private static bool IsMoneyIn(string s) => s is "BILL" or "DUE" or "ADVANCE_DEPOSIT";
        private static bool IsMoneyOut(string s) => s is "ADVANCE_REFUND" or "SALES_RETURN";

        private static List<HmsOpPaymodeAmount> PaymodeSum(IEnumerable<HmsLedgerRow> rows, bool signed, bool round = true)
            => rows.GroupBy(x => x.paymode)
                   .Select(g => new HmsOpPaymodeAmount
                   {
                       paymode = g.Key,
                       amount = round
                           ? Rnd(g.Sum(x => signed && IsMoneyOut(x.source) ? -x.amount : x.amount))
                           : g.Sum(x => signed && IsMoneyOut(x.source) ? -x.amount : x.amount),
                       bill_count = g.Sum(x => x.bill_count)
                   })
                   .Where(x => Math.Abs(x.amount) > 0.004)
                   .OrderByDescending(x => x.amount).ToList();

        // ═══════════════════════════════════════════════════════════════════════
        //  MAIN: GET /reports/fast-collection-summary
        // ═══════════════════════════════════════════════════════════════════════
        private async Task<Dictionary<string, (int count, double amount)>> GetUnbilledDeptSummary(DynamicParameters p)
        {
            using var db = GetConnection();
            var rows = await db.QueryAsync<(string dept, int cnt, double amt)>(@"
                SELECT CASE
                         WHEN ip_id IS NOT NULL THEN 'IP'
                         WHEN opvisitid IS NOT NULL AND TRIM(opvisitid) <> '' THEN 'OP'
                         ELSE 'OTHER'
                       END AS dept,
                       COUNT(*)::int AS cnt,
                       COALESCE(SUM(GREATEST(0, COALESCE(amount, 0) - COALESCE(discount, 0) - COALESCE(charityamount, 0))), 0)::float8 AS amt
                  FROM unbilledcharges
                 WHERE tenant_code = @t
                   AND COALESCE(billedstatus, false) = false
                   AND chargedate >= @fromUtc
                   AND chargedate <  @toUtc
                 GROUP BY 1", p);

            return rows
                .Where(r => r.dept is "OP" or "IP")
                .ToDictionary(r => r.dept, r => (r.cnt, Rnd(r.amt)));
        }

        public async Task<HmsFastCollectionReport> GetFastCollectionReport(
            DateTime fromdate, DateTime todate, int? bhcode, int? cntcode, int? dcode, string tenantCode)
        {
            DynamicParameters P() => CollParams(fromdate, todate, bhcode, cntcode, dcode, tenantCode);

            var tVisits = GetHospitalVisits(P());
            var tLedger = GetHospitalLedger(P());
            var tAdv = GetAdvanceLedger(P());
            var tOut = GetHospitalOutstanding(P());
            var tCancel = GetCancelledBills(P());
            var tPharm = GetPharmacyData(P());
            var tDocAdvice = GetDoctorCashAdvice(P());
            var tUnbilled = GetUnbilledDeptSummary(P());
            await Task.WhenAll(tVisits, tLedger, tAdv, tOut, tCancel, tPharm, tDocAdvice, tUnbilled);

            var visits = tVisits.Result;
            var pharm = tPharm.Result;
            var unbilledByDept = tUnbilled.Result;
            var ledger = tLedger.Result.Concat(tAdv.Result).Concat(pharm.ledger).ToList();
            var outstanding = tOut.Result.Concat(new[] { pharm.outstanding }).Where(x => x.amount > 0.004).ToList();
            var cancelled = tCancel.Result;

            // ── department summary: OP / IP from bills, PHARMACY from sales ──
            var depts = new List<HmsDeptSummaryRow>();
            foreach (var d in new[] { "OP", "IP" })
            {
                var v = visits.Where(x => x.dept == d).ToList();
                var hasUnbilled = unbilledByDept.TryGetValue(d, out var ub);
                depts.Add(new HmsDeptSummaryRow
                {
                    dept = d,
                    visit_count = v.Count,
                    bill_count = v.Sum(x => x.bill_count),
                    gross_amount = Rnd(v.Sum(x => x.gross_amount)),
                    discount_amount = Rnd(v.Sum(x => x.discount_amount)),
                    net_amount = Rnd(v.Sum(x => x.net_amount)),
                    collected_amount = Rnd(v.Sum(x => x.collected_amount)),
                    advance_used = Rnd(v.Sum(x => x.advance_used)),
                    due_amount = Rnd(v.Sum(x => x.due_amount)),
                    unbilled_count = hasUnbilled ? ub.count : 0,
                    unbilled_amount = hasUnbilled ? ub.amount : 0
                });
            }
            depts.Add(pharm.summary);

            // ── advance summary ──
            var adv = new HmsAdvanceSummary
            {
                deposited = Rnd(ledger.Where(x => x.source == "ADVANCE_DEPOSIT").Sum(x => x.amount)),
                used = Rnd(ledger.Where(x => x.source == "ADVANCE_USED").Sum(x => x.amount)),
                refunded = Rnd(ledger.Where(x => x.source == "ADVANCE_REFUND").Sum(x => x.amount)),
                deposited_by_paymode = PaymodeSum(ledger.Where(x => x.source == "ADVANCE_DEPOSIT"), false),
                used_by_paymode = PaymodeSum(ledger.Where(x => x.source == "ADVANCE_USED"), false),
                refunded_by_paymode = PaymodeSum(ledger.Where(x => x.source == "ADVANCE_REFUND"), false)
            };

            foreach (var d in depts)
            {
                var l = ledger.Where(x => x.dept == d.dept).ToList();
                if (d.dept is "OP" or "IP")
                {
                    double billCol = Rnd(l.Where(x => x.source == "BILL").Sum(x => x.amount));
                    double billAdvUsed = Rnd(l.Where(x => x.source == "ADVANCE_USED").Sum(x => x.amount));
                    if (billCol > 0.004)
                        d.collected_amount = billCol;
                    if (billAdvUsed > 0.004)
                        d.advance_used = billAdvUsed;
                    if (billCol > 0.004 || billAdvUsed > 0.004)
                        d.due_amount = Rnd(Math.Max(d.net_amount - d.collected_amount - d.advance_used, 0));
                }
                bool isPharm = d.dept == "PHARMACY";
                d.due_collected = isPharm ? l.Where(x => x.source == "DUE").Sum(x => x.amount) : Rnd(l.Where(x => x.source == "DUE").Sum(x => x.amount));
                d.sales_return = isPharm ? l.Where(x => x.source == "SALES_RETURN").Sum(x => x.amount) : Rnd(l.Where(x => x.source == "SALES_RETURN").Sum(x => x.amount));
                d.total_collected = isPharm ? d.collected_amount + d.due_collected : Rnd(d.collected_amount + d.due_collected);
                d.outstanding_due_overall = isPharm ? outstanding.Where(o => o.dept == d.dept).Sum(o => o.amount) : Rnd(outstanding.Where(o => o.dept == d.dept).Sum(o => o.amount));
                d.paymodes = PaymodeSum(l.Where(x => x.source is "BILL" or "DUE" or "ADVANCE_USED"), false, !isPharm);

                // Advance deposited / refunded per department (IP & OP)
                if (d.dept == "IP")
                {
                    d.advance_deposited = Rnd(l.Where(x => x.source == "ADVANCE_DEPOSIT").Sum(x => x.amount));
                    d.advance_refunded = Rnd(l.Where(x => x.source == "ADVANCE_REFUND").Sum(x => x.amount));
                    if (d.advance_deposited < 0.01 && adv.deposited > 0.01 && !ledger.Any(x => x.dept == "OP" && x.source == "ADVANCE_DEPOSIT"))
                        d.advance_deposited = adv.deposited;
                    if (d.advance_refunded < 0.01 && adv.refunded > 0.01 && !ledger.Any(x => x.dept == "OP" && x.source == "ADVANCE_REFUND"))
                        d.advance_refunded = adv.refunded;
                    d.advance_deposited_paymodes = PaymodeSum(l.Where(x => x.source == "ADVANCE_DEPOSIT"), false);
                    d.advance_refunded_paymodes = PaymodeSum(l.Where(x => x.source == "ADVANCE_REFUND"), false);
                }
                else if (d.dept == "OP")
                {
                    d.advance_deposited = Rnd(l.Where(x => x.source == "ADVANCE_DEPOSIT").Sum(x => x.amount));
                    d.advance_refunded = Rnd(l.Where(x => x.source == "ADVANCE_REFUND").Sum(x => x.amount));
                    d.advance_deposited_paymodes = PaymodeSum(l.Where(x => x.source == "ADVANCE_DEPOSIT"), false);
                    d.advance_refunded_paymodes = PaymodeSum(l.Where(x => x.source == "ADVANCE_REFUND"), false);
                }

                // ── the checks ──
                d.tally_diff = Rnd(d.net_amount - d.collected_amount - d.advance_used - d.due_amount);
                d.paymode_diff = Rnd(d.collected_amount + d.due_collected + d.advance_used - d.paymodes.Sum(x => x.amount));
            }

            // ── totals / money in hand (real money only; advance used is not cash) ──
            var real = ledger.Where(x => x.source != "ADVANCE_USED").ToList();
            var totals = new HmsCollectionTotals
            {
                gross_amount = Rnd(depts.Sum(x => x.gross_amount)),
                discount_amount = Rnd(depts.Sum(x => x.discount_amount)),
                roundoff = depts.Sum(x => x.roundoff),
                net_amount = Rnd(depts.Sum(x => x.net_amount)),
                bill_collected = Rnd(depts.Sum(x => x.collected_amount)),
                due_collected = Rnd(depts.Sum(x => x.due_collected)),
                total_collected = Rnd(depts.Sum(x => x.total_collected)),
                due_amount = Rnd(depts.Sum(x => x.due_amount)),
                outstanding_due_overall = Rnd(depts.Sum(x => x.outstanding_due_overall)),
                advance_used = Rnd(depts.Sum(x => x.advance_used)),
                advance_deposited = adv.deposited,
                advance_refunded = adv.refunded,
                sales_return = Rnd(ledger.Where(x => x.source == "SALES_RETURN").Sum(x => x.amount)),
                net_in_hand_by_paymode = PaymodeSum(real, true)
            };
            totals.net_in_hand = Rnd(totals.net_in_hand_by_paymode.Sum(x => x.amount));

            var opRow = depts.FirstOrDefault(x => x.dept == "OP");
            var ipRow = depts.FirstOrDefault(x => x.dept == "IP");
            var pharmRow = depts.FirstOrDefault(x => x.dept == "PHARMACY");

            double hospTodayDue = Rnd((opRow?.due_amount ?? 0) + (ipRow?.due_amount ?? 0));
            double pharmTodayDue = pharmRow?.due_amount ?? 0;
            double totalTodayDue = Rnd(hospTodayDue + pharmTodayDue);

            double hospDueCollected = Rnd((opRow?.due_collected ?? 0) + (ipRow?.due_collected ?? 0));
            double pharmDueCollected = pharmRow?.due_collected ?? 0;

            double hospOutstandingDue = Rnd(outstanding.Where(o => o.dept is "OP" or "IP").Sum(o => o.amount));
            int hospOutstandingCount = outstanding.Where(o => o.dept is "OP" or "IP").Sum(o => o.bill_count);
            double pharmOutstandingDue = outstanding.Where(o => o.dept == "PHARMACY").Sum(o => o.amount);
            int pharmOutstandingCount = outstanding.Where(o => o.dept == "PHARMACY").Sum(o => o.bill_count);

            var ipDeptRow = depts.FirstOrDefault(x => x.dept == "IP");
            return new HmsFastCollectionReport
            {
                fromdate = fromdate.Date,
                todate = todate.Date,
                bhcode = bhcode,
                cntcode = cntcode,
                dcode = dcode,
                totals = totals,
                department_summary = depts,
                op_visits = visits.Where(x => x.dept == "OP").ToList(),
                ip_visits = visits.Where(x => x.dept == "IP").ToList(),
                lab_bills = visits.Where(x => x.dept == "LAB").ToList(),
                paymode_wise = ledger.GroupBy(x => new { x.dept, x.source, x.paymode })
                    .Select(g => new HmsPaymodeWiseRow
                    {
                        dept = g.Key.dept, source = g.Key.source, paymode = g.Key.paymode,
                        amount = Rnd(g.Sum(x => x.amount)), bill_count = g.Sum(x => x.bill_count)
                    })
                    .OrderBy(x => x.dept).ThenBy(x => x.source).ThenByDescending(x => x.amount).ToList(),
                advance_summary = adv,
                ip_advance_deposited = ipDeptRow?.advance_deposited ?? 0,
                ip_advance_used = ipDeptRow?.advance_used ?? 0,
                ip_advance_refunded = ipDeptRow?.advance_refunded ?? 0,
                today_due = totalTodayDue,
                today_due_amount = totalTodayDue,
                hospital_today_due = hospTodayDue,
                pharmacy_today_due = pharmTodayDue,
                outstanding_due = outstanding,
                outstanding_due_total = Rnd(outstanding.Sum(x => x.amount)),
                hospital_outstanding_due = hospOutstandingDue,
                pharmacy_outstanding_due = pharmOutstandingDue,
                hospital_outstanding_bill_count = hospOutstandingCount,
                pharmacy_outstanding_bill_count = pharmOutstandingCount,
                hospital_due_collected = hospDueCollected,
                pharmacy_due_collected = pharmDueCollected,
                hospital_due_collection = hospDueCollected,
                pharmacy_due_collection = pharmDueCollected,
                pharmacy_roundoff = pharmRow?.roundoff ?? 0,
                cancelled_bill_count = cancelled.Count,
                cancelled_bill_amount = Rnd(cancelled.Sum(x => x.amount)),
                cancelled_bills = cancelled,
                all_tallied = depts.All(d => Math.Abs(d.tally_diff) < 0.05 && Math.Abs(d.paymode_diff) < 0.05),

                // ── Separate: Doctor Cash Advice ──
                doctor_cash_advice_amount = tDocAdvice.Result.total_amount,
                doctor_cash_advice = tDocAdvice.Result
            };
        }

        private async Task<HmsDoctorCashAdviceSummary> GetDoctorCashAdvice(DynamicParameters p)
        {
            try
            {
                using var db = GetConnection();
                const string sql = @"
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
                       AND (@dcode IS NULL OR dca.dcode = @dcode)
                       AND dca.entereddate >= @fromUtc
                       AND dca.entereddate <  @toUtc
                     GROUP BY dca.dcode, COALESCE(NULLIF(TRIM(dm.doctorfullname),''), NULLIF(TRIM(dm.name),''), '')
                     ORDER BY amount DESC";

                var rows = (await db.QueryAsync<HmsDoctorCashAdviceRow>(sql, p)).ToList();
                return new HmsDoctorCashAdviceSummary
                {
                    total_amount = Rnd(rows.Sum(x => x.amount)),
                    cash_amount = Rnd(rows.Sum(x => x.cash_amount)),
                    card_amount = Rnd(rows.Sum(x => x.card_amount)),
                    upi_amount = Rnd(rows.Sum(x => x.upi_amount)),
                    count = rows.Sum(x => x.count),
                    doctors = rows
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to retrieve doctor cash advice summary.");
                return new HmsDoctorCashAdviceSummary();
            }
        }

        public async Task<(List<PatientBillSummaryDto> data, int totalCount)> GetPatientBillsByCustId(
            decimal custid, string tenantCode, int page = 1, int pagesize = 20)
        {
            using var db = GetConnection();

            page = Math.Max(page, 1);
            pagesize = Math.Clamp(pagesize, 1, 200);
            int offset = (page - 1) * pagesize;

            string sql = @"
                SELECT COUNT(*)::int
                FROM lab_request_master lrm
                WHERE lrm.custid = @custid
                  AND lrm.tenant_code = @tenantCode
                  AND COALESCE(lrm.isdeleted, false) = false
                  AND COALESCE(lrm.deleted, false) = false;

                SELECT
                    lrm.requestguid,
                    COALESCE(NULLIF(TRIM(lrm.requestsno::text), ''), '') AS bill_no,
                    lrm.requestsnoprint,
                    lrm.requestdatetime AS bill_date,
                    lrm.opvisitid AS op_id,
                    lrm.ip_id::text AS ip_id,
                    COALESCE(lrm.requestamount, 0)::numeric AS gross_amount,
                    COALESCE(lrm.totalamount, 0)::numeric AS bill_amount,
                    COALESCE(lrm.paidamount, 0)::numeric AS paid_amount
                FROM lab_request_master lrm
                WHERE lrm.custid = @custid
                  AND lrm.tenant_code = @tenantCode
                  AND COALESCE(lrm.isdeleted, false) = false
                  AND COALESCE(lrm.deleted, false) = false
                ORDER BY lrm.requestdatetime DESC
                LIMIT @limit OFFSET @offset;";

            using var multi = await db.QueryMultipleAsync(sql, new { custid, tenantCode, limit = pagesize, offset });
            int totalCount = await multi.ReadFirstAsync<int>();
            var masters = (await multi.ReadAsync<PatientBillSummaryDto>()).ToList();

            if (masters.Count == 0)
                return (masters, totalCount);

            var guids = masters.Select(m => m.requestguid).Distinct().ToArray();

            var details = (await db.QueryAsync<PatientBillItemDto>(@"
                SELECT
                    lrd.requestguid,
                    lrd.requestdetailsid,
                    lrd.tcode,
                    lrd.chargetype AS charge_type,
                    COALESCE(NULLIF(TRIM(lrd.item_name), ''), tm.name, '') AS item_name,
                    COALESCE(lrd.qty, 1)::numeric AS qty,
                    COALESCE(lrd.testrate, 0)::numeric AS unit_rate,
                    COALESCE(lrd.testamount, 0)::numeric AS amount,
                    COALESCE(lrd.discount, 0)::numeric AS discount,
                    COALESCE(lrd.newamount, lrd.testamount, 0)::numeric AS final_amount,
                    COALESCE(lrd.gstper, 0)::numeric AS gst_per,
                    COALESCE(lrd.gstamount, 0)::numeric AS gst_amount
                FROM lab_request_details lrd
                LEFT JOIN test_master tm ON tm.tcode = lrd.tcode
                WHERE lrd.requestguid = ANY(@guids)
                  AND lrd.tenant_code = @tenantCode
                  AND COALESCE(lrd.isdeleted, false) = false
                ORDER BY lrd.testsno ASC",
                new { guids, tenantCode })).ToList();

            var byGuid = details
                .GroupBy(x => x.requestguid)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var m in masters)
            {
                if (byGuid.TryGetValue(m.requestguid, out var items))
                    m.items = items;
            }

            return (masters, totalCount);
        }
    }
}
