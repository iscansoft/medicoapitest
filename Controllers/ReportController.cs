using medico_backend.Class;
using medico_backend.Model;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace medico_backend.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReportController : ControllerBase
    {
        private readonly ReportClass _reportClass;
        private readonly DischargeSummaryClass _dsClass;

        public ReportController(ReportClass reportClass, DischargeSummaryClass dsClass)
        {
            _reportClass = reportClass;
            _dsClass = dsClass;
        }

        private string T => !string.IsNullOrWhiteSpace(Request.Headers["tenant_code"]) 
            ? Request.Headers["tenant_code"].ToString() 
            : (!string.IsNullOrWhiteSpace(Request.Query["tenant_code"]) 
                ? Request.Query["tenant_code"].ToString() 
                : (!string.IsNullOrWhiteSpace(Request.Query["tenantcode"]) 
                    ? Request.Query["tenantcode"].ToString() 
                    : ""));
        private int Me => int.Parse(User.FindFirst("user_code")?.Value ?? "1");

        [HttpGet("getstatement")]
        public async Task<IActionResult> Statement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.StatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getduestatement")]
        public async Task<IActionResult> DueStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.DueStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getdiscountstatement")]
        public async Task<IActionResult> DiscountStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.DiscountStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getreferralstatement")]
        public async Task<IActionResult> ReferralStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.ReferralStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getdiscountsummary")]
        public async Task<IActionResult> DiscountSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? periodtype)
        {
            var res = await _reportClass.DiscountSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getduesummary")]
        public async Task<IActionResult> DueSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? periodtype)
        {
            var res = await _reportClass.DueSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getgroupstatement")]
        public async Task<IActionResult> GroupStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.GroupStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getgroupsummary")]
        public async Task<IActionResult> GroupSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string periodtype)
        {
            var res = await _reportClass.GroupSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getteststatement")]
        public async Task<IActionResult> TestStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.TestStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("gettestsummary")]
        public async Task<IActionResult> TestSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string periodtype)
        {
            var res = await _reportClass.TestSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getreferralsummary")]
        public async Task<IActionResult> ReferralSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string periodtype)
        {
            var res = await _reportClass.ReferralSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getsummary")]
        public async Task<IActionResult> Summary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? periodtype)
        {
            var res = await _reportClass.SummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [HttpGet("getdailybillreport")]
        public async Task<IActionResult> DailyBillReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.DailyBillReportPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getreferralreceipt")]
        public async Task<IActionResult> ReferralReceipt([FromQuery] Guid receiptguid, [FromQuery] bool? isletterhead = false)
        {
            var res = await _reportClass.ReferralReceiptPDF(receiptguid, T, isletterhead);
            return Ok(res);
        }

        [HttpGet("getpatientreceipt")]
        public async Task<IActionResult> PatientReceipt(
            [FromQuery] Guid receiptguid,
            [FromQuery] Guid? requestguid = null,
            [FromQuery] string? billno = null,
            [FromQuery] int? custid = null,
            [FromQuery] bool? isletterhead = false)
        {
            var res = await _reportClass.PatientReceiptPDF(receiptguid, T, isletterhead, requestguid, billno, custid);
            return Ok(res);
        }


                [AllowAnonymous]
        [HttpGet("getadvancereceipt")]
        public async Task<IActionResult> GetAdvanceReceipt(
            [FromQuery] string? receiptguid = null, 
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null,
            [FromQuery] string? format = null,
            [FromQuery] int? custid = null,
            [FromQuery] string? admissionno = null,
            [FromQuery] string? pageformat = "A4")
        {
            string t = !string.IsNullOrEmpty(tenantcode) ? tenantcode : (!string.IsNullOrEmpty(tenant_code) ? tenant_code : T);
            var res = await _reportClass.GetAdvanceReceiptPDF(receiptguid, t, isletterhead, custid, admissionno, pageformat);
            if (res == null) return NotFound("Advance receipt not found.");

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getrefundreceipt")]
        public async Task<IActionResult> GetRefundReceipt(
            [FromQuery] string? receiptguid = null, 
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null,
            [FromQuery] string? format = null,
            [FromQuery] int? custid = null,
            [FromQuery] string? admissionno = null,
            [FromQuery] string? pageformat = "A4")
        {
            string t = !string.IsNullOrEmpty(tenantcode) ? tenantcode : (!string.IsNullOrEmpty(tenant_code) ? tenant_code : T);
            var res = await _reportClass.GetRefundReceiptPDF(receiptguid, t, isletterhead, custid, admissionno, pageformat);
            if (res == null) return NotFound("Refund receipt not found.");

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        

        [HttpGet("getbill")]
        public async Task<IActionResult> Bill([FromQuery] Guid requestguid, [FromQuery] bool? isletterhead = false)
        {
            var res = await _reportClass.BillPDF(requestguid, T, isletterhead);
            return Ok(res);
        }

        [HttpGet("getworklist")]
        public async Task<IActionResult> Worklist(
            [FromQuery] Guid? requestguid,
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] string? gcode)
        {
            var res = await _reportClass.WorklistPDF(requestguid, fromdate, todate, gcode, T);
            return Ok(res);
        }

        [HttpGet("culture-report")]
        public async Task<IActionResult> GetCultureReport(
            [FromQuery] Guid requestguid,
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? timezone = null,
            [FromQuery] string? paper_size = null,
            [FromQuery] string? paperSize = null,
            [FromQuery] string? orientation = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            string effectivePaperSize = !string.IsNullOrWhiteSpace(paper_size) ? paper_size : paperSize;
            var result = await _reportClass.GetCultureReportAsync(requestguid, T, isletterhead, timezone, effectivePaperSize, orientation);

            return Ok(result);
        }

        [HttpGet("labreport")]
        public async Task<IActionResult> GetLabReport(
            [FromQuery] Guid requestguid,
            [FromQuery] bool? isletterhead,
            [FromQuery] string? timezone = null,
            [FromQuery] List<int>? tcodes = null,
            [FromQuery] string? tcode = null,
            [FromQuery] string? paper_size = null,
            [FromQuery] string? paperSize = null,
            [FromQuery] string? orientation = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            IList<int>? finalTCodes = tcodes;
            if ((finalTCodes == null || finalTCodes.Count == 0) && !string.IsNullOrWhiteSpace(tcode))
            {
                finalTCodes = tcode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                   .Select(x => int.TryParse(x, out int c) ? c : 0)
                                   .Where(c => c > 0)
                                   .ToList();
            }

            string effectivePaperSize = !string.IsNullOrWhiteSpace(paper_size) ? paper_size : paperSize;
            var result = await _reportClass.GetLabReportAsync(requestguid, T, isletterhead, timezone, finalTCodes, effectivePaperSize, orientation);

            return Ok(result);
        }

        [HttpGet("getpaymodestatement")]
        public async Task<IActionResult> PayModeStatement([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            var res = await _reportClass.PayModeStatementPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getpaymodesummary")]
        public async Task<IActionResult> PayModeSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? periodtype)
        {
            var res = await _reportClass.PayModeSummaryPDF(fromdate, todate, T, periodtype);
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getopcasesheet")]
        public async Task<IActionResult> GetOPCasesheet([FromQuery] Guid sheet_id, [FromQuery] bool? isletterhead = false, [FromQuery] string? format = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.OPCasesheetPDF(sheet_id, T, isletterhead);
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getprescription")]
        [HttpGet("getdoctorprescription")]
        public async Task<IActionResult> GetDoctorPrescription(
            [FromQuery] Guid? pr_id = null,
            [FromQuery] string? pr_code = null,
            [FromQuery] Guid? sheet_id = null,
            [FromQuery] Guid? op_id = null,
            [FromQuery] Guid? ip_id = null,
            [FromQuery] decimal? custid = null,
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? format = null,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            string t = !string.IsNullOrEmpty(tenantcode) ? tenantcode : (!string.IsNullOrEmpty(tenant_code) ? tenant_code : T);
            if (string.IsNullOrWhiteSpace(t))
                return BadRequest(new { success = false, message = "tenant_code header or query parameter is required." });

            var res = await _reportClass.DoctorPrescriptionPDF(pr_id, pr_code, sheet_id, op_id, ip_id, custid, t, isletterhead);
            if (res == null) return NotFound("Prescription report not found.");

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpPost("getprescription")]
        [HttpPost("getdoctorprescription")]
        public async Task<IActionResult> PostDoctorPrescription([FromBody] DoctorPrescriptionReportApiRequest req)
        {
            string t = !string.IsNullOrEmpty(req.tenantcode) ? req.tenantcode : (!string.IsNullOrEmpty(req.tenant_code) ? req.tenant_code : T);
            if (string.IsNullOrWhiteSpace(t))
                t = !string.IsNullOrWhiteSpace(req.TenantId) ? req.TenantId : "0036";

            // If caller provided full CasesheetData directly in request body, forward directly to ReportingServer
            if (req.CasesheetData != null)
            {
                var resDirect = await _reportClass.DoctorPrescriptionDirectPDF(req);
                if (string.Equals(req.format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var clean = resDirect.Trim('"', ' ', '\r', '\n');
                        var bytes = Convert.FromBase64String(clean);
                        return File(bytes, "application/pdf");
                    }
                    catch { }
                }
                return Ok(resDirect);
            }

            var res = await _reportClass.DoctorPrescriptionPDF(req.pr_id, req.pr_code, req.sheet_id, req.op_id, req.ip_id, req.custid, t, req.IsLetterhead);
            if (res == null) return NotFound("Prescription report not found.");

            if (string.Equals(req.format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getipcasesheet")]
        public async Task<IActionResult> GetIPCasesheet([FromQuery] Guid sheet_id, [FromQuery] bool? isletterhead = false, [FromQuery] string? format = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.IPCasesheetPDF(sheet_id, T, isletterhead);
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getdischargesummary")]
        public async Task<IActionResult> GetDischargeSummary([FromQuery] Guid pds_id, [FromQuery] bool? isletterhead = false, [FromQuery] string? format = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _dsClass.GetDischargeSummaryReportPdfAsync(pds_id, T, isletterhead);
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [AllowAnonymous]
        [HttpGet("getconsolidatedbill")]
        public async Task<IActionResult> GetConsolidatedBill(
            [FromQuery] Guid requestguid, 
            [FromQuery] bool includeMedicines = true, 
            [FromQuery] bool? isletterhead = false,
            [FromQuery] Guid? op_id = null,
            [FromQuery] Guid? ip_id = null,
            [FromQuery] bool? is_ip = null,
            [FromQuery] string? format = null,
            [FromQuery] string? viewtype = null,
            [FromQuery] string? billformat = null,
            [FromQuery] string? bill_format = null,
            [FromQuery] string? filter = null,
            [FromQuery] string? type = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            if (requestguid == Guid.Empty)
            {
                if (ip_id.HasValue && ip_id.Value != Guid.Empty) requestguid = ip_id.Value;
                else if (op_id.HasValue && op_id.Value != Guid.Empty) requestguid = op_id.Value;
            }

            string? queryFilter = !string.IsNullOrWhiteSpace(filter) ? filter
                : (!string.IsNullOrWhiteSpace(viewtype) ? viewtype
                : (!string.IsNullOrWhiteSpace(billformat) ? billformat
                : (!string.IsNullOrWhiteSpace(bill_format) ? bill_format
                : type)));

            var res = await _reportClass.ConsolidatedBillPDF(requestguid, includeMedicines, T, isletterhead, op_id, queryFilter, ip_id, is_ip);
            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) || 
                (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
            {
                try
                {
                    var clean = res.Trim('"', ' ', '\r', '\n');
                    var bytes = Convert.FromBase64String(clean);
                    return File(bytes, "application/pdf");
                }
                catch { }
            }
            return Ok(res);
        }

        [HttpGet("stock-report")]
        public async Task<IActionResult> GetStockReport(
            [FromQuery] string? warehousecode,
            [FromQuery] DateTime? date,
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] long? itemcode,
            [FromQuery] string? search,
            [FromQuery] long? categorycode = null,
            [FromQuery] bool? categorywise = null,
            [FromQuery] int page = 1,
            [FromQuery] int pagesize = 100,
            [FromQuery] string? format = "base64")
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                var paged = await _reportClass.GetStockReportPagedDataAsync(T, warehousecode, date, fromdate, todate, itemcode, search, categorycode, categorywise, page, pagesize);
                return Ok(new
                {
                    Status = "Success",
                    page = paged.Page,
                    pagesize = paged.PageSize,
                    totalCount = paged.TotalCount,
                    totalPages = paged.TotalPages,
                    items = paged.Items
                });
            }

            bool isStream = string.Equals(format, "stream", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);

            var res = await _reportClass.StockReportPDF(T, warehousecode, date, fromdate, todate, itemcode, search, categorycode, categorywise, page, pagesize, allPages: isStream);
            if (isStream && !string.IsNullOrWhiteSpace(res))
            {
                var clean = res.Trim('"', ' ', '\r', '\n');
                var bytes = Convert.FromBase64String(clean);
                var stream = new MemoryStream(bytes);
                return File(stream, "application/pdf", $"StockReport_{DateTime.Today:yyyyMMdd}.pdf");
            }
            return Ok(res);
        }

        [HttpGet("sales-report")]
        public async Task<IActionResult> GetSalesReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? warehousecode)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.SalesReportPDF(fromdate, todate, T, warehousecode);
            return Ok(res);
        }

        [HttpGet("product-analysis-report")]
        public async Task<IActionResult> GetProductAnalysisReport(
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] string? warehousecode,
            [FromQuery] long? itemcode,
            [FromQuery] long? categorycode,
            [FromQuery] string? search,
            [FromQuery] string? tenant_code)
        {
            string t = !string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T;
            if (string.IsNullOrWhiteSpace(t))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetProductAnalysisReportAsync(t, fromdate, todate, warehousecode, itemcode, categorycode, search);
            return Ok(new { Status = "Success", Data = res });
        }

        [HttpGet("product-analysis-report/pdf")]
        public async Task<IActionResult> GetProductAnalysisReportPdf(
            [FromQuery] DateTime? fromdate,
            [FromQuery] DateTime? todate,
            [FromQuery] string? warehousecode,
            [FromQuery] long? itemcode,
            [FromQuery] long? categorycode,
            [FromQuery] string? search,
            [FromQuery] string? tenant_code)
        {
            string t = !string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T;
            if (string.IsNullOrWhiteSpace(t))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var pdfBase64 = await _reportClass.GetProductAnalysisReportPDF(t, fromdate, todate, warehousecode, itemcode, categorycode, search);
            if (string.IsNullOrWhiteSpace(pdfBase64))
                return BadRequest(new { Status = "Failed", Message = "Failed to generate report PDF." });

            var cleanBase64 = pdfBase64.Trim('"');
            var bytes = Convert.FromBase64String(cleanBase64);
            return File(bytes, "application/pdf", $"ProductAnalysisReport_{DateTime.Today:yyyyMMdd}.pdf");
        }

        [HttpGet("getdoctorwiseop")]
        public async Task<IActionResult> GetDoctorwiseOpReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetDoctorwiseOpReportPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getdoctorwiseip")]
        public async Task<IActionResult> GetDoctorwiseIpReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetDoctorwiseIpReportPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getop")]
        public async Task<IActionResult> GetOpReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetOpReportPDF(fromdate, todate, T);
            return Ok(res);
        }

        [HttpGet("getip")]
        public async Task<IActionResult> GetIpReport([FromQuery] DateTime fromdate, [FromQuery] DateTime todate)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetIpReportPDF(fromdate, todate, T);
            return Ok(res);
        }
        [HttpGet("getpharmacybill")]
        public async Task<IActionResult> GetPharmacyBill([FromQuery] string billNo, [FromQuery] string? orientation = "portrait")
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            if (string.IsNullOrEmpty(billNo))
                return BadRequest(new { success = false, message = "BillNo is required." });

            var res = await _reportClass.GetPharmacyBillAsync(billNo, T, orientation ?? "portrait");
            
            if (res == null)
                return NotFound(new { success = false, message = "Pharmacy bill not found." });
                
            return Ok(res);
        }

        [HttpGet("getgstbill")]
        public async Task<IActionResult> GetGstBill([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? billtype = "all", [FromQuery] long? warehousecode = null, [FromQuery] string? warehousefield = null, [FromQuery] string? warehousefeild = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            string? whField = !string.IsNullOrWhiteSpace(warehousefeild) ? warehousefeild : warehousefield;
            var res = await _reportClass.GetGstBillPDF(fromdate, todate, T, billtype, warehousecode, whField);
            return Ok(res);
        }

        [HttpGet("getgstsummary")]
        public async Task<IActionResult> GetGstSummary([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] string? billtype = "all", [FromQuery] long? warehousecode = null, [FromQuery] string? warehousefield = null, [FromQuery] string? warehousefeild = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            string? whField = !string.IsNullOrWhiteSpace(warehousefeild) ? warehousefeild : warehousefield;
            var res = await _reportClass.GetGstSummaryPDF(fromdate, todate, T, billtype, warehousecode, whField);
            return Ok(res);
        }

        [HttpGet("getsalesregister")]
        public async Task<IActionResult> GetSalesRegister([FromQuery] DateTime fromdate, [FromQuery] DateTime todate, [FromQuery] long? warehousecode = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetSalesRegisterPDF(fromdate, todate, T, warehousecode);
            return Ok(res);
        }

        [HttpGet("getconsolidatedlists")]
        public async Task<IActionResult> GetConsolidatedLists(
            [FromQuery] DateTime fromdate, 
            [FromQuery] DateTime todate, 
            [FromQuery] string? type = "ALL", 
            [FromQuery] string? search = null, 
            [FromQuery] bool? isletterhead = false)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.ConsolidatedListsReportPDF(fromdate, todate, T, type, search, isletterhead);
            return Ok(res);
        }

        [HttpGet("getconsolidatedlistsdata")]
        public async Task<IActionResult> GetConsolidatedListsData(
            [FromQuery] DateTime fromdate, 
            [FromQuery] DateTime todate, 
            [FromQuery] string? type = "ALL", 
            [FromQuery] string? search = null)
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            var res = await _reportClass.GetConsolidatedListsDataAsync(T, fromdate, todate, type, search);
            return Ok(res);
        }
    
        // ─── ITEM-WISE PATIENT SALES / MOVEMENT REPORT ────────────────────────────
        [AllowAnonymous]
        [HttpGet("getitemsforsalesreport")]
        [HttpGet("item-sales-report/items")]
        public async Task<IActionResult> GetItemsForSalesReport(
            [FromQuery] string? search = null,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(tenantcode) ? tenantcode : (!string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "Header or query parameter 'tenant_code' or 'tenantcode' is required." });

                var items = await _reportClass.GetItemsForSalesReport(t, search);
                return Ok(new { Status = "Success", Data = items });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [AllowAnonymous]
        [HttpGet("getitempatientsalesreport")]
        [HttpGet("item-sales-report/details")]
        public async Task<IActionResult> GetItemPatientSalesReport(
            [FromQuery] long itemcode,
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] string? batchno = null,
            [FromQuery] string? salestype = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(tenantcode) ? tenantcode : (!string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "Header or query parameter 'tenant_code' or 'tenantcode' is required." });

                if (itemcode <= 0)
                    return BadRequest(new { Status = "Failed", Message = "Valid 'itemcode' is required." });

                var report = await _reportClass.GetItemPatientSalesReport(itemcode, fromdate, todate, batchno, salestype, warehousecode, t);
                if (report == null)
                    return NotFound(new { Status = "Failed", Message = "Item not found." });

                return Ok(new { Status = "Success", Data = report });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [AllowAnonymous]
        [HttpGet("getitempatientsalesreportpdf")]
        [HttpGet("item-sales-report/pdf")]
        public async Task<IActionResult> GetItemPatientSalesReportPdf(
            [FromQuery] long itemcode,
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] string? batchno = null,
            [FromQuery] string? salestype = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] string? format = null,
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(tenantcode) ? tenantcode : (!string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "Header or query parameter 'tenant_code' or 'tenantcode' is required." });

                if (itemcode <= 0)
                    return BadRequest(new { Status = "Failed", Message = "Valid 'itemcode' is required." });

                var pdf = await _reportClass.GetItemPatientSalesReportPDF(itemcode, fromdate, todate, batchno, salestype, warehousecode, t);
                if (string.IsNullOrWhiteSpace(pdf))
                    return NotFound(new { Status = "Failed", Message = $"Could not generate report PDF for itemcode {itemcode}. Medicine not found or empty response." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdf);
                    return File(bytes, "application/pdf", $"ItemSalesReport_{itemcode}.pdf");
                }

                return Ok(new { Status = "Success", Data = pdf });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getaccountclosurereport")]
        public async Task<IActionResult> GetAccountClosureReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] string? dept = "all",
            [FromQuery] int? branchcode = null,
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? format = "json",
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(tenantcode) ? tenantcode : (!string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "tenant_code header or query parameter is required." });

                var pdf = await _reportClass.GetAccountClosureReportPDF(fromdate, todate, t, dept, branchcode, isletterhead);
                if (string.IsNullOrWhiteSpace(pdf))
                    return NotFound(new { Status = "Failed", Message = "Could not generate Account Closure report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdf);
                    return File(bytes, "application/pdf", $"AccountClosureReport_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(new { Status = "Success", Data = pdf });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getshiftclosurereport")]
        public async Task<IActionResult> GetShiftClosureReport(
            [FromQuery] string? cnttid = null,
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] int? cntcode = null,
            [FromQuery] int? bhcode = null,
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? format = "json",
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(tenantcode) ? tenantcode : (!string.IsNullOrWhiteSpace(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "tenant_code header or query parameter is required." });

                var pdf = await _reportClass.GetShiftClosureReportPDF(cnttid, fromdate, todate, cntcode, bhcode, t, isletterhead);
                if (string.IsNullOrWhiteSpace(pdf))
                    return NotFound(new { Status = "Failed", Message = "Could not generate Shift Closure report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdf);
                    return File(bytes, "application/pdf", $"ShiftClosureReport_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
                }

                return Ok(new { Status = "Success", Data = pdf });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getpurchasestatement")]
        public async Task<IActionResult> GetPurchaseStatement(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] long? vendorcode = null,
            [FromQuery] string? vendorname = null,
            [FromQuery] string? vendor = null,
            [FromQuery] bool detailed = false,
            [FromQuery] bool? detailedBreakup = null,
            [FromQuery] string? datefiltertype = "billdate",
            [FromQuery] string? format = "base64")
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            bool isDetailed = detailed || (detailedBreakup ?? false);
            string? resolvedVendorName = !string.IsNullOrWhiteSpace(vendorname) ? vendorname : vendor;

            if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                var data = await _reportClass.GetPurchaseStatementDataAsync(
                    fromdate, todate, T, vendorcode, resolvedVendorName, isDetailed, datefiltertype);
                return Ok(new { Status = "Success", Data = data });
            }

            var pdfBase64 = await _reportClass.PurchaseStatementPDF(
                fromdate, todate, T, vendorcode, resolvedVendorName, isDetailed, datefiltertype);

            if (string.IsNullOrWhiteSpace(pdfBase64))
                return NotFound(new { Status = "Failed", Message = "Failed to generate Purchase Statement PDF." });

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = Convert.FromBase64String(pdfBase64);
                return File(bytes, "application/pdf", $"PurchaseStatement_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
            }

            return Ok(pdfBase64);
        }

        [HttpGet("getpurchasesummary")]
        public async Task<IActionResult> GetPurchaseSummary(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] string? periodtype = "date-wise",
            [FromQuery] long? vendorcode = null,
            [FromQuery] string? vendorname = null,
            [FromQuery] string? vendor = null,
            [FromQuery] bool detailed = false,
            [FromQuery] bool? detailedBreakup = null,
            [FromQuery] string? datefiltertype = "billdate",
            [FromQuery] string? format = "base64")
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            bool isDetailed = detailed || (detailedBreakup ?? false);
            string? resolvedVendorName = !string.IsNullOrWhiteSpace(vendorname) ? vendorname : vendor;

            if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                var data = await _reportClass.GetPurchaseSummaryDataAsync(
                    fromdate, todate, T, periodtype, vendorcode, resolvedVendorName, isDetailed, datefiltertype);
                return Ok(new { Status = "Success", Data = data });
            }

            var pdfBase64 = await _reportClass.PurchaseSummaryPDF(
                fromdate, todate, T, periodtype, vendorcode, resolvedVendorName, isDetailed, datefiltertype);

            if (string.IsNullOrWhiteSpace(pdfBase64))
                return NotFound(new { Status = "Failed", Message = "Failed to generate Purchase Summary PDF." });

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = Convert.FromBase64String(pdfBase64);
                return File(bytes, "application/pdf", $"PurchaseSummary_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
            }

            return Ok(pdfBase64);
        }

        [HttpGet("getsupplierpurchasereport")]
        public async Task<IActionResult> GetSupplierPurchaseReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] long? vendorcode = null,
            [FromQuery] string? vendorname = null,
            [FromQuery] string? vendor = null,
            [FromQuery] bool detailed = false,
            [FromQuery] bool? detailedBreakup = null,
            [FromQuery] string? reportmode = null,
            [FromQuery] string? datefiltertype = "billdate",
            [FromQuery] string? format = "base64")
        {
            if (string.IsNullOrWhiteSpace(T))
                return BadRequest(new { success = false, message = "tenant_code header required" });

            bool isDetailed = detailed
                || (detailedBreakup ?? false)
                || string.Equals(reportmode, "itemwise", StringComparison.OrdinalIgnoreCase);

            string? resolvedVendorName = !string.IsNullOrWhiteSpace(vendorname) ? vendorname : vendor;

            if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                var data = await _reportClass.GetSupplierPurchaseReportDataAsync(
                    fromdate, todate, T, vendorcode, resolvedVendorName, isDetailed, datefiltertype);
                return Ok(new { Status = "Success", Data = data });
            }

            var pdfBase64 = await _reportClass.SupplierPurchaseReportPDF(
                fromdate, todate, T, vendorcode, resolvedVendorName, isDetailed, datefiltertype);

            if (string.IsNullOrWhiteSpace(pdfBase64))
                return NotFound(new { Status = "Failed", Message = "Failed to generate Supplier Purchase Report PDF." });

            if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = Convert.FromBase64String(pdfBase64);
                return File(bytes, "application/pdf", $"SupplierPurchaseReport_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
            }

            return Ok(pdfBase64);
        }

        [AllowAnonymous]
        [HttpGet("schedule-report")]
        [HttpGet("getschedulereport")]
        public async Task<IActionResult> GetScheduleRegisterReport(
            [FromQuery] long scheduleid,
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] string? format = "base64",
            [FromQuery] string? orientation = "landscape")
        {
            try
            {
                string t = !string.IsNullOrWhiteSpace(Request.Headers["tenantcode"])
                    ? Request.Headers["tenantcode"].ToString().Trim()
                    : (!string.IsNullOrWhiteSpace(Request.Headers["tenant_code"])
                        ? Request.Headers["tenant_code"].ToString().Trim()
                        : T);

                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenantcode' or 'tenant_code' is required." });

                if (scheduleid <= 0)
                    return BadRequest(new { Status = "Failed", Message = "Valid 'scheduleid' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var report = await _reportClass.GetScheduleRegisterReportAsync(scheduleid, fromdate, todate, warehousecode, t);
                    if (report == null)
                        return NotFound(new { Status = "Failed", Message = "Schedule not found." });

                    return Ok(new { Status = "Success", Data = report });
                }

                var pdfBase64 = await _reportClass.ScheduleRegisterReportPDF(scheduleid, fromdate, todate, warehousecode, t, orientation);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Schedule not found." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ScheduleReport_{scheduleid}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getdepartmentgroupcollectionreport")]
        public async Task<IActionResult> GetDepartmentGroupCollectionReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] decimal? dptcode = null,
            [FromQuery] decimal? gcode = null,
            [FromQuery] string? reportmode = "both",
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetDepartmentGroupCollectionDataAsync(fromdate, todate, T, dptcode, gcode, reportmode);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.DepartmentGroupCollectionReportPDF(fromdate, todate, T, dptcode, gcode, reportmode);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Department & Group Collection Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"DepartmentGroupCollection_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getconsolidatedadvancereport")]
        public async Task<IActionResult> GetConsolidatedAdvanceReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] string? advancetype = "all",
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetConsolidatedAdvanceDataAsync(fromdate, todate, T, advancetype);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.ConsolidatedAdvanceReportPDF(fromdate, todate, T, advancetype);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Consolidated Advance Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ConsolidatedAdvance_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getsalesreturnbill")]
        public async Task<IActionResult> GetSalesReturnBill(
            [FromQuery] string? billNo = null,
            [FromQuery] long? salesreturncode = null,
            [FromQuery] string? orientation = "portrait",
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.IsNullOrWhiteSpace(billNo) && (!salesreturncode.HasValue || salesreturncode.Value <= 0))
                    return BadRequest(new { Status = "Failed", Message = "Either 'billNo' or 'salesreturncode' is required." });

                var pdfBase64 = await _reportClass.GetSalesReturnBillAsync(billNo, T, orientation ?? "portrait", salesreturncode);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Sales return not found." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"SalesReturn_{billNo ?? salesreturncode?.ToString()}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [AllowAnonymous]
        [HttpGet("getestimatebill")]
        public async Task<IActionResult> GetEstimateBill(
            [FromQuery] long estimateid,
            [FromQuery] bool? isletterhead = false,
            [FromQuery] string? format = "base64",
            [FromQuery] string? tenantcode = null,
            [FromQuery] string? tenant_code = null)
        {
            try
            {
                string t = !string.IsNullOrEmpty(tenantcode) ? tenantcode : (!string.IsNullOrEmpty(tenant_code) ? tenant_code : T);
                if (string.IsNullOrWhiteSpace(t))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (estimateid <= 0)
                    return BadRequest(new { Status = "Failed", Message = "Valid 'estimateid' is required." });

                var pdfBase64 = await _reportClass.EstimateBillPDF(estimateid, t, isletterhead);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Estimate not found." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase) ||
                    (Request.Headers.Accept.ToString().Contains("text/html") && !Request.Headers.ContainsKey("tenantcode")))
                {
                    try
                    {
                        var clean = pdfBase64.Trim('"', ' ', '\r', '\n');
                        var bytes = Convert.FromBase64String(clean);
                        return File(bytes, "application/pdf", $"Estimate_{estimateid}.pdf");
                    }
                    catch { }
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getconsolidateddepartmentreport")]
        public async Task<IActionResult> GetConsolidatedDepartmentReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] decimal? dptcode = null,
            [FromQuery] decimal? gcode = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetConsolidatedDepartmentDataAsync(fromdate, todate, T, dptcode, gcode);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.ConsolidatedDepartmentReportPDF(fromdate, todate, T, dptcode, gcode);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Consolidated Department Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ConsolidatedDepartmentReport_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getconsolidatedadvancesummaryreport")]
        public async Task<IActionResult> GetConsolidatedAdvanceSummaryReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetConsolidatedAdvanceSummaryDataAsync(fromdate, todate, T);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.ConsolidatedAdvanceSummaryReportPDF(fromdate, todate, T);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Consolidated Advance Summary Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ConsolidatedAdvanceSummary_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getconsolidatedsalesreport")]
        public async Task<IActionResult> GetConsolidatedSalesReport(
            [FromQuery] DateTime fromdate,
            [FromQuery] DateTime todate,
            [FromQuery] string? warehousecode = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetConsolidatedSalesDataAsync(fromdate, todate, T, warehousecode);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.ConsolidatedSalesReportPDF(fromdate, todate, T, warehousecode);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Consolidated Sales Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ConsolidatedSales_{fromdate:yyyyMMdd}_{todate:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getitemstockmovementreport")]
        public async Task<IActionResult> GetItemStockMovementReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] string? warehousecode = null,
            [FromQuery] long? categorycode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetItemStockMovementDataAsync(fromdate, todate, T, warehousecode, categorycode, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.ItemStockMovementReportPDF(fromdate, todate, T, warehousecode, categorycode, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Item Stock Movement Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"ItemStockMovement_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getdoctorconsumptionreport")]
        public async Task<IActionResult> GetDoctorConsumptionReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? roomwarehousecode = null,
            [FromQuery] long? dcode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetDoctorConsumptionDataAsync(fromdate, todate, T, roomwarehousecode, dcode, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.DoctorConsumptionReportPDF(fromdate, todate, T, roomwarehousecode, dcode, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Doctor Consumption Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"DoctorConsumption_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getissuereceivestockreport")]
        public async Task<IActionResult> GetIssueReceiveStockReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] string? type = null,
            [FromQuery] string? status = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetIssueReceiveStockDataAsync(fromdate, todate, T, warehousecode, type, status, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.IssueReceiveStockReportPDF(fromdate, todate, T, warehousecode, type, status, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Issue & Receive Stock Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"IssueReceiveStock_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getstockadjustmentreport")]
        public async Task<IActionResult> GetStockAdjustmentReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] string? adjustmenttype = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetStockAdjustmentDataAsync(fromdate, todate, T, warehousecode, adjustmenttype, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.StockAdjustmentReportPDF(fromdate, todate, T, warehousecode, adjustmenttype, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Stock Adjustment Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"StockAdjustment_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getpurchasereturnreport")]
        public async Task<IActionResult> GetPurchaseReturnReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] long? vendorcode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetPurchaseReturnDataAsync(fromdate, todate, T, warehousecode, vendorcode, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.PurchaseReturnReportPDF(fromdate, todate, T, warehousecode, vendorcode, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Purchase Return Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"PurchaseReturn_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getsalesreturnreport")]
        public async Task<IActionResult> GetSalesReturnReport(
            [FromQuery] DateTime? fromdate = null,
            [FromQuery] DateTime? todate = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? salestype = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetSalesReturnDataAsync(fromdate, todate, T, warehousecode, itemcode, salestype, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.SalesReturnReportPDF(fromdate, todate, T, warehousecode, itemcode, salestype, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Sales Return Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"SalesReturn_{(fromdate ?? DateTime.Today):yyyyMMdd}_{(todate ?? DateTime.Today):yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getstockexpiryreport")]
        public async Task<IActionResult> GetStockExpiryReport(
            [FromQuery] string? status = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] long? categorycode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetStockExpiryDataAsync(T, status, warehousecode, itemcode, categorycode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.StockExpiryReportPDF(T, status, warehousecode, itemcode, categorycode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Stock Expiry Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"StockExpiry_{DateTime.Today:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }

        [HttpGet("getstockmovementclassificationreport")]
        public async Task<IActionResult> GetStockMovementClassificationReport(
            [FromQuery] string? classification = null,
            [FromQuery] long? warehousecode = null,
            [FromQuery] long? categorycode = null,
            [FromQuery] long? itemcode = null,
            [FromQuery] string? search = null,
            [FromQuery] string? format = "base64")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(T))
                    return BadRequest(new { Status = "Failed", Message = "Header 'tenant_code' or 'tenantcode' is required." });

                if (string.Equals(format, "data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await _reportClass.GetStockMovementClassificationDataAsync(T, classification, warehousecode, categorycode, itemcode, search);
                    return Ok(new { Status = "Success", Data = data });
                }

                var pdfBase64 = await _reportClass.StockMovementClassificationReportPDF(T, classification, warehousecode, categorycode, itemcode, search);
                if (string.IsNullOrWhiteSpace(pdfBase64))
                    return NotFound(new { Status = "Failed", Message = "Failed to generate Stock Movement Classification Report PDF." });

                if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = Convert.FromBase64String(pdfBase64);
                    return File(bytes, "application/pdf", $"StockMovementClassification_{DateTime.Today:yyyyMMdd}.pdf");
                }

                return Ok(pdfBase64);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Status = "Failed", Message = ex.Message });
            }
        }
    }
}
