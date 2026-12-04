using System;
using System.Collections.Generic;

namespace WorkShiftManagement.DAL.Entities;

public partial class ContractAddendum
{
    public int AddendumId { get; set; }

    public int ContractId { get; set; }

    public string AddendumNumber { get; set; } = null!;

    public string AddendumType { get; set; } = null!;

    public int? PreviousAddendumId { get; set; }

    public int? RegionalMinimumWageId { get; set; }

    public decimal? OldHourlyRate { get; set; }

    public decimal? NewHourlyRate { get; set; }

    public decimal? MinimumHourlyRateSnapshot { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    public string Reason { get; set; } = null!;

    public string? Terms { get; set; }

    public string Status { get; set; } = null!;

    public string? FilePath { get; set; }

    public string? TemplateVersion { get; set; }

    public DateTime? PdfGeneratedAt { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? SentToStaffAt { get; set; }

    public DateTime? StaffAcceptedAt { get; set; }

    public DateTime? StaffRejectedAt { get; set; }

    public string? StaffRejectionReason { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid? CancelledBy { get; set; }

    public DateTime? CancelledAt { get; set; }

    public string? CancellationReason { get; set; }

    public virtual User? ApprovedByNavigation { get; set; }

    public virtual User? CancelledByNavigation { get; set; }

    public virtual EmploymentContract Contract { get; set; } = null!;

    public virtual User CreatedByNavigation { get; set; } = null!;

    public virtual ICollection<ContractAddendum> InversePreviousAddendum { get; set; } = new List<ContractAddendum>();

    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    public virtual ContractAddendum? PreviousAddendum { get; set; }

    public virtual RegionalMinimumWage? RegionalMinimumWage { get; set; }

    public virtual ICollection<StaffSalaryHistory> StaffSalaryHistories { get; set; } = new List<StaffSalaryHistory>();
}
