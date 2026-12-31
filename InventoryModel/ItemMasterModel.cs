using Dapper.Contrib.Extensions;

namespace medico_backend.InventoryModel
{
    [Table("item_master")]
    public class item_master

    {
        [Key]
        public long itemcode { get; set; }
        public string itemname { get; set; }
        public string shortname { get; set; }
        public string description { get; set; }

        public int? categorycode { get; set; }
        public int subcategorycode { get; set; }

        public int hsncode { get; set; }

        public string itemtype { get; set; }

        public decimal gstpercentage { get; set; }

        public int uomcode { get; set; }

        public decimal purchaserate { get; set; }

        public decimal salesrate { get; set; }

        public decimal mrp { get; set; }

        public decimal currentstock { get; set; }

        public decimal minstock { get; set; }

        public decimal reorderlevel { get; set; }
        public decimal packsize { get; set; } = 1;
        public bool isexpiry { get; set; }          // Missing
        public int expiryalertdays { get; set; }    // Missing
        public bool batchrequired { get; set; }

        public bool expiryrequired { get; set; }

        public bool serialrequired { get; set; }

        public int brandcode { get; set; }

        public int manufacturercode { get; set; }

        public int taxcode { get; set; }

        // New Fields

        public int naturetype { get; set; }

        // Asset = 1
        // Liability = 2
        // Expense = 3
        // Income = 4

        public string? manufacturername { get; set; }
        public int ledgergroupcode { get; set; }

        public string? drugname { get; set; }

        public string? packaging { get; set; }

        public bool isactive { get; set; }

        public bool deleted { get; set; }

        public DateTime createddate { get; set; }

        public int usercode { get; set; }

        public string tenantcode { get; set; }
        public string? schedule { get; set; }
        public long? scheduleid { get; set; }

        public bool isnarcoticdrug { get; set; } = false;
    }
    [Table("vendor_master")]

    public class vendor_master
 {
        [Key]
     public long vendorcode { get; set; }

     public string vendorname { get; set; }

     public string shortname { get; set; }

     public string vendortype { get; set; }

     public string contactperson { get; set; }

     public string phonenumber { get; set; }

     public string alternatephonenumber { get; set; }

     public string emailid { get; set; }

     public string website { get; set; }

     public string gstnumber { get; set; }

     public string pannumber { get; set; }

     public string taxid { get; set; }

     public string registrationnumber { get; set; }

     // New Fields

     public string? druglicenseno { get; set; }

     public string? fssaino { get; set; }

     public decimal? vendorrating { get; set; }

     public string addressline1 { get; set; }

     public string addressline2 { get; set; }

     public string landmark { get; set; }

     public string city { get; set; }

     public string district { get; set; }

     public string state { get; set; }

     public string postalcode { get; set; }

     public string countrycode { get; set; }

     public string countryname { get; set; }

     public string currencycode { get; set; }

     public string paymentterms { get; set; }

     public string creditperiod { get; set; }

     public string bankname { get; set; }

     public string accountnumber { get; set; }

     public string ifsccode { get; set; }

     public string swiftcode { get; set; }

     public string ibannumber { get; set; }

     public bool isactive { get; set; }

     public bool deleted { get; set; }

     public DateTime createddate { get; set; }

     public DateTime? modifieddate { get; set; }

     public long usercode { get; set; }

     public string tenantcode { get; set; }

     public string branchcode { get; set; }
 }
   public class purchase_master
{
    public long purchasecode { get; set; }

    public string? billno { get; set; }

    public DateTime billdate { get; set; }

    public string? invoiceno { get; set; }

    public DateTime? invoicedate { get; set; }

    public long? vendorcode { get; set; }

    public decimal grossamount { get; set; }

    public decimal overalldiscount { get; set; }     // overall discount % applied on grossamount
    public decimal discountamount { get; set; }       // already existed — overall discount value
    public decimal totalamount { get; set; }

    public decimal taxamount { get; set; }

    public decimal netamount { get; set; }

    // New Fields
    public decimal transportationcharges { get; set; }

    public decimal roundoff { get; set; }

    public string? paymentmode { get; set; }

    public string? paymentstatus { get; set; }

    public string? currencycode { get; set; }

    public bool isactive { get; set; }

    public bool deleted { get; set; }

    public string? remarks { get; set; }

    public DateTime createddate { get; set; }

    public DateTime? modifieddate { get; set; }

    public long? usercode { get; set; }

    public string? tenantcode { get; set; }

    public string? branchcode { get; set; }

    public string? companycode { get; set; }

        public long grncode { get; set; }
        public string? chequeno { get; set; }     // NEW
        public string? accountno { get; set; }
        public bool isdraft { get; set; }
    }
    public class purchase_detail
{
    public long purchasedetailcode { get; set; }

    public long purchasecode { get; set; }

    public long itemcode { get; set; }

    public decimal quantity { get; set; }

        public decimal freequantity { get; set; }

        public long? uomcode { get; set; }

    public decimal rate { get; set; }

    public decimal discountpercentage { get; set; }

    public decimal discountamount { get; set; }

    public decimal taxpercentage { get; set; }

    public decimal taxamount { get; set; }

    public decimal amount { get; set; }

    public decimal totalamount { get; set; }

    public string? batchno { get; set; }

    public DateTime? manufacturingdate { get; set; }

    public DateTime? expirydate { get; set; }

    // New Fields

    public decimal orderedqty { get; set; }

    public decimal receivedqty { get; set; }

        public decimal rejectedqty { get; set; }
        public decimal returnedqty { get; set; }
        public decimal issuedqty { get; set; }

        // Warehouse / Store
        public long warehousecode { get; set; }

    // Packaging
    public string? packaging { get; set; }

    // Manufacturer
    public long manufacturercode { get; set; }

        public string? tenantcode { get; set; }
        public int packsize { get; set; }
        public decimal packg { get; set; }
        public decimal mrp { get; set; }
    }

    public class purchase_request
    {
        public purchase_master master { get; set; }
        public List<purchase_detail> details { get; set; }
    }
   public class stock_master
{
    public long stockcode { get; set; }

    public long itemcode { get; set; }

    public long? warehousecode { get; set; }
    public string? branchcode { get; set; }
    public string? locationcode { get; set; }

    public decimal openingstock { get; set; }
    public decimal openingstrip { get; set; }     // NEW
    public decimal openingloose { get; set; }
    public decimal purchasedqty { get; set; }
    public decimal soldqty { get; set; }
    public decimal damagedqty { get; set; }
    public decimal returnqty { get; set; }

