using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Services.Admin;

public static class HolidayPayrollPolicy
{
    /// <summary>Resolves the single authoritative holiday pay rule for a work date, ignoring DRAFT/CANCEL and superseding an unactivated ACTIVE rule once a scheduled PUBLISH rule reaches EffectiveFrom.</summary>
    public static HolidayPayRule ResolveForDate(IEnumerable<HolidayPayRule> rules, DateOnly workDate)
    {
        var candidates = rules
            .Where(r => r.Status is "ACTIVE" or "INACTIVE" or "PUBLISH"
                && r.EffectiveFrom.HasValue
                && r.EffectiveFrom.Value <= workDate
                && (r.EffectiveTo == null || workDate <= r.EffectiveTo.Value))
            .ToList();

        // If the activation worker has not run yet, an earlier ACTIVE rule still has EffectiveTo == null
        // while the scheduled PUBLISH rule has already reached workDate; treat the ACTIVE rule as superseded from the PUBLISH rule's EffectiveFrom.
        var publishedCutoff = candidates
            .Where(r => r.Status == "PUBLISH")
            .Select(r => r.EffectiveFrom!.Value)
            .OrderByDescending(d => d)
            .Cast<DateOnly?>()
            .FirstOrDefault();

        var applicable = candidates
            .Where(r => !(r.Status == "ACTIVE"
                && r.EffectiveTo == null
                && publishedCutoff.HasValue
                && r.EffectiveFrom!.Value < publishedCutoff.Value))
            .ToList();

        if (applicable.Count != 1 || applicable[0].PayMultiplier <= 0)
            throw new InvalidOperationException($"Holiday {workDate:dd/MM/yyyy}: missing holiday pay rule or overlapping rule multipliers detected.");

        return applicable[0];
    }

    private static HolidayPayRule? Resolve(IEnumerable<HolidayPayRule> rules, DateOnly workDate)
    {
        try { return ResolveForDate(rules, workDate); }
        catch (InvalidOperationException) { return null; }
    }

    public static void Validate(IEnumerable<PayrollDetail> details, IReadOnlyList<PublicHolidayConfig> holidays,
        IReadOnlyList<HolidayPayRule> rules)
    {
        foreach (var detail in details.Where(d => d.Type == "WORK"))
        {
            if (!detail.WorkFrom.HasValue || !detail.WorkTo.HasValue || detail.WorkTo < detail.WorkFrom)
                throw new InvalidOperationException("Work detail requires valid work dates to verify holiday multipliers.");
            var matching = holidays.Where(h => h.IsActive && h.HolidayDate >= detail.WorkFrom && h.HolidayDate <= detail.WorkTo).ToList();
            if (matching.Count == 0)
            {
                if (detail.PublicHolidayId != null || detail.HolidayPayRuleId != null)
                    throw new InvalidOperationException("Holiday pay detail no longer matches the holiday schedule. Recalculation required.");
                continue;
            }
            if (matching.Count != 1 || detail.WorkFrom != matching[0].HolidayDate || detail.WorkTo != matching[0].HolidayDate)
                throw new InvalidOperationException("Work details must be split per holiday before submitting for approval.");
            var expected = Resolve(rules, matching[0].HolidayDate)
                ?? throw new InvalidOperationException($"No holiday pay rule found for date {matching[0].HolidayDate:dd/MM/yyyy}.");
            if (detail.PublicHolidayId != matching[0].PublicHolidayId || detail.HolidayPayRuleId != expected.HolidayPayRuleId
                || detail.Multiplier != expected.PayMultiplier || detail.Quantity is null or < 0 || detail.Rate is null or < 0)
                throw new InvalidOperationException("Payroll detail does not correctly record holiday, rule, and multiplier. Recalculation required before approval.");
        }
    }
}
