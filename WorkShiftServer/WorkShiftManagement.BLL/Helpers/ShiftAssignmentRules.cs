using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Rules;

namespace WorkShiftManagement.BLL.Helpers;

internal static class ShiftAssignmentRules
{
    internal static void ValidateCapacity(WorkShift shift, ShiftEmployeeRequirement requirement)
    {
        if (shift.ShiftAssignments.Any(a => (a.Status is "ASSIGNED" or "COMPLETED") &&
            !shift.ShiftEmployeeRequirements.Any(r => r.ShiftRequirementId == a.ShiftRequirementId)))
            throw new InvalidOperationException("An existing assignment has an invalid employee requirement.");

        var occupied = shift.ShiftAssignments.Count(a => a.ShiftRequirementId == requirement.ShiftRequirementId &&
            (a.Status is "ASSIGNED" or "COMPLETED"));
        if (occupied >= requirement.RequiredCount)
            throw new InvalidOperationException("There are no remaining slots for this employee type.");
    }

    internal static void ValidateHistory(ShiftAssignment assignment, bool restoring)
    {
        if (assignment.Attendance != null || assignment.PayslipWorkDetails.Count != 0)
            throw new InvalidOperationException("The assignment has attendance or payroll data.");
        if (assignment.LeaveRequestAssignments.Any(l => restoring || l.Request.Status is "PENDING" or "APPROVED") ||
            assignment.TimeAdjustmentRequestDetails.Any(d => restoring || d.Request.Status is "PENDING" or "APPROVED") ||
            (restoring && (assignment.ShiftSwapRequestSourceAssignments.Any() ||
                assignment.ShiftSwapRequestTargetAssignments.Any())))
            throw new InvalidOperationException("Resolve the linked employee request before changing this assignment; assignments with request history cannot be restored.");
    }

