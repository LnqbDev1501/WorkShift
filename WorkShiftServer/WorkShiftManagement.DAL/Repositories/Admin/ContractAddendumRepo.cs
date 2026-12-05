using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WorkShiftManagement.DAL.Data;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using WorkShiftManagement.DAL.Policies.Requests;

namespace WorkShiftManagement.DAL.Repositories.Admin;

public class ContractAddendumRepo(AppDbContext context) : IContractAddendumRepo
{
    public Task<User?> GetActorUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return context.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .Include(u => u.Branch).ThenInclude(b => b!.Region).ThenInclude(r => r.RegionalMinimumWage)
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
    }

    public Task<EmploymentContract?> GetContractForAddendumAsync(int contractId, CancellationToken cancellationToken = default)
    {
        return context.EmploymentContracts
            .AsNoTracking()
            .Include(c => c.User)
            .Include(c => c.Branch).ThenInclude(b => b!.Region).ThenInclude(r => r.RegionalMinimumWage)
            .Include(c => c.Region).ThenInclude(r => r.RegionalMinimumWage)
            .Include(c => c.CreatedByNavigation)
            .FirstOrDefaultAsync(c => c.ContractId == contractId, cancellationToken);
    }

    public async Task<IReadOnlyList<ContractAddendum>> GetByContractIdAsync(int contractId, CancellationToken cancellationToken = default)
    {
        return await context.ContractAddendums
            .AsNoTracking()
            .Include(a => a.Contract)
            .Include(a => a.RegionalMinimumWage)
            .Include(a => a.PreviousAddendum)
            .Include(a => a.CreatedByNavigation)
            .Include(a => a.ApprovedByNavigation)
            .Include(a => a.CancelledByNavigation)
            .Where(a => a.ContractId == contractId)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.AddendumId)
            .ToListAsync(cancellationToken);
    }

    public Task<ContractAddendum?> GetByIdAsync(int addendumId, CancellationToken cancellationToken = default)
    {
        return context.ContractAddendums
            .AsNoTracking()
            .Include(a => a.Contract).ThenInclude(c => c.User)
            .Include(a => a.Contract).ThenInclude(c => c.Branch).ThenInclude(b => b!.Region).ThenInclude(r => r.RegionalMinimumWage)
            .Include(a => a.Contract).ThenInclude(c => c.Region).ThenInclude(r => r.RegionalMinimumWage)
            .Include(a => a.RegionalMinimumWage)
            .Include(a => a.PreviousAddendum)
            .Include(a => a.CreatedByNavigation)
            .Include(a => a.ApprovedByNavigation)
            .Include(a => a.CancelledByNavigation)
            .FirstOrDefaultAsync(a => a.AddendumId == addendumId, cancellationToken);
    }

    public async Task<IReadOnlyList<ContractAddendum>> GetStaffAddendumsByContractIdAsync(int contractId, Guid staffUserId, CancellationToken cancellationToken = default)
    {
        return await context.ContractAddendums
            .AsNoTracking()
            .Include(a => a.Contract)
            .Include(a => a.RegionalMinimumWage)
            .Include(a => a.PreviousAddendum)
            .Include(a => a.CreatedByNavigation)
            .Include(a => a.ApprovedByNavigation)
            .Include(a => a.CancelledByNavigation)
            .Where(a => a.ContractId == contractId && a.Contract.UserId == staffUserId && a.Status != "DRAFT")
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.AddendumId)
            .ToListAsync(cancellationToken);
    }

    public Task<ContractAddendum?> GetStaffAddendumByIdAsync(int addendumId, Guid staffUserId, CancellationToken cancellationToken = default)
    {
        return context.ContractAddendums
            .AsNoTracking()
            .Include(a => a.Contract).ThenInclude(c => c.User)
            .Include(a => a.Contract).ThenInclude(c => c.Branch)
            .Include(a => a.Contract).ThenInclude(c => c.Region)
            .Include(a => a.RegionalMinimumWage)
            .Include(a => a.PreviousAddendum)
            .Include(a => a.CreatedByNavigation)
            .Include(a => a.ApprovedByNavigation)
            .Include(a => a.CancelledByNavigation)
            .FirstOrDefaultAsync(a => a.AddendumId == addendumId && a.Contract.UserId == staffUserId && a.Status != "DRAFT", cancellationToken);
    }

    public async Task<IReadOnlyList<RegionalMinimumWage>> GetActiveOrPublishedRegionalWagesAsync(CancellationToken cancellationToken = default)
    {
        return await context.RegionalMinimumWages
            .AsNoTracking()
            .Where(w => w.Status == "ACTIVE" || w.Status == "PUBLISH" || w.Status == "PUBLISHED" || w.Status == "SCHEDULED")
            .OrderBy(w => w.EffectiveFrom)
            .ThenBy(w => w.RegionalMinimumWageId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RegionalMinimumWage>> GetAllRegionalMinimumWagesAsync(CancellationToken cancellationToken = default)
    {
        return await context.RegionalMinimumWages
            .AsNoTracking()
            .OrderBy(w => w.EffectiveFrom)
            .ThenBy(w => w.RegionalMinimumWageId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasBranchUnresolvedWageImpactAsync(
        int branchId,
        RegionalMinimumWage wage,
        DateOnly targetDate,
        CancellationToken cancellationToken = default)
    {
        if (branchId <= 0 || wage == null)
            return false;

        var contracts = await context.EmploymentContracts
            .AsNoTracking()
            .Where(c => c.BranchId == branchId
                     && c.StartDate <= targetDate
                     && (c.EndDate == null || c.EndDate >= targetDate)
                     && (c.Status == "ACTIVE"
                         || (c.Status == "SCHEDULED" && c.ApprovedAt != null && c.StaffAcceptedAt != null)))
            .Select(c => new { c.ContractId, c.UserId, c.HourlyRate })
            .ToListAsync(cancellationToken);

        if (contracts.Count == 0)
            return false;

        var contractIds = contracts.Select(c => c.ContractId).ToList();

        var hasPendingAddendum = await context.ContractAddendums
            .AsNoTracking()
            .AnyAsync(a => contractIds.Contains(a.ContractId)
                        && a.RegionalMinimumWageId == wage.RegionalMinimumWageId
                        && (a.Status == "DRAFT" || a.Status == "PENDING_STAFF" || a.Status == "PENDING_MANAGER_APPROVAL"),
                cancellationToken);
        if (hasPendingAddendum)
            return true;

        var activeAddendums = await context.ContractAddendums
            .AsNoTracking()
            .Where(a => contractIds.Contains(a.ContractId)
                     && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                     && (a.Status == "ACTIVE" || (a.Status == "SCHEDULED" && a.EffectiveFrom <= targetDate))
                     && a.EffectiveFrom <= targetDate
                     && a.NewHourlyRate.HasValue)
            .OrderByDescending(a => a.EffectiveFrom)
            .ThenByDescending(a => a.AddendumId)
            .ToListAsync(cancellationToken);

        var effectiveRatesByContract = new Dictionary<int, decimal>();
        foreach (var add in activeAddendums)
        {
            if (!effectiveRatesByContract.ContainsKey(add.ContractId) && add.NewHourlyRate.HasValue)
                effectiveRatesByContract[add.ContractId] = add.NewHourlyRate.Value;
        }

        var salaryRates = await context.StaffSalaryHistories
            .AsNoTracking()
            .Where(s => contractIds.Contains(s.ContractId)
                     && s.Status != "INACTIVE"
                     && s.EffectiveFrom <= targetDate
                     && (s.EffectiveTo == null || s.EffectiveTo >= targetDate))
            .OrderByDescending(s => s.EffectiveFrom)
            .ThenByDescending(s => s.SalaryHistoryId)
            .ToListAsync(cancellationToken);

        var actualByContract = new Dictionary<int, decimal>();
        foreach (var sal in salaryRates)
        {
            if (!actualByContract.ContainsKey(sal.ContractId))
                actualByContract[sal.ContractId] = sal.HourlyRate;
        }

        var existingForWage = await context.ContractAddendums
            .AsNoTracking()
            .Where(a => contractIds.Contains(a.ContractId)
                     && a.RegionalMinimumWageId == wage.RegionalMinimumWageId
                     && a.Status != "CANCELLED"
                     && a.Status != "REJECTED"
                     && a.Status != "SUPERSEDED")
            .Select(a => a.ContractId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var coveredSet = existingForWage.ToHashSet();

        foreach (var c in contracts)
        {
            if (coveredSet.Contains(c.ContractId))
                continue;

            var effectiveContractualRate = effectiveRatesByContract.TryGetValue(c.ContractId, out var addRate)
                ? addRate
                : c.HourlyRate;

            if (!actualByContract.TryGetValue(c.ContractId, out var actualRate))
                continue;

            // Case B or C: valid data and still below the new minimum wage without an existing addendum.
            if (actualRate >= effectiveContractualRate && wage.MinimumHourlyRate > effectiveContractualRate)
                return true;
        }

        return false;
    }

    public Task<RegionalMinimumWage?> GetRegionalMinimumWageByIdAsync(int regionalMinimumWageId, CancellationToken cancellationToken = default)
    {
        return context.RegionalMinimumWages
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.RegionalMinimumWageId == regionalMinimumWageId, cancellationToken);
    }

    public async Task<decimal> GetEffectiveContractualHourlyRateAsync(int contractId, DateOnly effectiveDate, CancellationToken cancellationToken = default)
    {
        var contract = await context.EmploymentContracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ContractId == contractId, cancellationToken)
            ?? throw new KeyNotFoundException("Employment contract was not found.");

        var latestWageAddendum = await context.ContractAddendums
            .AsNoTracking()
            .Where(a => a.ContractId == contractId
                     && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                     && (a.Status == "ACTIVE" || (a.Status == "SCHEDULED" && a.EffectiveFrom <= effectiveDate))
                     && a.EffectiveFrom <= effectiveDate
                     && a.NewHourlyRate.HasValue)
            .OrderByDescending(a => a.EffectiveFrom)
            .ThenByDescending(a => a.AddendumId)
            .FirstOrDefaultAsync(cancellationToken);

        return latestWageAddendum?.NewHourlyRate ?? contract.HourlyRate;
    }

    public async Task<decimal?> GetActualSalaryHourlyRateAtDateAsync(Guid userId, int contractId, DateOnly effectiveDate, CancellationToken cancellationToken = default)
    {
        var salary = await context.StaffSalaryHistories
            .AsNoTracking()
            .Where(s => s.UserId == userId
                     && s.ContractId == contractId
                     && s.Status != "INACTIVE"
                     && s.EffectiveFrom <= effectiveDate
                     && (s.EffectiveTo == null || s.EffectiveTo >= effectiveDate))
            .OrderByDescending(s => s.EffectiveFrom)
            .ThenByDescending(s => s.SalaryHistoryId)
            .FirstOrDefaultAsync(cancellationToken);

        if (salary != null)
            return salary.HourlyRate;

        // Fallback to any non-inactive salary history for the contract effective on or before effectiveDate
        var fallback = await context.StaffSalaryHistories
            .AsNoTracking()
            .Where(s => s.UserId == userId
                     && s.ContractId == contractId
                     && s.Status != "INACTIVE"
                     && s.EffectiveFrom <= effectiveDate)
            .OrderByDescending(s => s.EffectiveFrom)
            .ThenByDescending(s => s.SalaryHistoryId)
            .FirstOrDefaultAsync(cancellationToken);

        return fallback?.HourlyRate;
    }

    public Task<bool> HasDuplicateMinWageAddendumAsync(
        int contractId,
        int regionalMinimumWageId,
        DateOnly effectiveFrom,
        int? excludeAddendumId = null,
        CancellationToken cancellationToken = default)
    {
        return context.ContractAddendums
            .AsNoTracking()
            .AnyAsync(a => a.ContractId == contractId
                        && a.AddendumType == "MINIMUM_WAGE_ADJUSTMENT"
                        && a.RegionalMinimumWageId == regionalMinimumWageId
                        && a.Status != "CANCELLED"
                        && a.Status != "REJECTED"
                        && a.Status != "SUPERSEDED"
                        && (!excludeAddendumId.HasValue || a.AddendumId != excludeAddendumId.Value),
                cancellationToken);
    }

    public async Task<bool> HasPreviousAddendumCycleAsync(int? previousAddendumId, int? currentAddendumId, CancellationToken cancellationToken = default)
    {
        if (!previousAddendumId.HasValue)
            return false;
        if (currentAddendumId.HasValue && previousAddendumId.Value == currentAddendumId.Value)
            return true;

        var visited = new HashSet<int>();
        if (currentAddendumId.HasValue)
            visited.Add(currentAddendumId.Value);

        var cursorId = previousAddendumId;
        while (cursorId.HasValue)
        {
            if (!visited.Add(cursorId.Value))
                return true;

            cursorId = await context.ContractAddendums
                .AsNoTracking()
                .Where(a => a.AddendumId == cursorId.Value)
                .Select(a => a.PreviousAddendumId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return false;
    }

    public async Task CreateDraftAsync(ContractAddendum addendum, Guid managerId, CancellationToken cancellationToken = default)
    {
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        context.ContractAddendums.Add(addendum);
        await context.SaveChangesAsync(cancellationToken);

        context.AuditLogs.Add(new AuditLog
        {
            UserId = managerId,
            Action = "CREATE_CONTRACT_ADDENDUM_DRAFT",
            TableName = "contract_addendums",
            RecordId = addendum.AddendumId.ToString(),
            OldValue = null,
            NewValue = JsonSerializer.Serialize(new
            {
                addendumId = addendum.AddendumId,
                contractId = addendum.ContractId,
                addendumNumber = addendum.AddendumNumber,
                addendumType = addendum.AddendumType,
                previousAddendumId = addendum.PreviousAddendumId,
                regionalMinimumWageId = addendum.RegionalMinimumWageId,
                oldHourlyRate = addendum.OldHourlyRate,
                newHourlyRate = addendum.NewHourlyRate,
                minimumHourlyRateSnapshot = addendum.MinimumHourlyRateSnapshot,
                effectiveFrom = addendum.EffectiveFrom,
                status = addendum.Status,
                reason = addendum.Reason
            }),
            CreatedAt = addendum.CreatedAt
        });

        await context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task UpdateDraftAsync(ContractAddendum addendum, Guid managerId, object oldValue, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendum.AddendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");
            if (existing.Status != "DRAFT")
                throw new InvalidOperationException("Only DRAFT addendums can be updated.");

            var now = DateTime.UtcNow;
            existing.PreviousAddendumId = addendum.PreviousAddendumId;
            existing.RegionalMinimumWageId = addendum.RegionalMinimumWageId;
            existing.OldHourlyRate = addendum.OldHourlyRate;
            existing.NewHourlyRate = addendum.NewHourlyRate;
            existing.MinimumHourlyRateSnapshot = addendum.MinimumHourlyRateSnapshot;
            existing.EffectiveFrom = addendum.EffectiveFrom;
            existing.Reason = addendum.Reason;
            existing.Terms = addendum.Terms;
            existing.UpdatedAt = now;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = managerId,
                Action = "UPDATE_CONTRACT_ADDENDUM_DRAFT",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(oldValue),
                NewValue = JsonSerializer.Serialize(new
                {
                    previousAddendumId = existing.PreviousAddendumId,
                    regionalMinimumWageId = existing.RegionalMinimumWageId,
                    oldHourlyRate = existing.OldHourlyRate,
                    newHourlyRate = existing.NewHourlyRate,
                    minimumHourlyRateSnapshot = existing.MinimumHourlyRateSnapshot,
                    effectiveFrom = existing.EffectiveFrom,
                    reason = existing.Reason,
                    terms = existing.Terms,
                    updatedAt = now
                }),
                CreatedAt = now
            });

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task SendToStaffAsync(
        int addendumId,
        Guid managerId,
        string filePath,
        string templateVersion,
        DateTime pdfGeneratedAtUtc,
        DateTime sentAtUtc,
        CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");
            if (existing.Status != "DRAFT")
                throw new InvalidOperationException("Only DRAFT addendums can be sent to staff.");

            var oldStatus = existing.Status;
            existing.FilePath = filePath;
            existing.TemplateVersion = templateVersion;
            existing.PdfGeneratedAt = pdfGeneratedAtUtc;
            existing.SentToStaffAt = sentAtUtc;
            existing.StaffAcceptedAt = null;
            existing.StaffRejectedAt = null;
            existing.StaffRejectionReason = null;
            existing.ApprovedBy = null;
            existing.ApprovedAt = null;
            existing.Status = "PENDING_STAFF";
            existing.UpdatedAt = sentAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = managerId,
                Action = "SEND_CONTRACT_ADDENDUM",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = "PENDING_STAFF",
                    filePath,
                    templateVersion,
                    sentToStaffAt = sentAtUtc
                }),
                CreatedAt = sentAtUtc
            });

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task StaffAcceptAsync(int addendumId, Guid staffUserId, DateTime acceptedAtUtc, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");

            var contract = await context.EmploymentContracts
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ContractId == existing.ContractId && c.UserId == staffUserId, cancellationToken);
            if (contract == null)
                throw new UnauthorizedAccessException("You do not have permission to accept this addendum.");
            if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cannot accept this addendum because the parent employment contract is no longer ACTIVE.");

            if (existing.Status != "PENDING_STAFF")
                throw new InvalidOperationException("Only addendums in PENDING_STAFF status can be accepted.");

            var oldStatus = existing.Status;
            existing.Status = "PENDING_MANAGER_APPROVAL";
            existing.StaffAcceptedAt = acceptedAtUtc;
            existing.StaffRejectedAt = null;
            existing.StaffRejectionReason = null;
            existing.ApprovedBy = null;
            existing.ApprovedAt = null;
            existing.UpdatedAt = acceptedAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = staffUserId,
                Action = "STAFF_ACCEPT_CONTRACT_ADDENDUM",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = "PENDING_MANAGER_APPROVAL",
                    staffAcceptedAt = acceptedAtUtc
                }),
                CreatedAt = acceptedAtUtc
            });

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task StaffRejectAsync(int addendumId, Guid staffUserId, string reason, DateTime rejectedAtUtc, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");

            var contract = await context.EmploymentContracts
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ContractId == existing.ContractId && c.UserId == staffUserId, cancellationToken);
            if (contract == null)
                throw new UnauthorizedAccessException("You do not have permission to reject this addendum.");
            if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cannot reject this addendum because the parent employment contract is no longer ACTIVE.");

            if (existing.Status != "PENDING_STAFF")
                throw new InvalidOperationException("Only addendums in PENDING_STAFF status can be rejected.");

            var oldStatus = existing.Status;
            existing.Status = "REJECTED";
            existing.StaffRejectedAt = rejectedAtUtc;
            existing.StaffRejectionReason = reason;
            existing.UpdatedAt = rejectedAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = staffUserId,
                Action = "STAFF_REJECT_CONTRACT_ADDENDUM",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = "REJECTED",
                    staffRejectedAt = rejectedAtUtc,
                    staffRejectionReason = reason
                }),
                CreatedAt = rejectedAtUtc
            });

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task ApproveAsync(
        int addendumId,
        Guid managerId,
        string newStatus,
        DateTime approvedAtUtc,
        string filePath,
        string templateVersion,
        DateTime pdfGeneratedAtUtc,
        bool createStatutorySalaryHistory = false,
        CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");
            if (existing.Status != "PENDING_MANAGER_APPROVAL")
                throw new InvalidOperationException("Only addendums in PENDING_MANAGER_APPROVAL status can be approved.");
            if (!existing.StaffAcceptedAt.HasValue)
                throw new InvalidOperationException("The employee has not accepted this addendum yet.");

            // Only supersede the explicitly linked previous addendum when the replacement addendum becomes ACTIVE
            if (newStatus == "ACTIVE" && existing.PreviousAddendumId.HasValue)
            {
                var prev = await LockAddendumAsync(existing.PreviousAddendumId.Value, cancellationToken);
                if (prev != null && prev.ContractId == existing.ContractId && prev.Status == "ACTIVE")
                {
                    var prevOldStatus = prev.Status;
                    prev.Status = "SUPERSEDED";
                    prev.UpdatedAt = approvedAtUtc;

                    context.AuditLogs.Add(new AuditLog
                    {
                        UserId = managerId,
                        Action = "SUPERSEDE_CONTRACT_ADDENDUM",
                        TableName = "contract_addendums",
                        RecordId = prev.AddendumId.ToString(),
                        OldValue = JsonSerializer.Serialize(new { fromStatus = prevOldStatus }),
                        NewValue = JsonSerializer.Serialize(new
                        {
                            fromStatus = prevOldStatus,
                            toStatus = "SUPERSEDED",
                            supersededByAddendumId = existing.AddendumId,
                            supersededAt = approvedAtUtc
                        }),
                        CreatedAt = approvedAtUtc
                    });
                }
            }

            var oldStatus = existing.Status;
            existing.Status = newStatus;
            existing.ApprovedBy = managerId;
            existing.ApprovedAt = approvedAtUtc;
            existing.FilePath = filePath;
            existing.TemplateVersion = templateVersion;
            existing.PdfGeneratedAt = pdfGeneratedAtUtc;
            existing.UpdatedAt = approvedAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = managerId,
                Action = "MANAGER_APPROVE_CONTRACT_ADDENDUM",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = newStatus,
                    approvedBy = managerId,
                    approvedAt = approvedAtUtc,
                    filePath,
                    templateVersion
                }),
                CreatedAt = approvedAtUtc
            });

            if (string.Equals(existing.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase)
                && existing.RegionalMinimumWageId.HasValue
                && existing.NewHourlyRate.HasValue
                && (newStatus == "ACTIVE" || newStatus == "SCHEDULED"))
            {
                // 1. Legacy compatibility: link existing statutory StaffSalaryHistory if already present
                var legacyStatutory = await context.StaffSalaryHistories
                    .Where(s => s.ContractId == existing.ContractId
                             && s.RegionalMinimumWageId == existing.RegionalMinimumWageId.Value
                             && s.SalaryChangeRequestId == null
                             && s.SalaryIncreaseRequestId == null
                             && s.HourlyRate == existing.NewHourlyRate.Value)
                    .OrderByDescending(s => s.EffectiveFrom)
                    .ThenByDescending(s => s.SalaryHistoryId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (legacyStatutory != null)
                {
                    if (legacyStatutory.ContractAddendumId == null)
                    {
                        legacyStatutory.ContractAddendumId = existing.AddendumId;
                        context.AuditLogs.Add(new AuditLog
                        {
                            UserId = managerId,
                            Action = "LINK_ADDENDUM_TO_STATUTORY_SALARY",
                            TableName = "staff_salary_history",
                            RecordId = legacyStatutory.SalaryHistoryId.ToString(),
                            OldValue = JsonSerializer.Serialize(new { contractAddendumId = (int?)null }),
                            NewValue = JsonSerializer.Serialize(new
                            {
                                contractAddendumId = existing.AddendumId,
                                regionalMinimumWageId = existing.RegionalMinimumWageId.Value,
                                contractId = existing.ContractId
                            }),
                            CreatedAt = approvedAtUtc
                        });
                    }
                }
                else if (createStatutorySalaryHistory)
                {
                    // 2. Case C: Manager approval is the official creation point for minimum-wage StaffSalaryHistory
                    var contract = await context.EmploymentContracts
                        .FirstOrDefaultAsync(c => c.ContractId == existing.ContractId, cancellationToken)
                        ?? throw new KeyNotFoundException("Employment contract was not found.");

                    var wage = await context.RegionalMinimumWages
                        .AsNoTracking()
                        .FirstOrDefaultAsync(w => w.RegionalMinimumWageId == existing.RegionalMinimumWageId.Value, cancellationToken)
                        ?? throw new KeyNotFoundException("Regional minimum wage was not found.");

                    if (newStatus == "ACTIVE" && !string.Equals(wage.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"Cannot activate salary history because regional minimum wage '{wage.WageName}' has status '{wage.Status}'.");
                    var normalizedWageStatus = wage.Status?.Trim().ToUpperInvariant();
                    if (newStatus == "SCHEDULED" && normalizedWageStatus is not ("ACTIVE" or "PUBLISH" or "PUBLISHED" or "SCHEDULED"))
                        throw new InvalidOperationException($"Cannot schedule salary history because regional minimum wage '{wage.WageName}' has status '{wage.Status}'.");

                    if (context.Database.IsRelational())
                    {
                        await context.Database.ExecuteSqlInterpolatedAsync(
                            $"SELECT user_id FROM public.users WHERE user_id = {contract.UserId} FOR UPDATE",
                            cancellationToken);
                    }

                    var userSalaries = await context.StaffSalaryHistories
                        .Include(s => s.ContractAddendum)
                        .Where(s => s.UserId == contract.UserId)
                        .OrderBy(s => s.EffectiveFrom)
                        .ThenBy(s => s.SalaryHistoryId)
                        .ToListAsync(cancellationToken);

                    var activeMatches = StaffSalaryHistoryTimeline.FilterAuthoritativeForDate(
                        userSalaries.Where(s =>
                            s.ContractId == contract.ContractId
                            && s.Status is "ACTIVE" or "INACTIVE"
                            && s.EffectiveFrom <= existing.EffectiveFrom
                            && (!s.EffectiveTo.HasValue || s.EffectiveTo >= existing.EffectiveFrom)).ToList());

                    var currentSource = activeMatches.FirstOrDefault()
                        ?? userSalaries
                            .Where(s => s.ContractId == contract.ContractId && s.Status == "ACTIVE")
                            .OrderByDescending(s => s.EffectiveFrom)
                            .ThenByDescending(s => s.SalaryHistoryId)
                            .FirstOrDefault()
                        ?? throw new InvalidOperationException("Missing valid current Salary History for this contract.");

                    var conflictSameStart = userSalaries.Any(s =>
                        s.ContractId == contract.ContractId
                        && s.EffectiveFrom == existing.EffectiveFrom
                        && s.Status is "ACTIVE" or "SCHEDULED"
                        && !(s.ChangeType == "INITIAL" && s.EffectiveFrom == contract.StartDate));
                    if (conflictSameStart)
                        throw new InvalidOperationException("A conflicting active or scheduled salary history record already exists on the addendum effective date.");

                    var futureScheduled = userSalaries
                        .Where(s => s.ContractId == contract.ContractId
                                 && s.Status == "SCHEDULED"
                                 && s.EffectiveFrom > existing.EffectiveFrom)
                        .OrderBy(s => s.EffectiveFrom)
                        .ThenBy(s => s.SalaryHistoryId)
                        .ToList();

                    if (futureScheduled.Any(s => s.HourlyRate < existing.NewHourlyRate.Value))
                        throw new InvalidOperationException("A future scheduled salary rate is lower than the approved minimum wage addendum rate. Resolve the conflicting schedule before approving.");

                    var nextScheduledStart = futureScheduled.Select(s => (DateOnly?)s.EffectiveFrom).FirstOrDefault();
                    var computedEffectiveTo = contract.EndDate;
                    if (nextScheduledStart.HasValue)
                    {
                        var dayBeforeNext = nextScheduledStart.Value.AddDays(-1);
                        if (!computedEffectiveTo.HasValue || dayBeforeNext < computedEffectiveTo.Value)
                            computedEffectiveTo = dayBeforeNext;
                    }

                    if (computedEffectiveTo.HasValue && computedEffectiveTo.Value < existing.EffectiveFrom)
                        throw new InvalidOperationException("Computed salary history end date cannot precede the addendum effective date.");

                    var activeToUpdate = userSalaries.Where(s => s.Status == "ACTIVE").ToList();
                    var dayBefore = existing.EffectiveFrom.AddDays(-1);
                    foreach (var old in activeToUpdate)
                    {
                        if (newStatus == "ACTIVE")
                        {
                            old.Status = "INACTIVE";
                        }

                        if (!old.EffectiveTo.HasValue || old.EffectiveTo.Value >= existing.EffectiveFrom)
                        {
                            old.EffectiveTo = dayBefore >= old.EffectiveFrom ? dayBefore : old.EffectiveFrom;
                        }
                    }

                    if (newStatus == "ACTIVE" && activeToUpdate.Count > 0)
                    {
                        // Flush deactivation before inserting ACTIVE row to satisfy uq_active_salary_history_user
                        await context.SaveChangesAsync(cancellationToken);
                    }

                    var newSalary = new StaffSalaryHistory
                    {
                        UserId = contract.UserId,
                        ContractId = contract.ContractId,
                        HourlyRate = existing.NewHourlyRate.Value,
                        PreviousHourlyRate = currentSource.HourlyRate,
                        ChangeType = "INCREASE",
                        EffectiveFrom = existing.EffectiveFrom,
                        EffectiveTo = computedEffectiveTo,
                        Status = newStatus, // ACTIVE or SCHEDULED
                        ContractAddendumId = existing.AddendumId,
                        RegionalMinimumWageId = existing.RegionalMinimumWageId.Value,
                        SalaryChangeRequestId = null,
                        SalaryIncreaseRequestId = null,
                        Reason = $"Minimum wage addendum {existing.AddendumNumber} approved under '{wage.WageName}' effective {existing.EffectiveFrom:yyyy-MM-dd}.",
                        CreatedBy = managerId,
                        CreatedAt = approvedAtUtc
                    };

                    context.StaffSalaryHistories.Add(newSalary);
                    await context.SaveChangesAsync(cancellationToken);

                    context.AuditLogs.Add(new AuditLog
                    {
                        UserId = managerId,
                        Action = "CREATE_ADDENDUM_SALARY_HISTORY",
                        TableName = "staff_salary_history",
                        RecordId = newSalary.SalaryHistoryId.ToString(),
                        OldValue = JsonSerializer.Serialize(new { previousHourlyRate = currentSource.HourlyRate }),
                        NewValue = JsonSerializer.Serialize(new
                        {
                            salaryHistoryId = newSalary.SalaryHistoryId,
                            contractId = contract.ContractId,
                            contractAddendumId = existing.AddendumId,
                            regionalMinimumWageId = existing.RegionalMinimumWageId.Value,
                            hourlyRate = newSalary.HourlyRate,
                            effectiveFrom = newSalary.EffectiveFrom,
                            effectiveTo = newSalary.EffectiveTo,
                            status = newSalary.Status
                        }),
                        CreatedAt = approvedAtUtc
                    });
                }
            }

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task ReturnToDraftAsync(int addendumId, Guid managerId, string? reason, DateTime returnedAtUtc, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");
            if (existing.Status != "PENDING_MANAGER_APPROVAL")
                throw new InvalidOperationException("Only addendums in PENDING_MANAGER_APPROVAL status can be returned to DRAFT.");

            var oldStatus = existing.Status;
            var oldStaffAcceptedAt = existing.StaffAcceptedAt;
            var oldSentToStaffAt = existing.SentToStaffAt;

            existing.Status = "DRAFT";
            existing.StaffAcceptedAt = null;
            existing.SentToStaffAt = null;
            existing.ApprovedBy = null;
            existing.ApprovedAt = null;
            existing.UpdatedAt = returnedAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = managerId,
                Action = "RETURN_CONTRACT_ADDENDUM_TO_DRAFT",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    staffAcceptedAt = oldStaffAcceptedAt,
                    sentToStaffAt = oldSentToStaffAt
                }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = "DRAFT",
                    reason = string.IsNullOrWhiteSpace(reason) ? "Returned to DRAFT for revision; previous staff acceptance cleared." : reason.Trim(),
                    returnedAt = returnedAtUtc
                }),
                CreatedAt = returnedAtUtc
            });

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task CancelAsync(int addendumId, Guid managerId, string reason, DateTime cancelledAtUtc, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await LockAddendumAsync(addendumId, cancellationToken);
            if (existing == null)
                throw new KeyNotFoundException("Contract addendum was not found.");
            if (existing.Status is not ("DRAFT" or "PENDING_STAFF" or "PENDING_MANAGER_APPROVAL" or "SCHEDULED"))
                throw new InvalidOperationException($"Cannot cancel addendum with status {existing.Status}. Only DRAFT, PENDING_STAFF, PENDING_MANAGER_APPROVAL, or SCHEDULED addendums can be cancelled.");

            var oldStatus = existing.Status;
            existing.Status = "CANCELLED";
            existing.CancelledBy = managerId;
            existing.CancelledAt = cancelledAtUtc;
            existing.CancellationReason = reason;
            existing.UpdatedAt = cancelledAtUtc;

            context.AuditLogs.Add(new AuditLog
            {
                UserId = managerId,
                Action = "CANCEL_CONTRACT_ADDENDUM",
                TableName = "contract_addendums",
                RecordId = existing.AddendumId.ToString(),
                OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                NewValue = JsonSerializer.Serialize(new
                {
                    fromStatus = oldStatus,
                    toStatus = "CANCELLED",
                    cancelledBy = managerId,
                    cancelledAt = cancelledAtUtc,
                    cancellationReason = reason
                }),
                CreatedAt = cancelledAtUtc
            });

            if (oldStatus == "SCHEDULED")
            {
                await CancelScheduledSalaryForAddendumAsync(existing, managerId, cancelledAtUtc, reason, cancellationToken);
            }

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    private async Task CancelScheduledSalaryForAddendumAsync(
        ContractAddendum addendum,
        Guid? actorId,
        DateTime nowUtc,
        string reason,
        CancellationToken cancellationToken)
    {
        var scheduledSalaries = await context.StaffSalaryHistories
            .Where(s => s.ContractAddendumId == addendum.AddendumId && s.Status == "SCHEDULED")
            .ToListAsync(cancellationToken);

        if (scheduledSalaries.Count == 0)
            return;

        var contract = await context.EmploymentContracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ContractId == addendum.ContractId, cancellationToken);

        foreach (var sched in scheduledSalaries)
        {
            var oldState = sched.Status;
            sched.Status = "INACTIVE";
            context.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "CANCEL_SCHEDULED_ADDENDUM_SALARY",
                TableName = "staff_salary_history",
                RecordId = sched.SalaryHistoryId.ToString(),
                OldValue = JsonSerializer.Serialize(new { status = oldState }),
                NewValue = JsonSerializer.Serialize(new
                {
                    status = "INACTIVE",
                    contractAddendumId = addendum.AddendumId,
                    reason
                }),
                CreatedAt = nowUtc
            });

            // Restore prior ACTIVE salary EffectiveTo if it was shortened specifically to end on dayBefore
            var dayBefore = sched.EffectiveFrom.AddDays(-1);
            var priorActive = await context.StaffSalaryHistories
                .Where(s => s.ContractId == addendum.ContractId
                         && s.Status == "ACTIVE"
                         && s.EffectiveTo == dayBefore)
                .FirstOrDefaultAsync(cancellationToken);

            if (priorActive != null)
            {
                var nextScheduledStart = await context.StaffSalaryHistories
                    .Where(s => s.ContractId == addendum.ContractId
                             && s.Status == "SCHEDULED"
                             && s.SalaryHistoryId != sched.SalaryHistoryId
                             && s.EffectiveFrom > priorActive.EffectiveFrom)
                    .OrderBy(s => s.EffectiveFrom)
                    .Select(s => (DateOnly?)s.EffectiveFrom)
                    .FirstOrDefaultAsync(cancellationToken);

                var restoredTo = contract?.EndDate;
                if (nextScheduledStart.HasValue)
                {
                    var beforeNext = nextScheduledStart.Value.AddDays(-1);
                    if (!restoredTo.HasValue || beforeNext < restoredTo.Value)
                        restoredTo = beforeNext;
                }
                priorActive.EffectiveTo = restoredTo;
            }
        }
    }

    public async Task AddNotificationAsync(WorkShiftManagement.DAL.Entities.Notification notification, IEnumerable<Guid> targetUserIds, CancellationToken cancellationToken = default)
    {
        notification.TargetType = string.IsNullOrWhiteSpace(notification.TargetType) ? "Branch" : notification.TargetType;
        notification.Channels ??= new() { "InApp" };
        notification.TargetRoles ??= new();

        context.Notifications.Add(notification);
        await context.SaveChangesAsync(cancellationToken);

        foreach (var userId in targetUserIds.Distinct())
        {
            context.UserNotifications.Add(new UserNotification
            {
                NotificationId = notification.NotificationId,
                UserId = userId,
                IsRead = false
            });
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<ContractAddendum?> LockAddendumAsync(int addendumId, CancellationToken cancellationToken)
    {
        if (context.Database.IsRelational())
        {
            try
            {
                var locked = await context.ContractAddendums
                    .FromSqlInterpolated($"SELECT * FROM public.contract_addendums WHERE addendum_id = {addendumId} FOR UPDATE")
                    .AsTracking()
                    .ToListAsync(cancellationToken);
                return locked.FirstOrDefault();
            }
            catch
            {
                return await context.ContractAddendums
                    .FirstOrDefaultAsync(a => a.AddendumId == addendumId, cancellationToken);
            }
        }

        return await context.ContractAddendums
            .FirstOrDefaultAsync(a => a.AddendumId == addendumId, cancellationToken);
    }

    public async Task<int> ActivateDueAddendumsAsync(DateOnly todayVnDate, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var now = DateTime.UtcNow;

            var dueAddendums = await context.ContractAddendums
                .Include(a => a.Contract)
                .Include(a => a.RegionalMinimumWage)
                .Where(a => a.Status == "SCHEDULED"
                         && a.StaffAcceptedAt != null
                         && a.ApprovedAt != null
                         && a.EffectiveFrom <= todayVnDate)
                .OrderBy(a => a.EffectiveFrom)
                .ThenBy(a => a.AddendumId)
                .ToListAsync(cancellationToken);

            var activatedCount = 0;

            foreach (var addendum in dueAddendums)
            {
                // Guard: never activate a MINIMUM_WAGE_ADJUSTMENT addendum whose linked wage was cancelled
                if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase)
                    && addendum.RegionalMinimumWage != null
                    && string.Equals(addendum.RegionalMinimumWage.Status, "CANCEL", StringComparison.OrdinalIgnoreCase))
                {
                    var prevStatus = addendum.Status;
                    addendum.Status = "CANCELLED";
                    addendum.CancelledBy = addendum.RegionalMinimumWage.CreatedBy;
                    addendum.CancelledAt = now;
                    addendum.CancellationReason = "Linked regional minimum wage rule was cancelled.";
                    addendum.UpdatedAt = now;
                    await CancelScheduledSalaryForAddendumAsync(
                        addendum, null, now, "Linked regional minimum wage rule was cancelled.", cancellationToken);
                    context.AuditLogs.Add(new AuditLog
                    {
                        UserId = null,
                        Action = "AUTO_CANCEL_ADDENDUM_WAGE_CANCELLED",
                        TableName = "contract_addendums",
                        RecordId = addendum.AddendumId.ToString(),
                        OldValue = JsonSerializer.Serialize(new { fromStatus = prevStatus }),
                        NewValue = JsonSerializer.Serialize(new
                        {
                            fromStatus = prevStatus,
                            toStatus = "CANCELLED",
                            regionalMinimumWageId = addendum.RegionalMinimumWageId,
                            reason = "Linked regional minimum wage rule was cancelled."
                        }),
                        CreatedAt = now
                    });
                    continue;
                }

                if (addendum.Contract == null || !string.Equals(addendum.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase)
                    && (addendum.RegionalMinimumWage == null || !string.Equals(addendum.RegionalMinimumWage.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase)))
                {
                    // Never activate a minimum wage addendum before its wage regulation is ACTIVE
                    continue;
                }

                // If this addendum has a SCHEDULED StaffSalaryHistory created upon approval, activate it here (never INSERT new).
                var linkedScheduledSalary = await context.StaffSalaryHistories
                    .Where(s => s.ContractAddendumId == addendum.AddendumId && s.Status == "SCHEDULED")
                    .OrderBy(s => s.EffectiveFrom)
                    .ThenBy(s => s.SalaryHistoryId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (linkedScheduledSalary != null)
                {
                    var activeToDeactivate = await context.StaffSalaryHistories
                        .Where(s => s.UserId == addendum.Contract.UserId && s.Status == "ACTIVE")
                        .ToListAsync(cancellationToken);

                    var dayBefore = linkedScheduledSalary.EffectiveFrom.AddDays(-1);
                    foreach (var oldSal in activeToDeactivate)
                    {
                        oldSal.Status = "INACTIVE";
                        if (!oldSal.EffectiveTo.HasValue || oldSal.EffectiveTo.Value >= linkedScheduledSalary.EffectiveFrom)
                        {
                            oldSal.EffectiveTo = dayBefore >= oldSal.EffectiveFrom ? dayBefore : oldSal.EffectiveFrom;
                        }
                    }

                    if (activeToDeactivate.Count > 0)
                    {
                        await context.SaveChangesAsync(cancellationToken);
                    }

                    var oldSalStatus = linkedScheduledSalary.Status;
                    linkedScheduledSalary.Status = "ACTIVE";
                    context.AuditLogs.Add(new AuditLog
                    {
                        UserId = null,
                        Action = "ACTIVATE_ADDENDUM_SALARY_HISTORY",
                        TableName = "staff_salary_history",
                        RecordId = linkedScheduledSalary.SalaryHistoryId.ToString(),
                        OldValue = JsonSerializer.Serialize(new { status = oldSalStatus }),
                        NewValue = JsonSerializer.Serialize(new
                        {
                            status = "ACTIVE",
                            contractAddendumId = addendum.AddendumId,
                            hourlyRate = linkedScheduledSalary.HourlyRate,
                            effectiveFrom = linkedScheduledSalary.EffectiveFrom
                        }),
                        CreatedAt = now
                    });
                }

                if (addendum.PreviousAddendumId.HasValue)
                {
                    var prev = await LockAddendumAsync(addendum.PreviousAddendumId.Value, cancellationToken);
                    if (prev != null && prev.ContractId == addendum.ContractId && prev.Status == "ACTIVE")
                    {
                        var prevOldStatus = prev.Status;
                        prev.Status = "SUPERSEDED";
                        prev.UpdatedAt = now;
                        context.AuditLogs.Add(new AuditLog
                        {
                            UserId = null,
                            Action = "SUPERSEDE_CONTRACT_ADDENDUM",
                            TableName = "contract_addendums",
                            RecordId = prev.AddendumId.ToString(),
                            OldValue = JsonSerializer.Serialize(new { fromStatus = prevOldStatus }),
                            NewValue = JsonSerializer.Serialize(new
                            {
                                fromStatus = prevOldStatus,
                                toStatus = "SUPERSEDED",
                                supersededByAddendumId = addendum.AddendumId,
                                supersededAt = now
                            }),
                            CreatedAt = now
                        });
                    }
                }

                var oldStatus = addendum.Status;
                addendum.Status = "ACTIVE";
                addendum.UpdatedAt = now;
                context.AuditLogs.Add(new AuditLog
                {
                    UserId = null,
                    Action = "AUTO_ACTIVATE_CONTRACT_ADDENDUM",
                    TableName = "contract_addendums",
                    RecordId = addendum.AddendumId.ToString(),
                    OldValue = JsonSerializer.Serialize(new { fromStatus = oldStatus }),
                    NewValue = JsonSerializer.Serialize(new
                    {
                        fromStatus = oldStatus,
                        toStatus = "ACTIVE",
                        activatedAt = now,
                        effectiveFrom = addendum.EffectiveFrom
                    }),
                    CreatedAt = now
                });

                await context.SaveChangesAsync(cancellationToken);
                activatedCount++;
            }

            await context.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return activatedCount;
        });
    }
}
