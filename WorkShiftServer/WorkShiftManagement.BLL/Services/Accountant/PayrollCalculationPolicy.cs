using System.Text.Json;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Accountant;

namespace WorkShiftManagement.BLL.Services.Accountant;

/// <summary>Pure calculation: does not consume carry-forward balances or change locked work.</summary>
public static class PayrollCalculationPolicy
{
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(7);

    private static DateOnly WorkDate(DateTime start) => DateOnly.FromDateTime(start.Add(LocalOffset));

    private static StaffSalaryHistory Salary(PayrollCalculationInputs input, Guid user, DateOnly date)
    {
        // Only ACTIVE or historical INACTIVE records are authoritative; never use unactivated SCHEDULED records.
        var rawMatches = input.Salaries
            .Where(s => s.UserId == user
                && s.Status is "ACTIVE" or "INACTIVE"
                && s.EffectiveFrom <= date
                && (s.EffectiveTo == null || s.EffectiveTo >= date))
            .ToList();
        var matches = WorkShiftManagement.DAL.Policies.Requests.StaffSalaryHistoryTimeline.FilterAuthoritativeForDate(rawMatches);
        if (matches.Count != 1)
            throw new InvalidOperationException($"Date {date:dd/MM/yyyy}: missing salary rate or overlapping salary intervals detected.");
        var salary = matches[0];
        if (salary.HourlyRate <= 0
            || salary.Contract.UserId != user
            || salary.Contract.BranchId != input.Period.BranchId
            || salary.Contract.Status is "CANCELLED" or "REJECTED" or "DRAFT" or "PENDING_STAFF"
            || salary.Contract.ApprovedAt == null
            || salary.Contract.StaffAcceptedAt == null
            || salary.Contract.StartDate > date
            || (salary.Contract.EndDate.HasValue && salary.Contract.EndDate < date))
            throw new InvalidOperationException($"Date {date:dd/MM/yyyy}: invalid salary rate or contract for this employee and branch.");
        return salary;
    }

    public const decimal WeeklyDeductionCapRate = 0.30m;

    // The supplied database uses unconstrained NUMERIC. Preserve decimal results; do not round intermediate hours.
    private static decimal Money(decimal value)
    {
        if (value < 0)
            throw new InvalidOperationException("Monetary amount cannot be negative.");
        return value;
    }

    public static decimal WeeklyDeductionCap(decimal workPay) => Money(workPay) * WeeklyDeductionCapRate;

    public sealed record ResolvedAdjustments(
        IReadOnlyList<EmployeeRewardCompensation> Rewards,
        IReadOnlyList<EmployeeRewardCompensation> EffectivePenalties);

    public static ResolvedAdjustments ResolveAdjustments(PayrollCalculationInputs input, Guid user)
    {
        var period = input.Period;
        var userAdjustments = input.Adjustments
            .Where(a => a.UserId == user && !a.IsDeleted)
            .ToList();

        if (userAdjustments.Any(a =>
            (a.PayrollPeriodId.HasValue && a.PayrollPeriodId.Value != period.PayrollPeriodId)
                || (a.User != null && a.User.BranchId != period.BranchId)
                || a.Amount < 0
                || a.AdjustmentType is not ("REWARD" or "PENALTY")
                || a.RevisionNo < 1))
        {
            throw new InvalidOperationException("Reward or compensation source record violates period, branch, type, amount, or revision invariants.");
        }

        var rawRewards = userAdjustments
            .Where(a => a.AdjustmentType == "REWARD")
            .ToList();
        if (rawRewards.Any(r => r.RootCompensationId.HasValue || r.RevisionNo != 1))
            throw new InvalidOperationException("Employee Reward records cannot use compensation revision chains.");

        var rewards = rawRewards
            .Where(r => r.ApprovalStatus == "APPROVED")
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.RewardCompensationId)
            .ToList();

        var penalties = userAdjustments
            .Where(a => a.AdjustmentType == "PENALTY")
            .ToList();

