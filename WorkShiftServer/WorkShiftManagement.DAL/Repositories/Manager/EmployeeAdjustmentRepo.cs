using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WorkShiftManagement.DAL.Data;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Manager;
namespace WorkShiftManagement.DAL.Repositories.Manager;

public sealed class EmployeeAdjustmentRepo(AppDbContext db) : IEmployeeAdjustmentRepo
{
    public Task<User?> ActorAsync(Guid id, CancellationToken ct) => db.Users.AsNoTracking().Include(u => u.Role).SingleOrDefaultAsync(u => u.UserId == id, ct);
    public Task<User?> StaffAsync(Guid id, int branchId, CancellationToken ct) => db.Users.AsNoTracking().Include(u => u.Role)
        .SingleOrDefaultAsync(u => u.UserId == id && u.BranchId == branchId, ct);
    public async Task<bool> StaffHasContractAsync(Guid userId, int branchId, DateOnly applicableDate, CancellationToken ct)
    {
        var contracts = await db.EmploymentContracts.AsNoTracking()
            .Where(c => c.UserId == userId
                && c.BranchId == branchId
                && c.ApprovedAt.HasValue
                && c.StaffAcceptedAt.HasValue
                && (c.Status == "ACTIVE" || c.Status == "PENDING_TERMINATION" || c.Status == "EXPIRED" || c.Status == "TERMINATED")
                && c.StartDate <= applicableDate
                && (!c.EndDate.HasValue || applicableDate <= c.EndDate.Value))
            .Select(c => new { c.TerminationEffectiveAt })
            .ToListAsync(ct);

        return contracts.Any(c => !c.TerminationEffectiveAt.HasValue
            || applicableDate < DateOnly.FromDateTime(c.TerminationEffectiveAt.Value.AddHours(7)));
    }

    public Task<bool> StaffHasValidShiftOnDateAsync(Guid userId, int branchId, DateOnly date, CancellationToken ct)
    {
        var dayStartUtc = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);
        var dayEndUtcExclusive = dayStartUtc.AddDays(1);

