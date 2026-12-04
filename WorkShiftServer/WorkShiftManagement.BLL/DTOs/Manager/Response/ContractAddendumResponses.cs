using System;

namespace WorkShiftManagement.BLL.DTOs.Manager.Response;

public class ManagerContractAddendumResponse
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

public class RegionalWageOptionResponse
{
    public int RegionalMinimumWageId { get; set; }
    public string WageName { get; set; } = string.Empty;
    public decimal MinimumHourlyRate { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public class MinimumWageAddendumPreviewResponse
{
    public bool IsEligible { get; set; }
    public string CaseType { get; set; } = string.Empty; // A, B, C, D, INVALID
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

public class BulkAddendumOperationItemResult
{
    public int? ContractId { get; set; }
    public int? AddendumId { get; set; }
    public string? AddendumNumber { get; set; }
    public string StaffFullName { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty; // CREATED, SENT, APPROVED, SKIPPED, FAILED
    public string Message { get; set; } = string.Empty;
}

public class BulkAddendumOperationResponse
{
    public int RequestedCount { get; set; }
    public int SucceededCount { get; set; }
    public int SkippedCount { get; set; }
    public int FailedCount { get; set; }
    public List<BulkAddendumOperationItemResult> Results { get; set; } = [];
}
