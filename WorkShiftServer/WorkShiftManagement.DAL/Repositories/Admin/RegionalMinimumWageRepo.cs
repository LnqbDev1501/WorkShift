using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkShiftManagement.DAL.Data;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;

namespace WorkShiftManagement.DAL.Repositories.Admin;

/// <summary>
/// Repository implementation for accessing regional minimum wage data.
/// </summary>
public class RegionalMinimumWageRepo : IRegionalMinimumWageRepo
{
    private readonly AppDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="RegionalMinimumWageRepo"/>.
    /// </summary>
    /// <param name="context">The database context instance.</param>
    public RegionalMinimumWageRepo(AppDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<List<RegionalMinimumWage>> GetListAsync(string? status = null, string? search = null)
    {
        var query = _context.RegionalMinimumWages.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normStatus = status.Trim().ToUpperInvariant();
            query = query.Where(w => w.Status == normStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var normSearch = search.Trim();
            query = query.Where(w => EF.Functions.ILike(w.WageName, $"%{normSearch}%"));
        }

        return await query.OrderBy(w => w.RegionalMinimumWageId).ToListAsync();
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWage?> GetByIdAsync(int id)
    {
        return await _context.RegionalMinimumWages
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.RegionalMinimumWageId == id);
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.RegionalMinimumWages
            .AnyAsync(w => w.RegionalMinimumWageId == id);
    }

    /// <inheritdoc />
    public Task<bool> IsActiveAsync(int id)
    {
        return _context.RegionalMinimumWages
            .AsNoTracking()
            .AnyAsync(w => w.RegionalMinimumWageId == id && w.Status == "ACTIVE");
    }

    public Task<bool> HasPublishedReplacementAsync(int oldWageId)
    {
        return _context.RegionalMinimumWages
            .AsNoTracking()
            .AnyAsync(w => w.ReplacedWageId == oldWageId
                        && (w.Status == "PUBLISH" || w.Status == "PUBLISHED" || w.Status == "SCHEDULED"));
    }

    public Task<List<RegionalMinimumWage>> GetDuePublishedWagesAsync(DateOnly currentDate)
    {
        return _context.RegionalMinimumWages
            .AsNoTracking()
            .Where(w => (w.Status == "PUBLISH" || w.Status == "PUBLISHED" || w.Status == "SCHEDULED")
                     && w.EffectiveFrom != null
                     && w.EffectiveFrom <= currentDate)
            .OrderBy(w => w.EffectiveFrom)
            .ThenBy(w => w.RegionalMinimumWageId)
            .ToListAsync();
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWage> CreateAsync(RegionalMinimumWage entity)
    {
        _context.RegionalMinimumWages.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWage> UpdateAsync(RegionalMinimumWage entity)
    {
        _context.RegionalMinimumWages.Update(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    /// <inheritdoc />
    public async Task<bool> ActivateDueWageTransactionAsync(int newWageId, DateOnly currentDate)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock the target new wage row using FOR UPDATE to prevent concurrent activation by multiple workers
                var newWageList = await _context.RegionalMinimumWages
                    .FromSqlInterpolated($"SELECT * FROM public.regional_minimum_wages WHERE regional_minimum_wage_id = {newWageId} FOR UPDATE")
                    .AsTracking()
                    .ToListAsync();

                var newWage = newWageList.FirstOrDefault();

                if (newWage == null || newWage.Status is not ("PUBLISH" or "PUBLISHED" or "SCHEDULED"))
                {
                    await transaction.RollbackAsync();
                    return false;
                }

                newWage.Status = "ACTIVE";

                if (newWage.ReplacedWageId.HasValue)
                {
                    var oldWageId = newWage.ReplacedWageId.Value;

                    // Lock the old wage row using FOR UPDATE
                    var oldWageList = await _context.RegionalMinimumWages
                        .FromSqlInterpolated($"SELECT * FROM public.regional_minimum_wages WHERE regional_minimum_wage_id = {oldWageId} FOR UPDATE")
                        .AsTracking()
                        .ToListAsync();

                    var oldWage = oldWageList.FirstOrDefault();

                    // Old wage must still be ACTIVE; if already set to INACTIVE or modified concurrently, abort transaction safely
                    if (oldWage == null || oldWage.Status != "ACTIVE")
                    {
                        await transaction.RollbackAsync();
                        return false;
                    }

                    oldWage.Status = "INACTIVE";

                    if (newWage.EffectiveFrom.HasValue)
                    {
                        oldWage.EffectiveTo = newWage.EffectiveFrom.Value.AddDays(-1);
                    }

                    var affectedRegions = await _context.Regions
                        .Where(r => r.RegionalMinimumWageId == oldWageId)
                        .ToListAsync();

                    foreach (var region in affectedRegions)
                    {
                        region.RegionalMinimumWageId = newWage.RegionalMinimumWageId;
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        });
    }

    public Task<User?> GetManagerByIdAsync(Guid managerId, CancellationToken cancellationToken = default)
    {
        return _context.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .Include(u => u.Branch)
                .ThenInclude(b => b!.Region)
            .FirstOrDefaultAsync(u => u.UserId == managerId, cancellationToken);
    }

    public async Task<List<Region>> GetAffectedRegionsByWageChainAsync(int wageId, CancellationToken cancellationToken = default)
    {
        var allWages = await _context.RegionalMinimumWages
            .AsNoTracking()
            .Select(w => new { w.RegionalMinimumWageId, w.ReplacedWageId })
            .ToListAsync(cancellationToken);

        var chainIds = new HashSet<int>();
        var cursor = (int?)wageId;
        while (cursor.HasValue && chainIds.Add(cursor.Value))
        {
            cursor = allWages.FirstOrDefault(w => w.RegionalMinimumWageId == cursor.Value)?.ReplacedWageId;
        }

        return await _context.Regions
            .AsNoTracking()
            .Where(r => r.IsActive && r.RegionalMinimumWageId.HasValue && chainIds.Contains(r.RegionalMinimumWageId.Value))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<EmploymentContract>> GetEffectiveContractsForWageAsync(
        IReadOnlyCollection<int> regionIds,
        DateOnly effectiveDate,
        int? branchIdFilter = null,
        CancellationToken cancellationToken = default)
    {
        if (regionIds.Count == 0) return [];

        var query = _context.EmploymentContracts
            .AsNoTracking()
            .Include(c => c.User)
            .Include(c => c.Branch)
            .Include(c => c.Region)
            .Where(c => (regionIds.Contains(c.RegionId) || (c.Branch != null && regionIds.Contains(c.Branch.RegionId)))
                     && c.StartDate <= effectiveDate
                     && (c.EndDate == null || c.EndDate >= effectiveDate)
                     && (c.Status == "ACTIVE"
                         || (c.Status == "SCHEDULED" && c.ApprovedAt != null && c.StaffAcceptedAt != null)));

        if (branchIdFilter.HasValue)
        {
            query = query.Where(c => c.BranchId == branchIdFilter.Value);
        }

        return await query
            .OrderBy(c => c.BranchId)
            .ThenBy(c => c.EmployeeFullNameSnapshot)
            .ToListAsync(cancellationToken);
    }

    public async Task<Dictionary<int, decimal>> GetEffectiveAddendumRatesAsync(
        IReadOnlyCollection<int> contractIds,
        DateOnly effectiveDate,
        CancellationToken cancellationToken = default)
    {
        if (contractIds.Count == 0) return new Dictionary<int, decimal>();

        var addendums = await _context.ContractAddendums
            .AsNoTracking()
            .Where(a => contractIds.Contains(a.ContractId)
                     && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                     && (a.Status == "ACTIVE" || (a.Status == "SCHEDULED" && a.EffectiveFrom <= effectiveDate))
                     && a.EffectiveFrom <= effectiveDate
                     && a.NewHourlyRate.HasValue)
            .OrderByDescending(a => a.EffectiveFrom)
            .ThenByDescending(a => a.AddendumId)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, decimal>();
        foreach (var a in addendums)
        {
            if (!result.ContainsKey(a.ContractId) && a.NewHourlyRate.HasValue)
                result[a.ContractId] = a.NewHourlyRate.Value;
        }
        return result;
    }

    public async Task<Dictionary<int, decimal>> GetSalaryRatesAtDateAsync(
        IReadOnlyCollection<int> contractIds,
        DateOnly effectiveDate,
        CancellationToken cancellationToken = default)
    {
        if (contractIds.Count == 0) return new Dictionary<int, decimal>();

        var salaries = await _context.StaffSalaryHistories
            .AsNoTracking()
            .Where(s => contractIds.Contains(s.ContractId)
                     && s.Status != "INACTIVE"
                     && s.EffectiveFrom <= effectiveDate
                     && (s.EffectiveTo == null || s.EffectiveTo >= effectiveDate))
            .OrderByDescending(s => s.EffectiveFrom)
            .ThenByDescending(s => s.SalaryHistoryId)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, decimal>();
        foreach (var s in salaries)
        {
            if (!result.ContainsKey(s.ContractId))
                result[s.ContractId] = s.HourlyRate;
        }
        return result;
    }

    public async Task<List<User>> GetActiveBranchManagersAsync(IReadOnlyCollection<int> branchIds, CancellationToken cancellationToken = default)
    {
        if (branchIds.Count == 0) return [];

        return await _context.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .Where(u => u.BranchId.HasValue
                     && branchIds.Contains(u.BranchId.Value)
                     && u.Status == "ACTIVE"
                     && u.DeletedAt == null
                     && u.Role != null
                     && u.Role.RoleName == "MANAGER")
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AddBranchWageNotificationIfAbsentAsync(
        WorkShiftManagement.DAL.Entities.Notification notification,
        IReadOnlyCollection<Guid> recipientUserIds,
        CancellationToken cancellationToken = default)
    {
        if (recipientUserIds.Count == 0 || !notification.RegionalMinimumWageId.HasValue || !notification.TargetBranchId.HasValue)
            return false;

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var exists = await _context.Notifications
                .AnyAsync(n => !n.IsDeleted
                            && n.RegionalMinimumWageId == notification.RegionalMinimumWageId
                            && n.TargetBranchId == notification.TargetBranchId
                            && n.NotificationType == notification.NotificationType,
                    cancellationToken);

            if (exists)
            {
                await tx.RollbackAsync(cancellationToken);
                return false;
            }

            notification.TargetType = "Branch";
            notification.TargetRegionId = null;
            notification.TargetRoles = new();
            notification.Channels ??= new() { "InApp" };

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync(cancellationToken);

            foreach (var uid in recipientUserIds.Distinct())
            {
                _context.UserNotifications.Add(new UserNotification
                {
                    NotificationId = notification.NotificationId,
                    UserId = uid,
                    IsRead = false
                });
            }

            await _context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return true;
        });
    }

    public async Task<Dictionary<int, List<Guid>>> GetPublishedWageNotifiedManagersByBranchAsync(
        int regionalMinimumWageId,
        CancellationToken cancellationToken = default)
    {
        var items = await _context.UserNotifications
            .AsNoTracking()
            .Include(un => un.Notification)
            .Where(un => !un.IsDeleted
                      && !un.Notification.IsDeleted
                      && un.Notification.RegionalMinimumWageId == regionalMinimumWageId
                      && un.Notification.NotificationType == "REGIONAL_MINIMUM_WAGE_PUBLISHED"
                      && un.Notification.TargetBranchId.HasValue)
            .Select(un => new { BranchId = un.Notification.TargetBranchId!.Value, un.UserId })
            .ToListAsync(cancellationToken);

        return items
            .GroupBy(x => x.BranchId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).Distinct().ToList());
    }

    public async Task<Dictionary<int, ContractAddendum>> GetAddendumsForWageAsync(
        IReadOnlyCollection<int> contractIds,
        int regionalMinimumWageId,
        CancellationToken cancellationToken = default)
    {
        if (contractIds.Count == 0) return new Dictionary<int, ContractAddendum>();

        var list = await _context.ContractAddendums
            .AsNoTracking()
            .Where(a => contractIds.Contains(a.ContractId)
                     && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                     && a.RegionalMinimumWageId == regionalMinimumWageId
                     && a.Status != "CANCELLED"
                     && a.Status != "REJECTED"
                     && a.Status != "SUPERSEDED")
            .OrderByDescending(a => a.AddendumId)
            .ToListAsync(cancellationToken);

        var dict = new Dictionary<int, ContractAddendum>();
        foreach (var a in list)
        {
            dict.TryAdd(a.ContractId, a);
        }
        return dict;
    }

    public async Task<HashSet<int>> GetStatutorySalaryContractIdsForWageAsync(
        IReadOnlyCollection<int> contractIds,
        int regionalMinimumWageId,
        CancellationToken cancellationToken = default)
    {
        if (contractIds.Count == 0) return [];

        var ids = await _context.StaffSalaryHistories
            .AsNoTracking()
            .Where(s => contractIds.Contains(s.ContractId)
                     && s.RegionalMinimumWageId == regionalMinimumWageId
                     && s.SalaryChangeRequestId == null
                     && s.SalaryIncreaseRequestId == null)
            .Select(s => s.ContractId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    public async Task<int> CancelPendingOrScheduledAddendumsForWageAsync(
        int regionalMinimumWageId,
        Guid callerId,
        DateTime cancelledAtUtc,
        CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var addendums = await _context.ContractAddendums
                .Where(a => a.RegionalMinimumWageId == regionalMinimumWageId
                         && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                         && (a.Status == "DRAFT" || a.Status == "PENDING_STAFF" || a.Status == "PENDING_MANAGER_APPROVAL" || a.Status == "SCHEDULED"))
                .ToListAsync(cancellationToken);

            if (addendums.Count == 0)
            {
                await tx.CommitAsync(cancellationToken);
                return 0;
            }

            foreach (var addendum in addendums)
            {
                var oldStatus = addendum.Status;
                addendum.Status = "CANCELLED";
                addendum.CancelledBy = callerId;
                addendum.CancelledAt = cancelledAtUtc;
                addendum.CancellationReason = "Linked regional minimum wage rule was cancelled.";
                addendum.UpdatedAt = cancelledAtUtc;

                _context.AuditLogs.Add(new AuditLog
                {
                    UserId = callerId,
                    Action = "AUTO_CANCEL_ADDENDUM_WAGE_CANCELLED",
                    TableName = "contract_addendums",
                    RecordId = addendum.AddendumId.ToString(),
                    OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                    NewValue = JsonSerializer.Serialize(new
                    {
                        fromStatus = oldStatus,
                        toStatus = "CANCELLED",
                        regionalMinimumWageId
                    }),
                    CreatedAt = cancelledAtUtc
                });

                if (oldStatus == "SCHEDULED")
                {
                    var scheduledSalaries = await _context.StaffSalaryHistories
                        .Where(s => s.ContractAddendumId == addendum.AddendumId && s.Status == "SCHEDULED")
                        .ToListAsync(cancellationToken);

                    var contract = await _context.EmploymentContracts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.ContractId == addendum.ContractId, cancellationToken);

                    foreach (var sched in scheduledSalaries)
                    {
                        sched.Status = "INACTIVE";
                        _context.AuditLogs.Add(new AuditLog
                        {
                            UserId = callerId,
                            Action = "CANCEL_SCHEDULED_ADDENDUM_SALARY",
                            TableName = "staff_salary_history",
                            RecordId = sched.SalaryHistoryId.ToString(),
                            OldValue = JsonSerializer.Serialize(new { status = "SCHEDULED" }),
                            NewValue = JsonSerializer.Serialize(new
                            {
                                status = "INACTIVE",
                                contractAddendumId = addendum.AddendumId,
                                regionalMinimumWageId,
                                reason = "Linked regional minimum wage rule was cancelled."
                            }),
                            CreatedAt = cancelledAtUtc
                        });

                        var dayBefore = sched.EffectiveFrom.AddDays(-1);
                        var priorActive = await _context.StaffSalaryHistories
                            .Where(s => s.ContractId == addendum.ContractId
                                     && s.Status == "ACTIVE"
                                     && s.EffectiveTo == dayBefore)
                            .FirstOrDefaultAsync(cancellationToken);

                        if (priorActive != null)
                        {
                            var nextSchedStart = await _context.StaffSalaryHistories
                                .Where(s => s.ContractId == addendum.ContractId
                                         && s.Status == "SCHEDULED"
                                         && s.SalaryHistoryId != sched.SalaryHistoryId
                                         && s.EffectiveFrom > priorActive.EffectiveFrom)
                                .OrderBy(s => s.EffectiveFrom)
                                .Select(s => (DateOnly?)s.EffectiveFrom)
                                .FirstOrDefaultAsync(cancellationToken);

                            var restoredTo = contract?.EndDate;
                            if (nextSchedStart.HasValue)
                            {
                                var beforeNext = nextSchedStart.Value.AddDays(-1);
                                if (!restoredTo.HasValue || beforeNext < restoredTo.Value)
                                    restoredTo = beforeNext;
                            }
                            priorActive.EffectiveTo = restoredTo;
                        }
                    }
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return addendums.Count;
        });
    }
}