        return db.ShiftAssignments
            .AsNoTracking()
            .AnyAsync(sa =>
                sa.UserId == userId &&
                sa.Status != "CANCELLED" &&
                sa.Shift.Status != "CANCELLED" &&
                sa.Shift.ScheduleWeek.BranchId == branchId &&
                sa.Shift.ScheduleWeek.Status != "CANCELLED" &&
                sa.Shift.ScheduleWeek.Status != "DRAFT" &&
                sa.Shift.ScheduledStartAt >= dayStartUtc &&
                sa.Shift.ScheduledStartAt < dayEndUtcExclusive &&
                !sa.LeaveRequestAssignments.Any(l =>
                    l.Request.RequestType == "LEAVE" &&
                    (l.Request.Status == "APPROVED" || l.Request.Status == "PENDING")),
                ct);
    }
    public Task<PayrollPeriod?> PeriodAsync(int id, int? branchId, CancellationToken ct) => db.PayrollPeriods.AsNoTracking()
        .SingleOrDefaultAsync(p => p.PayrollPeriodId == id && (!branchId.HasValue || p.BranchId == branchId), ct);
    public Task<PayrollPeriod?> FindPeriodByDateAsync(int branchId, DateOnly date, CancellationToken ct) => db.PayrollPeriods.AsNoTracking()
        .Where(p => p.BranchId == branchId && p.Status != "CANCELLED" && p.StartDate <= date && date <= p.EndDate)
        .OrderByDescending(p => p.PayrollPeriodId)
        .FirstOrDefaultAsync(ct);
    public Task<List<PayrollPeriod>> PeriodsAsync(int branchId, IReadOnlyCollection<string> statuses, CancellationToken ct) => db.PayrollPeriods.AsNoTracking()
        .Where(p => p.BranchId == branchId && statuses.Contains(p.Status))
        .OrderByDescending(p => p.StartDate).ThenByDescending(p => p.PayrollPeriodId).ToListAsync(ct);
    private static IQueryable<EmployeeRewardCompensation> Details(IQueryable<EmployeeRewardCompensation> q) => q
        .Include(a => a.User).ThenInclude(u => u.Role)
        .Include(a => a.User).ThenInclude(u => u.Branch)
        .Include(a => a.PayrollPeriod)
        .Include(a => a.PayrollDetails)
        .Include(a => a.CreatedByNavigation)
        .Include(a => a.ApprovedByNavigation)
        .Include(a => a.RejectedByNavigation)
        .Include(a => a.PayrollCorrectionRequest)
        .AsSplitQuery();

    public Task<EmployeeRewardCompensation?> FindAsync(int id, string type, int? branchId, bool tracking, CancellationToken ct)
    {
        var q = db.EmployeeRewardCompensations.Where(a => a.RewardCompensationId == id && a.AdjustmentType == type
            && !a.IsDeleted && (!branchId.HasValue || a.User.BranchId == branchId));
        return Details(tracking ? q : q.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public Task<List<EmployeeRewardCompensation>> GetCompensationFamilyAsync(int rootId, int? branchId, bool tracking, CancellationToken ct)
    {
        var q = db.EmployeeRewardCompensations.Where(a =>
            !a.IsDeleted
            && a.AdjustmentType == "PENALTY"
            && (a.RewardCompensationId == rootId || a.RootCompensationId == rootId)
            && (!branchId.HasValue || a.User.BranchId == branchId));

        return Details(tracking ? q : q.AsNoTracking())
            .OrderBy(a => a.RevisionNo)
            .ThenBy(a => a.RewardCompensationId)
            .ToListAsync(ct);
    }

    public Task<List<EmployeeRewardCompensation>> GetCompensationFamiliesAsync(
        IReadOnlyCollection<int> rootIds,
        int? branchId,
        CancellationToken ct)
    {
        var distinctRootIds = rootIds.Where(id => id > 0).Distinct().ToArray();
        if (distinctRootIds.Length == 0)
            return Task.FromResult(new List<EmployeeRewardCompensation>());

        var q = db.EmployeeRewardCompensations.AsNoTracking().Where(a =>
            !a.IsDeleted
            && a.AdjustmentType == "PENALTY"
            && (distinctRootIds.Contains(a.RewardCompensationId)
                || (a.RootCompensationId.HasValue && distinctRootIds.Contains(a.RootCompensationId.Value)))
            && (!branchId.HasValue || a.User.BranchId == branchId));

        return Details(q)
            .OrderBy(a => a.RevisionNo)
            .ThenBy(a => a.RewardCompensationId)
            .ToListAsync(ct);
    }

    public Task<PayrollCorrectionRequest?> FindCorrectionRequestAsync(int correctionRequestId, CancellationToken ct) =>
        db.PayrollCorrectionRequests
            .AsNoTracking()
            .Include(r => r.Payroll).ThenInclude(p => p.PayrollPeriod)
            .Include(r => r.InversePreviousRequest)
            .SingleOrDefaultAsync(r => r.CorrectionRequestId == correctionRequestId, ct);

    public Task<List<PayrollCorrectionRequest>> GetOpenCorrectionRequestsAsync(Guid userId, int payrollPeriodId, DateTime nowUtc, CancellationToken ct) =>
        db.PayrollCorrectionRequests
            .AsNoTracking()
            .Include(r => r.Payroll)
            .Where(r => r.Payroll.UserId == userId
                && r.Payroll.PayrollPeriodId == payrollPeriodId
                && r.Status == "OPEN"
                && r.ExpiredAt == null
                && r.ResponseDeadlineAt > nowUtc
                && r.InversePreviousRequest == null)
            .OrderByDescending(r => r.CorrectionRequestId)
            .ToListAsync(ct);
    public async Task<(List<EmployeeRewardCompensation> Items, int Count)> ListAsync(string type, EmployeeAdjustmentFilter f, CancellationToken ct)
    {
        var q = db.EmployeeRewardCompensations.AsNoTracking().Where(a => !a.IsDeleted && a.AdjustmentType == type);
        if (f.BranchId.HasValue) q = q.Where(a => a.User.BranchId == f.BranchId);
        if (f.UserId.HasValue) q = q.Where(a => a.UserId == f.UserId);
        if (f.PeriodId.HasValue) q = q.Where(a => a.PayrollPeriodId == f.PeriodId);
        if (f.Status != null) q = q.Where(a => a.ApprovalStatus == f.Status);
        if (f.From.HasValue) q = q.Where(a => a.CreatedAt >= f.From);
        if (f.ToExclusive.HasValue) q = q.Where(a => a.CreatedAt < f.ToExclusive);
        if (f.Keyword != null)
        {
            var keyword = "%" + f.Keyword.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var exactId = Guid.TryParse(f.Keyword, out var userId);
            q = q.Where(a => EF.Functions.ILike(a.User.FullName, keyword, "\\")
                || EF.Functions.ILike(a.AdjustmentName, keyword, "\\")
                || (a.PayrollPeriod != null && EF.Functions.ILike(a.PayrollPeriod.PeriodCode, keyword, "\\")) || exactId && a.UserId == userId);
        }
        var count = await q.CountAsync(ct);
        return (await Details(q.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.RewardCompensationId)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)).ToListAsync(ct), count);
    }
    public Task<bool> HasPayrollSourceAsync(int id, CancellationToken ct) => db.PayrollDetails.AnyAsync(d => d.RewardCompensationId == id, ct);
    public async Task<IDbContextTransaction> BeginChangeAsync(CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        db.ChangeTracker.Clear();
        return tx;
    }

    public async Task LockScopeAsync(
        int? periodId,
        int? correctionRequestId,
        Guid? userId,
        IReadOnlyCollection<int> compensationIds,
        CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            // Canonical row-level lock order matching global table lock hierarchy:
            // payroll_periods -> payroll_correction_requests -> users -> employee_rewards_compensation (sorted by ID).
            if (periodId is > 0)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM public.payroll_periods WHERE payroll_period_id = {periodId.Value} FOR SHARE", ct);

            if (correctionRequestId is > 0)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM public.payroll_correction_requests WHERE correction_request_id = {correctionRequestId.Value} FOR SHARE", ct);

            if (userId is { } uid && uid != Guid.Empty)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM public.users WHERE user_id = {uid} FOR SHARE", ct);

            foreach (var compId in compensationIds.Where(id => id > 0).Distinct().OrderBy(id => id))
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM public.employee_rewards_compensation WHERE reward_compensation_id = {compId} FOR UPDATE", ct);
            }
        }

        db.ChangeTracker.Clear();
    }
    public void Add(EmployeeRewardCompensation item) => db.EmployeeRewardCompensations.Add(item);
    public static string Snapshot(EmployeeRewardCompensation item) => JsonSerializer.Serialize(new
    { item.UserId, item.PayrollPeriodId, item.AdjustmentDate, item.AdjustmentType, item.AdjustmentName, item.Amount, item.Reason,
        item.RootCompensationId, item.RevisionNo, item.PayrollCorrectionRequestId,
        item.ApprovalStatus, item.ApprovedBy, item.ApprovedAt, item.RejectedBy, item.RejectedAt, item.ReviewNote,
        item.IsDeleted, item.DeletedBy, item.DeletedAt });
    public void Audit(Guid actor, string action, EmployeeRewardCompensation item, string? oldValue) => db.AuditLogs.Add(new AuditLog
    { UserId = actor, Action = action, TableName = "employee_rewards_compensation", RecordId = item.RewardCompensationId.ToString(),
        OldValue = oldValue, NewValue = Snapshot(item), CreatedAt = DateTime.UtcNow });
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