        if (penalties.Any(p =>
            p.RootCompensationId == p.RewardCompensationId
                || (!p.RootCompensationId.HasValue && p.RevisionNo != 1)
                || (p.RootCompensationId.HasValue && p.RevisionNo <= 1)))
        {
            throw new InvalidOperationException("Compensation revision metadata is inconsistent.");
        }

        var selectedPenalties = new List<(EmployeeRewardCompensation Root, EmployeeRewardCompensation Effective)>();
        foreach (var group in penalties.GroupBy(p => p.RootCompensationId ?? p.RewardCompensationId))
        {
            var members = group.ToList();
            if (members.Select(m => m.RevisionNo).Distinct().Count() != members.Count)
                throw new InvalidOperationException($"Duplicate revision numbers detected for compensation #{group.Key}.");

            var root = members.SingleOrDefault(m => !m.RootCompensationId.HasValue && m.RewardCompensationId == group.Key)
                ?? throw new InvalidOperationException($"Orphaned compensation revision detected for missing root #{group.Key}.");

            if (members.Any(m => m.UserId != root.UserId || m.PayrollPeriodId != root.PayrollPeriodId))
                throw new InvalidOperationException($"Compensation revision family #{root.RewardCompensationId} has mismatched employee or payroll period.");

            var approvedMembers = members
                .Where(m => m.ApprovalStatus == "APPROVED")
                .ToList();

            if (approvedMembers.Count == 0)
                continue;

            if (root.ApprovalStatus != "APPROVED")
                throw new InvalidOperationException($"Compensation #{root.RewardCompensationId} has an approved revision while root is not APPROVED.");

            // Effective compensation is strictly the highest APPROVED RevisionNo; FIFO order remains anchored to Root.
            var effective = approvedMembers
                .OrderByDescending(m => m.RevisionNo)
                .ThenByDescending(m => m.RewardCompensationId)
                .First();

            selectedPenalties.Add((root, effective));
        }

        var orderedEffectivePenalties = selectedPenalties
            .OrderBy(x => x.Root.CreatedAt)
            .ThenBy(x => x.Root.RewardCompensationId)
            .Select(x => x.Effective)
            .ToList();

