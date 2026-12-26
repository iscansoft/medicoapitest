namespace medico_backend.Model

{

    public class StatementsModel

    {

        public int sampleid { get; set; }

        public DateTime date { get; set; }

        public string custcode { get; set; }

        public string patientname { get; set; }

        public string? mobile { get; set; }

        public string? referral { get; set; }

        public decimal? billedamount { get; set; }

        public string? netamount { get; set; }

        public string? paidamount { get; set; }

        public string? balanceamount { get; set; }

        public string? discountamount { get; set; }

    }



    public class StatementRequest

    {

        public IList<StatementsModel>? statements { get; set; }

        public byte[]? LogoImage { get; set; }

        //Company Details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? statementtype { get; set; }

    }



    public class SummaryModel

    {

        public DateTime date { get; set; }

        public long? billed { get; set; }

        public decimal? billedamount { get; set; }

        public decimal? paid { get; set; }

        public decimal? balance { get; set; }

        public decimal? discount { get; set; }

        public decimal? netamount { get; set; }

    }



    public class SummaryRequest

    {

        public IList<SummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        //Company Details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

        public string? summarytype { get; set; }

    }



    public class DueSummaryModel

    {

        public DateTime date { get; set; }

        public long? billed { get; set; }

        public decimal? billedamount { get; set; }

        public decimal? paid { get; set; }

        public decimal? balance { get; set; }

        public decimal? discount { get; set; }

        public decimal? netamount { get; set; }

    }



    public class DueSummaryRequest

    {

        public IList<DueSummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        //Company Details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class DiscountSummaryModel

    {

        public DateTime date { get; set; }

        public long? billed { get; set; }

        public decimal? billedamount { get; set; }

        public decimal? paid { get; set; }

        public decimal? balance { get; set; }

        public decimal? discount { get; set; }

        public decimal? netamount { get; set; }

    }



    public class DiscountSummaryRequest

    {

        public IList<DiscountSummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        //Company Details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class ReferralStatementModel

    {

        public DateTime date { get; set; }

        public string? referral { get; set; }

        public string? patientid { get; set; }

        public string? patientname { get; set; }

        public string? testname { get; set; }

        public decimal price { get; set; }

        public string? requestguid { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

        public string? mobile { get; set; }

        public string? custcode { get; set; }

    }



    public class ReferralStatementRequest

    {

        public IList<ReferralStatementModel>? statements { get; set; }

        public byte[]? LogoImage { get; set; }

        //Company Details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

    }



    public class GroupStatementModel

    {

        public DateTime date { get; set; }

        public string? groupname { get; set; }

        public string? patientid { get; set; }

        public string? patientname { get; set; }

        public string? testname { get; set; }

        public decimal price { get; set; }

        public string? requestguid { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

        public string? mobile { get; set; }

        public string? referral { get; set; }

        public string? custcode { get; set; }

    }



    public class GroupStatementRequest

    {

        public IList<GroupStatementModel>? statements { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

    }



    public class GroupSummaryModel

    {

        public string? groupname { get; set; }

        public long billed { get; set; }

        public decimal billedamount { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

    }



    public class GroupSummaryRequest

    {

        public IList<GroupSummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class TestStatementModel

    {

        public DateTime date { get; set; }

        public string? testname { get; set; }

        public string? patientid { get; set; }

        public string? patientname { get; set; }

        public decimal price { get; set; }

        public string? requestguid { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

        public string? mobile { get; set; }

        public string? referral { get; set; }

        public string? custcode { get; set; }

    }



    public class TestStatementRequest

    {

        public IList<TestStatementModel>? statements { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

    }



    public class TestSummaryModel

    {

        public string? testname { get; set; }

        public long billed { get; set; }

        public decimal billedamount { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

    }



    public class TestSummaryRequest

    {

        public IList<TestSummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class ReferralSummaryModel

    {

        public string? referral { get; set; }

        public long billed { get; set; }

        public decimal billedamount { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

    }



    public class ReferralSummaryRequest

    {

        public IList<ReferralSummaryModel>? summary { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class BillModel

    {

        public string TestName { get; set; }



        public decimal Amount { get; set; }

    }

    public class BillReceiptData

    {

        public string CustomerName { get; set; }



        public string InvoiceNo { get; set; }



        public decimal BillAmount { get; set; }



        public DateTime BillDate { get; set; }

    }



    public class CashBillModel

    {



        public string TenantId { get; set; }

        public byte[]? logo { get; set; }

        public byte[]? headerimage { get; set; }

        public byte[]? footerimage { get; set; }



        public bool isletterhead { get; set; } = false;

        // Header

        public string? LabName { get; set; }

        public string? BranchName { get; set; }

        public string? branchcode { get; set; }

        public string? branch_code { get; set; }

        public string? GSTNo { get; set; }

        public string? gst_no { get => GSTNo; set => GSTNo = value; }

        public string? druglicenseno { get; set; }

        public string? DrugLicenseNo { get => druglicenseno; set => druglicenseno = value; }

        public string? dl_no { get => druglicenseno; set => druglicenseno = value; }

        public string? warehousecode { get; set; }

        public string? warehousefield { get; set; }

        public string? GetBranchCode()
        {
            if (!string.IsNullOrWhiteSpace(branch_code)) return branch_code.Trim();
            if (!string.IsNullOrWhiteSpace(branchcode)) return branchcode.Trim();
            if (!string.IsNullOrWhiteSpace(BranchName) && (BranchName.Trim() == "82" || BranchName.Trim().Equals("82", StringComparison.OrdinalIgnoreCase))) return BranchName.Trim();
            return string.Empty;
        }

        public bool IsBranch82()
        {
            var code = GetBranchCode();
            if (code == "82" || code.Equals("82", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrWhiteSpace(BranchName) && (
                BranchName.Trim() == "82" ||
                BranchName.Contains("82") ||
                BranchName.Contains("main diagnostics", StringComparison.OrdinalIgnoreCase) ||
                BranchName.Contains("mani diagnostics", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        public bool IsManiMedicals()
        {
            if (IsBranch82()) return false;
            var bCode = GetBranchCode();
            if (!string.IsNullOrEmpty(bCode))
            {
                if (bCode == "36" || bCode.Contains("36") ||
                    bCode == "80" || bCode.Contains("80") ||
                    bCode.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                    bCode.Contains("mm", StringComparison.OrdinalIgnoreCase) ||
                    bCode.Contains("mani", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            var bName = BranchName?.Trim();
            if (!string.IsNullOrEmpty(bName))
            {
                if (bName.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                    bName.Contains("mm", StringComparison.OrdinalIgnoreCase) ||
                    bName.Contains("mani medicals", StringComparison.OrdinalIgnoreCase) ||
                    bName.Contains("mani", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            var lName = LabName?.Trim();
            if (!string.IsNullOrEmpty(lName))
            {
                if (lName.Contains("mani medicals", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            var whCode = warehousecode?.Trim();
            if (!string.IsNullOrEmpty(whCode))
            {
                if (whCode == "36" || whCode.Contains("36") ||
                    whCode.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                    whCode.Contains("mani", StringComparison.OrdinalIgnoreCase) ||
                    whCode.Equals("mani medicals", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            var whField = warehousefield?.Trim();
            if (!string.IsNullOrEmpty(whField))
            {
                if (whField == "36" || whField.Contains("36") ||
                    whField.Equals("mm", StringComparison.OrdinalIgnoreCase) ||
                    whField.Contains("mani", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public string? Address { get; set; }

        public string? MobileNo { get; set; }

        public string? ContactNo { get; set; }

        public string? Email { get; set; }

        public string? Website { get; set; }

        public string? HelplineNo { get; set; }



        // Bill Info

        public string BillNo { get; set; }

        public string? RequestSnoPrint { get; set; }

        public DateTime BillDate { get; set; }



        // Patient Info



        public string PatientId { get; set; }

        public string PatientName { get; set; }

        public string Age { get; set; }

        public DateTime? DateOfBirth { get; set; }

        public string Gender { get; set; }

        public string PatientAddress { get; set; }

        public string CusMobileNo { get; set; }

        public string CareOf { get; set; }

        public string DoctorName { get; set; }



        // Online Info

        public string OnlineCode { get; set; }

        public string Password { get; set; }



        // Footer

        public string CreatedBy { get; set; }

        public DateTime CreatedTime { get; set; }



        public decimal TotalAmount { get; set; }

        public decimal ReceivedAmount { get; set; }

        public decimal NetAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal BalanceAmount { get; set; }



        public string? billauthorizedby { get; set; }

        public byte[]? billauthorizesignature { get; set; }





        // Test Details

        public IList<CashBillItemModel> Items { get; set; } = new List<CashBillItemModel>();

    }



    public class CashBillItemModel

    {

        public int SNo { get; set; }



        public string TestName { get; set; }



        public decimal Amount { get; set; }



        public decimal? Unit { get; set; }



        public decimal? Rate { get; set; }



        public string? GroupName { get; set; }



        public IList<string>? SubParameters { get; set; }



        public int TCode { get; set; }

    }



    public class WorklistRequestModel

    {

        public IList<CashBillModel> Bills { get; set; } = new List<CashBillModel>();

        public string GroupBy { get; set; } = "Department"; // "Department" or "Patient"

        public string? DateRangeText { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? LabName { get; set; }

        public string? BranchName { get; set; }

        public string? Address { get; set; }

        public string? MobileNo { get; set; }

        public string? Email { get; set; }

    }

    public class CultureTestItemModel

    {

        public string Department { get; set; }

        public string ReportType { get; set; }

        public string TestName { get; set; }

        public string? Specimen { get; set; }

        public string ReportingMethod { get; set; }

        public string? GramStaining { get; set; }

        public string? PusCells { get; set; }

        public string Interpretation { get; set; }



        public string Diagnosis { get; set; } = "";

        public IList<OrganismModel> Organisms { get; set; } = new List<OrganismModel>();

    }



    public class AntibioticSensitivityModel

    {

        public string? AntibioticName { get; set; }

        public string? Disk { get; set; }

        public string? Result { get; set; }

        public string? MIC { get; set; }

    }



    public class OrganismModel

    {

        public string? OrganismName { get; set; }

        public string? ColonyCount { get; set; }

        public string? Comments { get; set; }

        public IList<AntibioticSensitivityModel>? Antibiotics { get; set; } = new List<AntibioticSensitivityModel>();

    }



    public class CultureReportDto

    {

        public string TenantId { get; set; }



        // Branding Byte Data

        public byte[]? logo { get; set; }

        public byte[]? headerimage { get; set; }

        public byte[]? footerimage { get; set; }

        public bool isletterhead { get; set; } = false;



        // Patient & Report Header Info

        public string SID { get; set; }

        public string PatId { get; set; }

        public string PatientName { get; set; }

        public string Age { get; set; }

        public DateTime? DateOfBirth { get; set; }

        public string Gender { get; set; }

        public string? DoctorName { get; set; }

        public string RefBy { get; set; }

        public string? LabName { get; set; }

        public string? BranchName { get; set; }

        public string? Address { get; set; }

        public string? MobileNo { get; set; }

        public string? Email { get; set; }



        // Dates

        // Change these three from DateTime to DateTime?

        public DateTime CollectedOn { get; set; }

        public DateTime ReceivedOn { get; set; }

        public DateTime ReportedOn { get; set; }



        // Barcode Value

        public string Barcode { get; set; }



        // Dynamic Flat Properties for Single-Test Backward Compatibility

        public string? Department { get; set; }

        public string? ReportType { get; set; }

        public string? TestName { get; set; }

        public string? Specimen { get; set; }

        public string? ReportingMethod { get; set; }

        public string? GramStaining { get; set; }

        public string? PusCells { get; set; }

        public string? Interpretation { get; set; }

        // Structured multi-organism / dynamic antibiotic properties

        public string? Diagnosis { get; set; }

        public IList<OrganismModel>? Organisms { get; set; } = new List<OrganismModel>();



        // List of multiple tests

        public IList<CultureTestItemModel>? Tests { get; set; } = new List<CultureTestItemModel>();

        // Doctor / Signature Info

        public byte[]? SignatureImage { get; set; }

        public string? SignatureDoctorName { get; set; }

        public string? SignatureDoctorDesignation { get; set; }

        public string? paper_size { get; set; } = "A4";

        public string? orientation { get; set; } = "Portrait";

    }



    public class RoutineReportModel

    {

        public string TenantId { get; set; }

        public int RequestSno { get; set; }

        public byte[] RequestBarCode { get; set; }

        public DateTime RequestDateTime { get; set; }

        public DateTime RequestedDateTime { get; set; }



        public string Name { get; set; }

        public string Gender { get; set; }

        public string DateofBirth { get; set; }

        public int AgeYears { get; set; }

        public int AgeMonths { get; set; }

        public int AgeDays { get; set; }

        public string Address { get; set; }

        public string MobileNo { get; set; }



        public Double RequestAmount { get; set; }



        public string Description { get; set; }

        public string CustCode { get; set; }

        public string Sample { get; set; }

        public string TestName { get; set; }

        public string GroupName { get; set; }



        public string Doctor { get; set; }

        public string Initial { get; set; }

        public string NameTitle { get; set; }

        public string Reference { get; set; }

        public string DoctorCode { get; set; }



        public string EnteredResult { get; set; }

        public string Reporting { get; set; }



        public string CityName { get; set; }

        public string AreaPinCode { get; set; }



        public string RequestGUID { get; set; }



        public int TestSno { get; set; }



        public string Col2 { get; set; }

        public string Units { get; set; }



        public int ResultSno { get; set; }



        public byte[]? CustomerImage { get; set; }

        public byte[]? SignatureImage { get; set; }



        public string ResultGUID { get; set; }



        public string ValueType { get; set; }

        public int TCode { get; set; }



        public DateTime? ResultDateTime { get; set; }



        public string ResultType { get; set; }



        public bool PrintInSeparatePage { get; set; }



        public int TestOrderNo { get; set; }

        public int GroupOrderNo { get; set; }



        public string RoomNo { get; set; }

        public string? OPID { get; set; }

        public string? IPID { get; set; }

        public string HospitalID { get; set; }



        public string Email { get; set; }

        public string AreaName { get; set; }

        public string AlteredBHCode { get; set; }



        public DateTime? CollectedDateTime { get; set; }



        public string OnlineCode { get; set; }

        public string ResultValueType { get; set; }



        public string DefaultValue { get; set; }

        public bool SimpleNormalValues { get; set; }

        public bool DetailedNormalValues { get; set; }



        public string RangeType { get; set; }



        public Double FromNormalValue { get; set; }

        public Double ToNormalValue { get; set; }



        public string ConclusionForHigher { get; set; }

        public string ConclusionForLower { get; set; }

        public string? ConclusionForFixedText { get; set; } = "";

        public bool PrintFixedTextConclusionInReport { get; set; }



        public bool ShowAgedBased { get; set; }

        public bool ShowAlertOnHigherLower { get; set; }



        public string FooterMessage { get; set; }



        public string TRPUName { get; set; }



        public string FixedValues { get; set; }



        public int DecimalPlaces { get; set; }



        public string ReportingMethod { get; set; }



        public Guid TestResultID { get; set; }



        public string RequestSnoPrint { get; set; }



        public bool PrintResultOnly { get; set; }



        public bool ResultNormal { get; set; }

        public bool ResultHigh { get; set; }

        public bool ResultLow { get; set; }



        public bool IsInvestigationPartial { get; set; }



        public string ResultSample { get; set; }



        public string DoctorFullName { get; set; }

        public int DCode { get; set; }



        public string FrontHospitalID { get; set; }

        public string FrontHospitalPatientID { get; set; }



        public bool IsAuthorized1 { get; set; }



        public string DoctorTitle { get; set; }

        public string SecondDoctorName { get; set; }

        public int SecondDCode { get; set; }



        public byte[]? DefaultAuthorizeImage { get; set; }

        public string DefaultAuthorizeName { get; set; }

        public string DefaultAuthorizeDesignation { get; set; }



        public string NormalValues { get; set; }



        public int RowNum { get; set; }

        public int MCCode { get; set; }





    }

    public class AuthorizedUser

    {

        public string? SignatureMode { get; set; } = "fixed";

        public bool? Auth1Show { get; set; } = true;

        public byte[] EnteredSign { get; set; }

        public string EnteredBy { get; set; }

        public string EnteredByDesignation { get; set; }



        public bool? Auth2Show { get; set; } = true;

        public byte[] AuthorizedSign { get; set; }

        public string AuthorizedBy { get; set; }

        public string AuthorizedByDesignation { get; set; }



        public bool? Auth3Show { get; set; } = true;

        public byte[] AuthorizedSign2 { get; set; }

        public string AuthorizedBy2 { get; set; }

        public string AuthorizedByDesignation2 { get; set; }

    }

    public class RoutineLabReport

    {

        public IList<RoutineReportModel> rrm { get; set; }

        public IList<AuthorizedUser> auth { get; set; }

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public bool? report_qr { get; set; } = true;

        public bool? sample_collection { get; set; } = true;

        public bool? ref_by { get; set; }

        public bool? critical_value_indication { get; set; } = true;

        public double? iscan_margin_top { get; set; } = 0;

        public double? iscan_margin_bottom { get; set; } = 0;

        public double? iscan_margin_left { get; set; } = 0;

        public double? iscan_margin_right { get; set; } = 0;

        public bool? ls_signature_on_end { get; set; } = false;

        public bool? ls_signature_on_each_page { get; set; } = true;

        public bool? show_name_age_single_row { get; set; } = false;

        public bool? result_row_align_top { get; set; } = false;

        public bool? show_bill_datetime_in_report { get; set; } = false;

        public bool? test_continue_dont_break { get; set; } = false;

        public bool? patient_details_boxing { get; set; } = false;

        public string? paper_size { get; set; } = "A4";

        public string? orientation { get; set; } = "Portrait";

        public string? TenantId { get; set; }

        public string? tenant_code { get; set; }

    }

    public class RoutineReportRequest

    {

        public IList<RoutineReportModel> results { get; set; }

        // Header & Footer branding

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

    }



    public class ReceiptPdfModel

    {

        public string? ReceiptNo { get; set; }

        public DateTime ReceiptDate { get; set; }



        public int? dcode { get; set; }



        public string? ReferralName { get; set; }

        public string? MobileNo { get; set; }

        public string? Address { get; set; }



        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }



        //public string? BillNo { get; set; }



        public int? Totalbills { get; set; }



        public decimal TotalAmount { get; set; }

        public decimal PaidAmount { get; set; }

        public decimal BalanceAmount { get; set; }



        public string? PaymentMode { get; set; }



        public int TotalBillsCount { get; set; }

        public int PaidBillsCount { get; set; }

        public int PendingBillsCount { get; set; }

    }



    public class ReceiptRequest

    {

        public ReceiptPdfModel? ReceiptData { get; set; }



        public byte[]? LogoImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public string? TenantId { get; set; }

    }



    public class PatientReceiptPdfModel

    {

        public string? ReceiptNo { get; set; }

        public DateTime ReceiptDate { get; set; }



        public string? PatientId { get; set; }

        public string? PatientName { get; set; }

        public string? Age { get; set; }

        public string? Gender { get; set; }

        public string? MobileNo { get; set; }

        public string? Address { get; set; }



        public string? ReferralName { get; set; }



        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }



        public decimal TotalAmount { get; set; }

        public decimal PaidAmount { get; set; }

        public decimal BalanceAmount { get; set; }



        public string? PaymentMode { get; set; }

        public string? ReceiptType { get; set; }

        public string? Remarks { get; set; }

    }



    public class PatientReceiptRequest

    {

        public PatientReceiptPdfModel? ReceiptData { get; set; }

        public byte[]? LogoImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public string? TenantId { get; set; }

    }







    // Lab Result TNV,DNV AND CF



    public class LabReportDNV

    {

        public Guid trdnid { get; set; }

        public Guid? testresultid { get; set; }

        public int? sno { get; set; }

        public int? agefrom { get; set; }

        public string? agefromtype { get; set; }

        public int? ageto { get; set; }

        public string? agetotype { get; set; }

        public string? sex { get; set; }

        public string? rangetype { get; set; }

        public double? rangefrom { get; set; }

        public double? rangeto { get; set; }

        public Guid? specialconditioncode { get; set; }

        public string? agerangetype { get; set; }

        public int? mccode { get; set; }

        public int? performedcount { get; set; }

        public int? scode { get; set; }

        public string? tenant_code { get; set; }

    }



    public class LabReportTNV

    {

        public Guid trtid { get; set; }

        public Guid? testresultid { get; set; }

        public string? sex { get; set; }

        public string? normalvalue { get; set; }

        public int? mccode { get; set; }

        public int? performedcount { get; set; }

        public int? scode { get; set; }

        public string? tenant_code { get; set; }

    }



    public class LabReportCF

    {

        public Guid trcfid { get; set; }

        public Guid? testresultid { get; set; }

        public string? sex { get; set; }

        public string? calculatedformula { get; set; }

        public int? mccode { get; set; }

        public int? performedcount { get; set; }

        public int? scode { get; set; }

        public string? tenant_code { get; set; }

    }



    public class PayModeHeader

    {

        public int pmcode { get; set; }

        public string name { get; set; } = string.Empty;

    }



    public class PayModeAmountModel

    {

        public int pmcode { get; set; }

        public decimal amount { get; set; }

    }



    public class PayModeStatementModel

    {

        public string sampleid { get; set; } = string.Empty;

        public DateTime date { get; set; }

        public string custcode { get; set; } = string.Empty;

        public string patientname { get; set; } = string.Empty;

        public string? mobile { get; set; }

        public string? referral { get; set; }

        public decimal billedamount { get; set; }

        public decimal discountamount { get; set; }

        public decimal netamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

        public int pmc1 { get; set; }

        public decimal pmc1_amount { get; set; }

        public int pmc2 { get; set; }

        public decimal pmc2_amount { get; set; }

        public int pmc3 { get; set; }

        public decimal pmc3_amount { get; set; }

    }



    public class PayModeStatementRequest

    {

        public IList<PayModeStatementModel>? statements { get; set; }

        public IList<PayModeHeader>? paymodes { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

    }



    public class PayModeSummaryModel

    {

        public DateTime date { get; set; }

        public long? billed { get; set; }

        public decimal? billedamount { get; set; }

        public decimal? paidamount { get; set; }

        public decimal? balanceamount { get; set; }

        public decimal? discountamount { get; set; }

        public decimal? netamount { get; set; }

        public List<PayModeAmountModel> paymode_amounts { get; set; } = new();

    }



    public class PayModeSummaryRequest

    {

        public IList<PayModeSummaryModel>? summary { get; set; }

        public IList<PayModeHeader>? paymodes { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? periodtype { get; set; }

    }



    public class Tenant

    {

        public string legal_name { get; set; }

        public string address_line1 { get; set; }

        public string contact_number { get; set; }

        public string contact_email { get; set; }

        public string? host_url { get; set; }

    }



    // ========================================================================

    // CONSOLIDATED BILL MODELS

    // ========================================================================



    public class ConsolidatedBillApiRequest

    {

        public string RequestGuid { get; set; }

        public bool IncludeMedicines { get; set; }

    }



    public class ConsolidatedBillApiResponse

    {

        public ConsolidatedBillData? BillData { get; set; }

        public bool Success { get; set; }

        public string? Message { get; set; }

    }



    public class ConsolidatedBillData

    {

        // Header Info

        public string? LabName { get; set; }

        public string? BranchName { get; set; }

        public string? Address { get; set; }

        public string? MobileNo { get; set; }

        public string? ContactNo { get; set; }

        public string? Email { get; set; }

        public string? Website { get; set; }

        public string? HelplineNo { get; set; }

        public string? RegNo { get; set; }

        public string? Timings { get; set; }

        public string? ClosedDay { get; set; }



        // Bill Info

        public string? BillNo { get; set; }

        public string? RequestGuid { get; set; }

        public DateTime? BillDate { get; set; }



        // Patient & Admission Info

        public string? PatientUid { get; set; }

        public string? PatientName { get; set; }

        public string? PatientId { get; set; }

        public string? Age { get; set; }

        public string? Gender { get; set; }

        public string? PatientAddress { get; set; }

        public string? CusMobileNo { get; set; }

        public string? CareOf { get; set; }

        public string? DoctorName { get; set; }

        public string? AdmissionNo { get; set; }

        public DateTime? AdmissionDate { get; set; }

        public DateTime? DischargeDate { get; set; }

        public string? BedNo { get; set; }



        // Bill Format: "SUMMARY", "DETAILED", "BOTH"
        public string? BillFormat { get; set; } = "BOTH";

        // Summary Section for Sample Report UI

        public List<ConsolidatedBillSummaryItem> BillSummary { get; set; } = new List<ConsolidatedBillSummaryItem>();



        // Categories (Legacy & Detailed Breakup)

        public ConsolidatedBillCategory? LabBills { get; set; }

        public ConsolidatedBillCategory? Consultation { get; set; }

        public ConsolidatedBillCategory? NurseCharges { get; set; }

        public ConsolidatedBillCategory? BedCharges { get; set; }

        public ConsolidatedBillCategory? Medicines { get; set; }

        public List<ConsolidatedBillCategory> DetailedBreakup { get; set; } = new List<ConsolidatedBillCategory>();

        public List<ConsolidatedBillAdvanceRow> Advances { get; set; } = new List<ConsolidatedBillAdvanceRow>();



        // Totals

        public decimal? TotalAmount { get; set; }

        public decimal? TotalBillAmount { get; set; }

        public decimal? AmountPayable { get; set; }

        public decimal? AmountPaid { get; set; }

        public decimal? ReceivedAmount { get; set; }

        public decimal? DiscountAmount { get; set; }

        public decimal? NetAmount { get; set; }

        public decimal? BalanceAmount { get; set; }

        public string? AmountInWords { get; set; }



        // Footer

        public string? CreatedBy { get; set; }

        public DateTime? CreatedTime { get; set; }

        public string? billauthorizedby { get; set; }

        public byte[]? billauthorizesignature { get; set; }

    }



    public class ConsolidatedBillSummaryItem

    {

        public string? PrimaryCode { get; set; }

        public string? Particulars { get; set; }

        public decimal? Amount { get; set; }

    }



    public class ConsolidatedBillAdvanceRow

    {

        public string? ReceiptNo { get; set; }

        public DateTime? Date { get; set; }

        public string? PaymentMode { get; set; }

        public string? Particulars { get; set; }

        public decimal DepositAmount { get; set; }

        public decimal AdjustedAmount { get; set; }

        public decimal RefundAmount { get; set; }

        public decimal BalanceAmount { get; set; }



        public string? Type { get; set; } // DEPOSIT, USED, REFUND

        public decimal Amount { get; set; }

        public string? Description { get; set; }

    }



    public class ConsolidatedBillCategory

    {

        public string? CategoryCode { get; set; }

        public string? CategoryName { get; set; }

        public List<ConsolidatedBillItem> Items { get; set; } = new List<ConsolidatedBillItem>();

        public decimal? SubTotal { get; set; }

    }



    public class ConsolidatedBillItem

    {

        public int SNo { get; set; }

        public string? Code { get; set; } = "NA";

        public string? ItemName { get; set; }

        public string? Particulars { get; set; }

        public string? Description { get; set; }

        public decimal? Quantity { get; set; }

        public decimal? Units { get; set; }

        public decimal? Rate { get; set; }

        public decimal? UnitPrice { get; set; }

        public decimal? Amount { get; set; }

        public DateTime? ServiceDate { get; set; }

        public DateTime? DateTime { get; set; }

    }



    public class ConsolidatedBillRequest

    {

        public string? RequestGuid { get; set; }

        public string? TenantId { get; set; }

        public bool IncludeMedicines { get; set; } = false;

        public bool isletterhead { get; set; } = false;

        public byte[]? logo { get; set; }

        public byte[]? headerimage { get; set; }

        public byte[]? footerimage { get; set; }

        public bool? show_header_footer_image { get; set; } = true;

        public string? bill_paper_size { get; set; } = "A4";

        public string? ip_consolidated_bill_format { get; set; } = "BOTH";

        public string? ViewType { get; set; } = "BOTH";

        public string? billformat { get; set; }

        public ConsolidatedBillData? BillData { get; set; }

    }



    public class RawReportHeader

    {

        public string? BillNo { get; set; }

        public string? RequestGuid { get; set; }

        public DateTime? BillDate { get; set; }

        public string? PatientName { get; set; }

        public string? PatientId { get; set; }

        public string? Age { get; set; }

        public string? Gender { get; set; }

        public string? PatientAddress { get; set; }

        public string? CusMobileNo { get; set; }

        public string? CareOf { get; set; }

        public string? DoctorName { get; set; }

        public string? AdmissionNo { get; set; }

        public DateTime? AdmissionDate { get; set; }

        public DateTime? DischargeDate { get; set; }

        public string? BedNo { get; set; }

        public decimal? TotalAmount { get; set; }

        public decimal? DiscountAmount { get; set; }

        public decimal? NetAmount { get; set; }

        public decimal? ReceivedAmount { get; set; }

        public decimal? BalanceAmount { get; set; }

        public string? CreatedBy { get; set; }

        public DateTime? CreatedTime { get; set; }

        public string? TenantCode { get; set; }

        public int? BhCode { get; set; }

        public decimal? CustId { get; set; }

        public string? IpId { get; set; }

        public string? OutpatientId { get; set; }

    }



    public class RawReportRow

    {

        public string? ResultImagePath { get; set; }

        public string TenantId { get; set; } = "";

        public int RequestSno { get; set; }

        public DateTime RequestDateTime { get; set; }

        public DateTime RequestedDateTime { get; set; }

        public string Name { get; set; } = "";

        public string Gender { get; set; } = "";

        public string DateofBirth { get; set; } = "";

        public int AgeYears { get; set; }

        public int AgeMonths { get; set; }

        public int AgeDays { get; set; }

        public string Address { get; set; } = "";

        public string MobileNo { get; set; } = "";

        public double RequestAmount { get; set; }

        public string Description { get; set; } = "";

        public string CustCode { get; set; } = "";

        public string Sample { get; set; } = "";

        public string TestName { get; set; } = "";

        public string GroupName { get; set; } = "";

        public string Doctor { get; set; } = "";

        public string Initial { get; set; } = "";

        public string NameTitle { get; set; } = "";

        public string Reference { get; set; } = "";

        public string DoctorCode { get; set; } = "";

        public string EnteredResult { get; set; } = "";

        public string Reporting { get; set; } = "";

        public string CityName { get; set; } = "";

        public string AreaPinCode { get; set; } = "";

        public string AreaName { get; set; } = "";

        public string RequestGUID { get; set; } = "";

        public int TestSno { get; set; }

        public string Col2 { get; set; } = "";

        public string Units { get; set; } = "";

        public int ResultSno { get; set; }

        public string ResultGUID { get; set; } = "";

        public string ValueType { get; set; } = "";

        public int TCode { get; set; }

        public DateTime? ResultDateTime { get; set; }

        public string ResultType { get; set; } = "";

        public bool PrintInSeparatePage { get; set; }

        public int TestOrderNo { get; set; }

        public int GroupOrderNo { get; set; }

        public string RoomNo { get; set; } = "";

        public string? OPID { get; set; } = "";

        public string? IPID { get; set; } = "";

        public string HospitalID { get; set; } = "";

        public string Email { get; set; } = "";

        public string AlteredBHCode { get; set; } = "";

        public DateTime? CollectedDateTime { get; set; }

        public string OnlineCode { get; set; } = "";

        public string ResultValueType { get; set; } = "";

        public string DefaultValue { get; set; } = "";

        public bool SimpleNormalValues { get; set; }

        public bool DetailedNormalValues { get; set; }

        public string RangeType { get; set; } = "";

        public double FromNormalValue { get; set; }

        public double ToNormalValue { get; set; }

        public string ConclusionForHigher { get; set; } = "";

        public string ConclusionForLower { get; set; } = "";

        public string ConclusionForFixedText { get; set; } = "";

        public bool PrintFixedTextConclusionInReport { get; set; }

        public bool ShowAgedBased { get; set; }

        public bool ShowAlertOnHigherLower { get; set; }

        public string FooterMessage { get; set; } = "";

        public string TRPUName { get; set; } = "";

        public string FixedValues { get; set; } = "";

        public int DecimalPlaces { get; set; }

        public string ReportingMethod { get; set; } = "";

        public Guid TestResultID { get; set; }

        public string RequestSnoPrint { get; set; } = "";

        public bool PrintResultOnly { get; set; }

        public bool ResultNormal { get; set; }

        public bool ResultHigh { get; set; }

        public bool ResultLow { get; set; }

        public bool IsInvestigationPartial { get; set; }

        public string ResultSample { get; set; } = "";

        public string DoctorFullName { get; set; } = "";

        public int DCode { get; set; }

        public string FrontHospitalID { get; set; } = "";

        public string FrontHospitalPatientID { get; set; } = "";

        public bool IsAuthorized1 { get; set; }

        public bool IsAuthorized2 { get; set; }

        public string DoctorTitle { get; set; } = "";

        public string SecondDoctorName { get; set; } = "";

        public int SecondDCode { get; set; }

        public string DefaultAuthorizeName { get; set; } = "";

        public string DefaultAuthorizeDesignation { get; set; } = "";

        public string NormalValues { get; set; } = "";

        public int RowNum { get; set; }

        public int MCCode { get; set; }



        public string RequestBarCode { get; set; }

        public string? CustomerImage { get; set; }

        public string? SignatureImage { get; set; }

        public string? DefaultAuthorizeImage { get; set; }

    }



    public class RawAuthUser

    {

        public string EnteredBy { get; set; } = "";

        public string EnteredByDesignation { get; set; } = "";

        public string AuthorizedBy { get; set; } = "";

        public string AuthorizedByDesignation { get; set; } = "";

        public string AuthorizedBy2 { get; set; } = "";

        public string AuthorizedByDesignation2 { get; set; } = "";



        public string? EnteredSign { get; set; }

        public string? AuthorizedSign { get; set; }

        public string? AuthorizedSign2 { get; set; }

    }



    public class CasesheetReportRequest

    {

        public CasesheetReportPdfModel? CasesheetData { get; set; }

        public byte[]? LogoImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public bool show_header_footer_image { get; set; } = true;

        public string? TenantId { get; set; }

    }



    public class CasesheetReportPdfModel

    {

        public string? ReportHeader { get; set; } // "OUT PATIENT CASE SHEET" or "IN PATIENT CASE SHEET"

        public string? VisitNo { get; set; } // OP No or IP No

        public DateTime? VisitDate { get; set; } // Visit date or Admission date
        public DateTime? CaseSheetVisitDate { get; set; }

        public string? BedNo { get; set; } // For IP

        public string? WardNo { get; set; } // For IP



        // Patient demographics

        public string? PatientId { get; set; }

        public string? PatientName { get; set; }

        public string? Age { get; set; }

        public string? Gender { get; set; }

        public int ageyears { get; set; }

        public int agemonths { get; set; }

        public int agedays { get; set; }

        public string? MobileNo { get; set; }

        public string? Address { get; set; }



        // Doctor

        public string? DoctorName { get; set; }
        public string? Doctor { get; set; }
        public string? Consultant { get; set; }
        public string? Street { get; set; }
        public string? AreaName { get; set; }
        public string? Area { get; set; }
        public string? City { get; set; }
        public string? Pincode { get; set; }
        public string? PatientAddress { get; set; }



        // Clinical notes

        public string? ChiefComplaint { get; set; }

        public string? Symptoms { get; set; }

        public string? Examination { get; set; }

        public string? Advise { get; set; }

        public string? Notes { get; set; }

        public DateTime? FollowupDate { get; set; }

        public string? FollowupNotes { get; set; }



        // Structured lists

        public List<CasesheetSymptomItemDto> SymptomsList { get; set; } = new();

        public List<CasesheetDiagnosisItemDto> DiagnosisList { get; set; } = new();

        public List<CasesheetPrescriptionItemDto> PrescriptionList { get; set; } = new();

        public List<CasesheetInvestigationItemDto> InvestigationList { get; set; } = new();



        // Branch/Company details

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }



        public Guid? sheet_id { get; set; }

        public Guid? op_id { get; set; }

        public Guid? ip_id { get; set; }

        public decimal custid { get; set; }

        public int? dcode { get; set; }



        // Vitals

        public decimal? height_cm { get; set; }

        public decimal? weight_kg { get; set; }

        public decimal? bmi { get; set; }

        public decimal? temperature_f { get; set; }

        public int? pulse_rate { get; set; }

        public int? respiratory_rate { get; set; }

        public int? bp_systolic { get; set; }

        public int? bp_diastolic { get; set; }

        public decimal? spo2 { get; set; }

        public decimal? sugar_level { get; set; }

        public int? pain_scale { get; set; }

        public decimal? waist_cm { get; set; }

        public decimal? hip_cm { get; set; }

        public string? pedal_oedema { get; set; }

        public string? jvp { get; set; }

        public string? cvs { get; set; }

        public string? rs { get; set; }

        public string? cns { get; set; }

        public string? abdomen { get; set; }

        public string? cardiac_monitor { get; set; }

        public string? cd_echo { get; set; }

        public string? blood_chemistry { get; set; }

        public string? allergy_notes { get; set; }

        public decimal? hba1c { get; set; }

        public string? ecg_notes { get; set; }

        public decimal? head_circumference_cm { get; set; }



        // Prescription & Investigation Remarks

        public string? topremarks { get; set; }

        public string? bottonremarks { get; set; }

        public string? InvestigationNotes { get; set; }

        public bool? IsInvestigationUrgent { get; set; }

        // Prescription specifics
        public string? PrNo { get; set; }
        public string? PrescriptionNo { get; set; }
        public string? bp { get; set; }
        public string? pulse { get; set; }
        public string? temp { get; set; }
        public string? height { get; set; }
        public string? weight { get; set; }

        public List<CasesheetCustomVitalDto> CustomVitalsList { get; set; } = new();

    }

    public class CasesheetCustomVitalDto
    {
        public string FieldName { get; set; } = "";
        public string Value { get; set; } = "";
        public bool IsAbnormal { get; set; }
    }



    public class CasesheetSymptomItemDto

    {

        public int Sno { get; set; }

        public string SymptomText { get; set; } = "";

        public string? Duration { get; set; }

        public string? Severity { get; set; }

        public string? Notes { get; set; }

    }



    public class CasesheetDiagnosisItemDto

    {

        public int Sno { get; set; }

        public string? IcdCode { get; set; }

        public string? IcdDescription { get; set; }

        public string? DiagnosisText { get; set; }

        public string? DiagnosisType { get; set; }

        public string? ConditionType { get; set; }

        public string? Severity { get; set; }

        public string Status { get; set; } = "ACTIVE";

    }



    public class DoctorPrescriptionReportApiRequest : CasesheetReportRequest
    {
        public Guid? pr_id { get; set; }
        public string? pr_code { get; set; }
        public Guid? sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal? custid { get; set; }
        public string? format { get; set; }
        public string? tenantcode { get; set; }
        public string? tenant_code { get; set; }
    }

    public class DoctorPrescriptionRequest : CasesheetReportRequest { }

    public class CasesheetPrescriptionItemDto

    {

        public int Sno { get; set; }

        public string DrugName { get; set; } = "";

        public string? GenericName { get; set; }

        public string? Composition { get; set; }

        public string? MedicineName { get; set; }

        public string? Category { get; set; }

        public string Morning { get; set; } = "0";

        public string Afternoon { get; set; } = "0";

        public string Evening { get; set; } = "0";

        public string Night { get; set; } = "0";

        public decimal? MorningDose { get; set; }

        public decimal? AfternoonDose { get; set; }

        public decimal? EveningDose { get; set; }

        public decimal? NightDose { get; set; }

        public string? Dosage { get; set; }

        public string? Time { get; set; }

        public string? Frequency { get; set; }
        public string? frequency { get => Frequency; set => Frequency = value; }

        public string? DoseUnit { get; set; }
        public string? dose_unit { get => DoseUnit; set => DoseUnit = value; }

        public bool BeforeFood { get; set; }

        public bool AfterFood { get; set; }

        public int? Days { get; set; }

        public decimal? Qty { get; set; }

        public string? Route { get; set; }

        public string? Notes { get; set; }

    }



    public class CasesheetInvestigationItemDto

    {

        public int Sno { get; set; }

        public string TestName { get; set; } = "";

        public string? TestCategory { get; set; }

        public decimal Quantity { get; set; }

    }



    public class DailyBillReportModel

    {

        public DateTime date { get; set; }

        public string custcode { get; set; }

        public string patientname { get; set; }

        public string? referral { get; set; }

        public string? testnames { get; set; }

        public decimal totalamount { get; set; }

        public decimal paidamount { get; set; }

        public decimal balanceamount { get; set; }

        public string? token_no { get; set; }



        // Category-wise OP amounts

        public decimal token_amount { get; set; }

        public decimal consultation_amount { get; set; }

        public decimal dressing_amount { get; set; }

        public decimal service_amount { get; set; }

        public decimal observation_amount { get; set; }

        public decimal other_amount { get; set; }

    }



    public class DailyBillReportRequest

    {

        public IList<DailyBillReportModel>? statements { get; set; }

        public byte[]? LogoImage { get; set; }

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime? fromdate { get; set; }

        public DateTime? todate { get; set; }

        public string? reportTitle { get; set; }

    }



    public class OpAndIpPatientDto

    {

        public string Type { get; set; } = ""; // "OP" or "IP"

        public string RequestGuid { get; set; } = "";

        public string Id { get; set; } = ""; // op_no or ip_no

        public decimal CustId { get; set; }

        public string PatientCode { get; set; } = ""; // custcode

        public string PatientName { get; set; } = "";

        public string Age { get; set; } = "";

        public string Gender { get; set; } = "";

        public string MobileNo { get; set; } = "";

        public string DoctorName { get; set; } = "";

        public DateTime VisitDate { get; set; } // Visit date or Admit date

        public DateTime? DischargeDate { get; set; }

        public string BedNo { get; set; } = "";

    }



    public class PharmacyBillResponse

    {

        public SalesMasterModel BillDetails { get; set; } = new();

        public List<SalesDetailModel> Items { get; set; } = new();

        public string? HeaderImagePath { get; set; }

        public string? FooterImagePath { get; set; }

        public bool ShowHeaderFooter { get; set; }



        // Company info

        public string? LabName { get; set; }

        public string? BranchName { get; set; }

        public string? Address { get; set; }

        public string? MobileNo { get; set; }

        public string? Email { get; set; }

        public string? GSTNo { get; set; }

        public string? druglicenseno { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? DrugLicenseNo { get => druglicenseno; set => druglicenseno = value; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? dl_no { get => druglicenseno; set => druglicenseno = value; }

        public byte[]? logo { get; set; }

        public bool isletterhead { get; set; }



        // Footer signature

        public string? billauthorizedby { get; set; }

        public byte[]? billauthorizesignature { get; set; }



        // Layout

        public string? Orientation { get; set; } = "portrait"; // "portrait" or "landscape"

    }



    public class SalesMasterModel

    {

        public long salescode { get; set; }

        public string? billno { get; set; }

        public DateTime billdate { get; set; }

        public string? invoiceno { get; set; }

        public DateTime? invoicedate { get; set; }

        public long? customercode { get; set; }

        public decimal? grossamount { get; set; }

        public decimal? discountamount { get; set; }

        public decimal? taxamount { get; set; }

        public decimal? netamount { get; set; }

        public string? paymentmode { get; set; }

        public string? paymentstatus { get; set; }

        public string? currencycode { get; set; }

        public bool? isactive { get; set; }

        public bool? deleted { get; set; }

        public string? remarks { get; set; }

        public DateTime? createddate { get; set; }

        public DateTime? modifieddate { get; set; }

        public long? usercode { get; set; }

        public string? tenantcode { get; set; }

        public string? branchcode { get; set; }

        public string? companycode { get; set; }

        public long? ordercode { get; set; }

        public string? salestype { get; set; }

        public string? warehousecode { get; set; }

        public string? warehousefield { get; set; }

        public string? gst_no { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? GSTNo { get => gst_no; set => gst_no = value; }

        public string? druglicenseno { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? DrugLicenseNo { get => druglicenseno; set => druglicenseno = value; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? dl_no { get => druglicenseno; set => druglicenseno = value; }

        public string? patientid { get; set; }

        public string? patientname { get; set; }

        public string? address { get; set; }

        public string? mobileno { get; set; }

        public string? consultant { get; set; }

        public int? bh_code { get; set; }

    }



    public class SalesDetailModel

    {

        public long salesdetailcode { get; set; }

        public long salescode { get; set; }

        public long itemcode { get; set; }

        public decimal? quantity { get; set; }

        public decimal? freequantity { get; set; }

        public long? uomcode { get; set; }

        public decimal? rate { get; set; }

        public decimal? discountpercentage { get; set; }

        public decimal? discountamount { get; set; }

        public decimal? taxpercentage { get; set; }

        public decimal? taxamount { get; set; }

        public decimal? amount { get; set; }

        public decimal? totalamount { get; set; }

        public string? batchno { get; set; }

        public DateTime? manufacturingdate { get; set; }

        public DateTime? expirydate { get; set; }

        public long? warehousecode { get; set; }

        public string? tenantcode { get; set; }

        public decimal? soldqty { get; set; }

        public decimal returnedqty { get; set; }



        // Joined field from item master

        public string? itemname { get; set; }

        public string? hsncode { get; set; }

    }



    // CONSOLIDATED LISTS REPORT MODELS (IP, OP & LAB)

    public class ConsolidatedListRowDto

    {

        public string Type { get; set; } = "OP"; // "IP", "OP", "LAB"

        public string RequestGuid { get; set; } = "";

        public string Id { get; set; } = ""; // Visit / Admission / Bill No

        public decimal CustId { get; set; }

        public string PatientCode { get; set; } = "";

        public string PatientName { get; set; } = "";

        public string Age { get; set; } = "";

        public string Gender { get; set; } = "";

        public string MobileNo { get; set; } = "";

        public string DoctorName { get; set; } = "";

        public string BedNo { get; set; } = "-";

        public DateTime VisitDate { get; set; }

        public DateTime? DischargeDate { get; set; }

        public string Status { get; set; } = "ACTIVE"; // Visit / Admission / Test status

        public string PaymentStatus { get; set; } = "UNPAID"; // "PAID", "PARTIAL", "UNPAID"

        public decimal TotalAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal NetAmount { get; set; }

        public decimal PaidAmount { get; set; }

        public decimal BalanceAmount { get; set; }

        public string? ServicesOrTests { get; set; }

    }



    public class ConsolidatedListsSummaryDto

    {

        public int TotalCount { get; set; }

        public int IpCount { get; set; }

        public int OpCount { get; set; }

        public int LabCount { get; set; }

        public decimal IpTotalAmount { get; set; }

        public decimal OpTotalAmount { get; set; }

        public decimal LabTotalAmount { get; set; }

        public decimal GrandTotalAmount { get; set; }

        public decimal TotalDiscountAmount { get; set; }

        public decimal TotalNetAmount { get; set; }

        public decimal TotalPaidAmount { get; set; }

        public decimal TotalBalanceAmount { get; set; }

    }



    public class ConsolidatedListsReportData

    {

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime FromDate { get; set; }

        public DateTime ToDate { get; set; }

        public string FilterType { get; set; } = "ALL";

        public ConsolidatedListsSummaryDto Summary { get; set; } = new();

        public List<ConsolidatedListRowDto> Rows { get; set; } = new();

    }



    public class ConsolidatedListsReportRequest

    {

        public ConsolidatedListsReportData? ReportData { get; set; }

        public byte[]? LogoImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public bool show_header_footer_image { get; set; } = true;

        public string? TenantId { get; set; }

    }



    // ========================================================================

    // LAB REPORT LISTS MODELS (LAB, SCAN, XRAY, ECG, ECHO, FISHO)

    // ========================================================================

    public class LabReportListRowDto

    {

        public string Type { get; set; } = "LAB"; // "LAB", "SCAN", "XRAY", "ECG", "ECHO", "FISHO"

        public string RequestGuid { get; set; } = "";

        public string Id { get; set; } = ""; // Bill / Request Sno

        public decimal CustId { get; set; }

        public string PatientCode { get; set; } = "";

        public string PatientName { get; set; } = "";

        public string Age { get; set; } = "";

        public string Gender { get; set; } = "";

        public string MobileNo { get; set; } = "";

        public string DoctorName { get; set; } = "";

        public string BedNo { get; set; } = "-";

        public DateTime VisitDate { get; set; }

        public string Status { get; set; } = "COMPLETED"; // Request / Test status

        public string PaymentStatus { get; set; } = "UNPAID"; // "PAID", "PARTIAL", "UNPAID"

        public decimal TotalAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal NetAmount { get; set; }

        public decimal PaidAmount { get; set; }

        public decimal BalanceAmount { get; set; }

        public string? ServicesOrTests { get; set; }

    }



    public class LabReportListsSummaryDto

    {

        public int TotalCount { get; set; }

        public int LabCount { get; set; }

        public int ScanCount { get; set; }

        public int XrayCount { get; set; }

        public int EcgCount { get; set; }

        public int EchoCount { get; set; }

        public int FishoCount { get; set; }

        public decimal LabTotalAmount { get; set; }

        public decimal ScanTotalAmount { get; set; }

        public decimal XrayTotalAmount { get; set; }

        public decimal EcgTotalAmount { get; set; }

        public decimal EchoTotalAmount { get; set; }

        public decimal FishoTotalAmount { get; set; }

        public decimal GrandTotalAmount { get; set; }

        public decimal TotalDiscountAmount { get; set; }

        public decimal TotalNetAmount { get; set; }

        public decimal TotalPaidAmount { get; set; }

        public decimal TotalBalanceAmount { get; set; }

    }



    public class LabReportListsReportData

    {

        public string? BranchName { get; set; }

        public string? CompanyName { get; set; }

        public string? CompanyAddress { get; set; }

        public string? CompanyContactNo { get; set; }

        public string? CompanyEmail { get; set; }

        public DateTime FromDate { get; set; }

        public DateTime ToDate { get; set; }

        public string FilterType { get; set; } = "ALL";

        public LabReportListsSummaryDto Summary { get; set; } = new();

        public List<LabReportListRowDto> Rows { get; set; } = new();

    }



    public class LabReportListsReportRequest

    {

        public LabReportListsReportData? ReportData { get; set; }

        public byte[]? LogoImage { get; set; }

        public bool IsLetterhead { get; set; } = false;

        public byte[]? HeaderImage { get; set; }

        public byte[]? FooterImage { get; set; }

        public bool show_header_footer_image { get; set; } = true;

        public string? TenantId { get; set; }

    }

    // ========================================================================
    // SCHEDULE H / H1 REGISTER REPORT MODELS
    // ========================================================================
    public class ScheduleRegisterHeader
    {
        public long scheduleid { get; set; }
        public string schedulename { get; set; } = string.Empty;
        public string? schedulecode { get; set; }
        public string? month_and_year { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
    }

    public class ScheduleRegisterRow
    {
        public int sl_no { get; set; }
        public DateTime date_of_supply { get; set; }
        public string date_of_supply_text { get; set; } = string.Empty;
        public string bill_no { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string drug_name_and_strength { get; set; } = string.Empty;
        public string batch_no { get; set; } = string.Empty;
        public DateTime? expiry_date { get; set; }
        public string expiry_date_text { get; set; } = string.Empty;
        public decimal quantity { get; set; }
        public string uom { get; set; } = string.Empty;
        public string quantity_supplied { get; set; } = string.Empty;
        public string patient_name { get; set; } = string.Empty;
        public string patient_mobile { get; set; } = string.Empty;
        public string doctor_name { get; set; } = string.Empty;
        public long? warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
    }

    public class ScheduleRegisterReportResponse
    {
        public ScheduleRegisterHeader Header { get; set; } = new();
        public List<ScheduleRegisterRow> Rows { get; set; } = new();
        public int TotalCount { get; set; }
        public decimal TotalQuantity { get; set; }
    }

    // ========================================================================
    // DEPARTMENT & GROUP WISE BILL / DUE COLLECTION REPORT MODELS
    // ========================================================================
    public class DepartmentGroupCollectionRowDto
    {
        public int sl_no { get; set; }
        public string collection_source { get; set; } = "BILL";
        public DateTime bill_date { get; set; }
        public DateTime? collected_date { get; set; }
        public string bill_no { get; set; } = string.Empty;
        public string custcode { get; set; } = string.Empty;
        public string patient_name { get; set; } = string.Empty;
        public string age_gender { get; set; } = string.Empty;
        public string address { get; set; } = string.Empty;
        public string mobile_no { get; set; } = string.Empty;
        public string test_names { get; set; } = string.Empty;
        public string paymode { get; set; } = string.Empty;
        public decimal total_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal paid_amount { get; set; }
        public decimal balance_amount { get; set; }
    }

    public class DepartmentGroupPaymodeSummaryDto
    {
        public string paymode { get; set; } = string.Empty;
        public decimal bill_amount { get; set; }
        public decimal due_amount { get; set; }
        public decimal total_amount { get; set; }
    }

    public class DepartmentGroupSectionDto
    {
        public decimal dptcode { get; set; }
        public string department_name { get; set; } = string.Empty;
        public decimal gcode { get; set; }
        public string group_name { get; set; } = string.Empty;

        public List<DepartmentGroupCollectionRowDto> bill_rows { get; set; } = new();
        public List<DepartmentGroupCollectionRowDto> due_rows { get; set; } = new();
        public List<DepartmentGroupPaymodeSummaryDto> paymode_summary { get; set; } = new();

        public decimal bill_total_amount { get; set; }
        public decimal bill_discount_amount { get; set; }
        public decimal bill_paid_amount { get; set; }
        public decimal bill_balance_amount { get; set; }

        public decimal due_total_amount { get; set; }
        public decimal due_discount_amount { get; set; }
        public decimal due_paid_amount { get; set; }
        public decimal due_balance_amount { get; set; }

        public decimal group_total_collection { get; set; }
    }

    public class DepartmentGroupCollectionReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string reportmode { get; set; } = "both";
        public string? department_filter_name { get; set; }
        public string? group_filter_name { get; set; }

        public List<DepartmentGroupSectionDto> groups { get; set; } = new();
        public List<DepartmentGroupPaymodeSummaryDto> overall_paymode_summary { get; set; } = new();

        public int total_bill_count { get; set; }
        public int total_due_count { get; set; }
        public decimal grand_total_amount { get; set; }
        public decimal grand_discount_amount { get; set; }
        public decimal grand_bill_paid { get; set; }
        public decimal grand_due_paid { get; set; }
        public decimal grand_total_collection { get; set; }
    }

    // ========================================================================
    // CONSOLIDATED ADVANCE REPORT MODELS (DATE-WISE DEPOSIT / REFUND / USED)
    // ========================================================================
    public class ConsolidatedAdvanceRowDto
    {
        public int sl_no { get; set; }
        public DateTime trans_date { get; set; }
        public string trans_type { get; set; } = "DEPOSIT"; // "DEPOSIT", "REFUND", "USED"
        public string receipt_or_bill_no { get; set; } = string.Empty;
        public string patient_name { get; set; } = string.Empty;
        public string age_gender { get; set; } = string.Empty;
        public string address { get; set; } = string.Empty;
        public string mobile_no { get; set; } = string.Empty;
        public string paymode { get; set; } = string.Empty;
        public decimal amount { get; set; }
    }

    public class ConsolidatedAdvanceDateGroupDto
    {
        public DateTime date { get; set; }
        public string date_label { get; set; } = string.Empty;
        public List<ConsolidatedAdvanceRowDto> rows { get; set; } = new();
        public decimal deposit_total { get; set; }
        public decimal refund_total { get; set; }
        public decimal used_total { get; set; }
    }

    public class ConsolidatedAdvancePaymodeDto
    {
        public string paymode { get; set; } = string.Empty;
        public decimal deposit_amount { get; set; }
        public decimal refund_amount { get; set; }
        public decimal used_amount { get; set; }
        public decimal net_amount { get; set; }
    }

    public class ConsolidatedAdvanceReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string advancetype { get; set; } = "all";

        public List<ConsolidatedAdvanceDateGroupDto> date_groups { get; set; } = new();
        public List<ConsolidatedAdvancePaymodeDto> paymode_summary { get; set; } = new();

        public int total_count { get; set; }
        public decimal total_deposit { get; set; }
        public decimal total_refund { get; set; }
        public decimal total_used { get; set; }
        public decimal net_advance { get; set; }
    }

    // ========================================================================
    // CONSOLIDATED DEPARTMENT & GROUP DATE-WISE SUMMARY REPORT MODELS
    // ========================================================================
    public class ConsolidatedDepartmentDateRowDto
    {
        public DateTime date { get; set; }
        public string date_label { get; set; } = string.Empty;
        public int bill_count { get; set; }
        public string bill_no_from { get; set; } = string.Empty;
        public string bill_no_to { get; set; } = string.Empty;
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal net_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal old_due_collected { get; set; }
        public decimal balance_amount { get; set; }
        public decimal total_collection { get; set; }
        public Dictionary<string, decimal> paymode_amounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ConsolidatedDepartmentSectionDto
    {
        public decimal dptcode { get; set; }
        public string department_name { get; set; } = string.Empty;
        public decimal gcode { get; set; }
        public string group_name { get; set; } = string.Empty;
        public List<ConsolidatedDepartmentDateRowDto> rows { get; set; } = new();

        public int total_bill_count { get; set; }
        public decimal total_gross { get; set; }
        public decimal total_discount { get; set; }
        public decimal total_net { get; set; }
        public decimal total_collected { get; set; }
        public decimal total_old_due { get; set; }
        public decimal total_balance { get; set; }
        public decimal total_collection { get; set; }
        public Dictionary<string, decimal> paymode_totals { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ConsolidatedDepartmentReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string? department_filter_name { get; set; }
        public string? group_filter_name { get; set; }

        public List<string> paymode_columns { get; set; } = new();
        public List<ConsolidatedDepartmentSectionDto> sections { get; set; } = new();

        public int grand_bill_count { get; set; }
        public decimal grand_gross { get; set; }
        public decimal grand_discount { get; set; }
        public decimal grand_net { get; set; }
        public decimal grand_collected { get; set; }
        public decimal grand_old_due { get; set; }
        public decimal grand_balance { get; set; }
        public decimal grand_total_collection { get; set; }
        public Dictionary<string, decimal> grand_paymode_totals { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    // ========================================================================
    // CONSOLIDATED ADVANCE SUMMARY REPORT MODELS (ONE LINE PER DATE)
    // ========================================================================
    public class ConsolidatedAdvanceSummaryDateRowDto
    {
        public DateTime date { get; set; }
        public string date_label { get; set; } = string.Empty;
        public int deposit_count { get; set; }
        public decimal deposit_total { get; set; }
        public Dictionary<string, decimal> deposit_paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public int refund_count { get; set; }
        public decimal refund_total { get; set; }
        public Dictionary<string, decimal> refund_paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public int used_count { get; set; }
        public decimal used_total { get; set; }
        public decimal net_advance { get; set; }
    }

    public class ConsolidatedAdvanceSummaryReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }

        public List<string> deposit_paymode_columns { get; set; } = new();
        public List<string> refund_paymode_columns { get; set; } = new();
        public List<ConsolidatedAdvanceSummaryDateRowDto> rows { get; set; } = new();

        public int total_deposit_count { get; set; }
        public decimal total_deposit { get; set; }
        public Dictionary<string, decimal> total_deposit_paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public int total_refund_count { get; set; }
        public decimal total_refund { get; set; }
        public Dictionary<string, decimal> total_refund_paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public int total_used_count { get; set; }
        public decimal total_used { get; set; }
        public decimal net_advance { get; set; }
    }

}
