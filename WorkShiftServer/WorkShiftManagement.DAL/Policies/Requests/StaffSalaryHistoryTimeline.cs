using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.DAL.Policies.Requests;

/// <summary>
/// Resolves authoritative salary history records for a given date, filtering out
/// historical INACTIVE records that were superseded on their very first day.
/// </summary>
public static class StaffSalaryHistoryTimeline
{
    public static bool IsSameDaySuperseded(
        StaffSalaryHistory candidate,
        IReadOnlyCollection<StaffSalaryHistory> sameDayMatches)
    {
        if (candidate.Status != "INACTIVE" || candidate.EffectiveTo != candidate.EffectiveFrom)
            return false;

        return sameDayMatches.Any(other =>
            other.SalaryHistoryId != candidate.SalaryHistoryId &&
            other.ContractId == candidate.ContractId &&
            other.EffectiveFrom == candidate.EffectiveFrom &&
            (other.Status == "ACTIVE" ||
             (other.Status == "INACTIVE" && other.SalaryHistoryId > candidate.SalaryHistoryId)));
    }

    public static bool IsCancelledBeforeActivation(StaffSalaryHistory candidate)
    {
        return candidate.Status == "INACTIVE"
            && candidate.ContractAddendum != null
            && candidate.ContractAddendum.Status == "CANCELLED";
    }

    public static List<StaffSalaryHistory> FilterAuthoritativeForDate(
        IReadOnlyCollection<StaffSalaryHistory> sameDayMatches)
    {
        var nonCancelled = sameDayMatches
            .Where(s => !IsCancelledBeforeActivation(s))
            .ToList();

        if (nonCancelled.Count <= 1)
            return nonCancelled;

        return nonCancelled
            .Where(s => !IsSameDaySuperseded(s, nonCancelled))
            .ToList();
    }
}