    // New fields for Stock Adjustment
    public decimal adjustedqty { get; set; }           // Latest adjustment quantity
    public DateTime? adjusteddate { get; set; }        // Latest adjustment date
    public long? adjustedby { get; set; }              // User who adjusted
    public string? adjustmentreason { get; set; }      // Physical Count, Damage, Expiry...
    public string? adjustmenttype { get; set; }        // Increase / Decrease

    public decimal closingstock { get; set; }

    public decimal unitcost { get; set; }
    public decimal stockvalue { get; set; }
    public decimal mrpunit { get; set; }

    public string? batchno { get; set; }
    public DateTime? manufacturingdate { get; set; }
    public DateTime? expirydate { get; set; }

    public bool isactive { get; set; }
    public bool deleted { get; set; }

    public DateTime createddate { get; set; }
    public DateTime? modifieddate { get; set; }

    public long? usercode { get; set; }

    public string? tenantcode { get; set; }
    public string? companycode { get; set; }
}
    public class indent_master
    {
        public long indentcode { get; set; }

        // Indent Info
        public string? indentno { get; set; }
        public DateTime indentdate { get; set; }

        // Request Info
        public long? requestedby { get; set; }
        public long? departmentcode { get; set; }
        public string? branchcode { get; set; }
        public long purchasedetailcode { get; set; }

        public decimal issuedqty { get; set; }
        // Remarks
        public string? remarks { get; set; }

        // Approval
        public string? approvalstatus { get; set; }   // PENDING / APPROVED / REJECTED
        public long? approvedby { get; set; }
        public DateTime? approveddate { get; set; }
        public string? approvalremarks { get; set; }

        // Status
        public bool isactive { get; set; }
        public bool deleted { get; set; }

        // Audit
        public DateTime createddate { get; set; }

        // Multi Tenant
        public string? tenantcode { get; set; }
    }
    public class indent_detail
    {
        public long indentdetailcode { get; set; }

        // Parent Indent
        public long indentcode { get; set; }

        // Item Reference
        public long itemcode { get; set; }
        public long purchasedetailcode { get; set; }
            
        // Quantity
        public decimal requestedqty { get; set; }
        public decimal approvedqty { get; set; }
        public decimal issuedqty { get; set; }

        // Remarks
        public string? remarks { get; set; }
    }
    public class indent_request
    {
        public indent_master master { get; set; }
        public List<indent_detail> details { get; set; }
    }
    public class purchase_entry_master
    {
        public long purchaseentrycode { get; set; }

        // GRN
        public string? grnno { get; set; }
        public DateTime grndate { get; set; }
        public long? receivedby { get; set; }

        // Purchase
        public string? billno { get; set; }
        public DateTime? billdate { get; set; }
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }

        public long vendorcode { get; set; }

        public decimal totalqty { get; set; }
        public decimal receivedqty { get; set; }

        public decimal grossamount { get; set; }
        public decimal discountamount { get; set; }
        public decimal taxamount { get; set; }
        public decimal othercharges { get; set; }
        public decimal netamount { get; set; }

        public string? paymentmode { get; set; }
        public string? paymentstatus { get; set; }

        public string? approvalstatus { get; set; }
        public bool posted { get; set; }

        public string? remarks { get; set; }

        public bool isactive { get; set; }
        public bool deleted { get; set; }

        public DateTime createddate { get; set; }
        public DateTime? modifieddate { get; set; }
        public long? usercode { get; set; }

