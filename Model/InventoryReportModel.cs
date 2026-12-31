using System;
using System.Collections.Generic;

namespace medico_backend.Model
{
    public class StockReportModel
    {
        public long stockcode { get; set; }
        public long itemcode { get; set; }
        public string? itemname { get; set; }
        public long? categorycode { get; set; }
        public string? categoryname { get; set; }
        public string? batchno { get; set; }
        public DateTime? expirydate { get; set; }
        public string? warehousename { get; set; }
        public decimal openingstock { get; set; }
        public decimal purchasedqty { get; set; }
        public decimal soldqty { get; set; }
        public decimal closingstock { get; set; }
        public decimal unitcost { get; set; }
        public decimal stockvalue { get; set; }
    }

    public class StockReportRequest
    {
        public IList<StockReportModel>? items { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public string? reporttype { get; set; } = "Stock Master Report";
        public DateTime? asofdate { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public long? categorycode { get; set; }
        public bool categorywise { get; set; }
        public string? tenant_code { get; set; }
    }

    public class SalesReportModel
    {
        public long salescode { get; set; }
        public string? billno { get; set; }
        public DateTime billdate { get; set; }
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }
        public string? patientid { get; set; }
        public string? patientname { get; set; }
        public string? salestype { get; set; }
        public string? consultant { get; set; }
        public decimal grossamount { get; set; }
        public decimal discountamount { get; set; }
        public string? taxpercentage { get; set; }
        public decimal taxamount { get; set; }
        public decimal roundoff { get; set; }
        public decimal netamount { get; set; }
        public decimal paidamount { get; set; }
        public decimal balanceamount { get; set; }
        public string? paymentmode { get; set; }
        public string? paymentstatus { get; set; }
        public string? warehousename { get; set; }
    }

    public class SalesReportRequest
    {
        public IList<SalesReportModel>? items { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public string? reporttype { get; set; } = "Sales Master Report";
    }

    public class ProductAnalysisReportItemModel
    {
        public long itemcode { get; set; }
        public string itemname { get; set; } = "";
        public string? drugname { get; set; }
        public string? categoryname { get; set; }
        public string? uomname { get; set; }
        public string? hsncode { get; set; }
        public string? warehousename { get; set; }
        public string? batchno { get; set; }

        // Rates
        public decimal purchaserate { get; set; }
        public decimal salesrate { get; set; }
        public decimal mrp { get; set; }

        // Stock Metrics
        public decimal openingstock { get; set; }
        public decimal purchasedqty { get; set; }
        public decimal soldqty { get; set; }
        public decimal freeqty { get; set; }
        public decimal returnedqty { get; set; }
        public decimal closingstock { get; set; }
        public decimal stockvalue { get; set; }

        // Sales Financials
        public int invoicecount { get; set; }
        public decimal grossamount { get; set; }
        public decimal discountamount { get; set; }
        public string? taxpercentage { get; set; }
        public decimal taxamount { get; set; }
        public decimal roundoff { get; set; }
        public decimal netamount { get; set; }

        // Profitability
        public decimal cogsamount { get; set; }
        public decimal profitamount { get; set; }
        public decimal profitmarginpercentage { get; set; }

        // Due & Collections
        public decimal collectedamount { get; set; }
        public decimal dueamount { get; set; }
    }

    public class ProductAnalysisReportRequest
    {
        public IList<ProductAnalysisReportItemModel>? items { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public string? warehousecode { get; set; }
        public string? warehousename { get; set; }
        public string? reporttype { get; set; } = "Product Analysis Report";

        // Summary KPI Totals
        public int TotalProducts { get; set; }
        public decimal TotalSoldQty { get; set; }
        public decimal TotalGrossAmount { get; set; }
        public decimal TotalDiscountAmount { get; set; }
        public decimal TotalTaxAmount { get; set; }
        public decimal TotalNetAmount { get; set; }
        public decimal TotalDueAmount { get; set; }
        public decimal TotalCollectedAmount { get; set; }
        public decimal TotalClosingStock { get; set; }
        public decimal TotalStockValue { get; set; }
        public decimal TotalProfitAmount { get; set; }
        public decimal AverageProfitMargin { get; set; }
    }

    public class PurchaseStatementItemModel
    {
        public long purchasedetailcode { get; set; }
        public long purchasecode { get; set; }
        public long itemcode { get; set; }
        public string? itemname { get; set; }
        public string? uomname { get; set; }
        public string? batchno { get; set; }
        public DateTime? expirydate { get; set; }
        public decimal quantity { get; set; }
        public decimal freequantity { get; set; }
        public decimal rate { get; set; }
        public decimal mrp { get; set; }
        public decimal discountpercentage { get; set; }
        public decimal discountamount { get; set; }
        public decimal taxpercentage { get; set; }
        public decimal taxamount { get; set; }
        public decimal amount { get; set; }
        public decimal totalamount { get; set; }
    }

