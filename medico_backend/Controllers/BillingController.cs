using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controller
{
    [ApiController]
    [Route("api/[controller]")]
    [Route("api/Billing")]
    public class HmsBillingController : ControllerBase
    {
        private readonly HmsBillingClass _billingService;
        private readonly HmsBillShareClass _shareService;

        public HmsBillingController(HmsBillingClass billingService, HmsBillShareClass shareService)
        {
            _billingService = billingService;
            _shareService = shareService;
        }

        // Helper framework parsing tenant claims identifiers safely
        private string GetTenantCode()
        {
            // 1. Try JWT claim first
            var fromClaim = User.FindFirst("tenant_code")?.Value
                         ?? User.FindFirst("TenantCode")?.Value;
            if (!string.IsNullOrEmpty(fromClaim)) return fromClaim;

            // 2. Read from request header
            if (Request.Headers.TryGetValue("tenant_code", out var headerVal)
                && !string.IsNullOrEmpty(headerVal))
                return headerVal.ToString();

            // 3. Last fallback
            return "SYSTEM";
        }

        [HttpPost("save-bill")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> SaveBill([FromBody] CreateHmsBillRequest request)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.SaveBill(request, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        [HttpGet("get-bill/{requestGuid}")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetBillByGuid(string requestGuid)
        {
            string tenantToken = GetTenantCode();
            var result = await _billingService.FetchBillRecordByGuid(requestGuid, tenantToken);

            if (result == null)
                return NotFound(new { message = "Requested billing document resource not tracked down inside workspace." });

            return Ok(result);
        }

        [HttpPost("list-bills")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(object))]
        public async Task<IActionResult> GetPaginatedBillsList([FromBody] HmsBillFilterRequest criteria)
        {
            string tenantToken = GetTenantCode();
            var (recordsList, totalCount) = await _billingService.QueryPaginatedBillsList(criteria, tenantToken);

            return Ok(new
            {
                total = totalCount,
                page = criteria.page,
                pageSize = criteria.pagesize,
                data = recordsList
            });
        }

        [HttpPost("add-payment")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RecordSettlePayment([FromBody] AddHmsPaymentRequest paymentPayload)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.AddPayment(paymentPayload, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        [HttpPost("cancel-bill")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> TerminateInvoiceEntry([FromBody] CancelHmsBillRequest cancelPayload)
        {
            string tenantToken = GetTenantCode();
            string status = await _billingService.CancelBill(cancelPayload, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(new { message = "Billing matrix and relative receipting lines successfully voided." });
        }

        [HttpPost("counter/open-shift")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsCounterTimingDto))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> InitializeSessionShift([FromBody] HmsCounterTiming shiftParams)
        {
            string tenantToken = GetTenantCode();
            var (status, session) = await _billingService.OpenCounterShift(shiftParams, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(session);
        }

        [HttpPost("counter/close-shift")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CloseActiveShiftSession([FromBody] CloseCounterRequest closePayload)
        {
            string tenantToken = GetTenantCode();
            string status = await _billingService.CloseCounterShift(closePayload, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(new { message = "Operational work window safely shut down recorded." });
        }

        [HttpGet("reports/daily-collection")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<HmsDailyCollectionDto>))]
        public async Task<IActionResult> RetrieveDailyCollectionSummary([FromQuery] int branchCode, [FromQuery] DateTime date)
        {
            string tenantToken = GetTenantCode();
            var metricsData = await _billingService.ExtractDailyCollectionSummaryReport(branchCode, date, tenantToken);
            return Ok(metricsData);
        }
        // ════════════════════════════════════════════════════════════════════════
        //  BILLNO MASTER CONFIGURATION — manage Bill No / Receipt No / Sample No setup
        // ════════════════════════════════════════════════════════════════════════

        [HttpPost("billno/create")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BillNoMasterResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CreateBillNoConfig([FromBody] CreateBillNoMasterRequest req)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.CreateBillNoConfig(req, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        [HttpPost("billno/update")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BillNoMasterResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> UpdateBillNoConfig([FromBody] UpdateBillNoMasterRequest req)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.UpdateBillNoConfig(req, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        [HttpPost("billno/delete")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DeleteBillNoConfig([FromBody] DeleteBillNoMasterRequest req)
        {
            string tenantToken = GetTenantCode();
            string status = await _billingService.DeleteBillNoConfig(req, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(new { message = "Configuration deactivated successfully." });
        }

        [HttpGet("billno/restore/{bncode}")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BillNoMasterResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RestoreBillNoConfig(decimal bncode)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.RestoreBillNoConfig(bncode, tenantToken);

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        [HttpGet("billno/{bncode}")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BillNoMasterResponse))]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetBillNoConfig(decimal bncode)
        {
            string tenantToken = GetTenantCode();
            var data = await _billingService.GetBillNoConfigByCode(bncode, tenantToken);

            if (data == null)
                return NotFound(new { message = "Configuration not found." });

            return Ok(data);
        }

        [HttpPost("billno/list")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(object))]
        public async Task<IActionResult> GetBillNoConfigList([FromBody] BillNoMasterFilterRequest filter)
        {
            string tenantToken = GetTenantCode();
            var (data, totalCount) = await _billingService.GetBillNoConfigList(filter, tenantToken);

            return Ok(new
            {
                total = totalCount,
                page = filter.page,
                pageSize = filter.pagesize,
                data
            });
        }
        // ════════════════════════════════════════════════════════════════════════
        //  DEDICATED UPDATE BILL ENDPOINT
        //  POST /api/HmsBilling/update-bill
        // ════════════════════════════════════════════════════════════════════════

        [HttpPost("update-bill")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(UpdateHmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> UpdateBill([FromBody] UpdateHmsBillRequest request)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.UpdateBillDedicated(request, tenantToken);

            if (status == "Bill not found.")
                return NotFound(new { message = status });

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }
        [HttpGet("counter/active-shift")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsCounterTimingDto))]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetActiveShift([FromQuery] int bhcode, [FromQuery] int cntcode)
        {
            string tenantToken = GetTenantCode();
            var session = await _billingService.GetActiveShiftByBranchCounter(bhcode, cntcode, tenantToken);

            if (session == null)
                return NotFound(new { message = "No active shift found for this branch/counter." });

            return Ok(session);
        }
        // POST /api/HmsBilling/auto-bill-op
        [HttpPost("auto-bill-op")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AutoBillOp([FromBody] AutoBillOpRequest request)
        {
            string tenantToken = GetTenantCode();
            var (status, data) = await _billingService.AutoBillOpByOpId(request, tenantToken);

            // Bill was committed but the re-read failed -> still a success, don't make the UI retry
            if (status == "SUCCESS_FETCH_FAILED")
                return Ok(new { message = "Bill created successfully. Please refresh the cash counter list." });

            if (status != "SUCCESS")
                return BadRequest(new { message = status });

            return Ok(data);
        }
        // GET /api/HmsBilling/reports/paymode-collection?fromdate=2026-10-01&todate=2026-10-14&bhcode=1&cntcode=2
        [HttpGet("reports/paymode-collection")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsPayModeCollectionResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetPayModeCollection(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] int? bhcode,
            [FromQuery] int? cntcode)
        {
            if (fromdate == default || todate == default)
                return BadRequest(new { message = "fromdate and todate are required." });
            if (todate.Date < fromdate.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate." });

            var result = await _billingService.GetPayModeCollectionReport(
                fromdate, todate, bhcode, cntcode, GetTenantCode());
            return Ok(result);
        }
        // Reads tenant code from the request header only (no JWT / "SYSTEM" fallback)
        private string? GetTenantFromHeader()
        {
            if (Request.Headers.TryGetValue("tenant_code", out var v) && !string.IsNullOrWhiteSpace(v))
                return v.ToString().Trim();
            return null;
        }

        // GET /api/HmsBilling/reports/op-category-collection?fromdate=2026-10-18&todate=2026-10-18&bhcode=1&cntcode=2&dcode=5
        // Header: tenant_code: TEN123
        [HttpGet("reports/op-category-collection")]
        [HttpGet("reports/category-collection")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsOpCategoryCollectionResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetOpCategoryCollection(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] int? bhcode,
            [FromQuery] int? cntcode,
            [FromQuery] int? dcode)
        {
            var tenant = GetTenantFromHeader() ?? GetTenantCode();
            if (string.IsNullOrEmpty(tenant))
                return BadRequest(new { message = "tenant_code header is required." });

            if (fromdate == default || todate == default)
                return BadRequest(new { message = "fromdate and todate are required." });
            if (todate.Date < fromdate.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate." });

            var result = await _billingService.GetOpCategoryCollectionReport(
                fromdate, todate, bhcode, cntcode, dcode, tenant);
            return Ok(result);
        }

        // GET /api/HmsBilling/reports/fast-collection-summary
        // GET /api/HmsBilling/reports/efficient-collection
        [HttpGet("reports/fast-collection-summary")]
        [HttpGet("reports/efficient-collection")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsFastCollectionSummaryResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetFastCollectionSummary(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] int? bhcode,
            [FromQuery] int? cntcode,
            [FromQuery] int? dcode)
        {
            var tenant = GetTenantFromHeader() ?? GetTenantCode();
            if (string.IsNullOrEmpty(tenant))
                return BadRequest(new { message = "tenant_code header is required." });

            if (fromdate == default || todate == default)
                return BadRequest(new { message = "fromdate and todate are required." });
            if (todate.Date < fromdate.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate." });

            var result = await _billingService.GetFastCollectionSummary(
                fromdate, todate, bhcode, cntcode, dcode, tenant);
            return Ok(result);
        }

        // GET /api/HmsBilling/reports/accounts-summary
        // GET /api/Billing/reports/accounts-summary
        // GET /api/Billing/reports/accounts-clear-summary
        [HttpGet("reports/accounts-summary")]
        [HttpGet("reports/accounts-clear-summary")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsAccountsSummaryResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetAccountsSummary(
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] int? bhcode,
            [FromQuery] int? cntcode,
            [FromQuery] int? dcode)
        {
            var tenant = GetTenantFromHeader() ?? GetTenantCode();
            if (string.IsNullOrEmpty(tenant))
                return BadRequest(new { message = "tenant_code header is required." });

            DateTime from = fromdate ?? DateTime.Today;
            DateTime to = todate ?? DateTime.Today;
            if (to.Date < from.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate." });

            var result = await _billingService.GetAccountsSummary(
                from, to, bhcode, cntcode, dcode, tenant);
            return Ok(result);
        }

        // GET /api/HmsBilling/reports/daily-collection-summary
        // GET /api/Billing/reports/daily-collection-summary
        // GET /api/Billing/reports/accounts-collection-summary
        // GET /api/Billing/reports/user-collection-summary
        [HttpGet("reports/daily-collection-summary")]
        [HttpGet("reports/accounts-collection-summary")]
        [HttpGet("reports/user-collection-summary")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HmsDailyCollectionSummaryResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetDailyCollectionSummary(
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] int? bhcode,
            [FromQuery] int? cntcode,
            [FromQuery] int? dcode)
        {
            var tenant = GetTenantFromHeader() ?? GetTenantCode();
            if (string.IsNullOrEmpty(tenant))
                return BadRequest(new { message = "tenant_code header is required." });

            DateTime from = fromdate ?? DateTime.Today;
            DateTime to = todate ?? DateTime.Today;
            if (to.Date < from.Date)
                return BadRequest(new { message = "todate cannot be earlier than fromdate." });

            var result = await _billingService.GetDailyCollectionSummary(
                from, to, bhcode, cntcode, dcode, tenant);
            return Ok(result);
        }

        // POST /api/HmsBilling/send-bill
        [HttpPost("send-bill")]
        [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(SendHmsBillResponse))]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> SendBill([FromBody] SendHmsBillRequest request)
        {
            var (status, data) = await _shareService.SendBill(request, GetTenantCode());
            if (status != "SUCCESS")
                return BadRequest(new { message = status });
            return Ok(data);
        }
    }
}