        public string? tenantcode { get; set; }
        public string? branchcode { get; set; }
        public string? companycode { get; set; }
    }
    public class purchase_entry_detail
    {
        public long purchaseentrydetailcode { get; set; }

        public long purchaseentrycode { get; set; }
        public long itemcode { get; set; }

        public decimal orderedqty { get; set; }
        public decimal receivedqty { get; set; }
        public decimal rejectedqty { get; set; }
        public decimal quantity { get; set; }

        public decimal rate { get; set; }
        public decimal discountpercentage { get; set; }
        public decimal discountamount { get; set; }
        public decimal taxpercentage { get; set; }
        public decimal taxamount { get; set; }

        public decimal amount { get; set; }
        public decimal totalamount { get; set; }

        public string? batchno { get; set; }
        public DateTime? manufacturingdate { get; set; }
        public DateTime? expirydate { get; set; }

        public long? warehousecode { get; set; }

        public string? tenantcode { get; set; }
        
    }
    public class purchase_entry_request
    {
        public purchase_entry_master master { get; set; }
        public List<purchase_entry_detail> details { get; set; }
    }
    public class category_master
    {
        public long categorycode { get; set; }
        public string categoryname { get; set; }
        public string shortname { get; set; }
        public string? description { get; set; }
        public int parentcategorycode { get; set; }
        public bool isactive { get; set; }
        public bool deleted { get; set; }
        public DateTime createddate { get; set; }
        public int usercode { get; set; }
        public string? tenantcode { get; set; }
    }
    public class uom_master
    {
        public long ucode { get; set; }

        public int orderno { get; set; }

        public string? name { get; set; }

        public string? shortname { get; set; }

        public string? description { get; set; }

        public bool? deleted { get; set; } = false;

        public int? usercode { get; set; }

        public int? computercode { get; set; }

        public DateTime? entereddate { get; set; }

        public DateTime? ibsdate { get; set; }

        public int? packsize { get; set; }

        public int? decimalplaces { get; set; }

        public string? tenant_code { get; set; }
    }
    public class parent_category_master
    {
        public int parentcategorycode { get; set; }
        public string parentcategoryname { get; set; }
        public string shortname { get; set; }
        public string description { get; set; }
        public bool isactive { get; set; }
        public bool deleted { get; set; }
        public DateTime createddate { get; set; }
        public string? tenantcode { get; set; }
    }

    public class ledger_master
    {
        public int ledgercode { get; set; }
        public string ledgername { get; set; }
        public string lcode { get; set; }
        public string ldgcode { get; set; }

        public string taxtype { get; set; }
        public string taxsubtype { get; set; }
        public decimal taxpercentage { get; set; }

        public decimal gstpercentage { get; set; }
        public string hsncode { get; set; }

        public bool isactive { get; set; }
        public bool deleted { get; set; }
        public DateTime createddate { get; set; }
        public string? tenantcode { get; set; }
    }
    [Table("ledger_type_master")]
    public class ledger_type_master
    {
        [Key]
        public int? ledgertypecode { get; set; }
        public string ledgertypename { get; set; }
        public string shortname { get; set; }
        public string description { get; set; }
        public int naturetype { get; set; }
        public bool isactive { get; set; } = true;
        public DateTime createddate { get; set; } = DateTime.UtcNow;
        public string tenantcode { get; set; }
        public bool isgstapplicable { get; set; } = false;
        public bool isvatapplicable { get; set; } = false;
        public decimal sgstpercentage { get; set; } = 0;
        public decimal cgstpercentage { get; set; } = 0;
        public decimal igstpercentage { get; set; } = 0;
        public bool deleted { get; set; } = false;
    }
    [Table("ledger_group_master")]
    public class ledger_group_master
    {
        [Key]
        public int? ledgergroupcode { get; set; }

        public string ledgergroupname { get; set; }

        public string shortname { get; set; }

        public int ledgertypecode { get; set; }

        public string description { get; set; }

        public bool isactive { get; set; } = true;

        public DateTime createddate { get; set; } = DateTime.Now;

        public string tenantcode { get; set; }

        public bool deleted { get; set; } = false;
    }
    public class sales_master
 {
     public long salescode { get; set; }

     public string? billno { get; set; }

     public DateTime billdate { get; set; }

     public string? invoiceno { get; set; }

     public DateTime? invoicedate { get; set; }

     public long? customercode { get; set; }

     // NEW FIELDS
     public string? salestype { get; set; }      // IP/OP or Counter Sales

     public string? warehousefield { get; set; }  // Warehouse

     public string? patientid { get; set; }      // Patient ID

     public string? patientname { get; set; }    // Patient Name
     public string? mobileno { get; set; }

     public string? address { get; set; }        // Patient Address

     public string? consultant { get; set; }     // Consultant Name
     public int? prescribeddays { get; set; }   // total days prescribed by doctor
     public int? converteddays { get; set; }

     public decimal grossamount { get; set; }
     public decimal discountpercentage { get; set; }
     public decimal discountamount { get; set; }

     public decimal taxamount { get; set; }
     public decimal roundoff { get; set; }

     public decimal netamount { get; set; }

     public string? paymentmode { get; set; }

     public string? paymentstatus { get; set; }

     public string? currencycode { get; set; }

     public bool isactive { get; set; }

     public bool deleted { get; set; }

     public bool is_deleted { get => deleted; set => deleted = value; }

     public string? delete_reason { get; set; }

     public string? remarks { get; set; }

     public DateTime createddate { get; set; }

     public DateTime? modifieddate { get; set; }

     public long? usercode { get; set; }

     public string? tenantcode { get; set; }

     public string? branchcode { get; set; }

     public string? companycode { get; set; }

     public long? ordercode { get; set; }
     public decimal? cntcode { get; set; }
        public int? bh_code { get; set; }
        public string? cnttid { get; set; }   // counter shift session id

        public decimal collectedamount { get; set; }   // total collected at billing

        public string? pmc1 { get; set; }             // payment mode 1 (CASH / UPI / CARD ...)
        public decimal pmc1_amount { get; set; }

        public string? pmc2 { get; set; }
        public decimal pmc2_amount { get; set; }

        public string? pmc3 { get; set; }
        public decimal pmc3_amount { get; set; }

        public decimal paidviarecipt { get; set; }     // total collected via receipts/due collection
        public decimal paidviareceipt { get => paidviarecipt; set => paidviarecipt = value; }
        public long? bncode { get; set; }
    }
    public class sales_detail
 {
     public long salesdetailcode { get; set; }

     public long salescode { get; set; }

     public long itemcode { get; set; }

     public decimal quantity { get; set; }

     public decimal freequantity { get; set; }

     public long? uomcode { get; set; }

     public decimal rate { get; set; }

     public decimal discountpercentage { get; set; }

     public decimal discountamount { get; set; }

     public decimal taxpercentage { get; set; }

     public decimal taxamount { get; set; }

     public decimal amount { get; set; }

     public decimal totalamount { get; set; }

     public string? batchno { get; set; }

     public DateTime? manufacturingdate { get; set; }

     public DateTime? expirydate { get; set; }

     // Sales Specific

     public decimal soldqty { get; set; }
      public decimal returnedqty { get; set; }
        public int days { get; set; }


        public long? warehousecode { get; set; }

        public string? tenantcode { get; set; }
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
    }
    public class sales_request
 {
     public sales_master master { get; set; }
        public List<sales_detail> details { get; set; }
        public List<Guid>? queue_ids { get; set; }   // pharmacy queue rows being billed in this sale
    }
    [Table("warehouse_master")]
    public class warehouse_master
 {
        [Key]
     public int? warehousecode { get; set; }
     public int orderno { get; set; }

     public string warehousename { get; set; }
     public string shortname { get; set; }
     public string description { get; set; }
     public string location { get; set; }

     public string? tenantcode { get; set; }

     public bool isactive { get; set; }
     public bool isdeleted { get; set; }

     public DateTime createddate { get; set; }
     public bool purchaseallow { get; set; } = false;

     public bool salesallow { get; set; } = false;
     public bool isdoctor_room { get; set; } = false;
     public string? druglicenseno { get; set; }
     public string? pharmacyregistrationno { get; set; }
     public string? gstno { get; set; }
     public string? msmeno { get; set; }
    }
    public class manufacturer_master
    {
        public long manufacturercode { get; set; }
        public string manufacturername { get; set; }
        public string shortname { get; set; }
        public string description { get; set; }
        public string contactperson { get; set; }
        public string phoneno { get; set; }
        public string email { get; set; }
        public string address { get; set; }
        public string gstno { get; set; }
        public bool isactive { get; set; }
        public bool deleted { get; set; }
        public DateTime createddate { get; set; }
        public int usercode { get; set; }
        public string tenantcode { get; set; }
    }
    // ─── PURCHASE RETURN ──────────────────────────────────────────────────────────

    // Step 1 input: user types item name + batch no
    public class purchase_return_lookup_request
    {
        public long itemcode { get; set; }
        public string? batchno { get; set; }   // optional now — filters results if provided
    }

    // Step 1 output: vendor + rate + available qty for that item/batch
    public class purchase_return_lookup_result
    {
        public long purchasedetailcode { get; set; }
        public long purchasecode { get; set; }
        public long itemcode { get; set; }
        public string itemname { get; set; }
        public string batchno { get; set; }

        public long vendorcode { get; set; }
        public string vendorname { get; set; }
        public string contactperson { get; set; }
        public string phonenumber { get; set; }
        public string gstnumber { get; set; }

        public decimal rate { get; set; }
        public decimal taxpercentage { get; set; }
        public decimal receivedqty { get; set; }
        public decimal returnedqty { get; set; }
        public decimal availableqty { get; set; }   // receivedqty - returnedqty
        public decimal packsize { get; set; }

        public long? warehousecode { get; set; }
    }

    // Step 2 input: ONE line item inside a multi-item return submission
    public class purchase_return_item_request
    {
        public long purchasedetailcode { get; set; }
        public long purchasecode { get; set; }
        public long itemcode { get; set; }
        public string batchno { get; set; }

        public decimal returnqty { get; set; }
        public decimal packsize { get; set; }

        public long? warehousecode { get; set; }
        public string? remarks { get; set; }
    }

    // Step 2 input: the whole submission — one vendor, many items
    public class purchase_return_request
    {
        public long vendorcode { get; set; }
        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
        public string? remarks { get; set; }   // header-level remark, optional

        public List<purchase_return_item_request> items { get; set; } = new();
    }
    // Persisted return record
    [Table("purchase_return_master")]
    public class purchase_return_master
    {
        [Key]
        public long purchasereturncode { get; set; }

        public long purchasedetailcode { get; set; }
        public long purchasecode { get; set; }
        public long itemcode { get; set; }
        public long vendorcode { get; set; }
        public string? batchno { get; set; }

        public decimal returnqty { get; set; }
        public decimal packsize { get; set; }
        public decimal totalqty { get; set; }   // returnqty * packsize
        public decimal rate { get; set; }
        public decimal amount { get; set; }     // totalqty * rate
        public decimal taxpercentage { get; set; }   // from the purchase line
        public decimal taxamount { get; set; }       // amount * taxpercentage / 100

        public long? warehousecode { get; set; }
        public string? remarks { get; set; }

        public bool isactive { get; set; }
        public bool deleted { get; set; }
        public DateTime createddate { get; set; }
        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
    }

       public class sales_return_lookup_request
   {
       public long itemcode { get; set; }

       public string? batchno { get; set; }   // Optional
   }
   public class sales_return_lookup_result
   {
       public long salesdetailcode { get; set; }

       public long salescode { get; set; }

       public long itemcode { get; set; }

       public string? itemname { get; set; }

       public string? batchno { get; set; }

public long? customercode { get; set; }

     public string? customername { get; set; }

       public string? patientid { get; set; }

       public string? patientname { get; set; }

       public decimal rate { get; set; }

       public decimal deliveredqty { get; set; }

       public decimal returnedqty { get; set; }

       public decimal availableqty { get; set; }

       public decimal packsize { get; set; }

       public long? warehousecode { get; set; }
   }
   
    // Step 2 input: ONE line item inside a multi-item sales return submission
    public class sales_return_item_request
    {
        public long salesdetailcode { get; set; }
        public long salescode { get; set; }
        public long itemcode { get; set; }
        public string? batchno { get; set; }

        public decimal returnqty { get; set; }
        public decimal packsize { get; set; }

        public long? warehousecode { get; set; }
        public string? remarks { get; set; }
    }

    // Step 2 input: the whole submission — one customer, many items
    public class sales_return_request
    {
        public long? customercode { get; set; }
        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
        public string? remarks { get; set; }   // header-level remark, optional
        public int? bh_code { get; set; }          // branch of the cash counter
        public decimal? cntcode { get; set; }      // cash counter
        public string? paymentmode { get; set; }   // CASH / UPI / CARD ... (default CASH)
        public string? referenceno { get; set; }
        public decimal? refundamount { get; set; } // optional; default = total return amount

        public List<sales_return_item_request> items { get; set; } = new();
    }
    public class sales_return_master
    {

        public long salesreturncode { get; set; }

        public long salesdetailcode { get; set; }

        public long salescode { get; set; }

        public long itemcode { get; set; }

        public long? customercode { get; set; }

        public string? batchno { get; set; }

        public decimal returnqty { get; set; }

        public decimal packsize { get; set; }

        public decimal totalqty { get; set; }

        public decimal rate { get; set; }

        public decimal grossamount { get; set; }         // totalqty * rate
        public decimal linediscountamount { get; set; }  // item-level discount share
        public decimal billdiscountamount { get; set; }  // overall bill discount share
        public decimal discountamount { get; set; }      // line + bill discount
        public decimal amount { get; set; }              // NET = gross - discount

        public long? warehousecode { get; set; }

        public string? remarks { get; set; }

        public int? bh_code { get; set; }
        public decimal? cntcode { get; set; }
        public string? cnttid { get; set; }
        public string? paymentmode { get; set; }
        public string? referenceno { get; set; }
        public decimal refundamount { get; set; }

        public bool isactive { get; set; }

        public bool deleted { get; set; }

        public DateTime createddate { get; set; }

        public long? usercode { get; set; }

        public string? tenantcode { get; set; }

        [Write(false)] public string? billno { get; set; }
        [Write(false)] public DateTime? billdate { get; set; }
        [Write(false)] public string? salestype { get; set; }
        [Write(false)] public string? patientid { get; set; }
        [Write(false)] public string? patientname { get; set; }
        [Write(false)] public string? mobileno { get; set; }
        [Write(false)] public string? address { get; set; }
        [Write(false)] public string? consultant { get; set; }
    }

     public class stock_adjustment_log
 {
     public long adjustmentlogcode { get; set; }

     public long stockcode { get; set; }

     public long itemcode { get; set; }

     public long? warehousecode { get; set; }

     public string? branchcode { get; set; }

     public string? locationcode { get; set; }

     public string? batchno { get; set; }

     // Stock before adjustment
     public decimal beforeqty { get; set; }

     // Adjustment quantity (+/-)
     public decimal adjustedqty { get; set; }

     // Stock after adjustment
     public decimal afterqty { get; set; }

     public decimal unitcost { get; set; }

     public decimal stockvalue { get; set; }

     // Increase / Decrease
     public string adjustmenttype { get; set; } = string.Empty;

     // Physical Count, Damage, Expiry, Theft, etc.
     public string adjustmentreason { get; set; } = string.Empty;

     public string? remarks { get; set; }

     public DateTime adjustmentdate { get; set; }

     // User who performed the adjustment
     public long? adjustedby { get; set; }

     public bool isactive { get; set; } = true;

     public bool deleted { get; set; } = false;

     public DateTime createddate { get; set; }

     public DateTime? modifieddate { get; set; }

     public string? tenantcode { get; set; }

     public string? companycode { get; set; }
 }
 public class stock_adjustment_request
 {
     public stock_master stock { get; set; } = new();

     public stock_adjustment_log adjustmentlog { get; set; } = new();
 }
    public class stock_transfer_master
{
    public long transfercode { get; set; }
    public string? transferno { get; set; }
    public DateTime transferdate { get; set; }
    public string? transfertype { get; set; }
    public long? indentcode { get; set; }
    public long? fromwarehousecode { get; set; }
    public long? towarehousecode { get; set; }
    public string? branchcode { get; set; }
    public string? reason { get; set; }
    public string? remarks { get; set; }
    public string? status { get; set; }
    public long? createdby { get; set; }
    public DateTime? createddate { get; set; }
    public string? tenantcode { get; set; }