    internal static DateOnly StartOfWeek(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    internal static DateTime ToUtc(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);

    internal static void ValidateContractWorkingTime(
        WorkShift candidate,
        List<WorkShift> others,
        EmploymentContract registrationContract,
        IReadOnlyList<EmploymentContract> weekContracts)
    {
        var (dailyLimit, contractWeeklyLimit) = GetContractLimits(registrationContract);
        var firstDay = DateOnly.FromDateTime(candidate.ScheduledStartAt.AddHours(7));
        var lastDay = DateOnly.FromDateTime(candidate.ScheduledEndAt.AddTicks(-1).AddHours(7));
        var shifts = others.Append(candidate).ToList();

        for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
        {
            var start = ToUtc(day);
            var dailyMinutes = shifts.Sum(s => MinutesWithin(s, start, start.AddDays(1)));
            if (dailyMinutes > dailyLimit + 0.000001)
                throw new InvalidOperationException(
                    $"The selected shift exceeds your contractual daily working hour limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(dailyLimit)} hours/day) on {day:yyyy-MM-dd}.");
        }

        var lastWeek = StartOfWeek(lastDay);
        for (var week = StartOfWeek(firstDay); week <= lastWeek; week = week.AddDays(7))
        {
            var weeklyMinutes = 0.0;
            var weeklyLimit = contractWeeklyLimit;
            for (var day = week; day < week.AddDays(7); day = day.AddDays(1))
            {
                var start = ToUtc(day);
                var minutes = shifts.Sum(s => MinutesWithin(s, start, start.AddDays(1)));
                if (minutes <= 0)
                    continue;

                var contract = ResolveContractForDate(day, registrationContract, weekContracts, requireOnMissing: true)!;
                var (_, limit) = GetContractLimits(contract);
                weeklyLimit = Math.Min(weeklyLimit, limit);
                weeklyMinutes += minutes;
            }

            if (weeklyMinutes > weeklyLimit + 0.000001)
                throw new InvalidOperationException(
                    $"The selected shift exceeds your contractual weekly working hour limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(weeklyLimit)} hours/week).");
        }
    }

    private static (int Daily, int Weekly) GetContractLimits(EmploymentContract contract)
    {
        if (contract.MaxDailyWorkingMinutes is not int daily || daily <= 0 ||
            contract.MaxWeeklyWorkingMinutes is not int weekly || weekly < daily)
            throw new InvalidOperationException(
                $"Employment contract {contract.ContractNumber} must have valid daily and weekly working hour limits. Contact your manager.");
        return (daily, weekly);
    }

    internal static void ValidateWorkingTime(
        WorkShift candidate,
        List<WorkShift> others,
        List<WorkingTimeRule> rules,
        EmploymentContract? activeContract = null,
        IReadOnlyList<EmploymentContract>? weekContracts = null)
    {
        EnsureConsistentWorkingMinutes(activeContract);

        var first = DateOnly.FromDateTime(candidate.ScheduledStartAt.AddHours(7));
        var last = DateOnly.FromDateTime(candidate.ScheduledEndAt.AddTicks(-1).AddHours(7));
        var all = others.Append(candidate).ToList();

        // 1. Validate daily limits across every Vietnam calendar day spanned by the candidate shift
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            var rule = WorkingTimeRuleLifecycle.SelectApplicable(rules, day)
                ?? throw new InvalidOperationException($"No working time rule applies on {day:yyyy-MM-dd}.");
            var contract = ResolveContractForDate(day, activeContract, weekContracts, requireOnMissing: false);
            var effectiveDaily = contract?.MaxDailyWorkingMinutes is int cDaily
                ? Math.Min(rule.MaxDailyMinutes, cDaily)
                : rule.MaxDailyMinutes;

            var dayStart = ToUtc(day);
            var dailyMinutes = all.Sum(s => MinutesWithin(s, dayStart, dayStart.AddDays(1)));
            if (dailyMinutes > effectiveDaily + 0.000001)
            {
                if (contract?.MaxDailyWorkingMinutes is int contractDaily &&
                    contractDaily < rule.MaxDailyMinutes &&
                    dailyMinutes <= rule.MaxDailyMinutes + 0.000001)
                {
                    throw new InvalidOperationException(
                        $"The selected shift exceeds your contractual daily working hour limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(contractDaily)} hours/day) on {day:yyyy-MM-dd}.");
                }

                throw new InvalidOperationException(
                    $"The assignment exceeds the daily working time limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(rule.MaxDailyMinutes)} hours/day) on {day:yyyy-MM-dd}.");
            }
        }

        // 2. Validate weekly limits (Monday-Sunday) using the lowest effective weekly cap across all relevant working days in the week
        var firstWeek = StartOfWeek(first);
        var lastWeek = StartOfWeek(last);
        for (var weekStart = firstWeek; weekStart <= lastWeek; weekStart = weekStart.AddDays(7))
        {
            var weekStartUtc = ToUtc(weekStart);
            var weeklyMinutes = all.Sum(s => MinutesWithin(s, weekStartUtc, weekStartUtc.AddDays(7)));

            int? minEffectiveWeekly = null;
            int? minRuleWeekly = null;
            int? minContractWeekly = null;

            for (var d = weekStart; d <= weekStart.AddDays(6); d = d.AddDays(1))
            {
                var dStartUtc = ToUtc(d);
                if (all.Sum(s => MinutesWithin(s, dStartUtc, dStartUtc.AddDays(1))) <= 0.000001)
                    continue;

                var rule = WorkingTimeRuleLifecycle.SelectApplicable(rules, d)
                    ?? throw new InvalidOperationException($"No working time rule applies on {d:yyyy-MM-dd}.");
                var requireHistoricalContract = weekContracts != null;
                var contract = ResolveContractForDate(d, activeContract, weekContracts, requireOnMissing: requireHistoricalContract);

                var effectiveWeekly = contract?.MaxWeeklyWorkingMinutes is int cWeekly
                    ? Math.Min(rule.MaxWeeklyMinutes, cWeekly)
                    : rule.MaxWeeklyMinutes;

                if (!minEffectiveWeekly.HasValue || effectiveWeekly < minEffectiveWeekly.Value)
                    minEffectiveWeekly = effectiveWeekly;
                if (!minRuleWeekly.HasValue || rule.MaxWeeklyMinutes < minRuleWeekly.Value)
                    minRuleWeekly = rule.MaxWeeklyMinutes;
                if (contract?.MaxWeeklyWorkingMinutes is int cw && (!minContractWeekly.HasValue || cw < minContractWeekly.Value))
                    minContractWeekly = cw;
            }

            if (minEffectiveWeekly.HasValue && weeklyMinutes > minEffectiveWeekly.Value + 0.000001)
            {
                if (minRuleWeekly.HasValue &&
                    minContractWeekly.HasValue &&
                    minContractWeekly.Value < minRuleWeekly.Value &&
                    weeklyMinutes <= minRuleWeekly.Value + 0.000001)
                {
                    throw new InvalidOperationException(
                        $"The selected shift exceeds your contractual weekly working hour limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(minContractWeekly)} hours/week).");
                }

                throw new InvalidOperationException(
                    $"The assignment exceeds the weekly working time limit ({ContractWorkingTimeHelper.FormatMinutesAsHours(minRuleWeekly)} hours/week).");
            }
        }
    }