    public class PurchaseStatementModel
    {
        public long purchasecode { get; set; }
        public string? billno { get; set; }
        public DateTime? billdate { get; set; }         // Pharmacy Receive Date
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }      // Vendor Purchase Date
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public string? vendorphone { get; set; }
        public string? vendorgst { get; set; }
        public decimal grossamount { get; set; }
        public decimal overalldiscount { get; set; }
        public decimal discountamount { get; set; }
        public decimal itemdiscountamount { get; set; }
        public decimal totaldiscount { get; set; }
        public decimal taxamount { get; set; }
        public decimal netamount { get; set; }
        public string? paymentmode { get; set; }
        public string? paymentstatus { get; set; }
        public List<PurchaseStatementItemModel> items { get; set; } = new();
    }

    public class PurchaseStatementRequest
    {
        public IList<PurchaseStatementModel>? statements { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public bool detailed { get; set; }
        public string? datefiltertype { get; set; }
        public string? tenant_code { get; set; }
    }

    public class PurchaseSummaryDetailModel
    {
        public DateTime perioddate { get; set; }
        public long purchasecode { get; set; }
        public string? billno { get; set; }
        public DateTime? billdate { get; set; }         // Pharmacy Receive Date
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }      // Vendor Purchase Date
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public decimal grossamount { get; set; }
        public decimal overalldiscount { get; set; }
        public decimal discountamount { get; set; }
        public decimal taxamount { get; set; }
        public decimal netamount { get; set; }
    }

    public class PurchaseSummaryModel
    {
        public DateTime date { get; set; }
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public long billed { get; set; }
        public decimal grossamount { get; set; }
        public decimal discount { get; set; }
        public decimal taxamount { get; set; }
        public decimal paidamount { get; set; }
        public decimal balanceamount { get; set; }
        public decimal netamount { get; set; }
        public List<PurchaseSummaryDetailModel> details { get; set; } = new();
    }

    public class SupplierPurchaseItemRow
    {
        public long itemcode { get; set; }
        public string? itemname { get; set; }
        public string? batchno { get; set; }
        public DateTime? expirydate { get; set; }
        public decimal amount { get; set; }
        public decimal discount { get; set; }
        public decimal paidamount { get; set; }
        public decimal balanceamount { get; set; }
    }

    public class SupplierPurchaseBillRow
    {
        public long purchasecode { get; set; }
        public string? grnno { get; set; }
        public DateTime? grndate { get; set; }
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }
        public decimal totalamount { get; set; }
        public decimal discount { get; set; }
        public decimal paidamount { get; set; }
        public decimal balanceamount { get; set; }
        public List<SupplierPurchaseItemRow> items { get; set; } = new();
    }

    public class SupplierPurchaseGroupModel
    {
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public string? vendorphone { get; set; }
        public string? vendorgst { get; set; }
        public List<SupplierPurchaseBillRow> bills { get; set; } = new();
    }

    public class SupplierPurchaseReportRequest
    {
        public IList<SupplierPurchaseGroupModel>? suppliers { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public bool detailed { get; set; }
        public string? datefiltertype { get; set; }
        public string? tenant_code { get; set; }
    }

    public class PurchaseSummaryRequest
    {
        public IList<PurchaseSummaryModel>? summary { get; set; }
        public byte[]? LogoImage { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public string? periodtype { get; set; }
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public bool detailed { get; set; }
        public string? datefiltertype { get; set; }
        public string? tenant_code { get; set; }
    }

    public class ConsolidatedSalesDateRowDto
    {
        public DateTime date { get; set; }
        public string date_label { get; set; } = string.Empty;
        public string bill_from { get; set; } = string.Empty;
        public string bill_to { get; set; } = string.Empty;
        public int bill_count { get; set; }
        public decimal gross_amount { get; set; }
        public decimal discount_amount { get; set; }
        public string tax_percents { get; set; } = string.Empty;
        public decimal tax_amount { get; set; }
        public decimal net_amount { get; set; }
        public decimal collected_amount { get; set; }
        public Dictionary<string, decimal> paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public decimal balance_amount { get; set; }
    }

    public class ConsolidatedSalesReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string? warehouse_name { get; set; }
        public List<string> paymode_columns { get; set; } = new();
        public List<ConsolidatedSalesDateRowDto> rows { get; set; } = new();
        public int total_bill_count { get; set; }
        public decimal total_gross { get; set; }
        public decimal total_discount { get; set; }
        public decimal total_tax { get; set; }
        public decimal total_net { get; set; }
        public decimal total_collected { get; set; }
        public Dictionary<string, decimal> total_paymodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public decimal total_balance { get; set; }
    }

