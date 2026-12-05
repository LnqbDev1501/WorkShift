using System;
using System.ComponentModel.DataAnnotations;

namespace UI_Admin.Models.Manager;

public class ManagerContractAddendumViewModel
{
    public int AddendumId { get; set; }
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string AddendumNumber { get; set; } = string.Empty;
    public string AddendumType { get; set; } = string.Empty;
    public int? PreviousAddendumId { get; set; }
    public string? PreviousAddendumNumber { get; set; }

    public int? RegionalMinimumWageId { get; set; }
    public string? RegionalMinimumWageName { get; set; }
    public decimal? OldHourlyRate { get; set; }
    public decimal? NewHourlyRate { get; set; }
    public decimal? MinimumHourlyRateSnapshot { get; set; }

    public DateOnly EffectiveFrom { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Terms { get; set; }
    public string Status { get; set; } = string.Empty;

    public bool HasPdf { get; set; }
    public string? TemplateVersion { get; set; }
    public DateTime? PdfGeneratedAt { get; set; }

    public Guid CreatedBy { get; set; }
    public string? CreatedByManagerName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? SentToStaffAt { get; set; }
    public DateTime? StaffAcceptedAt { get; set; }
    public DateTime? StaffRejectedAt { get; set; }
    public string? StaffRejectionReason { get; set; }
    public Guid? ApprovedBy { get; set; }
    public string? ApprovedByManagerName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public string? CancelledByManagerName { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }

    public bool CanEdit { get; set; }
    public bool CanSend { get; set; }
    public bool CanApprove { get; set; }
    public bool CanReturnToDraft { get; set; }
    public bool CanCancel { get; set; }
}

public class RegionalWageOptionViewModel
{
    public int RegionalMinimumWageId { get; set; }
    public string WageName { get; set; } = string.Empty;
    public decimal MinimumHourlyRate { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public class MinimumWageAddendumPreviewViewModel
{
    public bool IsEligible { get; set; }
    public string CaseType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int RegionalMinimumWageId { get; set; }
    public string WageName { get; set; } = string.Empty;
    public string WageStatus { get; set; } = string.Empty;
    public DateOnly? WageEffectiveFrom { get; set; }
    public decimal EffectiveContractualHourlyRate { get; set; }
    public decimal ActualHourlyRate { get; set; }
    public decimal NewMinimumHourlyRate { get; set; }
    public decimal? SuggestedNewHourlyRate { get; set; }
}

public class CreateContractAddendumInputModel
{
    [Required]
    public string AddendumType { get; set; } = "OTHER";
    public int? PreviousAddendumId { get; set; }
    public int? RegionalMinimumWageId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    [Required]
    public string Reason { get; set; } = string.Empty;
    public string? Terms { get; set; }
}

public class UpdateContractAddendumInputModel
{
    public int? PreviousAddendumId { get; set; }
    public int? RegionalMinimumWageId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    [Required]
    public string Reason { get; set; } = string.Empty;
    public string? Terms { get; set; }
}

public class RegionalMinimumWageImpactListViewModel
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
    public List<RegionalMinimumWageImpactItemViewModel> Items { get; set; } = [];
}

public class RegionalMinimumWageImpactItemViewModel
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
    public string CaseType { get; set; } = string.Empty;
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

public class BulkAddendumUiResultViewModel
{
    public string ActionName { get; set; } = string.Empty;
    public BulkAddendumOperationResponseViewModel Result { get; set; } = new();
}

public class BulkAddendumOperationItemResultViewModel
{
    public int? ContractId { get; set; }
    public int? AddendumId { get; set; }
    public string? AddendumNumber { get; set; }
    public string StaffFullName { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class BulkAddendumOperationResponseViewModel
{
    public int RequestedCount { get; set; }
    public int SucceededCount { get; set; }
    public int SkippedCount { get; set; }
    public int FailedCount { get; set; }
    public List<BulkAddendumOperationItemResultViewModel> Results { get; set; } = [];
}