        return new ResolvedAdjustments(rewards, orderedEffectivePenalties);
    }

    public static Payroll Build(PayrollCalculationInputs input, Guid user, Guid actor, DateTime now, bool refresh = false)
    {
        var period = input.Period;
        if (period.Status is not ("OPEN" or "CALCULATED")
            && !(refresh && (period.Status is "REVISION_REQUIRED" or "SUBMITTED")))
            throw new InvalidOperationException("Initial payroll calculation is only allowed when period is OPEN or CALCULATED.");
        if (period.ScheduleWeekId == null || period.StartDate > period.EndDate)
            throw new InvalidOperationException("Payroll period does not have a valid working schedule week or date range.");
        if (!input.EmployeeIds.Contains(user))
            throw new KeyNotFoundException("Staff member does not belong to this payroll period.");
        if (input.UnsettledPriorEmployees.Contains(user))
            throw new InvalidOperationException("Prior payroll period for this employee is not settled; official Carry Forward cannot be determined.");
        if (!refresh && input.Payrolls.Any(p => p.UserId == user))
            throw new InvalidOperationException("Staff member already has a Payroll. Rejected payroll must be processed via correction/versioning workflow.");
        var sheets = input.Timesheets.Where(t => t.UserId == user).ToList();
        if (sheets.Count != 1 || sheets[0].Status != "REVIEWED" || sheets[0].ReviewedAt == null)
            throw new InvalidOperationException("Staff member must have exactly one REVIEWED timesheet with approval timestamp.");
        var sheet = sheets[0];
        if (sheet.TimesheetAdjustmentRequests.Any(r => r.Status == "PENDING"))
            throw new InvalidOperationException("Pending timesheet adjustment requests exist that have not been processed by Manager.");
        if (sheet.User.BranchId != period.BranchId
            || sheet.TotalWorkMinutes < 0
            || sheet.IncompleteShiftCount != 0)
            throw new InvalidOperationException("Timesheet belongs to wrong branch, has invalid minutes, or contains incomplete shifts.");
        var assignments = input.Assignments
            .Where(a => a.UserId == user)
            .OrderBy(a => a.Shift.ScheduledStartAt)
            .ThenBy(a => a.AssignmentId)
            .ToList();
        if (assignments.Count != sheet.TotalAssignedShifts || assignments.Any(a => a.Attendance == null))
            throw new InvalidOperationException("Shift and attendance details are incomplete compared to approved Timesheet.");
        if (assignments.Any(a => a.Attendance!.ActualWorkingMinutes < 0
                || a.Attendance.UpdatedAt > sheet.ReviewedAt
                || a.UpdatedAt > sheet.ReviewedAt
                || a.Shift.UpdatedAt > sheet.ReviewedAt))
            throw new InvalidOperationException("Shift or attendance data has changed after review or contains invalid minutes; cannot be used as snapshot.");
        if (assignments.Sum(a => (long)a.Attendance!.ActualWorkingMinutes) != sheet.TotalWorkMinutes
            || assignments.Sum(a => (long)a.Attendance!.TotalLateMinutes) != sheet.TotalLateMinutes
            || assignments.Sum(a => (long)a.Attendance!.ChargeableLateMinutes) != sheet.ChargeableLateMinutes
            || assignments.Sum(a => (long)a.Attendance!.TotalEarlyLeaveMinutes) != sheet.TotalEarlyLeaveMinutes
            || assignments.Sum(a => (long)a.Attendance!.ChargeableEarlyLeaveMinutes) != sheet.ChargeableEarlyLeaveMinutes)
            throw new InvalidOperationException("Work details do not match REVIEWED timesheet. Accountant cannot unilaterally modify work minutes.");
        var dated = assignments.Select(a => (Assignment: a, Date: WorkDate(a.Shift.ScheduledStartAt))).ToList();
        if (dated.Any(x => x.Date < period.StartDate || x.Date > period.EndDate))
            throw new InvalidOperationException("Shift falls outside of payroll period boundaries.");
        var salaryDates = dated.Select(x => x.Date).Distinct().ToList();
        if (salaryDates.Count == 0)
        {
            // No-shift edge case (e.g. midweek contract start/end or 0 shifts): pick first date in period covered by an active/historical salary.
            DateOnly? fallbackDate = null;
            for (var d = period.StartDate; d <= period.EndDate; d = d.AddDays(1))
            {
                if (input.Salaries.Any(s => s.UserId == user
                        && s.Status is "ACTIVE" or "INACTIVE"
                        && s.EffectiveFrom <= d
                        && (s.EffectiveTo == null || s.EffectiveTo >= d)
                        && s.Contract.StartDate <= d
                        && (!s.Contract.EndDate.HasValue || s.Contract.EndDate >= d)))
                {
                    fallbackDate = d;
                    break;
                }
            }
            salaryDates.Add(fallbackDate ?? period.StartDate);
        }
        var salaryByDate = salaryDates.ToDictionary(d => d, d => Salary(input, user, d));
        var firstSalary = salaryByDate.OrderBy(x => x.Key).First().Value;
        var payroll = new Payroll
        {
            UserId = user,
            PayrollPeriodId = period.PayrollPeriodId,
            BranchId = period.BranchId,
            TimesheetId = sheet.TimesheetId,
            SalaryHistoryId = firstSalary.SalaryHistoryId,
            EmployeeFullNameSnapshot = sheet.User.FullName,
            EmployeePositionSnapshot = firstSalary.Contract.EmployeePositionSnapshot,
            BranchNameSnapshot = period.BranchNameSnapshot,
            HourlyRateSnapshot = firstSalary.HourlyRate,
            // Hours/quantity are display summaries. All money uses the original integer minutes.
            TotalWorkHours = sheet.TotalWorkMinutes / 60m,
            Status = "CALCULATED",
            VersionNo = 1,
            CalculatedBy = actor,
            CalculatedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        var workSnapshots = new List<object>();
        foreach (var (assignment, date) in dated)
        {
            var attendance = assignment.Attendance!;
            var salary = salaryByDate[date];
            var holiday = input.Holidays.SingleOrDefault(h => h.IsActive && h.HolidayDate == date);
            HolidayPayRule? rule = null;
            if (holiday != null)
            {
                rule = Admin.HolidayPayrollPolicy.ResolveForDate(input.HolidayRules, date);
            }
            var multiplier = rule?.PayMultiplier ?? 1m;
            var amount = Money(attendance.ActualWorkingMinutes * salary.HourlyRate * multiplier / 60m);
            payroll.PayrollDetails.Add(new PayrollDetail
            {
                Type = "WORK",
                ItemCode = $"WORK-{assignment.AssignmentId}",
                Description = $"{date:dd/MM/yyyy} - {assignment.Shift.ShiftNameSnapshot}",
                SalaryHistoryId = salary.SalaryHistoryId,
                PublicHolidayId = holiday?.PublicHolidayId,
                HolidayPayRuleId = rule?.HolidayPayRuleId,
                WorkFrom = date,
                WorkTo = date,
                Quantity = attendance.ActualWorkingMinutes / 60m,
                Rate = salary.HourlyRate,
                Multiplier = multiplier,
                Amount = amount,
                CreatedAt = now,
                Note = $"payable_minutes={attendance.ActualWorkingMinutes}; pay calculated directly from payable minutes"
            });
            workSnapshots.Add(new
            {
                sourceAssignmentId = assignment.AssignmentId,
                sourceAttendanceId = attendance.AttendanceId,
                workDate = date,
                shiftNameSnapshot = assignment.Shift.ShiftNameSnapshot,
                scheduledStartAt = attendance.ShiftStartAtSnapshot,
                scheduledEndAt = attendance.ShiftEndAtSnapshot,
                breakMinutesSnapshot = 0,
                checkInTime = attendance.CheckInTime,
                checkOutTime = attendance.CheckOutTime,
                attendanceStatusSnapshot = attendance.Status,
                actualWorkingMinutes = attendance.ActualWorkingMinutes,
                payableMinutes = attendance.ActualWorkingMinutes,
                totalLateMinutes = attendance.TotalLateMinutes,
                excusedLateMinutes = attendance.ExcusedLateMinutes,
                chargeableLateMinutes = attendance.ChargeableLateMinutes,
                totalEarlyLeaveMinutes = attendance.TotalEarlyLeaveMinutes,
                excusedEarlyLeaveMinutes = attendance.ExcusedEarlyLeaveMinutes,
                chargeableEarlyLeaveMinutes = attendance.ChargeableEarlyLeaveMinutes,
                // Financial inputs belong in payroll_details, so RATE/REWARD corrections preserve this work snapshot.
                displayOrder = workSnapshots.Count + 1
            });
        }
        payroll.WorkInputSnapshot = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            timesheetId = sheet.TimesheetId,
            reviewedAt = sheet.ReviewedAt,
            totalPayableMinutes = sheet.TotalWorkMinutes,
            workDetails = workSnapshots
        });
        var resolvedAdjustments = ResolveAdjustments(input, user);
        foreach (var reward in resolvedAdjustments.Rewards)
            payroll.PayrollDetails.Add(new PayrollDetail
            {
                Type = "REWARD",
                RewardCompensationId = reward.RewardCompensationId,
                ItemCode = $"REWARD-{reward.RewardCompensationId}",
                Description = reward.AdjustmentName,
                Note = reward.Reason,
                Amount = Money(reward.Amount),
                Multiplier = 1,
                CreatedAt = now
            });
        payroll.WorkPay = Money(payroll.PayrollDetails.Where(d => d.Type == "WORK").Sum(d => d.Amount));
        payroll.TotalReward = Money(payroll.PayrollDetails.Where(d => d.Type == "REWARD").Sum(d => d.Amount));
        payroll.GrossSalary = Money(payroll.WorkPay + payroll.TotalReward);
        // Phase 5: Single weekly deduction budget shared FIFO across old Carry Forward then current-period penalties.
        // Reward never increases the weekly deduction cap.
        var deductionBudget = WeeklyDeductionCap(payroll.WorkPay);
        var available = deductionBudget;
        void Deduct(PayrollDetail detail)
        {
            detail.Amount = Money(detail.Amount);
            detail.AppliedAmount = Math.Min(available, detail.Amount);
            available -= detail.AppliedAmount.Value;
            detail.Multiplier = 1;
            detail.CreatedAt = now;
            payroll.PayrollDetails.Add(detail);
        }
        foreach (var carry in input.CarryForwards
            .Where(c => c.UserId == user
                && c.Status is "OPEN" or "PARTIALLY_APPLIED" && c.RemainingAmount > 0)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.CarryForwardId))
        {
            if (carry.SourcePayroll.UserId != user
                || carry.SourcePayroll.Status != "PAID"
                || carry.SourcePayroll.PayrollPeriodId == period.PayrollPeriodId
                || carry.SourcePayroll.PayrollPeriod.EndDate >= period.StartDate
                || carry.SourcePayrollDetail.PayrollId != carry.SourcePayrollId
                || carry.SourcePayrollDetail.PayrollDetailId != carry.SourcePayrollDetailId
                || carry.RemainingAmount > carry.OriginalAmount)
                throw new InvalidOperationException("Carry Forward record has mismatched employee/source payroll or invalid remaining balance.");
            Deduct(new PayrollDetail
            {
                Type = "CARRY_FORWARD_DEDUCTION",
                CarryForwardId = carry.CarryForwardId,
                ItemCode = $"CF-{carry.CarryForwardId}",
                Description = carry.Reason,
                Amount = carry.RemainingAmount
            });
        }
        // Deterministic order within NEW deductions: Manager penalties (FIFO by root CreatedAt), then attendance penalties.
        foreach (var penalty in resolvedAdjustments.EffectivePenalties)
            Deduct(new PayrollDetail
            {
                Type = "PENALTY",
                RewardCompensationId = penalty.RewardCompensationId,
                ItemCode = $"PENALTY-{penalty.RewardCompensationId}",
                Description = penalty.AdjustmentName,
                Note = penalty.Reason,
                Amount = penalty.Amount
            });
        payroll.TotalPenalty = Money(payroll.PayrollDetails.Where(d => d.Type == "PENALTY").Sum(d => d.Amount));
        payroll.AttendanceDeduction = Money(payroll.PayrollDetails.Where(d => d.Type == "ATTENDANCE_DEDUCTION").Sum(d => d.Amount));
        payroll.CarryForwardDeduction = payroll.PayrollDetails
            .Where(d => d.Type == "CARRY_FORWARD_DEDUCTION")
            .Sum(d => d.AppliedAmount ?? 0);
        payroll.DeferredDeductionAmount = payroll.PayrollDetails
            .Where(d => d.Type is "PENALTY" or "ATTENDANCE_DEDUCTION")
            .Sum(d => d.Amount - (d.AppliedAmount ?? 0));
        payroll.TotalDeduction = payroll.PayrollDetails.Sum(d => d.AppliedAmount ?? 0);
        if (payroll.TotalDeduction > deductionBudget || payroll.TotalDeduction > payroll.GrossSalary)
            throw new InvalidOperationException("Calculated payroll deductions exceed Weekly Deduction Cap (30% of WorkPay) or GrossSalary.");
        payroll.NetSalary = Money(payroll.GrossSalary - payroll.TotalDeduction);
        var order = 0;
        foreach (var detail in payroll.PayrollDetails)
            detail.DisplayOrder = ++order;
        return payroll;
    }
}