    public class ItemStockMovementRowDto
    {
        public string warehouse_code { get; set; } = string.Empty;
        public string warehouse_name { get; set; } = "Main Store";
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public decimal opening_stock { get; set; }
        public decimal purchase_qty { get; set; }
        public decimal purchase_return_qty { get; set; }
        public decimal sales_qty { get; set; }
        public decimal sales_return_qty { get; set; }
        public decimal closing_stock { get; set; }
        public decimal unit_cost { get; set; }
        public decimal stock_value { get; set; }
    }

    public class ItemStockMovementStoreGroupDto
    {
        public string warehouse_code { get; set; } = string.Empty;
        public string warehouse_name { get; set; } = "Main Store";
        public List<ItemStockMovementRowDto> items { get; set; } = new();
        public decimal total_opening { get; set; }
        public decimal total_purchase { get; set; }
        public decimal total_purchase_return { get; set; }
        public decimal total_sales { get; set; }
        public decimal total_sales_return { get; set; }
        public decimal total_closing { get; set; }
        public decimal total_stock_value { get; set; }
    }

    public class ItemStockMovementReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public List<ItemStockMovementStoreGroupDto> stores { get; set; } = new();
        public int total_items { get; set; }
        public decimal total_opening { get; set; }
        public decimal total_purchase { get; set; }
        public decimal total_purchase_return { get; set; }
        public decimal total_sales { get; set; }
        public decimal total_sales_return { get; set; }
        public decimal total_closing { get; set; }
        public decimal total_stock_value { get; set; }
    }

    public class DoctorConsumptionRowDto
    {
        public long consumptioncode { get; set; }
        public string consumptionno { get; set; } = string.Empty;
        public DateTime consumptiondate { get; set; }
        public long roomwarehousecode { get; set; }
        public string roomwarehousename { get; set; } = string.Empty;
        public string doctorname { get; set; } = string.Empty;
        public string departmentname { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string batchno { get; set; } = string.Empty;
        public decimal availableqty { get; set; }
        public decimal consumedqty { get; set; }
        public decimal unitcost { get; set; }
        public decimal stockvalue { get; set; }
        public string? remarks { get; set; }
    }

    public class DoctorConsumptionReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public List<DoctorConsumptionRowDto> rows { get; set; } = new();
        public int total_entries { get; set; }
        public int total_items { get; set; }
        public decimal total_qty { get; set; }
        public decimal total_value { get; set; }
    }

    public class IssueReceiveStockRowDto
    {
        public long transfercode { get; set; }
        public string transferno { get; set; } = string.Empty;
        public DateTime transferdate { get; set; }
        public DateTime? dispatcheddate { get; set; }
        public DateTime? receiveddate { get; set; }
        public string transfertype { get; set; } = string.Empty;
        public long fromwarehousecode { get; set; }
        public string fromwarehousename { get; set; } = string.Empty;
        public long towarehousecode { get; set; }
        public string towarehousename { get; set; } = string.Empty;
        public string status { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string batchno { get; set; } = string.Empty;
        public DateTime? expirydate { get; set; }
        public decimal transferqty { get; set; }
        public decimal unitcost { get; set; }
        public decimal stockvalue { get; set; }
        public string? reason { get; set; }
        public string? remarks { get; set; }
    }

    public class IssueReceiveStockReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string report_type_label { get; set; } = "ISSUE & RECEIVE STOCK REPORT";
        public List<IssueReceiveStockRowDto> rows { get; set; } = new();
        public int total_transfers { get; set; }
        public int total_items { get; set; }
        public decimal total_qty { get; set; }
        public decimal total_value { get; set; }
    }

    public class StockAdjustmentRowDto
    {
        public long adjustmentlogcode { get; set; }
        public long stockcode { get; set; }
        public DateTime adjustmentdate { get; set; }
        public long warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string batchno { get; set; } = string.Empty;
        public string adjustmenttype { get; set; } = string.Empty;
        public string adjustmentreason { get; set; } = string.Empty;
        public string remarks { get; set; } = string.Empty;
        public decimal beforeqty { get; set; }
        public decimal adjustedqty { get; set; }
        public decimal afterqty { get; set; }
        public decimal unitcost { get; set; }
        public decimal stockvalue { get; set; }
    }

    public class StockAdjustmentReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public List<StockAdjustmentRowDto> rows { get; set; } = new();
        public int total_count { get; set; }
        public decimal total_increase_qty { get; set; }
        public decimal total_decrease_qty { get; set; }
        public decimal net_adjusted_qty { get; set; }
        public decimal total_value { get; set; }
    }

