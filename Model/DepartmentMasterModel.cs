using Dapper.Contrib.Extensions;

namespace Medico_Backend.Model
{
    [Table("department_master")]
    public class DepartmentMasterModel
    {
        [ExplicitKey]
        public decimal? dptcode { get; set; }

        public string? tenant_code { get; set; }

        public int orderno { get; set; }

        public string? name { get; set; }

        public string? shortname { get; set; }

        public string? description { get; set; }

        public string? footer { get; set; }

        public bool? isscan { get; set; }

        public bool? islab { get; set; }

        public bool deleted { get; set; } = false;

        public int usercode { get; set; } = 1;

        public int computercode { get; set; } = 1;

        public DateTime entereddate { get; set; }

        public DateTime ibsdate { get; set; }

        public bool? ischarges { get; set; }

        public bool? isinventory { get; set; }

        public bool? ispackage { get; set; }

        public bool? istreatment { get; set; }
    }

    public class DepartmentCollectionSummaryResponse
    {
        public DateTime from_date { get; set; }
        public DateTime to_date { get; set; }
        public int? filtered_bhcode { get; set; }
        public decimal? filtered_cntcode { get; set; }
        public decimal? filtered_dptcode { get; set; }
        public decimal total_gross_amount { get; set; }
        public decimal total_discount_amount { get; set; }
        public decimal total_net_amount { get; set; }
        public decimal total_collected_amount { get; set; }
        public decimal total_advance_used { get; set; }
        public decimal total_today_due { get; set; }
        public decimal total_overall_due { get; set; }
        public List<DepartmentPaymodeSummary> paymode_summary { get; set; } = new();
        public List<DepartmentBranchSummary> branch_summary { get; set; } = new();
        public List<DepartmentCounterSummary> counter_summary { get; set; } = new();
        public List<DepartmentCollectionItem> departments { get; set; } = new();
    }

    public class DepartmentCollectionItem
    {
        public decimal dptcode { get; set; }
        public string department_name { get; set; } = string.Empty;
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal total_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal advance_used { get; set; }
        public decimal today_due { get; set; }
        public decimal overall_due { get; set; }
        public List<DepartmentPaymodeSummary> paymodes { get; set; } = new();
        public List<DepartmentBranchSummary> branches { get; set; } = new();
        public List<DepartmentCounterSummary> counters { get; set; } = new();
        public List<DepartmentGroupBreakdown> groups { get; set; } = new();
    }

    public class DepartmentGroupBreakdown
    {
        public decimal gcode { get; set; }
        public string group_name { get; set; } = string.Empty;
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal total_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal advance_used { get; set; }
        public decimal due_amount { get; set; }
        public List<DepartmentTestBreakdown> tests { get; set; } = new();
    }

    public class DepartmentTestBreakdown
    {
        public decimal tcode { get; set; }
        public string test_name { get; set; } = string.Empty;
        public int billed_count { get; set; }
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal total_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal advance_used { get; set; }
        public decimal due_amount { get; set; }
    }

    public class DepartmentBranchSummary
    {
        public int bhcode { get; set; }
        public string branch_name { get; set; } = string.Empty;
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal total_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal advance_used { get; set; }
        public decimal today_due { get; set; }
        public decimal overall_due { get; set; }
        public List<DepartmentCounterSummary> counters { get; set; } = new();
    }

    public class DepartmentCounterSummary
    {
        public decimal cntcode { get; set; }
        public string counter_name { get; set; } = string.Empty;
        public int bhcode { get; set; }
        public string branch_name { get; set; } = string.Empty;
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public decimal total_amount { get; set; }
        public decimal collected_amount { get; set; }
        public decimal advance_used { get; set; }
        public decimal today_due { get; set; }
    }

    public class DepartmentPaymodeSummary
    {
        public string paymode { get; set; } = string.Empty;
        public decimal amount { get; set; }
    }
}
