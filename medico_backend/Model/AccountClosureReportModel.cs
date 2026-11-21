using System;
using System.Collections.Generic;

namespace medico_backend.Model
{
    public class AccountClosureReportRequest
    {
        public string? tenant_code { get; set; }
        public string? tenant_id { get; set; }
        public DateTime fromdate { get; set; }
        public DateTime todate { get; set; }
        public string? dept { get; set; } = "all";
        public int? branchcode { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public byte[]? LogoImage { get; set; }

        public HospitalClosureDto Hospital { get; set; } = new();
        public LabClosureDto Lab { get; set; } = new();
        public PharmacyClosureDto Pharmacy { get; set; } = new();
        public ConsolidatedClosureSummaryDto Consolidated { get; set; } = new();
    }

    public class HospitalClosureDto
    {
        public int OpVisitsCount { get; set; }
        public int OpNewCount { get; set; }
        public int OpRevisitCount { get; set; }
        public int IpAdmissionsCount { get; set; }
        public int IpDischargesCount { get; set; }
        public int IpActiveCount { get; set; }

        public double OpTokenBilled { get; set; }
        public double OpConsultationBilled { get; set; }
        public double OpServiceBilled { get; set; }
        public double OpDressingBilled { get; set; }
        public double OpObservationBilled { get; set; }

        public double IpRoomBedBilled { get; set; }
        public double IpNursingBilled { get; set; }
        public double IpProcedureBilled { get; set; }
        public double IpOtherBilled { get; set; }

        public double GrossBilledAmount { get; set; }
        public double ConcessionsAmount { get; set; }
        public double NetBilledAmount { get; set; }
        public double CollectedOnBill { get; set; }
        public double AdvancesCollected { get; set; }
        public double AdvancesAdjusted { get; set; }
        public double DueCollected { get; set; }
        public double RefundsGiven { get; set; }
        public double NetCollection { get; set; }
        public double PendingDue { get; set; }
    }

    public class LabClosureDto
    {
        public int TotalRequestsCount { get; set; }
        public int TotalPatientsCount { get; set; }
        public int TotalTestsCount { get; set; }

        public double GrossBilledAmount { get; set; }
        public double ConcessionsAmount { get; set; }
        public double NetBilledAmount { get; set; }
        public double CollectedOnBill { get; set; }
        public double DueCreated { get; set; }
        public double DueCollected { get; set; }
        public double RefundsGiven { get; set; }
        public double NetCollection { get; set; }
        public double PendingDue { get; set; }
    }

    public class PharmacyClosureDto
    {
        public int TotalInvoicesCount { get; set; }
        public double GrossSalesAmount { get; set; }
        public double SalesReturnAmount { get; set; }
        public double NetSalesAmount { get; set; }
        public double ConcessionsAmount { get; set; }
        public double CollectedOnBill { get; set; }
        public double DueCreated { get; set; }
        public double DueCollected { get; set; }
        public double RefundsGiven { get; set; }
        public double NetCollection { get; set; }
        public double PendingDue { get; set; }
    }

    public class ConsolidatedClosureSummaryDto
    {
        public int TotalFootfall { get; set; }
        public int TotalDischarges { get; set; }
        public double TotalGrossBilled { get; set; }
        public double TotalConcessions { get; set; }
        public double TotalNetBilled { get; set; }
        public double TotalCollectedOnBill { get; set; }
        public double TotalAdvancesCollected { get; set; }
        public double TotalAdvancesAdjusted { get; set; }
        public double TotalDueCollected { get; set; }
        public double TotalRefundsGiven { get; set; }
        public double GrandNetCollection { get; set; }
        public double GrandPendingDue { get; set; }
    }

    public class ShiftClosureReportRequest
    {
        public string? tenant_code { get; set; }
        public string? tenant_id { get; set; }
        public string? BranchName { get; set; }
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyContactNo { get; set; }
        public string? CompanyEmail { get; set; }
        public byte[]? LogoImage { get; set; }

        public string? cnttid { get; set; }
        public string? CounterName { get; set; }
        public int ShiftNo { get; set; }
        public string? ShiftMode { get; set; }
        public string? CashierName { get; set; }
        public DateTime? OpenedAt { get; set; }
        public DateTime? ClosedAt { get; set; }
        public string? ShiftStatus { get; set; } = "CLOSED";
        public string? CloseType { get; set; } = "MANUAL";

        public List<PaymentModeBreakdownDto> PaymentModes { get; set; } = new();

        public int TotalBillsCount { get; set; }
        public double DirectBillCollections { get; set; }
        public double AdvanceCollections { get; set; }
        public double DueCollections { get; set; }
        public double RefundsIssued { get; set; }
        public double NetCounterCollection { get; set; }

        public List<DenominationItemDto> Denominations { get; set; } = new();

        public double OpeningFloatAmount { get; set; }
        public double CountedPhysicalCash { get; set; }
        public double ExpectedCashAmount { get; set; }
        public double CashVarianceAmount { get; set; }
        public string? VarianceStatus { get; set; } = "BALANCED";

        public string? CashierRemarks { get; set; }
        public string? SupervisorRemarks { get; set; }
    }

    public class PaymentModeBreakdownDto
    {
        public string ModeName { get; set; } = "";
        public int TransactionsCount { get; set; }
        public double TotalAmount { get; set; }
    }

    public class DenominationItemDto
    {
        public int DenominationValue { get; set; }
        public int Count { get; set; }
        public double TotalAmount => DenominationValue * Count;
    }
}

