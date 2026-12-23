namespace medico_backend.Model
{
    public class UserCollectionSummaryResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public int? usercode { get; set; }

        // 1st: Overall summary & paymode-wise
        public UserCollectionTotals summary { get; set; } = new();
        public List<UserPaymodeSummary> paymode_wise { get; set; } = new();

        // 2nd: User-wise bill details (from lab_request_master + due receipts)
        public List<UserBillDetailItem> bill_details { get; set; } = new();

        // 3rd: User-wise cash collected details (from receipt_master + pmcode/pmc split)
        public List<UserCashDetailItem> cash_details { get; set; } = new();
    }

    public class UserCollectionTotals
    {
        public int user_count { get; set; }
        public int bill_count { get; set; }
        public double gross_amount { get; set; }
        public double discount_amount { get; set; }
        public double concession_amount { get; set; }
        public double net_amount { get; set; }
        public double advance_used { get; set; }
        public double due_amount { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public int cancelled_count { get; set; }
        public double cancelled_amount { get; set; }
        public int edited_count { get; set; }
        public double edited_amount { get; set; }

        public double today_bill_collected { get; set; }
        public double op_old_due_collected { get; set; }
        public double ip_old_due_collected { get; set; }
        public double old_due_collected { get; set; }
        public double op_old_due { get; set; }
        public double ip_old_due { get; set; }
        public double old_due { get; set; }
        public double total_collected { get; set; }
        public double advance_deposited { get; set; }
        public double advance_refunded { get; set; }
        public double net_cash_in { get; set; }
    }

    public class UserBillDetailItem
    {
        public int usercode { get; set; }
        public string user_name { get; set; } = string.Empty;
        public int bill_count { get; set; }
        public double gross_amount { get; set; }
        public double discount_amount { get; set; }
        public double concession_amount { get; set; }
        public double net_amount { get; set; }
        public double advance_used { get; set; }
        public double op_old_due_collected { get; set; }
        public double ip_old_due_collected { get; set; }
        public double old_due_collected { get; set; }
        public double due_amount { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public int cancelled_count { get; set; }
        public double cancelled_amount { get; set; }
        public int edited_count { get; set; }
        public double edited_amount { get; set; }
    }

    public class UserCashDetailItem
    {
        public int usercode { get; set; }
        public string user_name { get; set; } = string.Empty;
        public int receipt_count { get; set; }
        public double today_bill_collected { get; set; }
        public double op_old_due_collected { get; set; }
        public double ip_old_due_collected { get; set; }
        public double old_due_collected { get; set; }
        public double op_old_due { get; set; }
        public double ip_old_due { get; set; }
        public double old_due { get; set; }
        public double total_collected { get; set; }
        public double advance_deposited { get; set; }
        public double advance_refunded { get; set; }
        public double advance_used { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public double net_cash_in { get; set; }
        public List<UserPaymodeSummary> paymodes { get; set; } = new();
    }

    public class UserPaymodeSummary
    {
        public double? pmcode { get; set; }
        public string paymode { get; set; } = string.Empty;
        public double today_bill_amount { get; set; }
        public double old_due_amount { get; set; }
        public double advance_deposit_amount { get; set; }
        public double advance_refund_amount { get; set; }
        public double amount { get; set; }
        public int count { get; set; }
    }

    public class ShiftUserCollectionSummaryResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public string? cnttid { get; set; }
        public int? usercode { get; set; }

        public UserCollectionTotals summary { get; set; } = new();
        public List<UserPaymodeSummary> paymode_wise { get; set; } = new();
        public List<ShiftCollectionSummaryItem> shifts { get; set; } = new();
    }

    public class ShiftCollectionSummaryItem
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

        public UserCollectionTotals summary { get; set; } = new();
        public List<UserPaymodeSummary> paymode_wise { get; set; } = new();
        public List<UserBillDetailItem> bill_details { get; set; } = new();
        public List<UserCashDetailItem> cash_details { get; set; } = new();
    }
}
