using System;
using System.Collections.Generic;
using Dapper.Contrib.Extensions;

namespace medico_backend.Model
{
    [Table("estimate_bill_master")]
    public class HmsEstimateMaster
    {
        [Key] public long estimateid { get; set; }
        public int estimatesno { get; set; }
        public int finyear { get; set; }
        public string? estimatesnoprint { get; set; }
        public DateTime estimatedate { get; set; }
        public DateTime? validupto { get; set; }
        public string status { get; set; } = "ACTIVE";
        public decimal? custid { get; set; }
        public Guid? ip_id { get; set; }
        public string? name { get; set; }
        public string? gender { get; set; }
        public string? ageyears { get; set; }
        public string? mobileno { get; set; }
        public int? dcode { get; set; }
        public double requestamount { get; set; }
        public double discountper { get; set; }
        public double discountamount { get; set; }
        public double specialdiscount { get; set; }
        public double ourdispercentage { get; set; }
        public double ourdiscount { get; set; }
        public string? referral_concession_reason { get; set; }
        public double totalamount { get; set; }
        public string? remarks { get; set; }
        public string? cancel_reason { get; set; }
        public string? requestguid { get; set; }
        public int? enteredbhcode { get; set; }
        public int? usercode { get; set; }
        public int? computercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool deleted { get; set; }
        public string? tenant_code { get; set; }

        // ── Response only (not columns) ──
        [Write(false)][Computed] public List<HmsEstimateDetail> items { get; set; } = new();
        [Write(false)][Computed] public double available_advance { get; set; }
        [Write(false)][Computed] public double balance_payable { get; set; }
        [Write(false)][Computed] public bool is_expired { get; set; }
    }

    [Table("estimate_bill_details")]
    public class HmsEstimateDetail
    {
        [Key] public long estimatedetailid { get; set; }
        public long estimateid { get; set; }
        public int testsno { get; set; }
        public decimal? tcode { get; set; }
        public string? item_ref_id { get; set; }
        public string? chargetype { get; set; }
        public string? item_name { get; set; }
        public double qty { get; set; }
        public double? testrate { get; set; }
        public double? testamount { get; set; }
        public double? discount { get; set; }
        public double? discountper { get; set; }
        public double? newamount { get; set; }
        public double? gstper { get; set; }
        public double? gstamount { get; set; }
        public int? ttid { get; set; }
        public int? usercode { get; set; }
        public int? computercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool deleted { get; set; }
        public string? tenant_code { get; set; }
    }

    public class SaveHmsEstimateRequest
    {
        public long? estimateid { get; set; }          // null = new, value = edit
        public decimal? custid { get; set; }
        public Guid? ip_id { get; set; }
        public string? patient_name { get; set; }
        public string? gender { get; set; }
        public string? ageyears { get; set; }
        public string? mobileno { get; set; }
        public int? dcode { get; set; }
        public int validdays { get; set; } = 15;
        public double? discountper { get; set; }
        public double? discountamount { get; set; }
        public double? specialdiscount { get; set; }
        public double? ourdispercentage { get; set; }
        public double? ourdiscount { get; set; }
        public string? referral_concession_reason { get; set; }
        public string? remarks { get; set; }
        public int? enteredbhcode { get; set; }
        public int? usercode { get; set; }
        public int? computercode { get; set; }
        public List<HmsBillLineItemDto> items { get; set; } = new();   // same DTO as billing
    }

    public class HmsEstimateFilterRequest
    {
        public Guid? ip_id { get; set; }
        public decimal? custid { get; set; }
        public string? status { get; set; }
        public string? search { get; set; }
        public DateTime? fromdate { get; set; }
        public DateTime? todate { get; set; }
        public int page { get; set; } = 1;
        public int pagesize { get; set; } = 20;
    }

    public class CancelHmsEstimateRequest
    {
        public long estimateid { get; set; }
        public string? reason { get; set; }
        public int? usercode { get; set; }
    }

    public class ConvertHmsEstimateRequest
    {
        public long estimateid { get; set; }
        public string? requestguid { get; set; }   // optional: if omitted, bill is created via SaveBill
        public int? enteredbhcode { get; set; }    // required when creating bill
        public int? cntcode { get; set; }          // required when creating bill
        public int? usercode { get; set; }
        public double? paidamount { get; set; }
        public string? collection_type { get; set; }
        public bool? iscashbill { get; set; }
        public bool? iscreditbill { get; set; }
        public List<string>? unbilled_charge_ids { get; set; }
    }

    public class HmsEstimateLogRow
    {
        public long logid { get; set; }
        public long estimateid { get; set; }
        public string? estimatesnoprint { get; set; }
        public string action { get; set; } = string.Empty;
        public string? old_status { get; set; }
        public string? new_status { get; set; }
        public string? requestguid { get; set; }
        public double? totalamount { get; set; }
        public string? remarks { get; set; }
        public int? usercode { get; set; }
        public string? tenant_code { get; set; }
        public DateTime logged_at { get; set; }
    }
}