    private static EmploymentContract? ResolveContractForDate(
        DateOnly day,
        EmploymentContract? activeContract,
        IReadOnlyList<EmploymentContract>? weekContracts,
        bool requireOnMissing)
    {
        if (activeContract != null && CoversDate(activeContract, day))
        {
            EnsureConsistentWorkingMinutes(activeContract);
            return activeContract;
        }

        if (weekContracts != null && weekContracts.Count > 0)
        {
            var matched = weekContracts
                .Where(c => CoversDate(c, day) &&
                    (c.Status == "ACTIVE" || ((c.Status is "EXPIRED" or "TERMINATED") && c.ApprovedAt.HasValue)))
                .OrderByDescending(c => c.Status == "ACTIVE")
                .ThenByDescending(c => c.ApprovedAt)
                .ThenByDescending(c => c.ContractId)
                .FirstOrDefault();

            if (matched != null)
            {
                EnsureConsistentWorkingMinutes(matched);
                return matched;
            }
        }

        if (requireOnMissing)
        {
            throw new InvalidOperationException(
                $"Cannot reliably determine the historical employment contract effective on {day:yyyy-MM-dd} during the transition week.");
        }

        return activeContract;
    }

    private static bool CoversDate(EmploymentContract contract, DateOnly day)
    {
        if (contract.StartDate > day)
            return false;
        if (contract.EndDate.HasValue && day > contract.EndDate.Value)
            return false;
        if (contract.TerminationEffectiveAt.HasValue)
        {
            var termVnDate = DateOnly.FromDateTime(contract.TerminationEffectiveAt.Value.AddHours(7));
            if (day >= termVnDate)
                return false;
        }
        return true;
    }

    private static void EnsureConsistentWorkingMinutes(EmploymentContract? contract)
    {
        if (contract != null && contract.MaxDailyWorkingMinutes.HasValue != contract.MaxWeeklyWorkingMinutes.HasValue)
        {
            throw new InvalidOperationException(
                $"Employment contract {contract.ContractNumber} has inconsistent working time limits (only one of daily/weekly limits is set).");
        }
    }

    private static double MinutesWithin(WorkShift shift, DateTime from, DateTime to)
    {
        var start = shift.ScheduledStartAt > from ? shift.ScheduledStartAt : from;
        var end = shift.ScheduledEndAt < to ? shift.ScheduledEndAt : to;
        if (end <= start) return 0;
        var duration = (shift.ScheduledEndAt - shift.ScheduledStartAt).TotalMinutes;
        if (duration <= 0)
            throw new InvalidOperationException("An existing shift has invalid working time data.");
        return (end - start).TotalMinutes;
    }
}
