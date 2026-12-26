namespace medico_backend.InventoryModel
{
    public class InventoryDashboardResponse
    {
        public string date_from { get; set; } = string.Empty;
        public string date_to { get; set; } = string.Empty;
        public long? warehousecode { get; set; }

        public InventoryDashboardKpis kpis { get; set; } = new();
        public InventoryStockAlertsSummary stock_alerts { get; set; } = new();
        public InventoryIssueReceiveSummary issue_receive_stock { get; set; } = new();
        public List<InventoryDoctorConsumptionItem> doctor_consumption { get; set; } = new();
        public List<InventoryStockAdjustmentItem> stock_adjustment_log { get; set; } = new();
        public List<InventoryPurchaseOrderItem> purchase_orders { get; set; } = new();
        public List<InventoryWeeklyTrendItem> sales_purchase_return_trend { get; set; } = new();
        public List<InventoryStoreStockAllocationItem> store_stock_allocation { get; set; } = new();
    }

    public class InventoryDashboardKpis
    {
        public decimal sales_today { get; set; }
        public decimal yesterday_sales { get; set; }
        public decimal sales_return { get; set; }
        public decimal yesterday_sales_return { get; set; }
        public decimal purchases_today { get; set; }
        public int purchase_count { get; set; }
        public decimal purchase_return { get; set; }
        public int purchase_return_count { get; set; }
        public int total_items_master { get; set; }
        public decimal available_stock_units { get; set; }
        public decimal in_stock_percent { get; set; }
        public int expired_and_near_expiry_count { get; set; }
        public int expired_count { get; set; }
    }

    public class InventoryStockAlertsSummary
    {
        public int minimum_stock_alert_count { get; set; }
        public decimal critical_percent { get; set; }
        public int expired_items_count { get; set; }
        public int near_expiry_30_days_count { get; set; }
        public decimal today_dispatched_units { get; set; }
        public int purchase_return_items_count { get; set; }
        public decimal stock_turnover_percent { get; set; }
    }

    public class InventoryIssueReceiveSummary
    {
        public decimal issued_total_units { get; set; }
        public List<InventoryStoreTransferGroup> issued_to_wards { get; set; } = new();
        public decimal received_total_units { get; set; }
        public List<InventoryStoreTransferGroup> received_by_stores { get; set; } = new();
        public int pending_verification_count { get; set; }
    }

    public class InventoryStoreTransferGroup
    {
        public long? warehousecode { get; set; }
        public string store_name { get; set; } = string.Empty;
        public decimal units { get; set; }
    }

    public class InventoryDoctorConsumptionItem
    {
        public string doctor_name { get; set; } = string.Empty;
        public string patient_name { get; set; } = string.Empty;
        public string item_name { get; set; } = string.Empty;
        public decimal qty { get; set; }
        public string ward_or_dept { get; set; } = string.Empty;
        public decimal cost { get; set; }
    }

    public class InventoryStockAdjustmentItem
    {
        public string item_name { get; set; } = string.Empty;
        public string batch_no { get; set; } = string.Empty;
        public decimal adjusted_qty { get; set; }
        public string adjustment_type { get; set; } = string.Empty;
        public string reason { get; set; } = string.Empty;
        public DateTime date_time { get; set; }
        public string status { get; set; } = string.Empty;
    }

    public class InventoryPurchaseOrderItem
    {
        public long ordercode { get; set; }
        public string orderno { get; set; } = string.Empty;
        public string vendor_name { get; set; } = string.Empty;
        public DateTime order_date { get; set; }
        public decimal total_value { get; set; }
        public string status { get; set; } = string.Empty;
        public int overdue_days { get; set; }
    }

    public class InventoryWeeklyTrendItem
    {
        public string label { get; set; } = string.Empty;
        public decimal sales { get; set; }
        public decimal purchases { get; set; }
        public decimal returns { get; set; }
    }

    public class InventoryStoreStockAllocationItem
    {
        public long warehousecode { get; set; }
        public string store_name { get; set; } = string.Empty;
        public decimal stock_value { get; set; }
        public decimal percentage { get; set; }
    }
}
