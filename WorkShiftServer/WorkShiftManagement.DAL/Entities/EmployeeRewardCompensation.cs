using System;
using System.Collections.Generic;

namespace WorkShiftManagement.DAL.Entities;

public partial class EmployeeRewardCompensation
{
    public int RewardCompensationId { get; set; }

    public Guid UserId { get; set; }

    public string AdjustmentType { get; set; } = null!;

    public int? PayrollPeriodId { get; set; }

    public int? PayrollId { get; set; }

    public string AdjustmentName { get; set; } = null!;

    public decimal Amount { get; set; }

    public string Reason { get; set; } = null!;

    public Guid CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public bool IsDeleted { get; set; }

    public Guid? DeletedBy { get; set; }

    public DateTime? DeletedAt { get; set; }

    public string? DeletionReason { get; set; }

    public string? ApprovalStatus { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public Guid? RejectedBy { get; set; }

    public DateTime? RejectedAt { get; set; }

    public string? ReviewNote { get; set; }

    public DateOnly? AdjustmentDate { get; set; }

    public int? RootCompensationId { get; set; }

    public int RevisionNo { get; set; } = 1;

    public int? PayrollCorrectionRequestId { get; set; }

    public virtual User? ApprovedByNavigation { get; set; }

    public virtual User CreatedByNavigation { get; set; } = null!;

    public virtual User? DeletedByNavigation { get; set; }

    public virtual ICollection<EmployeeRewardCompensation> InverseRootCompensation { get; set; } = new List<EmployeeRewardCompensation>();

    public virtual Payroll? Payroll { get; set; }

    public virtual PayrollCorrectionRequest? PayrollCorrectionRequest { get; set; }

    public virtual ICollection<PayrollDetail> PayrollDetails { get; set; } = new List<PayrollDetail>();

    public virtual PayrollPeriod? PayrollPeriod { get; set; }

    public virtual User? RejectedByNavigation { get; set; }

    public virtual EmployeeRewardCompensation? RootCompensation { get; set; }

    public virtual User User { get; set; } = null!;
}
