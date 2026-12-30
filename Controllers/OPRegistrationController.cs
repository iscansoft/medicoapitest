using medico_backend.Class;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using static medico_backend.Model.OPRegistrationModel;

namespace medico_backend.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OpRegistrationController : ControllerBase
    {
        private readonly OpRegistrationClass cls;

        public OpRegistrationController(OpRegistrationClass _cls)
        {
            cls = _cls;
        }

        [HttpPost("create")]
        public async Task<IActionResult> Create([FromBody] OpRegistrationModel data)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            data.tenant_code = tenant;
            var res = await cls.CreateOpRegistration(data);

            // Success looks like: "Success|OpNo:...|OpId:...|Token:...|RegType:..."
            if (res.StartsWith("Success", StringComparison.OrdinalIgnoreCase))
            {
                var parts = res.Split('|');
                string GetVal(string prefix) =>
                    parts.FirstOrDefault(p => p.StartsWith(prefix + ":"))?.Substring(prefix.Length + 1) ?? "";

                return Ok(new
                {
                    Status = "Success",
                    OpNo = GetVal("OpNo"),
                    OpId = GetVal("OpId"),
                    Token = GetVal("Token"),
                    RegType = GetVal("RegType")
                });
            }

            // Any error string returned by CreateOpRegistration
            return Ok(new
            {
                Status = "Error",
                Message = res
            });
        }

        [HttpPost("update-visit-status")]
        public async Task<IActionResult> UpdateVisitStatus(
            Guid op_id, string visit_status)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.UpdateVisitStatus(op_id, visit_status, tenant);
            return Ok(res);
        }

        [HttpPost("save-vitals")]
        public async Task<IActionResult> SaveVitals([FromBody] PatientVitalsModel data)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            data.tenant_code = tenant;
            var res = await cls.SaveVitals(data);
            return Ok(res);
        }

        [HttpGet("today")]
        public async Task<IActionResult> GetTodayOpList(int dcode)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetTodayOpList(dcode, tenant);
            return Ok(data);
        }

        // GET api/OpRegistration/all
        // Query params: dcode, from_date (yyyy-MM-dd), to_date, visit_status (single or comma-separated), visit_statuses (repeated)
        [HttpGet("all")]
        public async Task<IActionResult> GetAllOpList(
            int? dcode, DateOnly? from_date, DateOnly? to_date, string? visit_status, [FromQuery] string[]? visit_statuses = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetAllOpList(tenant, dcode, from_date, to_date, visit_status, visit_statuses);
            return Ok(data);
        }

        // PUT api/OpRegistration/update-vitals
        [HttpPost("update-vitals")]
        public async Task<IActionResult> UpdateVitals([FromBody] PatientVitalsModel data)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            data.tenant_code = tenant;
            var res = await cls.UpdateVitals(data);
            return Ok(res);
        }

        // GET api/OpRegistration/vitals/all
        // Query params: op_id OR custid (at least one required)
        [HttpGet("vitals/all")]
        public async Task<IActionResult> GetAllVitals(Guid? op_id, Guid? ip_id, decimal? custid)
        {
            var tenant = Request.Headers["tenant_code"].ToString();

            if (op_id == null && ip_id == null && custid == null)
                return BadRequest("Provide at least one filter: op_id, ip_id, or custid");

            var data = await cls.GetAllVitals(tenant, op_id, ip_id, custid);
            return Ok(data);
        }

        // GET api/OpRegistration/vitals/detail?vital_id=...
        [HttpGet("vitals/detail")]
        public async Task<IActionResult> GetVitalById(Guid vital_id)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var data = await cls.GetVitalById(vital_id, tenant);

            if (data == null) return NotFound("Vital record not found");
            return Ok(data);
        }
        // POST api/OpRegistration/direct-walkin
        // Option 1: Pass dcode  → patient knows which doctor
        // Option 2: Pass duty_dcode only → assigned to duty doctor at reception
        [HttpPost("direct-walkin")]
        public async Task<IActionResult> DirectWalkin([FromBody] DirectWalkinRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.DirectWalkinRegistration(req, tenant);

            if (res.StartsWith("Success", StringComparison.OrdinalIgnoreCase))
            {
                var parts = res.Split('|');
                string GetVal(string prefix) =>
                    parts.FirstOrDefault(p => p.StartsWith(prefix + ":"))?.Substring(prefix.Length + 1) ?? "";
                string[] SplitCsv(string val) =>
                    string.IsNullOrEmpty(val) ? Array.Empty<string>() : val.Split(',');

                var countStr = GetVal("Count");
                if (!string.IsNullOrEmpty(countStr))
                {
                    return Ok(new
                    {
                        Status = "Success",
                        Count = int.TryParse(countStr, out int c) ? c : 0,
                        OpNos = SplitCsv(GetVal("OpNos")),
                        OpIds = SplitCsv(GetVal("OpIds")),
                        Tokens = SplitCsv(GetVal("Tokens")),
                        AutoBilled = string.Equals(GetVal("AutoBilled"), "true", StringComparison.OrdinalIgnoreCase),
                        BillNos = SplitCsv(GetVal("BillNos")),
                        BillGuids = SplitCsv(GetVal("BillGuids")),
                        Balances = SplitCsv(GetVal("Balances")),
                        AutoBillErrors = GetVal("AutoBillErrors")
                    });
                }

                return Ok(new
                {
                    Status = "Success",
                    OpNo = GetVal("OpNo"),
                    OpId = GetVal("OpId"),
                    Token = GetVal("Token"),
                    ServiceId = GetVal("ServiceId"),
                    AutoBilled = string.Equals(GetVal("AutoBilled"), "true", StringComparison.OrdinalIgnoreCase),
                    BillNo = GetVal("BillNo"),
                    BillGuid = GetVal("BillGuid"),
                    Balance = GetVal("Balance"),
                    AutoBillError = GetVal("AutoBillError")
                });
            }

            return Ok(new { Status = "Error", Message = res });
        }

        // POST api/OpRegistration/transfer-doctor
        // After duty doctor consultation, transfer patient to specialist if needed
        [HttpPost("transfer-doctor")]
        public async Task<IActionResult> TransferDoctor([FromBody] TransferDoctorRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.TransferDoctor(req, tenant);
            return Ok(res);
        }
        [HttpGet("doctor-bookings")]
        public async Task<IActionResult> GetDoctorBookings(
     int dcode,
     DateOnly appointment_date)
        {
            var tenant = Request.Headers["tenant_code"].ToString();

            var data = await cls.GetDoctorBookings(
                dcode,
                appointment_date,
                tenant);

            return Ok(data);
        }
        // GET api/OpRegistration/customers-with-op
        [HttpGet("customers-with-op")]
        public async Task<IActionResult> GetAllCustomersWithOp(
            DateOnly? from_date = null, DateOnly? to_date = null)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrEmpty(tenant))
                return BadRequest(new { message = "Tenant code required" });

            var data = await cls.GetAllCustomersWithOp(tenant, from_date, to_date);
            return Ok(data);
        }
        // POST api/OpRegistration/dressing
        // Separate token sequence from regular consultation walk-ins
        [HttpPost("dressing")]
        public async Task<IActionResult> DressingRegistration([FromBody] DressingRegistrationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.DressingRegistration(req, tenant);
            return Ok(res);
        }
        [HttpPost("cancel")]
        public async Task<IActionResult> Cancel([FromBody] CancelOpRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.CancelOp(req, tenant);

            if (!res.StartsWith("Success", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = res });

            return Ok(new { message = res });
        }
        [HttpPost("service-registration")]
        public async Task<IActionResult> ServiceRegistration([FromBody] ServiceRegistrationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.ServiceRegistration(req, tenant);
            return Ok(res);
        }
        // POST api/OpRegistration/combo-registration
        // Bundles a primary item (consultation/service/dressing) with any
        // number of additional services/dressing under ONE visit + op_id.
        // Only active when lab_settings.enable_combo_registration = true.
        [HttpPost("combo-registration")]
        public async Task<IActionResult> ComboRegistration([FromBody] ComboRegistrationRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.ComboRegistration(req, tenant);

            if (res.StartsWith("Success", StringComparison.OrdinalIgnoreCase))
            {
                var parts = res.Split('|');
                string GetVal(string prefix) =>
                    parts.FirstOrDefault(p => p.StartsWith(prefix + ":"))?.Substring(prefix.Length + 1) ?? "";

                return Ok(new
                {
                    Status = res.StartsWith("Success-Partial") ? "Partial" : "Success",
                    OpNo = GetVal("OpNo"),
                    OpId = GetVal("OpId"),
                    Token = GetVal("Token"),
                    Items = GetVal("Items"),
                    RouteToBilling = GetVal("RouteToBilling") == "True",
                    DressingUnbilled = GetVal("DressingUnbilled") == "True",
                    AutoBilled = GetVal("AutoBilled") == "true",
                    BillNo = GetVal("BillNo"),
                    BillGuid = GetVal("BillGuid"),
                    Balance = GetVal("Balance"),
                    AutoBillSkipped = GetVal("AutoBillSkipped"),
                    AutoBillError = GetVal("AutoBillError"),
                    Error = GetVal("Error")
                });
            }

            return Ok(new { Status = "Error", Message = res });
        }

        // GET api/OpRegistration/registration-settings
        // Frontend calls this once (e.g. on the registration screen load)
        // to know whether combo registration is available and whether it
        // should navigate to billing right after any successful register
        // (create / direct-walkin / dressing / service-registration / combo).
        [HttpGet("registration-settings")]
        public async Task<IActionResult> GetRegistrationSettings()
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var flags = await cls.GetRegistrationSettings(tenant);
            return Ok(new
            {
                EnableComboRegistration = flags.comboEnabled,
                AutoRouteBillingAfterRegister = flags.routeToBilling,
                IsSlotRequired = flags.slotRequired
            });
        }
        // POST api/OpRegistration/add-services
        // Attach extra SERVICE/DRESSING charges to an ALREADY-REGISTERED op visit.
        // No token generated, no new op_registration row — pure billing add-on
        // against the existing op_id. Requires op_id; op_no optional cross-check.
        [HttpPost("add-services")]
        public async Task<IActionResult> AddServicesToOp([FromBody] AddServicesToOpRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            var res = await cls.AddServicesToOp(req, tenant);

            if (res.StartsWith("Success", StringComparison.OrdinalIgnoreCase))
            {
                var parts = res.Split('|');
                string GetVal(string prefix) =>
                    parts.FirstOrDefault(p => p.StartsWith(prefix + ":"))?.Substring(prefix.Length + 1) ?? "";

                return Ok(new
                {
                    Status = res.StartsWith("Success-Partial") ? "Partial" : "Success",
                    OpId = GetVal("OpId"),
                    OpNo = GetVal("OpNo"),
                    Items = GetVal("Items"),
                    RouteToBilling = GetVal("RouteToBilling") == "True",
                    DressingUnbilled = GetVal("DressingUnbilled") == "True",
                    AutoBilled = GetVal("AutoBilled") == "true",
                    BillNo = GetVal("BillNo"),
                    BillGuid = GetVal("BillGuid"),
                    Balance = GetVal("Balance"),
                    AutoBillError = GetVal("AutoBillError"),
                    Error = GetVal("Error")
                });
            }

            return Ok(new { Status = "Error", Message = res });
        }
        // GET api/OpRegistration/op-services?op_id=...&include_billed=true
        // Lists SERVICE / DRESSING charges attached to an op visit
        // (what add-services / combo-registration / service-registration created).
        [HttpGet("op-services")]
        [HttpGet("view-services")]
        [HttpGet("services")]
        public async Task<IActionResult> GetServicesByOpId(Guid op_id, bool include_billed = true)
        {
            var tenant = Request.Headers["tenant_code"].ToString();

            if (op_id == Guid.Empty)
                return BadRequest(new { message = "op_id is required" });

            var (status, data) = await cls.GetServicesByOpId(op_id, tenant, include_billed);

            if (status == "OP Registration not found")
                return NotFound(new { message = status });

            if (status != "Success")
                return BadRequest(new { message = status });

            return Ok(data);
        }

        // POST api/OpRegistration/add-doctors
        // Add 1 or multiple doctors for an existing OP visit (or custid),
        // generating doctor-wise tokens and pushing consultation charges to unbilled.
        [HttpPost("add-doctors")]
        public async Task<IActionResult> AddDoctorsToOp([FromBody] AddDoctorsToOpRequest req)
        {
            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest(new { message = "tenant_code header is required" });

            var (status, data) = await cls.AddDoctorsToOp(req, tenant);
            if (status != "Success")
                return BadRequest(new { Status = "Error", Message = status });

            return Ok(data);
        }

        // GET api/OpRegistration/by-customer?custid=1001&page=1&pagesize=20
        [HttpGet("by-customer")]
        public async Task<IActionResult> GetByCustomer(
            [FromQuery] decimal custid,
            [FromQuery] DateOnly? from_date = null,
            [FromQuery] DateOnly? to_date = null,
            [FromQuery] string? visit_status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pagesize = 20)
        {
            if (custid <= 0)
                return BadRequest(new { message = "Valid custid is required" });

            var tenant = Request.Headers["tenant_code"].ToString();
            if (string.IsNullOrWhiteSpace(tenant))
                return BadRequest(new { message = "tenant_code header is required" });

            page = Math.Max(page, 1);
            pagesize = Math.Clamp(pagesize, 1, 200);

            var (data, total) = await cls.GetOpRegistrationsByCustomer(
                custid, tenant, from_date, to_date, visit_status, page, pagesize);
            return Ok(new { total, page, pageSize = pagesize, data });
        }
    }
}
