using System;
using System.Collections.Generic;

namespace WorkShiftManagement.BLL.DTOs.Admin.Response;

public class RegionalMinimumWageImpactListResponse
{
    public int RegionalMinimumWageId { get; set; }
    public string WageName { get; set; } = string.Empty;
    public decimal? PreviousMinimumHourlyRate { get; set; }
    public decimal NewMinimumHourlyRate { get; set; }
    public string WageStatus { get; set; } = string.Empty;
    public DateOnly? EffectiveFrom { get; set; }
    public int RegionId { get; set; }
    public string RegionName { get; set; } = string.Empty;
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public int TotalAffectedContracts { get; set; }
    public int CaseACount { get; set; }
    public int CaseBCount { get; set; }
    public int CaseCCount { get; set; }
    public int CaseDCount { get; set; }
    public int RequiresAddendumCount { get; set; }
    public int RequiresSalaryHistoryCount { get; set; }
    public int ExistingAddendumCount { get; set; }
    public int PendingAddendumCount { get; set; }
    public bool IsCreationLocked { get; set; }
    public string? LockReason { get; set; }
    public List<RegionalMinimumWageImpactItemResponse> Items { get; set; } = [];
}

public class RegionalMinimumWageImpactItemResponse
{
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string ContractStatus { get; set; } = string.Empty;
    public Guid StaffUserId { get; set; }
    public string StaffFullName { get; set; } = string.Empty;
    public string EmployeePosition { get; set; } = string.Empty;
    public decimal OriginalContractHourlyRate { get; set; }
    public decimal EffectiveContractualHourlyRate { get; set; }
    public decimal ActualSalaryHourlyRate { get; set; }
    public decimal NewMinimumHourlyRate { get; set; }
    public string CaseType { get; set; } = string.Empty; // A, B, C, D
    public bool RequiresAddendum { get; set; }
    public bool RequiresSalaryHistory { get; set; }
    public bool HasExistingStatutorySalaryHistory { get; set; }
    public decimal? SuggestedAddendumNewRate { get; set; }
    public int? ExistingAddendumId { get; set; }
    public string? ExistingAddendumNumber { get; set; }
    public string? ExistingAddendumStatus { get; set; }
    public DateOnly? ExistingAddendumEffectiveFrom { get; set; }
    public bool ExistingAddendumStaffAccepted { get; set; }
    public bool CanBulkCreate { get; set; }
    public bool CanBulkSend { get; set; }
    public bool CanBulkApprove { get; set; }
    public string EligibilityReason { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
}
