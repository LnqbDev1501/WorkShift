using System;
using System.Collections.Generic;

namespace WorkShiftManagement.BLL.DTOs.Manager.Response;

public class ManagerEmploymentContractDetailResponse
{
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = null!;
    public string Status { get; set; } = null!;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal? MaxDailyWorkingHours { get; set; }
    public decimal? MaxWeeklyWorkingHours { get; set; }
    public decimal? ApplicableRuleMaxDailyHours { get; set; }
    public decimal? ApplicableRuleMaxWeeklyHours { get; set; }
    public string? ApplicableWorkingTimeRuleName { get; set; }
    public string? ContractTerms { get; set; }
    public int? ReplacesContractId { get; set; }

    public Guid StaffUserId { get; set; }
    public string EmployeeFullName { get; set; } = null!;
    public string EmployeePhone { get; set; } = null!;
    public string EmployeeAddress { get; set; } = null!;
    public string EmployeeIdentityNo { get; set; } = null!;
    public string EmployeePosition { get; set; } = null!;

    public int BranchId { get; set; }
    public string BranchName { get; set; } = null!;
    public string BranchAddress { get; set; } = null!;
    public int RegionId { get; set; }
    public string RegionName { get; set; } = null!;

    public Guid CreatedBy { get; set; }
    public string? CreatedByManagerName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? SentToStaffAt { get; set; }
    public DateTime? StaffAcceptedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public string? ApprovedByManagerName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? TerminationReason { get; set; }
    public DateTime? TerminationEffectiveAt { get; set; }
    public Guid? TerminatedBy { get; set; }
    public DateTime? TerminatedAt { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public string? ManagerRejectionComment { get; set; }

    public bool HasPdf { get; set; }
    public string? ContractTemplateVersion { get; set; }
    public int? OpenChangeRequestId { get; set; }
    public string? OpenChangeRequestStatus { get; set; }
    public bool HasPendingChangeRequest { get; set; }
    public bool CanApprove { get; set; }
    public string? CannotApproveReason { get; set; }
    public bool CanReturnToDraft { get; set; }

    // Termination Warnings
    public int TerminationWarningCount { get; set; }
    public bool CanTerminateEarly { get; set; }
    public bool IsStaffCurrentlyInShift { get; set; }
    public string? StaffInShiftMessage { get; set; }
    public List<ContractTerminationWarningDto> TerminationWarnings { get; set; } = new();
}