    public class PurchaseReturnRowDto
    {
        public long purchasereturncode { get; set; }
        public long purchasecode { get; set; }
        public string billno { get; set; } = string.Empty;
        public string invoiceno { get; set; } = string.Empty;
        public DateTime returndate { get; set; }
        public long warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public long vendorcode { get; set; }
        public string vendorname { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string batchno { get; set; } = string.Empty;
        public decimal returnqty { get; set; }
        public decimal packsize { get; set; }
        public decimal totalqty { get; set; }
        public decimal rate { get; set; }
        public decimal amount { get; set; }
        public decimal taxpercentage { get; set; }
        public decimal taxamount { get; set; }
        public decimal netamount { get; set; }
        public string remarks { get; set; } = string.Empty;
    }

    public class PurchaseReturnReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public List<PurchaseReturnRowDto> rows { get; set; } = new();
        public int total_count { get; set; }
        public decimal total_return_qty { get; set; }
        public decimal total_units_qty { get; set; }
        public decimal total_amount { get; set; }
        public decimal total_tax_amount { get; set; }
        public decimal total_net_amount { get; set; }
    }

    public class SalesReturnRowDto
    {
        public long salesreturncode { get; set; }
        public long salescode { get; set; }
        public string billno { get; set; } = string.Empty;
        public string salestype { get; set; } = string.Empty;
        public DateTime returndate { get; set; }
        public long warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public string patientid { get; set; } = string.Empty;
        public string patientname { get; set; } = string.Empty;
        public string mobileno { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string batchno { get; set; } = string.Empty;
        public decimal returnqty { get; set; }
        public decimal packsize { get; set; }
        public decimal totalqty { get; set; }
        public decimal rate { get; set; }
        public decimal grossamount { get; set; }
        public decimal discountamount { get; set; }
        public decimal amount { get; set; }
        public decimal refundamount { get; set; }
        public string paymentmode { get; set; } = string.Empty;
        public string remarks { get; set; } = string.Empty;
    }

    public class SalesReturnReportResponse
    {
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public List<SalesReturnRowDto> rows { get; set; } = new();
        public int total_count { get; set; }
        public decimal total_return_qty { get; set; }
        public decimal total_units_qty { get; set; }
        public decimal total_gross_amount { get; set; }
        public decimal total_discount_amount { get; set; }
        public decimal total_net_amount { get; set; }
        public decimal total_refund_amount { get; set; }
    }

    public class StockExpiryRowDto
    {
        public long stockcode { get; set; }
        public long warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public string uomname { get; set; } = string.Empty;
        public string batchno { get; set; } = string.Empty;
        public DateTime expirydate { get; set; }
        public decimal closingstock { get; set; }
        public decimal unitcost { get; set; }
        public decimal mrpunit { get; set; }
        public decimal cost_value { get; set; }
        public decimal mrp_value { get; set; }
        public int days_left { get; set; }
        public string status { get; set; } = string.Empty;
        public string supplier_name { get; set; } = string.Empty;
        public string invoice_no { get; set; } = string.Empty;
    }

    public class StockExpiryReportResponse
    {
        public DateTime as_of_date { get; set; }
        public string status_filter { get; set; } = "ALL";
        public List<StockExpiryRowDto> rows { get; set; } = new();
        public int total_count { get; set; }
        public decimal total_closing_qty { get; set; }
        public decimal total_cost_value { get; set; }
        public decimal total_mrp_value { get; set; }
        public int expired_count { get; set; }
        public int critical_count { get; set; }
        public int high_risk_count { get; set; }
        public int warning_count { get; set; }
        public int upcoming_count { get; set; }
        public int good_count { get; set; }
    }

    public class StockMovementRowDto
    {
        public long stockcode { get; set; }
        public long itemcode { get; set; }
        public string sku_code { get; set; } = string.Empty;
        public string itemname { get; set; } = string.Empty;
        public string categoryname { get; set; } = "General";
        public long warehousecode { get; set; }
        public string warehousename { get; set; } = string.Empty;
        public string batchno { get; set; } = string.Empty;
        public DateTime? expirydate { get; set; }
        public decimal openingstock { get; set; }
        public decimal qty_sold_period { get; set; }
        public decimal closingstock { get; set; }
        public decimal unitcost { get; set; }
        public decimal stock_value { get; set; }
        public DateTime? last_sale_date { get; set; }
        public int? days_since_last_sale { get; set; }
        public string fsn_class { get; set; } = string.Empty;
    }

    public class StockMovementReportResponse
    {
        public DateTime as_of_date { get; set; }
        public string classification_filter { get; set; } = "ALL";
        public List<StockMovementRowDto> rows { get; set; } = new();
        public int total_count { get; set; }
        public decimal total_closing_qty { get; set; }
        public decimal total_qty_sold_period { get; set; }
        public decimal total_stock_value { get; set; }
        public int fast_moving_count { get; set; }
        public int slow_moving_count { get; set; }
        public int non_moving_count { get; set; }
    }
}
