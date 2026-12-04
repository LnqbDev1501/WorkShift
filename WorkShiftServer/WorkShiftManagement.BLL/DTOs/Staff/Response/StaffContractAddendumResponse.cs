using System;

namespace WorkShiftManagement.BLL.DTOs.Staff.Response;

public class StaffContractAddendumResponse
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

    public string? CreatedByManagerName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentToStaffAt { get; set; }
    public DateTime? StaffAcceptedAt { get; set; }
    public DateTime? StaffRejectedAt { get; set; }
    public string? StaffRejectionReason { get; set; }
    public string? ApprovedByManagerName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }

    public bool CanAccept { get; set; }
    public bool CanReject { get; set; }
}
