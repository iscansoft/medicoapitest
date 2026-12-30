namespace medico_backend.InventoryModel
{
    public class PharmacyUserCollectionResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public int? warehousecode { get; set; }
        public int? usercode { get; set; }

        public PharmacyCollectionTotals summary { get; set; } = new();
        public List<PharmacyPaymodeSummary> paymode_wise { get; set; } = new();
        public List<PharmacyStoreCollectionItem> store_wise { get; set; } = new();
        public List<PharmacyUserBillDetailItem> bill_details { get; set; } = new();
        public List<PharmacyUserCashDetailItem> cash_details { get; set; } = new();
    }

    public class PharmacyCollectionTotals
    {
        public int user_count { get; set; }
        public int store_count { get; set; }
        public int bill_count { get; set; }
        public double gross_amount { get; set; }
        public double discount_amount { get; set; }
        public double roundoff { get; set; }
        public double net_amount { get; set; }
        public double due_amount { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public double today_bill_collected { get; set; }
        public double old_due_collected { get; set; }
        public double total_collected { get; set; }
        public double sales_return { get; set; }
        public double net_cash_in { get; set; }
    }

    public class PharmacyStoreCollectionItem
    {
        public int warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public int bill_count { get; set; }
        public double gross_amount { get; set; }
        public double discount_amount { get; set; }
        public double roundoff { get; set; }
        public double net_amount { get; set; }
        public double today_bill_collected { get; set; }
        public double old_due_collected { get; set; }
        public double total_collected { get; set; }
        public double due_amount { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public double sales_return { get; set; }
        public double net_cash_in { get; set; }
        public List<PharmacyPaymodeSummary> paymodes { get; set; } = new();
    }

    public class PharmacyUserBillDetailItem
    {
        public int usercode { get; set; }
        public string user_name { get; set; } = string.Empty;
        public int bill_count { get; set; }
        public double gross_amount { get; set; }
        public double discount_amount { get; set; }
        public double roundoff { get; set; }
        public double net_amount { get; set; }
        public double old_due_collected { get; set; }
        public double due_amount { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public double sales_return { get; set; }
    }

    public class PharmacyUserCashDetailItem
    {
        public int usercode { get; set; }
        public string user_name { get; set; } = string.Empty;
        public int receipt_count { get; set; }
        public double today_bill_collected { get; set; }
        public double old_due_collected { get; set; }
        public double total_collected { get; set; }
        public double op_balance { get; set; }
        public double ip_balance { get; set; }
        public double balance { get; set; }
        public double sales_return { get; set; }
        public double net_cash_in { get; set; }
        public List<PharmacyPaymodeSummary> paymodes { get; set; } = new();
    }

    public class PharmacyPaymodeSummary
    {
        public int? pmcode { get; set; }
        public string paymode { get; set; } = string.Empty;
        public double today_bill_amount { get; set; }
        public double old_due_amount { get; set; }
        public double sales_return_amount { get; set; }
        public double amount { get; set; }
        public int count { get; set; }
    }

    public class PharmacyShiftCollectionResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public string? cnttid { get; set; }
        public int? warehousecode { get; set; }
        public int? usercode { get; set; }

        public PharmacyCollectionTotals summary { get; set; } = new();
        public List<PharmacyPaymodeSummary> paymode_wise { get; set; } = new();
        public List<PharmacyStoreCollectionItem> store_wise { get; set; } = new();
        public List<PharmacyShiftCollectionItem> shifts { get; set; } = new();
    }

    public class PharmacyShiftCollectionItem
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

        public PharmacyCollectionTotals summary { get; set; } = new();
        public List<PharmacyPaymodeSummary> paymode_wise { get; set; } = new();
        public List<PharmacyStoreCollectionItem> store_wise { get; set; } = new();
        public List<PharmacyUserBillDetailItem> bill_details { get; set; } = new();
        public List<PharmacyUserCashDetailItem> cash_details { get; set; } = new();
    }
}
