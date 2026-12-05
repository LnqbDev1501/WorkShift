using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Policies;

/// <summary>
/// Canonical lifecycle and eligibility rules determining when a regional minimum wage change
/// qualifies for Wage Impact evaluation and Minimum Wage Addendum creation.
/// </summary>
public static class RegionalMinimumWageChangePolicy
{
    public const string NoNewWageChangeMessage =
        "No new published, scheduled, or newly effective regional minimum wage change is available.";

    public static string NormalizeStatus(string? status) =>
        status?.Trim().ToUpperInvariant() ?? string.Empty;

    public static bool IsPublishedOrScheduledStatus(string? status) =>
        NormalizeStatus(status) is "PUBLISH" or "PUBLISHED" or "SCHEDULED";

    public static bool IsActiveStatus(string? status) =>
        NormalizeStatus(status) == "ACTIVE";

    public static bool IsActiveOrPendingChangeStatus(string? status) =>
        IsActiveStatus(status) || IsPublishedOrScheduledStatus(status);

    /// <summary>
    /// A wage change must represent a positive minimum hourly rate and, when replacing a prior rule,
    /// an actual monetary rate change rather than re-publishing an identical baseline rate.
    /// </summary>
    public static bool HasRealRateChange(RegionalMinimumWage wage, RegionalMinimumWage? replacedWage)
    {
        if (wage == null || wage.MinimumHourlyRate <= 0)
            return false;

        if (wage.ReplacedWageId.HasValue && replacedWage != null)
            return wage.MinimumHourlyRate != replacedWage.MinimumHourlyRate;

        return true;
    }

    /// <summary>
    /// Determines whether <paramref name="wage"/> represents a valid new regional minimum wage change:
    /// - PUBLISH / PUBLISHED / SCHEDULED rules with a real rate change are eligible.
    /// - ACTIVE rules are eligible ONLY if they replaced a prior rule with a real rate change,
    ///   have reached their EffectiveFrom date (not early), AND still have unresolved impact or
    ///   pending addendums for the target branch/contract (old baseline ACTIVE rules are excluded).
    /// - DRAFT, CANCEL/CANCELLED, REJECTED, INACTIVE, EXPIRED are never eligible.
    /// </summary>
    public static bool IsEligibleNewWageChange(
        RegionalMinimumWage? wage,
        RegionalMinimumWage? replacedWage,
        DateOnly todayVn,
        bool hasUnresolvedBranchOrContractNeed = true)
    {
        if (wage == null)
            return false;

        if (!HasRealRateChange(wage, replacedWage))
            return false;

        var status = NormalizeStatus(wage.Status);

        if (IsPublishedOrScheduledStatus(status))
            return true;

        if (status == "ACTIVE")
        {
            // Baseline initial ACTIVE rules (without a predecessor) are never treated as a new change.
            if (!wage.ReplacedWageId.HasValue)
                return false;

            // Never apply an ACTIVE rate before its EffectiveFrom date.
            if (wage.EffectiveFrom.HasValue && wage.EffectiveFrom.Value > todayVn)
                return false;

            return hasUnresolvedBranchOrContractNeed;
        }

        return false;
    }
}
