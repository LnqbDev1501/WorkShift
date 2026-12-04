using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace UI_Admin.Models.Staff.Contract;

public class StaffContractListViewModel
{
    public IReadOnlyList<StaffContractListItemViewModel> Items { get; set; } = [];
    public string? Search { get; set; }
    public string? StatusFilter { get; set; }
    public string? StartDateFrom { get; set; }
    public string? StartDateTo { get; set; }
    public string? ErrorMessage { get; set; }
}

public class StaffContractListItemViewModel
{
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal? MaxDailyWorkingHours { get; set; }
    public decimal? MaxWeeklyWorkingHours { get; set; }
    public decimal? ApplicableRuleMaxDailyHours { get; set; }
    public decimal? ApplicableRuleMaxWeeklyHours { get; set; }
    public string? ApplicableWorkingTimeRuleName { get; set; }
    public string EmployeePosition { get; set; } = string.Empty;
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public int RegionId { get; set; }
    public string RegionName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? SentToStaffAt { get; set; }
    public DateTime? StaffAcceptedAt { get; set; }
    public string? ApprovedByManagerName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public bool HasPdf { get; set; }
}

public class StaffContractDetailViewModel
{
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal? MaxDailyWorkingHours { get; set; }
    public decimal? MaxWeeklyWorkingHours { get; set; }
    public decimal? ApplicableRuleMaxDailyHours { get; set; }
    public decimal? ApplicableRuleMaxWeeklyHours { get; set; }
    public string? ApplicableWorkingTimeRuleName { get; set; }
    public string EmployeePosition { get; set; } = string.Empty;
    public string? ContractTerms { get; set; }

    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public string BranchAddress { get; set; } = string.Empty;
    public int RegionId { get; set; }
    public string RegionName { get; set; } = string.Empty;

    public string? CreatedByManagerName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentToStaffAt { get; set; }
    public DateTime? StaffAcceptedAt { get; set; }
    public string? ApprovedByManagerName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public bool HasPdf { get; set; }

    public bool CanAccept { get; set; }
    public string? CannotAcceptReason { get; set; }

    public bool CanSubmitChangeRequest { get; set; }
    public string? CannotSubmitChangeRequestReason { get; set; }
    public int? OpenChangeRequestId { get; set; }
    public string? OpenChangeRequestStatus { get; set; }

    public string? TerminationReason { get; set; }
    public DateTime? TerminationEffectiveAt { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime? CancelledAt { get; set; }

    public IReadOnlyList<StaffContractChangeRequestViewModel> ChangeRequests { get; set; } = [];
    public SubmitStaffContractChangeRequestViewModel ChangeRequestForm { get; set; } = new();
    public IReadOnlyList<string> PositionOptions { get; set; } = [];
    public IReadOnlyList<StaffContractAddendumViewModel> Addendums { get; set; } = [];
}

public class StaffContractAddendumViewModel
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

public class StaffContractChangeRequestViewModel
{
    public int ChangeRequestId { get; set; }
    public int ContractId { get; set; }
    public string RequestType { get; set; } = string.Empty;
    public string? StaffComment { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? SubmittedAt { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public IReadOnlyList<StaffContractChangeRequestItemViewModel> Items { get; set; } = [];
}

public class StaffContractChangeRequestItemViewModel
{
    public int ChangeRequestItemId { get; set; }
    public string FieldName { get; set; } = string.Empty;
    public string? OriginalValue { get; set; }
    public string ProposedValue { get; set; } = string.Empty;
    public string? Reason { get; set; }
}

public class SubmitStaffContractChangeRequestViewModel
{
    public int ContractId { get; set; }

    public string RequestType { get; set; } = "CHANGE_REQUEST";

    [MaxLength(1000, ErrorMessage = "Employee notes cannot exceed 1,000 characters.")]
    public string? StaffComment { get; set; }

    [Required(ErrorMessage = "Please select the field to change.")]
    public string FieldName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter the proposed value.")]
    [MaxLength(500, ErrorMessage = "The proposed value cannot exceed 500 characters.")]
    public string ProposedValue { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "The reason cannot exceed 500 characters.")]
    public string? Reason { get; set; }
}