    public List<stock_transfer_detail>? details { get; set; }
}
 public class stock_transfer_detail
 {
     public long transferdetailcode { get; set; }

     public long transfercode { get; set; }

     public long itemcode { get; set; }

     public string? batchno { get; set; }

     public DateTime? manufacturingdate { get; set; }

     public DateTime? expirydate { get; set; }

     public long? uomcode { get; set; }

     public decimal availableqty { get; set; }

     public decimal requestedqty { get; set; }

     public decimal approvedqty { get; set; }

     public decimal transferqty { get; set; }

     // Partial receiving / rejection
     public decimal receivedqty { get; set; }

     public decimal rejectedqty { get; set; }

     public decimal unitcost { get; set; }

     public decimal stockvalue { get; set; }

     public string? remarks { get; set; }

        public string? tenantcode { get; set; }
        public long? dispatchedby { get; set; }
        public DateTime? dispatcheddate { get; set; }
        public long? receivedby { get; set; }
        public DateTime? receiveddate { get; set; }
        public long? rejectedby { get; set; }
        public DateTime? rejecteddate { get; set; }
        public long? reversedby { get; set; }
        public DateTime? reverseddate { get; set; }
        public string? reversereason { get; set; }
    }
    public class stock_transfer_request
 {
     public stock_transfer_master master { get; set; }
         = new stock_transfer_master();

     public List<stock_transfer_detail> details { get; set; }
         = new List<stock_transfer_detail>();
 }
 public class stock_transfer_action_request
 {
     public long transfercode { get; set; }

     public long usercode { get; set; }

     public string? remarks { get; set; }
 }
 public class stock_transfer_partial_reject_detail
 {
     public long transferdetailcode { get; set; }

     public decimal acceptedqty { get; set; }

     public decimal rejectedqty { get; set; }

     public string? remarks { get; set; }
 }

 public class stock_transfer_partial_reject_request
 {
     public long transfercode { get; set; }

     public long usercode { get; set; }

     public string? remarks { get; set; }

     public List<stock_transfer_partial_reject_detail> details { get; set; }
         = new List<stock_transfer_partial_reject_detail>();
 }



    // ─── PHARMACY QUEUE ──────────────────────────────────────────────────────────
    [Table("pharmacy_prescription_queue")]
    public class PharmacyPrescriptionQueueRow
    {
        [ExplicitKey] public Guid queue_id { get; set; } = Guid.NewGuid();
        public Guid? pr_det_id { get; set; }
        public string? pr_code { get; set; }
        public Guid? sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public decimal custid { get; set; }

        public string drug_name { get; set; } = string.Empty;
        public long? matched_itemcode { get; set; }
        public string? matched_itemname { get; set; }

        public decimal? qty { get; set; }
        public string? morning { get; set; }
        public string? afternoon { get; set; }
        public string? evening { get; set; }
        public string? night { get; set; }
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
        public string? dose_unit { get; set; }
        public bool before_food { get; set; }
        public bool after_food { get; set; }
        public int? days { get; set; }
        public string? frequency { get; set; }
        public string? route { get; set; }
        public string? notes { get; set; }
        public bool billed_status { get; set; } = false;
        public string? billno { get; set; }
        public long? salescode { get; set; }
        public DateTime? billed_date { get; set; }
        public string status { get; set; } = "PENDING";
        public string? tenant_code { get; set; }
        public DateTime created_at { get; set; } = DateTime.UtcNow;
        public DateTime updated_at { get; set; } = DateTime.UtcNow;
    }

    public class ReceivePrescriptionRequest
    {
        public decimal custid { get; set; }
        public string? op_id { get; set; }
        public string? ip_id { get; set; }
        public string? sheet_id { get; set; }
        public string? pr_code { get; set; }
        public List<PrescriptionQueueItem> items { get; set; } = new();
    }

    public class PrescriptionQueueItem
    {
        public string? pr_det_id { get; set; }
        public string drug_name { get; set; } = string.Empty;
        public decimal qty { get; set; }
        public string? morning { get; set; }
        public string? afternoon { get; set; }
        public string? evening { get; set; }
        public string? night { get; set; }
        public string? morning_dose { get; set; }
        public string? afternoon_dose { get; set; }
        public string? evening_dose { get; set; }
        public string? night_dose { get; set; }
        public string? dose_unit { get; set; }
        public bool before_food { get; set; }
        public bool after_food { get; set; }
        public int? days { get; set; }
        public string? frequency { get; set; }
        public string? route { get; set; }
        public string? notes { get; set; }
    }
    public class MatchQueueItemRequest
    {
        public Guid queue_id { get; set; }
        public long itemcode { get; set; }
    }

    public class DispenseQueueItemRequest
    {
        public Guid queue_id { get; set; }
    }
    public class PharmacyQueueGroup
    {
        public decimal custid { get; set; }
        public string? pr_code { get; set; }
        public Guid? sheet_id { get; set; }
        public Guid? op_id { get; set; }
        public Guid? ip_id { get; set; }
        public bool all_billed { get; set; }
        public int unbilled_count { get; set; }
        public List<PharmacyPrescriptionQueueRow> items { get; set; } = new();
    }

    public class UpdateQueueStatusRequest
    {
        public Guid queue_id { get; set; }
        public string status { get; set; } = string.Empty;   // PENDING / MATCHED / DISPENSED / CANCELLED
    }
    // ─── PURCHASE FILTER ──────────────────────────────────────────────────────────
    public class purchase_filter_result
    {
        public long purchasecode { get; set; }
        public string? billno { get; set; }
        public DateTime billdate { get; set; }
        public string? invoiceno { get; set; }
        public DateTime? invoicedate { get; set; }
        public long? vendorcode { get; set; }
        public string? vendorname { get; set; }
        public decimal grossamount { get; set; }
        public decimal totalamount { get; set; }
        public decimal taxamount { get; set; }
        public decimal netamount { get; set; }
        public string? paymentmode { get; set; }
        public string? paymentstatus { get; set; }
        public string? chequeno { get; set; }     // NEW
        public string? accountno { get; set; }
        public bool isdraft { get; set; }
        public DateTime createddate { get; set; }
        public long? warehousecode { get; set; }
        public string? warehousename { get; set; }
    }

    // ─── PURCHASE BULK STATUS UPDATE ──────────────────────────────────────────────
    public class purchase_bulk_status_request
    {
        public List<long> purchasecodes { get; set; } = new();
        public string paymentstatus { get; set; } = string.Empty;
        public string? paymentmode { get; set; }   // NEW
        public string? chequeno { get; set; }      // NEW
        public string? accountno { get; set; }     // NEW
        public long? usercode { get; set; }
    }
    public class consumption_master
    {
        public long consumptioncode { get; set; }
        public string? consumptionno { get; set; }
        public DateTime consumptiondate { get; set; }

        public long roomwarehousecode { get; set; }   // must be a warehouse_master row with isdoctor_room = true
        public int? dcode { get; set; }        // NEW – doctor code
        public decimal? custid { get; set; }
        public string? departmentname { get; set; }
        public string? doctorname { get; set; }
        public string? remarks { get; set; }

        public decimal totalitems { get; set; }
        public decimal totalqty { get; set; }
        public decimal totalvalue { get; set; }

        public bool isactive { get; set; } = true;
        public bool deleted { get; set; } = false;
        public DateTime createddate { get; set; }
        public DateTime? modifieddate { get; set; }
        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
        public string? branchcode { get; set; }
    }

    public class consumption_detail
    {
        public long consumptiondetailcode { get; set; }
        public long consumptioncode { get; set; }

        public long stockcode { get; set; }     // exact batch/stock row selected by the user
        public long itemcode { get; set; }
        public string? batchno { get; set; }

        public decimal availableqty { get; set; }   // system-filled, snapshot before deduction
        public decimal consumedqty { get; set; }    // user input
        public decimal unitcost { get; set; }       // system-filled
        public decimal stockvalue { get; set; }     // system-filled

        public string? remarks { get; set; }
        public string? tenantcode { get; set; }
    }

    public class consumption_request
    {
        public consumption_master master { get; set; } = new();
        public List<consumption_detail> details { get; set; } = new();
    }
    

    
        // ─── PURCHASE ORDER MASTER ─────────────────────────────────────────────
        public class purchase_order_master
        {
            public long ordercode { get; set; }

            public string? orderno { get; set; }
            public DateTime orderdate { get; set; }
            public string? llrcode { get; set; }
            public long? vendorcode { get; set; }

            public bool overalltax { get; set; }
            public decimal taxpercentage { get; set; }

            public decimal grossamount { get; set; }
            public decimal discountamount { get; set; }
            public decimal taxamount { get; set; }
            public decimal roundoff { get; set; }
            public decimal grandtotal { get; set; }

            public string? status { get; set; }   // PENDING / APPROVED / CLOSED / CANCELLED / CONVERTED

            public string? remarks { get; set; }

            public bool isactive { get; set; }
            public bool deleted { get; set; }

            public DateTime createddate { get; set; }
            public DateTime? modifieddate { get; set; }
            public long? usercode { get; set; }

            public string? tenantcode { get; set; }
            public string? branchcode { get; set; }
            public string? companycode { get; set; }
        }

        // ─── PURCHASE ORDER DETAIL (item lines) ────────────────────────────────
        public class purchase_order_detail
        {
            public long orderdetailcode { get; set; }
            public long ordercode { get; set; }

            public long itemcode { get; set; }
            public int? itemgroupcode { get; set; }

            public decimal quantity { get; set; }
            public decimal packing { get; set; }
            public decimal freeqty { get; set; }
            public decimal mrp { get; set; }
            public decimal orderrate { get; set; }

            public decimal discountpercentage { get; set; }
            public decimal discountamount { get; set; }

            public decimal amount { get; set; }

            public string? tenantcode { get; set; }
        }

        // ─── PURCHASE ORDER TERMS & CONDITIONS ─────────────────────────────────
        public class purchase_order_terms
        {
            public long termcode { get; set; }
            public long ordercode { get; set; }
            public int slno { get; set; }
            public string? termcondition { get; set; }
            public string? value { get; set; }
            public string? tenantcode { get; set; }
        }

        // ─── COMPOSITE REQUEST (what the controller receives) ─────────────────
        public class purchase_order_request
        {
            public purchase_order_master master { get; set; } = new();
            public List<purchase_order_detail> details { get; set; } = new();
            public List<purchase_order_terms>? terms { get; set; }
        }
    public class MarkQueueBilledRequest
    {
        public List<Guid> queue_ids { get; set; } = new();
        public long? salescode { get; set; }
        public string? billno { get; set; }
    }

    public class UnbillQueueRequest
    {
        public List<Guid> queue_ids { get; set; } = new();
    }
    public class ItemExcelUploadResult
    {
        public int total_rows { get; set; }
        public int inserted { get; set; }
        public int skipped_blank { get; set; }
        public int skipped_duplicate { get; set; }
        public List<string> ignored_columns { get; set; } = new();
        public List<ItemExcelRowError> errors { get; set; } = new();
    }

    public class ItemExcelRowError
    {
        public int row { get; set; }
        public string message { get; set; } = string.Empty;
    }
    // ─── DUE COLLECTION ──────────────────────────────────────────────────────────
    public class due_collection_master
    {
        public long duecollectioncode { get; set; }
        public string? requestno { get; set; }
        public DateTime requestdate { get; set; } = DateTime.Now;

        public string? salestype { get; set; }   // OP / IP / COUNTER / MIXED (NEW)

        public string? patientid { get; set; }
        public string? patientname { get; set; }
        public string? mobileno { get; set; }
        public string? address { get; set; }
        public decimal? custid { get; set; }

        public int totalbills { get; set; }
        public decimal totaldueamount { get; set; }
        public decimal totalcollectedamount { get; set; }
        public decimal totalremainingamount { get; set; }

        public string? paymentmode { get; set; }
        public string? chequeno { get; set; }
        public string? accountno { get; set; }
        public string? referenceno { get; set; }

        public string? remarks { get; set; }
        public string? status { get; set; }

        public bool isactive { get; set; } = true;
        public bool deleted { get; set; } = false;
        public DateTime createddate { get; set; }
        public DateTime? modifieddate { get; set; }
        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
        public string? branchcode { get; set; }
        public string? companycode { get; set; }

        public int? bh_code { get; set; }
        public decimal? cntcode { get; set; }
        public string? cnttid { get; set; }
    }

    public class due_collection_detail
    {
        public long duecollectiondetailcode { get; set; }
        public long duecollectioncode { get; set; }

        public long salescode { get; set; }
        public string? billno { get; set; }
        public DateTime? billdate { get; set; }
        public string? salestype { get; set; }               // server (NEW)

        public decimal billamount { get; set; }
        public decimal previouslypaidamount { get; set; }
        public decimal dueamount { get; set; }
        public decimal collectedamount { get; set; }
        public decimal remainingamount { get; set; }
        public string? paymentstatus { get; set; }

        public string? remarks { get; set; }
        public string? tenantcode { get; set; }
    }

    public class due_collection_request
    {
        public due_collection_master master { get; set; } = new();
        public List<due_collection_detail> details { get; set; } = new();
    }

    public class due_pending_bill
    {
        public long salescode { get; set; }
        public string? billno { get; set; }
        public DateTime billdate { get; set; }
        public string? salestype { get; set; }     // OP / IP / COUNTER (NEW)
        public string? patientid { get; set; }
        public string? patientname { get; set; }
        public string? mobileno { get; set; }
        public decimal billamount { get; set; }
        public decimal paidamount { get; set; }
        public decimal remainingamount { get; set; }
        public string? paymentstatus { get; set; }
    }

    // ─── BULK DUE COLLECTION (NEW) ───────────────────────────────────────────────
    public class due_bulk_item
    {
        public long salescode { get; set; }
        public decimal collectedamount { get; set; }
        public string? remarks { get; set; }
    }

    public class due_bulk_collection_request
    {
        // ── which bills (filters, same as getpendingdues) ──
        public string? salestype { get; set; }      // OP / IP / COUNTER / null = all
        public string? patientid { get; set; }
        public string? mobileno { get; set; }
        public string? patientname { get; set; }
        public string? billno { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public List<long> salescodes { get; set; } = new();   // optional: restrict to these bills

        // ── how much: pick ONE mode ──
        public List<due_bulk_item> items { get; set; } = new();  // 1) explicit amount per bill
        public bool collectfull { get; set; }                    // 2) pay the full balance of every matched bill
        public decimal totalamount { get; set; }                 // 3) lump sum, allocated oldest bill first

        // ── payment info ──
        public DateTime? requestdate { get; set; }
        public string? paymentmode { get; set; }
        public string? chequeno { get; set; }
        public string? accountno { get; set; }
        public string? referenceno { get; set; }
        public string? remarks { get; set; }

        public long? usercode { get; set; }
        public string? tenantcode { get; set; }
        public string? branchcode { get; set; }
        public string? companycode { get; set; }
        public int? bh_code { get; set; }
        public decimal? cntcode { get; set; }
        public string? cnttid { get; set; }
    }

    public class due_bulk_collection_result
    {
        public long duecollectioncode { get; set; }
        public string? requestno { get; set; }
        public string? salestype { get; set; }
        public string? patientid { get; set; }
        public string? patientname { get; set; }
        public int bills { get; set; }
        public decimal collected { get; set; }
    }

    // ===============================================================================
    // ITEM-WISE PATIENT SALES / MOVEMENT REPORT MODELS
    // ===============================================================================
    public class ItemSalesReportSearchItemDto
    {
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string? drugname { get; set; }
        public string? packaging { get; set; }
        public decimal packsize { get; set; }
        public decimal mrp { get; set; }
        public decimal salesrate { get; set; }
        public decimal currentstock { get; set; }
    }
    public class ItemSalesReportItemHeader
    {
        public long itemcode { get; set; }
        public string itemname { get; set; } = string.Empty;
        public string? drugname { get; set; }
        public string? packaging { get; set; }
        public decimal packsize { get; set; }
        public decimal mrp { get; set; }
        public decimal salesrate { get; set; }
        public decimal purchaserate { get; set; }
        public decimal currentstock { get; set; }
        public decimal gstpercentage { get; set; }
    }
    public class ItemSalesReportRowDto
    {
        public DateTime trans_date { get; set; }
        public string bill_no { get; set; } = string.Empty;
        public string transaction_type { get; set; } = "SALES"; // "SALES" or "PURCHASE"
        public string movement_type { get; set; } = "ISSUE";    // "ISSUE" (Sales) or "RECEIVE" (Purchase)
        
        // Patient / Particulars
        public string particulars { get; set; } = string.Empty;
        public string? patient_id { get; set; }
        public string? patient_name { get; set; }
        public string? mobile_no { get; set; }
        public string? doctor_name { get; set; }
        public string? sales_type { get; set; } // OP, IP, COUNTER, PURCHASE
        
        // Batch & Quantities
        public string? batch_no { get; set; }
        public DateTime? expiry_date { get; set; }
        public decimal receive_qty { get; set; }
        public decimal issue_qty { get; set; }
        public decimal balance_qty { get; set; }
        
        // Financials
        public decimal rate { get; set; }
        public decimal total_amount { get; set; }

        // Store / Warehouse
        public string? warehouse_code { get; set; }
        public string? warehouse_name { get; set; }
    }
    public class ItemSalesStoreSectionDto
    {
        public string warehouse_code { get; set; } = string.Empty;
        public string warehouse_name { get; set; } = "Main Store";
        public decimal opening_balance { get; set; }
        public decimal total_received { get; set; }
        public decimal total_issued { get; set; }
        public decimal closing_balance { get; set; }
        public decimal total_sales_amount { get; set; }
        public decimal current_stock { get; set; }
        public List<ItemSalesReportRowDto> transactions { get; set; } = new();
    }
    public class ItemSalesReportSummary
    {
        public decimal opening_balance { get; set; }
        public decimal total_received { get; set; }
        public decimal total_issued { get; set; }
        public decimal closing_balance { get; set; }
        public decimal total_sales_amount { get; set; }
    }
    public class ItemSalesReportResponse
    {
        public ItemSalesReportItemHeader Item { get; set; } = new();
        public ItemSalesReportSummary Summary { get; set; } = new();
        public List<ItemSalesReportRowDto> Transactions { get; set; } = new();
        public List<ItemSalesStoreSectionDto> StoreWise { get; set; } = new();
    }

    public class ItemSalesReportHeaderInfo
    {
        public string? CompanyName { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public byte[]? LogoImage { get; set; }

        public string? PharmacyName { get; set; }
        public string? LicenseNo { get; set; }
        public string? PharmacyRCNo { get; set; }
        public string? GSTNo { get; set; }
        public string? MSMENo { get; set; }
        public string? Address { get; set; }
        public string? Branch { get; set; }
        public long? WarehouseCode { get; set; }
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public DateTime GeneratedDate { get; set; } = DateTime.Now;

        // Item Header Info
        public long ItemCode { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string? DrugName { get; set; }
        public string? Packaging { get; set; }
        public decimal PackSize { get; set; } = 1;
        public decimal Mrp { get; set; }
        public decimal SalesRate { get; set; }
        public decimal PurchaseRate { get; set; }
        public decimal CurrentStock { get; set; }
        public decimal GstPercentage { get; set; }
    }

    public class ItemSalesReportRowInfo
    {
        public int SNo { get; set; }
        public DateTime TransDate { get; set; }
        public string BillNo { get; set; } = string.Empty;
        public string TransactionType { get; set; } = "SALES";
        public string MovementType { get; set; } = "ISSUE";
        public string Particulars { get; set; } = string.Empty;
        public string? PatientId { get; set; }
        public string? PatientName { get; set; }
        public string? MobileNo { get; set; }
        public string? DoctorName { get; set; }
        public string? SalesType { get; set; }
        public string? BatchNo { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public decimal ReceiveQty { get; set; }
        public decimal IssueQty { get; set; }
        public decimal BalanceQty { get; set; }
        public decimal Rate { get; set; }
        public decimal TotalAmount { get; set; }
        public string? WarehouseCode { get; set; }
        public string? WarehouseName { get; set; }
    }

    public class ItemSalesStoreSectionInfo
    {
        public string WarehouseCode { get; set; } = string.Empty;
        public string WarehouseName { get; set; } = "Main Store";
        public decimal OpeningBalance { get; set; }
        public decimal TotalReceived { get; set; }
        public decimal TotalIssued { get; set; }
        public decimal ClosingBalance { get; set; }
        public decimal TotalSalesAmount { get; set; }
        public decimal CurrentStock { get; set; }
        public List<ItemSalesReportRowInfo> Transactions { get; set; } = new();
    }

    public class ItemSalesReportSummaryInfo
    {
        public decimal OpeningBalance { get; set; }
        public decimal TotalReceived { get; set; }
        public decimal TotalIssued { get; set; }
        public decimal ClosingBalance { get; set; }
        public decimal TotalSalesAmount { get; set; }
    }

    public class ItemPatientSalesReportPdfModel
    {
        public ItemSalesReportHeaderInfo Header { get; set; } = new();
        public ItemSalesReportSummaryInfo Summary { get; set; } = new();
        public List<ItemSalesReportRowInfo> Transactions { get; set; } = new();
        public List<ItemSalesStoreSectionInfo> StoreWise { get; set; } = new();
    }
    public class UnbillCancelQueueRequest
    {
        public List<Guid> queue_ids { get; set; } = new();
        public bool cancel { get; set; } = false;   // true = also mark the queue item CANCELLED
        public string? reason { get; set; }
    }
    public class sales_return_receive_update_request
    {
        public long salesreturncode { get; set; }
        public decimal? refundamount { get; set; }
        public int? bh_code { get; set; }
        public decimal? cntcode { get; set; }
        public string? cnttid { get; set; }        // if blank and bh_code + cntcode are sent, taken from the open counter shift
        public string? paymentmode { get; set; }
        public string? referenceno { get; set; }
        public string? tenantcode { get; set; }
    }
    public class sales_return_refund_summary
    {
        public string paymode { get; set; } = "";
        public int return_count { get; set; }
        public decimal total_return_amount { get; set; }
        public decimal total_refunded { get; set; }
        public decimal total_pending { get; set; }
    }

    public class sales_return_customer_summary
    {
        public long? customercode { get; set; }   // custid
        public string? patientid { get; set; }
        public string? patientname { get; set; }
        public int return_count { get; set; }
        public decimal total_return_amount { get; set; }
        public decimal total_refunded { get; set; }
        public decimal total_pending { get; set; }
    }

    [Table("inv_billno_master")]
    public class InvBillNoMaster
    {
        [ExplicitKey]
        public long bncode { get; set; }
        public string? name { get; set; }
        public string shortname { get; set; } = "INV";
        public string? prefix_format { get; set; }
        public int orderno { get; set; } = 1;
        public int digits { get; set; } = 4;
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public long? warehousecode { get; set; }
        public bool? allbranch { get; set; } = false;
        public bool? allcounter { get; set; } = false;
        public bool? allwarehouse { get; set; } = false;
        public bool? isdefault { get; set; } = false;
        public bool? restartfinancialyear { get; set; } = false;
        public bool? restartcalendaryear { get; set; } = false;
        public bool? restartmonthly { get; set; } = false;
        public bool? restartdaily { get; set; } = false;
        public bool deleted { get; set; } = false;
        public string? tenantcode { get; set; }
        public int usercode { get; set; } = 0;
        public DateTime entereddate { get; set; } = DateTime.UtcNow;
        public DateTime? modifieddate { get; set; }
    }

    [Table("inv_billno_sequence")]
    public class InvBillNoSequence
    {
        [Key]
        public long seq_id { get; set; }
        public long bncode { get; set; }
        public int? bhcode { get; set; }
        public int? cntcode { get; set; }
        public long? warehousecode { get; set; }
        public int orderno { get; set; }
        public DateTime? last_used_date { get; set; }
        public string? tenantcode { get; set; }
        public string? snoprint { get; set; }
    }
    public class schedule_master
    {
        public long scheduleid { get; set; }
        public string schedulename { get; set; } = string.Empty;
        public string? schedulecode { get; set; }
        public string? description { get; set; }
        public bool isdeleted { get; set; } = false;
        public int? usercode { get; set; }
        public string? tenantcode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
    }

    public class sales_add_payment_request
    {
        public long salescode { get; set; }
        public decimal amount { get; set; }
        public string? paymentmode { get; set; }
        public int? pmcode { get; set; }
        public double? pmc1 { get; set; }
        public double? pmc1_amount { get; set; }
        public double? pmc2 { get; set; }
        public double? pmc2_amount { get; set; }
        public double? pmc3 { get; set; }
        public double? pmc3_amount { get; set; }
        public string? chequeno { get; set; }
        public string? accountno { get; set; }
        public string? referenceno { get; set; }
        public string? remarks { get; set; }
        public long? usercode { get; set; }
        public string? branchcode { get; set; }
        public string? companycode { get; set; }
        public int? bh_code { get; set; }
        public decimal? cntcode { get; set; }
        public string? cnttid { get; set; }
    }
}