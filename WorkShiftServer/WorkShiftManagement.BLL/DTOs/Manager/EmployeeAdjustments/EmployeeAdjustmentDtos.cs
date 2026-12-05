using System.ComponentModel.DataAnnotations;
namespace WorkShiftManagement.BLL.DTOs.Manager.EmployeeAdjustments;

public sealed class EmployeeAdjustmentQuery
{
    [StringLength(200)] public string? Keyword { get; set; }
    public Guid? UserId { get; set; }
    [Range(1, int.MaxValue)] public int? PayrollPeriodId { get; set; }
    [Range(1, int.MaxValue)] public int? BranchId { get; set; }
    public string? ApprovalStatus { get; set; }
    public DateOnly? CreatedFrom { get; set; }
    public DateOnly? CreatedTo { get; set; }
    [Range(1, int.MaxValue / 100)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}
public sealed class SaveEmployeeAdjustmentRequest
{
    public Guid UserId { get; set; }
    [Range(1, int.MaxValue)] public int? PayrollPeriodId { get; set; }
    public DateOnly? AdjustmentDate { get; set; }
    [Required, StringLength(100)] public string AdjustmentName { get; set; } = "";
    [Range(typeof(decimal), "0.01", "9999999999999999.99", ErrorMessage = "Amount must be greater than 0.")]
    public decimal Amount { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = "";
}
public sealed class ReviewEmployeeAdjustmentRequest
{
    [StringLength(1000)] public string? ReviewNote { get; set; }
}
public sealed class RequestCompensationAdjustmentRequest
{
    [Range(typeof(decimal), "0.01", "9999999999999999.99", ErrorMessage = "Proposed new amount must be greater than 0.")]
    public decimal NewAmount { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = "";
    [Range(1, int.MaxValue)] public int? PayrollCorrectionRequestId { get; set; }
}
public sealed class CompensationRevisionItemResponse
{
    public int RewardCompensationId { get; set; }
    /// <summary>Deprecated JSON alias kept for clients still reading the pre-rename field. Read-only; prefer the Compensation-named property.</summary>
    [System.Obsolete("Use the RewardCompensation-named property.")]
    public int RewardPenaltyId => RewardCompensationId;
    public int? RootCompensationId { get; set; }
    public int RevisionNo { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = "";
    public string ApprovalStatus { get; set; } = "";
    public int? PayrollCorrectionRequestId { get; set; }
    public Guid CreatedBy { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? ReviewedByName { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public bool IsEffective { get; set; }
}
public sealed class EligibleCorrectionOptionResponse
{
    public int CorrectionRequestId { get; set; }
    public int PayrollId { get; set; }
    public int PayrollVersionNo { get; set; }
    public string Reason { get; set; } = "";
    public DateTime ResponseDeadlineAt { get; set; }
    public string Status { get; set; } = "";
}
public sealed class CompensationRevisionHistoryResponse
{
    public int RootCompensationId { get; set; }
    public string AdjustmentName { get; set; } = "";
    public Guid UserId { get; set; }
    public string EmployeeName { get; set; } = "";
    public DateOnly? AdjustmentDate { get; set; }
    public int? PayrollPeriodId { get; set; }
    public string PeriodCode { get; set; } = "";
    public string PeriodStatus { get; set; } = "";
    public decimal OriginalAmount { get; set; }
    public decimal EffectiveAmount { get; set; }
    public bool HasPendingAdjustment { get; set; }
    public bool CanRequestAdjustment { get; set; }
    public List<CompensationRevisionItemResponse> Revisions { get; set; } = [];
    public List<EligibleCorrectionOptionResponse> EligibleCorrectionRequests { get; set; } = [];
}
public sealed class EmployeeAdjustmentResponse
{
    public int RewardCompensationId { get; set; }
    /// <summary>Deprecated JSON alias kept for clients still reading the pre-rename field. Read-only; prefer the Compensation-named property.</summary>
    [System.Obsolete("Use the RewardCompensation-named property.")]
    public int RewardPenaltyId => RewardCompensationId;
    public string AdjustmentType { get; set; } = "";
    public int? RootCompensationId { get; set; }
    public int RevisionNo { get; set; } = 1;
    public int? PayrollCorrectionRequestId { get; set; }
    public bool IsAdjustment => RootCompensationId.HasValue;
    public Guid UserId { get; set; }
    public string EmployeeName { get; set; } = "";
    public int BranchId { get; set; }
    public string BranchName { get; set; } = "";
    public int? PayrollPeriodId { get; set; }
    public DateOnly? AdjustmentDate { get; set; }
    public string PeriodCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public string PeriodStatus { get; set; } = "";
    public string AdjustmentName { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal OriginalAmount { get; set; }
    public decimal EffectiveAmount { get; set; }
    public decimal AmountDifference => Amount - EffectiveAmount;
    public string Reason { get; set; } = "";
    public string ApprovalStatus { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public string? ApprovedByName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? RejectedBy { get; set; }
    public string? RejectedByName { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? ReviewNote { get; set; }
    public bool CanUpdate { get; set; }
    public bool CanDelete { get; set; }
    public bool CanApprove { get; set; }
    public bool CanReject { get; set; }
    public bool HasPendingAdjustment { get; set; }
    public bool CanRequestAdjustment { get; set; }
    public List<CompensationRevisionItemResponse> Revisions { get; set; } = [];
    public List<EligibleCorrectionOptionResponse> EligibleCorrectionRequests { get; set; } = [];
}
public sealed class PayrollPeriodOptionResponse
{
    public int? PayrollPeriodId { get; set; }
    public DateOnly? AdjustmentDate { get; set; }
    public string PeriodCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Status { get; set; } = "";
}
