using System;
using System.Collections.Generic;
using System.Globalization;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Rules;

namespace WorkShiftManagement.BLL.Helpers;

public static class ContractWorkingTimeHelper
{
    public const decimal IncrementHours = 0.25m;
    public const decimal MinHours = 0.25m;
    public const decimal MaxDailyHours = 24m;
    public const decimal MaxWeeklyHours = 168m;
    public const int MinutesPerHour = 60;

    public static int ToMinutes(decimal? hours, string fieldLabel, bool isWeekly)
    {
        if (!hours.HasValue)
            throw new ArgumentException($"{fieldLabel} is required.");

        var value = hours.Value;
        var maxHours = isWeekly ? MaxWeeklyHours : MaxDailyHours;

        if (value <= 0m)
            throw new ArgumentException($"{fieldLabel} must be greater than 0.");

        if (value % IncrementHours != 0m)
            throw new ArgumentException($"{fieldLabel} must be an exact multiple of 0.25 hours (15 minutes).");

        if (value > maxHours)
            throw new ArgumentException($"{fieldLabel} cannot exceed {maxHours:0.##} hours.");

        return decimal.ToInt32(value * MinutesPerHour);
    }

    public static int ParseHoursToMinutes(string? rawValue, string fieldLabel, bool isWeekly)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            throw new ArgumentException($"{fieldLabel} is required.");

        var trimmed = rawValue.Trim();
        if (!decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new ArgumentException($"{fieldLabel} must be a valid decimal number of hours (e.g. 4, 4.5, 25).");
        }

        return ToMinutes(parsed, fieldLabel, isWeekly);
    }

    public static decimal? ToHours(int? minutes) =>
        minutes.HasValue ? minutes.Value / (decimal)MinutesPerHour : null;

    public static string FormatHours(decimal? hours) =>
        hours.HasValue ? hours.Value.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

    public static string FormatMinutesAsHours(int? minutes) =>
        minutes.HasValue ? (minutes.Value / (decimal)MinutesPerHour).ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

    public static WorkingTimeRule? ResolveApplicableRule(IEnumerable<WorkingTimeRule> rules, DateOnly targetDate) =>
        WorkingTimeRuleLifecycle.SelectApplicable(rules, targetDate);

    public static void ValidateContractWorkingTime(
        int? dailyMinutes,
        int? weeklyMinutes,
        WorkingTimeRule? applicableRule,
        DateOnly startDate,
        bool isApprovalOrSend = false)
    {
        if (dailyMinutes.HasValue != weeklyMinutes.HasValue)
        {
            const string partialMsg = "Contract working time limits are inconsistent: both Maximum Daily Working Hours and Maximum Weekly Working Hours must be specified together.";
            throw isApprovalOrSend
                ? new InvalidOperationException($"{partialMsg} Please return the contract to draft and update both limits.")
                : new ArgumentException(partialMsg);
        }

        if (!dailyMinutes.HasValue || !weeklyMinutes.HasValue)
        {
            if (isApprovalOrSend)
            {
                throw new InvalidOperationException(
                    "Both Maximum Daily Working Hours and Maximum Weekly Working Hours must be configured before sending or approving this contract. Please return to draft or edit the draft to add both working hour limits.");
            }
            throw new ArgumentException("Both Maximum Daily Working Hours and Maximum Weekly Working Hours are required.");
        }

        var dMin = dailyMinutes.Value;
        var wMin = weeklyMinutes.Value;

        if (dMin < 15 || dMin > 1440 || dMin % 15 != 0)
            throw new ArgumentException("Maximum Daily Working Hours must be between 0.25 and 24 hours in 0.25-hour increments.");

        if (wMin < 15 || wMin > 10080 || wMin % 15 != 0)
            throw new ArgumentException("Maximum Weekly Working Hours must be between 0.25 and 168 hours in 0.25-hour increments.");

        if (wMin < dMin)
        {
            const string orderMsg = "Maximum Weekly Working Hours must be greater than or equal to Maximum Daily Working Hours.";
            throw isApprovalOrSend ? new InvalidOperationException(orderMsg) : new ArgumentException(orderMsg);
        }

        if (applicableRule == null)
        {
            throw new InvalidOperationException(
                $"No applicable working time rule is effective on the contract start date ({startDate:yyyy-MM-dd}).");
        }

        if (dMin > applicableRule.MaxDailyMinutes)
        {
            var contractDailyHrs = FormatMinutesAsHours(dMin);
            var ruleDailyHrs = FormatMinutesAsHours(applicableRule.MaxDailyMinutes);
            var msg = $"Contract Maximum Daily Working Hours ({contractDailyHrs}h) exceeds the applicable Working Time Rule '{applicableRule.RuleName}' limit ({ruleDailyHrs}h/day) effective on {startDate:yyyy-MM-dd}.";
            throw isApprovalOrSend
                ? new InvalidOperationException($"{msg} Please return the contract to draft, adjust the daily limit, and resend to staff for confirmation.")
                : new ArgumentException(msg);
        }

        if (wMin > applicableRule.MaxWeeklyMinutes)
        {
            var contractWeeklyHrs = FormatMinutesAsHours(wMin);
            var ruleWeeklyHrs = FormatMinutesAsHours(applicableRule.MaxWeeklyMinutes);
            var msg = $"Contract Maximum Weekly Working Hours ({contractWeeklyHrs}h) exceeds the applicable Working Time Rule '{applicableRule.RuleName}' limit ({ruleWeeklyHrs}h/week) effective on {startDate:yyyy-MM-dd}.";
            throw isApprovalOrSend
                ? new InvalidOperationException($"{msg} Please return the contract to draft, adjust the weekly limit, and resend to staff for confirmation.")
                : new ArgumentException(msg);
        }
    }
}
