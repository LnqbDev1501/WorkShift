using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.DTOs.Manager.EmployeeAdjustments;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Manager;
namespace WorkShiftManagement.BLL.Services.Manager;

public sealed class EmployeeAdjustmentService(
    IEmployeeAdjustmentRepo repo,
    TimeProvider? clock = null,
    IMemoryCache? cache = null) : IEmployeeAdjustmentService
{
    private sealed record IdempotencyCacheEntry(byte[] PayloadHash, int RewardCompensationId, Guid ActorId, int BranchId);

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> CreateIdempotencyLocks = new();
    private static readonly TimeSpan CreateIdempotencyTtl = TimeSpan.FromMinutes(10);

    public static readonly IReadOnlyList<string> AllowedCompensationNames =
    [
        "Equipment Damage",
        "Property Loss",
        "Goods or Material Damage",
        "Other Material Damage"
    ];

    private static void Type(string type)
    { if (type is not ("REWARD" or "PENALTY")) throw new ArgumentException("Invalid reward/compensation adjustment type."); }
    
    private async Task<User> Actor(Guid id, string? requiredRole, CancellationToken ct)
    {
        var actor = await repo.ActorAsync(id, ct);
        if (id == Guid.Empty || actor == null || actor.DeletedAt != null || actor.Status != "ACTIVE" || actor.Role.Status != "ACTIVE"
            || actor.Role.RoleName is not ("ADMIN" or "MANAGER" or "ACCOUNTANT")
            || requiredRole != null && actor.Role.RoleName != requiredRole
            || actor.Role.RoleName != "ADMIN" && !actor.BranchId.HasValue)
            throw new UnauthorizedAccessException("You are not authorized to manage employee rewards/compensations.");
        return actor;
    }
    
    private static int? Scope(User actor) => actor.Role.RoleName == "ADMIN" ? null : actor.BranchId;
    
    // Rewards/compensations only feed the payroll that has not been calculated yet. Once the accountant
    // calculates the period, adjusting a reward/compensation would invalidate the computed payroll, so new
    // compensation creation and approval are limited to DRAFT and OPEN periods.
    private static readonly string[] MutablePeriodStatuses = ["DRAFT", "OPEN"];
    private static bool MutablePeriod(PayrollPeriod? p) => p != null && MutablePeriodStatuses.Contains(p.Status);
    private static void CheckPeriod(PayrollPeriod? p)
    { if (p != null && !MutablePeriod(p)) throw new InvalidOperationException("The payroll period is already calculated, locked, or invalid; reward/compensation is read-only."); }

    private static bool ReviewablePeriod(PayrollPeriod? p) =>
        p == null || !string.Equals(p.Status, "CLOSED", StringComparison.OrdinalIgnoreCase);

    private static bool IsAdjustmentWindowPeriod(PayrollPeriod? p, bool isRevision = true)
    {
        if (p == null) return false;
        if (MutablePeriod(p)) return true;
        return isRevision && string.Equals(p.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase);
    }

    private static void CheckReviewPeriod(PayrollPeriod? p, EmployeeRewardCompensation item, bool approve)
    {
        if (string.Equals(item.AdjustmentType, "PENALTY", StringComparison.OrdinalIgnoreCase))
        {
            var isRevision = item.RootCompensationId.HasValue;
            if (approve)
            {
                if (isRevision)
                {
                    if (!IsAdjustmentWindowPeriod(p))
                        throw new InvalidOperationException("Compensation adjustment can only be approved while the payroll period is DRAFT, OPEN, or REVISION_REQUIRED with an OPEN correction request.");
                    return;
                }

                if (!MutablePeriod(p))
                    throw new InvalidOperationException("New compensation can only be approved while the payroll period is DRAFT or OPEN.");
                return;
            }

            if (p != null && p.Status is "APPROVED" or "PAID" or "CLOSED" or "CANCELLED")
                throw new InvalidOperationException($"The payroll period is {p.Status}; compensation can no longer be rejected.");
            return;
        }

        if (p != null && !ReviewablePeriod(p))
            throw new InvalidOperationException("The payroll period is CLOSED; reward/compensation can no longer be reviewed.");
    }

    private DateTime UtcNow => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public static (DateOnly WeekStart, DateOnly Today) GetCurrentWeekBounds() => GetCurrentWeekBounds(null);

    public static (DateOnly WeekStart, DateOnly Today) GetCurrentWeekBounds(TimeProvider? clock)
    {
        var utcNow = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var todayVn = DateOnly.FromDateTime(utcNow.AddHours(7));
        int diff = (7 + (int)todayVn.DayOfWeek - (int)DayOfWeek.Monday) % 7;
        var weekStart = todayVn.AddDays(-diff);
        return (weekStart, todayVn);
    }

    private async Task<EmployeeRewardCompensation> Item(int id, string type, User actor, bool tracking, CancellationToken ct)
    {
        Type(type);
        if (id <= 0) throw new ArgumentException("Invalid reward/compensation ID.");
        return await repo.FindAsync(id, type, Scope(actor), tracking, ct)
            ?? throw new KeyNotFoundException("Employee reward/compensation record not found within your authorized scope.");
    }
    
    private void Validate(SaveEmployeeAdjustmentRequest r, string type)
    {
        if (r == null || r.UserId == Guid.Empty
            || string.IsNullOrWhiteSpace(r.AdjustmentName) || r.AdjustmentName.Trim().Length > 100
            || string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Trim().Length > 500)
            throw new ArgumentException("Please select an employee, enter an item name (max 100 chars), and enter a reason (max 500 chars).");

        var isPenalty = string.Equals(type, "PENALTY", StringComparison.OrdinalIgnoreCase);
        if (isPenalty && string.Equals(r.AdjustmentName.Trim(), "Other Material Damage", StringComparison.OrdinalIgnoreCase))
        {
            var reasonTrimmed = r.Reason.Trim();
            if (reasonTrimmed.Length < 5
                || string.Equals(reasonTrimmed, "Other Material Damage", StringComparison.OrdinalIgnoreCase)
                || string.Equals(reasonTrimmed, "Other", StringComparison.OrdinalIgnoreCase)
                || string.Equals(reasonTrimmed, "Khác", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("When selecting 'Other Material Damage', please provide a specific reason describing the material damage.");
        }

        var (weekStart, today) = GetCurrentWeekBounds(clock);
        var date = r.AdjustmentDate ?? today;
        if (date < weekStart)
            throw new ArgumentException("Applicable date must be within the current week (from Monday to today).");
        if (date > today)
            throw new ArgumentException("Cannot create employee reward/compensation for a future date.");

        // Existing source column is NUMERIC(18,2); reject unsupported precision rather than silently round money.
        var minAmount = isPenalty ? 0.01m : 1000m;
        if (r.Amount < minAmount || r.Amount > 9999999999999999.99m || r.Amount != decimal.Truncate(r.Amount * 100) / 100)
            throw new ArgumentException(isPenalty
                ? "Compensation amount must be greater than 0 VND, max 16 integer digits and 2 decimal places."
                : "Amount must be at least 1,000 VND, max 16 integer digits and 2 decimal places.");
    }
    
    private async Task<PayrollPeriod?> Targets(User actor, SaveEmployeeAdjustmentRequest r, DateOnly date, string type, CancellationToken ct)
    {
        var branchId = Scope(actor);
        var effectiveBranchId = branchId ?? (actor.BranchId ?? 0);
        if (effectiveBranchId <= 0)
            throw new UnauthorizedAccessException("Manager must belong to an active branch.");

        var staff = await repo.StaffAsync(r.UserId, effectiveBranchId, ct);
        if (staff == null || staff.DeletedAt != null || staff.Status != "ACTIVE" || staff.Role.RoleName != "STAFF" || staff.Role.Status != "ACTIVE")
            throw new ArgumentException("Employee must be an active staff member in the manager's branch.");

        var hasContract = await repo.StaffHasContractAsync(r.UserId, effectiveBranchId, date, ct);
        if (!hasContract)
            throw new ArgumentException($"Reward/compensation can only be created for employees with an approved contract effective on {date:dd/MM/yyyy} in your branch.");

        var hasValidShift = await repo.StaffHasValidShiftOnDateAsync(r.UserId, effectiveBranchId, date, ct);
        if (!hasValidShift)
            throw new ArgumentException($"Employee does not have a valid work shift on {date:dd/MM/yyyy} (no assigned shift, shift was cancelled, or employee has a leave request).");

        var period = await ResolvePeriodAsync(effectiveBranchId, r, date, type, ct);
        if (period != null)
            CheckPeriod(period);

        return period;
    }

    private async Task<PayrollPeriod?> ResolvePeriodAsync(int effectiveBranchId, SaveEmployeeAdjustmentRequest r, DateOnly date, string type, CancellationToken ct)
    {
        var byDate = await repo.FindPeriodByDateAsync(effectiveBranchId, date, ct);
        PayrollPeriod? period;
        if (r.PayrollPeriodId.HasValue && r.PayrollPeriodId.Value > 0)
        {
            period = await repo.PeriodAsync(r.PayrollPeriodId.Value, effectiveBranchId, ct)
                ?? throw new ArgumentException("Selected payroll period does not exist in your branch.");
            if (date < period.StartDate || date > period.EndDate)
                throw new ArgumentException($"Selected payroll period ({period.PeriodCode}) does not cover {date:dd/MM/yyyy}.");
            if (byDate != null && byDate.PayrollPeriodId != period.PayrollPeriodId)
                throw new ArgumentException($"Selected payroll period does not match the payroll period covering {date:dd/MM/yyyy}.");
        }
        else
        {
            period = byDate;
        }

        var isPenalty = string.Equals(type, "PENALTY", StringComparison.OrdinalIgnoreCase);
        if (isPenalty && period == null)
            throw new InvalidOperationException($"No payroll period exists for your branch covering {date:dd/MM/yyyy}. Please ensure the weekly payroll period is created first.");

        if (period != null)
        {
            if (period.BranchId != effectiveBranchId)
                throw new UnauthorizedAccessException("Payroll period does not belong to the manager's branch.");
            if (date < period.StartDate || date > period.EndDate)
                throw new ArgumentException($"Payroll period does not cover {date:dd/MM/yyyy}.");
        }

        return period;
    }

    private static byte[] ComputePayloadHash(
        string adjustmentType,
        Guid staffUserId,
        DateOnly adjustmentDate,
        string normalizedAdjustmentName,
        decimal amount,
        string trimmedReason,
        int? resolvedPayrollPeriodId,
        int branchId)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            type = adjustmentType.ToUpperInvariant(),
            userId = staffUserId,
            adjustmentDate = adjustmentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            adjustmentName = normalizedAdjustmentName,
            amount = amount.ToString("0.00", CultureInfo.InvariantCulture),
            reason = trimmedReason,
            payrollPeriodId = resolvedPayrollPeriodId,
            branchId
        });
        return SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
    }
    
    private async Task Pending(EmployeeRewardCompensation item, bool forAdminReview, bool approve, CancellationToken ct)
    {
        if (forAdminReview)
            CheckReviewPeriod(item.PayrollPeriod, item, approve);
        else
        {
            if (string.Equals(item.AdjustmentType, "PENALTY", StringComparison.OrdinalIgnoreCase) && item.PayrollPeriod == null)
                throw new InvalidOperationException("Compensation must belong to a valid payroll period.");
            CheckPeriod(item.PayrollPeriod);
        }
        if (item.ApprovalStatus != "PENDING") throw new InvalidOperationException("Only PENDING items can be processed; approved/rejected items cannot be edited, deleted, or re-evaluated.");
        if (item.PayrollId != null || await repo.HasPayrollSourceAsync(item.RewardCompensationId, ct))
            throw new InvalidOperationException("Adjustment item is linked to Payroll data; direct source modification prohibited.");
    }
    
    private static string Snapshot(EmployeeRewardCompensation a) => JsonSerializer.Serialize(new
    { a.UserId, a.PayrollPeriodId, a.AdjustmentDate, a.AdjustmentType, a.AdjustmentName, a.Amount, a.Reason,
        a.RootCompensationId, a.RevisionNo, a.PayrollCorrectionRequestId, a.ApprovalStatus,
        a.ApprovedBy, a.ApprovedAt, a.RejectedBy, a.RejectedAt, a.ReviewNote, a.IsDeleted, a.DeletedBy, a.DeletedAt });

    private static List<EmployeeRewardCompensation> ExtractFamily(EmployeeRewardCompensation a)
    {
        var rootEntity = a.RootCompensationId.HasValue ? (a.RootCompensation ?? a) : a;
        var list = new List<EmployeeRewardCompensation>();
        if (!rootEntity.IsDeleted) list.Add(rootEntity);
        if (rootEntity.InverseRootCompensation != null)
            list.AddRange(rootEntity.InverseRootCompensation.Where(x => !x.IsDeleted && x.RewardCompensationId != rootEntity.RewardCompensationId));
        if (!list.Any(x => x.RewardCompensationId == a.RewardCompensationId) && !a.IsDeleted)
            list.Add(a);
        return list.OrderBy(x => x.RevisionNo).ThenBy(x => x.RewardCompensationId).ToList();
    }

    private static EmployeeRewardCompensation ResolveEffectiveFromFamily(IReadOnlyList<EmployeeRewardCompensation> family, EmployeeRewardCompensation fallback) =>
        family.Where(x => x.ApprovalStatus == "APPROVED")
            .OrderByDescending(x => x.RevisionNo)
            .ThenByDescending(x => x.RewardCompensationId)
            .FirstOrDefault() ?? fallback;

    private EmployeeAdjustmentResponse Map(
        EmployeeRewardCompensation a,
        User actor,
        IReadOnlyList<EmployeeRewardCompensation>? explicitFamily = null,
        List<EligibleCorrectionOptionResponse>? eligibleCorrections = null)
    {
        var isPendingUnlinked = a.ApprovalStatus == "PENDING" && !a.IsDeleted && a.PayrollId == null && a.PayrollDetails.Count == 0;
        var isPenalty = string.Equals(a.AdjustmentType, "PENALTY", StringComparison.OrdinalIgnoreCase);
        var isRevision = a.RootCompensationId.HasValue;
        var family = explicitFamily?.ToList() ?? ExtractFamily(a);
        var root = family.FirstOrDefault(x => !x.RootCompensationId.HasValue) ?? (a.RootCompensation ?? a);
        var effective = isPenalty ? ResolveEffectiveFromFamily(family, root) : a;
        var hasPendingAdj = isPenalty && family.Any(x => x.RootCompensationId.HasValue && x.ApprovalStatus == "PENDING");

        var pendingForManager = isPendingUnlinked && !isRevision && (!isPenalty ? (a.PayrollPeriod == null || MutablePeriod(a.PayrollPeriod)) : MutablePeriod(a.PayrollPeriod));
        bool canApprovePeriod;
        if (isPenalty)
        {
            if (isRevision)
            {
                canApprovePeriod = IsAdjustmentWindowPeriod(a.PayrollPeriod)
                    && root.ApprovalStatus == "APPROVED"
                    && a.CreatedBy != actor.UserId
                    && (!string.Equals(a.PayrollPeriod?.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase)
                        || (a.PayrollCorrectionRequestId.HasValue
                            && (a.PayrollCorrectionRequest == null
                                || (a.PayrollCorrectionRequest.Status == "OPEN"
                                    && a.PayrollCorrectionRequest.ExpiredAt == null
                                    && a.CreatedAt < a.PayrollCorrectionRequest.ResponseDeadlineAt))));
            }
            else
            {
                canApprovePeriod = MutablePeriod(a.PayrollPeriod);
            }
        }
        else
        {
            canApprovePeriod = ReviewablePeriod(a.PayrollPeriod);
        }

        var canRejectPeriod = isPenalty
            ? (a.PayrollPeriod == null || a.PayrollPeriod.Status is not ("APPROVED" or "PAID" or "CLOSED" or "CANCELLED"))
            : ReviewablePeriod(a.PayrollPeriod);
        var branchId = a.PayrollPeriod?.BranchId ?? a.User?.BranchId ?? actor.BranchId ?? 0;
        var manager = actor.Role.RoleName == "MANAGER" && actor.BranchId == branchId;
        var admin = actor.Role.RoleName == "ADMIN";

        var canRequestAdjustment = manager
            && isPenalty
            && !isRevision
            && a.ApprovalStatus == "APPROVED"
            && !hasPendingAdj
            && a.PayrollPeriod != null
            && (MutablePeriod(a.PayrollPeriod)
                || (string.Equals(a.PayrollPeriod.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase)
                    && (eligibleCorrections == null || eligibleCorrections.Count > 0)));

        var revisions = isPenalty
            ? family.Select(rev => new CompensationRevisionItemResponse
            {
                RewardCompensationId = rev.RewardCompensationId,
                RootCompensationId = rev.RootCompensationId,
                RevisionNo = rev.RevisionNo,
                Amount = rev.Amount,
                Reason = rev.Reason,
                ApprovalStatus = rev.ApprovalStatus ?? "",
                PayrollCorrectionRequestId = rev.PayrollCorrectionRequestId,
                CreatedBy = rev.CreatedBy,
                CreatedByName = rev.CreatedByNavigation?.FullName,
                CreatedAt = rev.CreatedAt,
                ReviewedBy = rev.ApprovedBy ?? rev.RejectedBy,
                ReviewedByName = rev.ApprovedByNavigation?.FullName ?? rev.RejectedByNavigation?.FullName,
                ReviewedAt = rev.ApprovedAt ?? rev.RejectedAt,
                ReviewNote = rev.ReviewNote,
                IsEffective = rev.RewardCompensationId == effective.RewardCompensationId && rev.ApprovalStatus == "APPROVED"
            }).ToList()
            : [];

        return new()
        {
            RewardCompensationId = a.RewardCompensationId, AdjustmentType = a.AdjustmentType,
            RootCompensationId = a.RootCompensationId, RevisionNo = a.RevisionNo, PayrollCorrectionRequestId = a.PayrollCorrectionRequestId,
            UserId = a.UserId,
            EmployeeName = a.User?.FullName ?? "", BranchId = branchId, BranchName = a.PayrollPeriod?.BranchNameSnapshot ?? a.User?.Branch?.BranchName ?? "",
            PayrollPeriodId = a.PayrollPeriodId ?? 0, PeriodCode = a.PayrollPeriod?.PeriodCode ?? "N/A", PeriodName = a.PayrollPeriod?.PeriodName ?? "Daily",
            PeriodStart = a.PayrollPeriod?.StartDate ?? (a.AdjustmentDate ?? DateOnly.MinValue), PeriodEnd = a.PayrollPeriod?.EndDate ?? (a.AdjustmentDate ?? DateOnly.MinValue),
            PeriodStatus = a.PayrollPeriod?.Status ?? "", AdjustmentDate = a.AdjustmentDate,
            AdjustmentName = a.AdjustmentName, Amount = a.Amount,
            OriginalAmount = root.Amount, EffectiveAmount = effective.Amount,
            Reason = a.Reason, ApprovalStatus = a.ApprovalStatus ?? "",
            CreatedBy = a.CreatedBy, CreatedByName = a.CreatedByNavigation?.FullName, CreatedAt = a.CreatedAt,
            ApprovedBy = a.ApprovedBy, ApprovedByName = a.ApprovedByNavigation?.FullName, ApprovedAt = a.ApprovedAt,
            RejectedBy = a.RejectedBy, RejectedByName = a.RejectedByNavigation?.FullName, RejectedAt = a.RejectedAt, ReviewNote = a.ReviewNote,
            CanUpdate = pendingForManager && manager, CanDelete = pendingForManager && manager,
            CanApprove = isPendingUnlinked && canApprovePeriod && admin && a.User != null && a.User.Status == "ACTIVE" && a.User.DeletedAt == null
                && (branchId == 0 || a.User.BranchId == branchId) && a.User.Role != null && a.User.Role.RoleName == "STAFF" && a.User.Role.Status == "ACTIVE",
            CanReject = isPendingUnlinked && canRejectPeriod && admin && (!isRevision || a.CreatedBy != actor.UserId),
            HasPendingAdjustment = hasPendingAdj,
            CanRequestAdjustment = canRequestAdjustment,
            Revisions = revisions,
            EligibleCorrectionRequests = eligibleCorrections ?? []
        };
    }
    
    public async Task<PagedResponse<EmployeeAdjustmentResponse>> ListAsync(Guid id, string type, EmployeeAdjustmentQuery q, CancellationToken ct)
    {
        Type(type); var actor = await Actor(id, null, ct);
        if (q == null || q.Page < 1 || q.PageSize is < 1 or > 100 || (long)(q.Page - 1) * q.PageSize > int.MaxValue
            || q.UserId == Guid.Empty || q.PayrollPeriodId <= 0 || q.BranchId <= 0 || q.Keyword?.Length > 200
            || q.CreatedFrom > q.CreatedTo || q.CreatedFrom == DateOnly.MinValue || q.CreatedTo == DateOnly.MaxValue)
            throw new ArgumentException("Invalid filter or pagination parameters.");
        var status = string.IsNullOrWhiteSpace(q.ApprovalStatus) ? null : q.ApprovalStatus.Trim().ToUpperInvariant();
        if (status != null && status is not ("PENDING" or "APPROVED" or "REJECTED")) throw new ArgumentException("Invalid approval status.");
        var scope = Scope(actor);
        if (scope.HasValue && q.BranchId.HasValue && q.BranchId != scope) throw new UnauthorizedAccessException("Cannot access employee rewards/compensations from another branch.");
        var from = q.CreatedFrom.HasValue ? DateTime.SpecifyKind(q.CreatedFrom.Value.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc) : (DateTime?)null;
        var to = q.CreatedTo.HasValue ? DateTime.SpecifyKind(q.CreatedTo.Value.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc) : (DateTime?)null;
        var (items, count) = await repo.ListAsync(type, new(string.IsNullOrWhiteSpace(q.Keyword) ? null : q.Keyword.Trim(), q.UserId,
            q.PayrollPeriodId, scope ?? q.BranchId, status, from, to, q.Page, q.PageSize), ct);
        Dictionary<int, IReadOnlyList<EmployeeRewardCompensation>>? familiesByRoot = null;
        if (string.Equals(type, "PENALTY", StringComparison.OrdinalIgnoreCase) && items.Count > 0)
        {
            var rootIds = items.Select(a => a.RootCompensationId ?? a.RewardCompensationId).Distinct().ToArray();
            var familyRows = await repo.GetCompensationFamiliesAsync(rootIds, scope ?? q.BranchId, ct);
            familiesByRoot = familyRows
                .GroupBy(x => x.RootCompensationId ?? x.RewardCompensationId)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<EmployeeRewardCompensation>)g.OrderBy(x => x.RevisionNo).ThenBy(x => x.RewardCompensationId).ToList());
        }

        return new()
        {
            Items = items.Select(a =>
            {
                IReadOnlyList<EmployeeRewardCompensation> fam = familiesByRoot != null
                    && familiesByRoot.TryGetValue(a.RootCompensationId ?? a.RewardCompensationId, out var loadedFam)
                    ? loadedFam
                    : (a.IsDeleted ? Array.Empty<EmployeeRewardCompensation>() : [a]);
                return Map(a, actor, fam);
            }).ToList(),
            TotalItems = count,
            PageNumber = q.Page,
            PageSize = q.PageSize
        };
    }
    
    public async Task<EmployeeAdjustmentResponse> DetailAsync(Guid id, string type, int itemId, CancellationToken ct)
    {
        var actor = await Actor(id, null, ct);
        var item = await Item(itemId, type, actor, false, ct);
        if (!string.Equals(type, "PENALTY", StringComparison.OrdinalIgnoreCase))
            return Map(item, actor, [item]);

        var rootId = item.RootCompensationId ?? item.RewardCompensationId;
        var family = await repo.GetCompensationFamilyAsync(rootId, Scope(actor), false, ct);
        var eligibleCorrections = item.PayrollPeriodId.HasValue
            && string.Equals(item.PayrollPeriod?.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase)
            ? (await repo.GetOpenCorrectionRequestsAsync(item.UserId, item.PayrollPeriodId.Value, UtcNow, ct))
                .Select(c => new EligibleCorrectionOptionResponse
                {
                    CorrectionRequestId = c.CorrectionRequestId,
                    PayrollId = c.PayrollId,
                    PayrollVersionNo = c.Payroll.VersionNo,
                    Reason = c.Reason,
                    ResponseDeadlineAt = c.ResponseDeadlineAt,
                    Status = c.Status
                }).ToList()
            : [];
        return Map(item, actor, family, eligibleCorrections);
    }
    
    private static string NormalizeAdjustmentName(string type, string rawName, string? existingName = null)
    {
        var trimmed = rawName.Trim();
        if (type != "PENALTY")
            return trimmed;

        var matched = AllowedCompensationNames.FirstOrDefault(
            opt => string.Equals(opt, trimmed, StringComparison.OrdinalIgnoreCase));
        if (matched != null)
            return matched;

        if (!string.IsNullOrWhiteSpace(existingName) &&
            string.Equals(existingName.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
            return trimmed;

        throw new ArgumentException("Please select a valid compensation name.");
    }

    public async Task<EmployeeAdjustmentResponse> CreateAsync(Guid id, string type, SaveEmployeeAdjustmentRequest r, CancellationToken ct, string? idempotencyKey = null)
    {
        Type(type); Validate(r, type);
        var normalizedName = NormalizeAdjustmentName(type, r.AdjustmentName);

        var trimmedKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (trimmedKey != null && trimmedKey.Length > 128)
            throw new ArgumentException("Invalid Idempotency-Key header.");

        if (trimmedKey == null || cache == null)
            return await CreateCoreAsync(id, type, r, normalizedName, ct);

        var actor = await Actor(id, "MANAGER", ct);
        var effectiveBranchId = Scope(actor) ?? (actor.BranchId ?? 0);
        if (effectiveBranchId <= 0)
            throw new UnauthorizedAccessException("Manager must belong to an active branch.");

        var date = r.AdjustmentDate ?? GetCurrentWeekBounds(clock).Today;
        var cacheKey = $"erp:create:{type}:{id}:{trimmedKey}";
        var gate = CreateIdempotencyLocks.GetOrAdd(cacheKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var resolvedPeriod = await ResolvePeriodAsync(effectiveBranchId, r, date, type, ct);
            var payloadHash = ComputePayloadHash(
                type,
                r.UserId,
                date,
                normalizedName,
                r.Amount,
                r.Reason.Trim(),
                resolvedPeriod?.PayrollPeriodId,
                effectiveBranchId);

            if (cache.TryGetValue(cacheKey, out IdempotencyCacheEntry? entry) && entry != null)
            {
                if (entry.ActorId != id || entry.BranchId != effectiveBranchId
                    || !CryptographicOperations.FixedTimeEquals(entry.PayloadHash, payloadHash))
                    throw new InvalidOperationException("Idempotency-Key has already been used with a different request payload.");

                var existing = await Item(entry.RewardCompensationId, type, actor, false, ct);
                IReadOnlyList<EmployeeRewardCompensation> existingFamily = string.Equals(type, "PENALTY", StringComparison.OrdinalIgnoreCase)
                    ? await repo.GetCompensationFamilyAsync(existing.RootCompensationId ?? existing.RewardCompensationId, effectiveBranchId, false, ct)
                    : [existing];
                return Map(existing, actor, existingFamily);
            }

            var created = await CreateCoreAsync(id, type, r, normalizedName, ct);
            cache.Set(
                cacheKey,
                new IdempotencyCacheEntry(payloadHash, created.RewardCompensationId, id, effectiveBranchId),
                CreateIdempotencyTtl);
            return created;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<EmployeeAdjustmentResponse> CreateCoreAsync(Guid id, string type, SaveEmployeeAdjustmentRequest r, string normalizedName, CancellationToken ct)
    {
        await using var tx = await repo.BeginChangeAsync(ct);
        var date = r.AdjustmentDate ?? GetCurrentWeekBounds(clock).Today;
        var actor = await Actor(id, "MANAGER", ct);
        var period = await Targets(actor, r, date, type, ct);
        await repo.LockScopeAsync(period?.PayrollPeriodId, null, r.UserId, [], ct);
        actor = await Actor(id, "MANAGER", ct);
        period = await Targets(actor, r, date, type, ct);

        var item = new EmployeeRewardCompensation {
            UserId = r.UserId,
            PayrollPeriodId = period?.PayrollPeriodId,
            AdjustmentDate = date,
            AdjustmentType = type,
            AdjustmentName = normalizedName,
            Amount = r.Amount,
            Reason = r.Reason.Trim(),
            RootCompensationId = null,
            RevisionNo = 1,
            PayrollCorrectionRequestId = null,
            ApprovalStatus = "PENDING",
            CreatedBy = id,
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };
        repo.Add(item); await repo.SaveAsync(ct);
        repo.Audit(id, "CREATE_EMPLOYEE_" + type, item, null); await repo.SaveAsync(ct);
        var created = await Item(item.RewardCompensationId, type, actor, true, ct);
        var response = Map(created, actor, [created]);
        await tx.CommitAsync(ct); return response;
    }

    private static bool IsUniqueViolation(DbUpdateException ex, out string? constraintName)
    {
        for (Exception? cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                constraintName = pg.ConstraintName;
                return true;
            }
        }
        constraintName = null;
        return false;
    }

    public async Task<CompensationRevisionHistoryResponse> GetRevisionsAsync(Guid id, int itemId, CancellationToken ct)
    {
        var actor = await Actor(id, null, ct);
        if (itemId <= 0) throw new ArgumentException("Invalid compensation ID.");
        var scope = Scope(actor);
        var target = await repo.FindAsync(itemId, "PENALTY", scope, false, ct);
        if (target == null)
        {
            if (await repo.FindAsync(itemId, "REWARD", scope, false, ct) != null)
                throw new InvalidOperationException("Compensation adjustments are not supported for Employee Rewards.");
            throw new KeyNotFoundException("Compensation record not found within your authorized scope.");
        }

        var rootId = target.RootCompensationId ?? target.RewardCompensationId;
        var family = await repo.GetCompensationFamilyAsync(rootId, scope, false, ct);
        var root = family.SingleOrDefault(x => x.RewardCompensationId == rootId)
            ?? throw new KeyNotFoundException("Root compensation record not found.");
        var eligible = root.PayrollPeriodId.HasValue
            && string.Equals(root.PayrollPeriod?.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase)
            ? (await repo.GetOpenCorrectionRequestsAsync(root.UserId, root.PayrollPeriodId.Value, UtcNow, ct))
                .Select(c => new EligibleCorrectionOptionResponse
                {
                    CorrectionRequestId = c.CorrectionRequestId,
                    PayrollId = c.PayrollId,
                    PayrollVersionNo = c.Payroll.VersionNo,
                    Reason = c.Reason,
                    ResponseDeadlineAt = c.ResponseDeadlineAt,
                    Status = c.Status
                }).ToList()
            : [];

        var mapped = Map(root, actor, family, eligible);
        return new CompensationRevisionHistoryResponse
        {
            RootCompensationId = root.RewardCompensationId,
            AdjustmentName = root.AdjustmentName,
            UserId = root.UserId,
            EmployeeName = mapped.EmployeeName,
            AdjustmentDate = root.AdjustmentDate,
            PayrollPeriodId = root.PayrollPeriodId,
            PeriodCode = mapped.PeriodCode,
            PeriodStatus = mapped.PeriodStatus,
            OriginalAmount = mapped.OriginalAmount,
            EffectiveAmount = mapped.EffectiveAmount,
            HasPendingAdjustment = mapped.HasPendingAdjustment,
            CanRequestAdjustment = mapped.CanRequestAdjustment,
            Revisions = mapped.Revisions,
            EligibleCorrectionRequests = mapped.EligibleCorrectionRequests
        };
    }

    public async Task<EmployeeAdjustmentResponse> RequestAdjustmentAsync(Guid id, int rootCompensationId, RequestCompensationAdjustmentRequest r, CancellationToken ct)
    {
        if (rootCompensationId <= 0) throw new ArgumentException("Invalid compensation ID.");
        if (r == null || string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Trim().Length > 500)
            throw new ArgumentException("Adjustment reason is required (max 500 chars).");
        if (r.NewAmount < 0.01m || r.NewAmount > 9999999999999999.99m || decimal.Round(r.NewAmount, 2) != r.NewAmount)
            throw new ArgumentException("Proposed new amount must be greater than 0 VND, max 16 integer digits and 2 decimal places.");

        await using var tx = await repo.BeginChangeAsync(ct);
        var actor = await Actor(id, "MANAGER", ct);
        var scope = Scope(actor);
        var target = await repo.FindAsync(rootCompensationId, "PENALTY", scope, false, ct);
        if (target == null)
        {
            if (await repo.FindAsync(rootCompensationId, "REWARD", scope, false, ct) != null)
                throw new InvalidOperationException("Compensation adjustments are not supported for Employee Rewards.");
            throw new KeyNotFoundException("Compensation record not found within your authorized scope.");
        }

        if (target.RootCompensationId.HasValue || target.RevisionNo != 1)
            throw new InvalidOperationException("Adjustments can only be requested on the root compensation record.");

        await repo.LockScopeAsync(target.PayrollPeriodId, r.PayrollCorrectionRequestId, target.UserId, [rootCompensationId], ct);
        actor = await Actor(id, "MANAGER", ct);
        scope = Scope(actor);
        var family = await repo.GetCompensationFamilyAsync(rootCompensationId, scope, true, ct);
        var root = family.SingleOrDefault(x => x.RewardCompensationId == rootCompensationId)
            ?? throw new KeyNotFoundException("Root compensation record not found within your authorized scope.");

        if (!string.Equals(root.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only APPROVED compensations can be adjusted.");

        if (!root.PayrollPeriodId.HasValue || root.PayrollPeriod == null)
            throw new InvalidOperationException("Compensation is not linked to a valid payroll period.");

        var period = root.PayrollPeriod;
        if (period.BranchId != actor.BranchId || root.User?.BranchId != actor.BranchId)
            throw new UnauthorizedAccessException("Cannot adjust compensation outside your assigned branch.");

        if (period.Status is "PAID" or "CLOSED" or "APPROVED" or "SUBMITTED" or "CANCELLED")
            throw new InvalidOperationException($"The payroll period is {period.Status}; compensation adjustments are no longer allowed.");

        var now = UtcNow;
        int? correctionRequestId = null;
        if (MutablePeriod(period))
        {
            if (r.PayrollCorrectionRequestId.HasValue)
                throw new InvalidOperationException("Payroll Correction Request can only be linked after payroll calculation (when period is REVISION_REQUIRED).");
        }
        else if (string.Equals(period.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase))
        {
            if (!r.PayrollCorrectionRequestId.HasValue || r.PayrollCorrectionRequestId.Value <= 0)
                throw new InvalidOperationException("An active OPEN Payroll Correction Request is required to adjust compensation after payroll calculation.");

            var correction = await repo.FindCorrectionRequestAsync(r.PayrollCorrectionRequestId.Value, ct)
                ?? throw new KeyNotFoundException("Payroll Correction Request not found.");
            if (correction.InversePreviousRequest != null)
                throw new InvalidOperationException("Only the latest Payroll Correction Request can be referenced.");
            if (correction.Payroll.PayrollPeriodId != root.PayrollPeriodId.Value || correction.Payroll.BranchId != actor.BranchId)
                throw new ArgumentException("Payroll Correction Request does not match the compensation's payroll period and branch.");
            if (correction.Payroll.UserId != root.UserId)
                throw new ArgumentException("Payroll Correction Request does not belong to the same employee as the compensation.");
            if (!string.Equals(correction.Status, "OPEN", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Payroll Correction Request is {correction.Status}; must be OPEN to submit an adjustment.");
            if (correction.ExpiredAt.HasValue || now >= correction.ResponseDeadlineAt)
                throw new InvalidOperationException("Payroll Correction Request has expired (response deadline passed). Request Accountant to resend before adjusting.");

            correctionRequestId = correction.CorrectionRequestId;
        }
        else
        {
            throw new InvalidOperationException($"Compensation adjustments are not allowed when the payroll period is {period.Status}.");
        }

        if (family.Any(x => x.RootCompensationId == root.RewardCompensationId && string.Equals(x.ApprovalStatus, "PENDING", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A pending adjustment request already exists for this compensation.");

        var effective = ResolveEffectiveFromFamily(family, root);
        if (r.NewAmount == effective.Amount)
            throw new ArgumentException("Proposed new amount must differ from the current effective approved amount.");

        var nextRevision = family.Max(x => x.RevisionNo) + 1;
        var revision = new EmployeeRewardCompensation
        {
            UserId = root.UserId,
            PayrollPeriodId = root.PayrollPeriodId,
            AdjustmentDate = root.AdjustmentDate,
            AdjustmentType = "PENALTY",
            AdjustmentName = root.AdjustmentName,
            Amount = r.NewAmount,
            Reason = r.Reason.Trim(),
            RootCompensationId = root.RewardCompensationId,
            RevisionNo = nextRevision,
            PayrollCorrectionRequestId = correctionRequestId,
            ApprovalStatus = "PENDING",
            CreatedBy = id,
            CreatedAt = now,
            IsDeleted = false
        };

        repo.Add(revision);
        try
        {
            await repo.SaveAsync(ct);
            repo.Audit(id, "REQUEST_COMPENSATION_ADJUSTMENT", revision, Snapshot(root));
            await repo.SaveAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, out var constraintName))
        {
            var msg = constraintName?.Contains("one_pending", StringComparison.OrdinalIgnoreCase) == true
                ? "A pending adjustment request already exists for this compensation."
                : "A conflicting adjustment revision was created concurrently. Reload and try again.";
            throw new InvalidOperationException(msg, ex);
        }

        var updatedFamily = await repo.GetCompensationFamilyAsync(root.RewardCompensationId, scope, false, ct);
        var loadedRevision = updatedFamily.Single(x => x.RewardCompensationId == revision.RewardCompensationId);
        await tx.CommitAsync(ct);
        return Map(loadedRevision, actor, updatedFamily);
    }
    
    public async Task<EmployeeAdjustmentResponse> UpdateAsync(Guid id, string type, int itemId, SaveEmployeeAdjustmentRequest r, CancellationToken ct)
    {
        Type(type); Validate(r, type);
        await using var tx = await repo.BeginChangeAsync(ct);
        var actor = await Actor(id, "MANAGER", ct);
        var preItem = await Item(itemId, type, actor, false, ct);
        await repo.LockScopeAsync(preItem.PayrollPeriodId, preItem.PayrollCorrectionRequestId, preItem.UserId, [itemId], ct);
        actor = await Actor(id, "MANAGER", ct);
        var item = await Item(itemId, type, actor, true, ct);
        if (item.RootCompensationId.HasValue)
            throw new InvalidOperationException("Compensation adjustment revisions cannot be edited directly; wait for Admin review or request a new revision after rejection.");
        var normalizedName = NormalizeAdjustmentName(type, r.AdjustmentName, item.AdjustmentName);
        var date = r.AdjustmentDate ?? item.AdjustmentDate ?? GetCurrentWeekBounds(clock).Today;
        await Pending(item, forAdminReview: false, approve: false, ct);
        var period = await Targets(actor, r, date, type, ct);
        var old = Snapshot(item);

        item.UserId = r.UserId;
        item.PayrollPeriodId = period?.PayrollPeriodId;
        item.AdjustmentDate = date;
        item.AdjustmentName = normalizedName;
        item.Amount = r.Amount;
        item.Reason = r.Reason.Trim();
        repo.Audit(id, "UPDATE_EMPLOYEE_" + type, item, old); await repo.SaveAsync(ct);
        var updated = await Item(itemId, type, actor, false, ct);
        var response = Map(updated, actor, [updated]);
        await tx.CommitAsync(ct); return response;
    }
    
    public async Task DeleteAsync(Guid id, string type, int itemId, CancellationToken ct)
    {
        await using var tx = await repo.BeginChangeAsync(ct);
        var actor = await Actor(id, "MANAGER", ct);
        var preItem = await Item(itemId, type, actor, false, ct);
        await repo.LockScopeAsync(preItem.PayrollPeriodId, preItem.PayrollCorrectionRequestId, preItem.UserId, [itemId], ct);
        actor = await Actor(id, "MANAGER", ct);
        var item = await Item(itemId, type, actor, true, ct);
        await Pending(item, forAdminReview: false, approve: false, ct); var old = Snapshot(item);
        item.IsDeleted = true; item.DeletedBy = id; item.DeletedAt = DateTime.UtcNow; item.DeletionReason = "Deleted pending item by manager.";
        repo.Audit(id, "DELETE_EMPLOYEE_" + type, item, old); await repo.SaveAsync(ct); await tx.CommitAsync(ct);
    }
    
    public async Task<List<PayrollPeriodOptionResponse>> PeriodsAsync(Guid id, CancellationToken ct)
    {
        var actor = await Actor(id, "MANAGER", ct);
        var periods = await repo.PeriodsAsync(actor.BranchId!.Value, MutablePeriodStatuses, ct);
        return periods.Select(p => new PayrollPeriodOptionResponse
        {
            PayrollPeriodId = p.PayrollPeriodId, PeriodCode = p.PeriodCode, PeriodName = p.PeriodName,
            StartDate = p.StartDate, EndDate = p.EndDate, Status = p.Status
        }).ToList();
    }
    
    public async Task<EmployeeAdjustmentResponse> ReviewAsync(Guid id, string type, int itemId, bool approve, ReviewEmployeeAdjustmentRequest r, CancellationToken ct)
    {
        if (r == null || r.ReviewNote?.Length > 1000 || !approve && string.IsNullOrWhiteSpace(r.ReviewNote))
            throw new ArgumentException("Rejection reason is required; review note cannot exceed 1000 characters.");
        await using var tx = await repo.BeginChangeAsync(ct);
        var actor = await Actor(id, "ADMIN", ct);
        var preItem = await Item(itemId, type, actor, false, ct);
        var lockCompIds = preItem.RootCompensationId.HasValue
            ? new[] { preItem.RootCompensationId.Value, itemId }
            : new[] { itemId };
        await repo.LockScopeAsync(preItem.PayrollPeriodId, preItem.PayrollCorrectionRequestId, preItem.UserId, lockCompIds, ct);
        actor = await Actor(id, "ADMIN", ct);
        var item = await Item(itemId, type, actor, true, ct);
        await Pending(item, forAdminReview: true, approve, ct);
        var old = Snapshot(item);
        var now = UtcNow;
        var isPenalty = string.Equals(item.AdjustmentType, "PENALTY", StringComparison.OrdinalIgnoreCase);
        var isRevision = isPenalty && item.RootCompensationId.HasValue;

        if (isRevision)
        {
            if (item.CreatedBy == id)
                throw new UnauthorizedAccessException("You cannot approve or reject your own compensation adjustment request.");

            var family = await repo.GetCompensationFamilyAsync(item.RootCompensationId!.Value, null, false, ct);
            var root = family.SingleOrDefault(x => x.RewardCompensationId == item.RootCompensationId.Value)
                ?? throw new InvalidOperationException("Root compensation record not found or deleted.");
            if (root.RootCompensationId.HasValue || root.RevisionNo != 1
                || !string.Equals(root.AdjustmentType, "PENALTY", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(root.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase)
                || root.UserId != item.UserId || root.PayrollPeriodId != item.PayrollPeriodId)
                throw new InvalidOperationException("Compensation adjustment does not match a valid APPROVED root compensation.");
        }

        if (approve)
        {
            var staff = item.User;
            if (staff == null || staff.DeletedAt != null || staff.Status != "ACTIVE"
                || staff.Role == null || staff.Role.RoleName != "STAFF" || staff.Role.Status != "ACTIVE"
                || !staff.BranchId.HasValue || staff.BranchId.Value <= 0)
                throw new ArgumentException("Employee must be an active staff member in a valid branch.");

            var staffBranchId = staff.BranchId.Value;
            var applicableDate = item.AdjustmentDate ?? GetCurrentWeekBounds(clock).Today;
            var hasContract = await repo.StaffHasContractAsync(item.UserId, staffBranchId, applicableDate, ct);
            if (!hasContract)
                throw new ArgumentException($"Reward/compensation can only be approved for employees with an approved contract effective on {applicableDate:dd/MM/yyyy} in their branch.");

            if (item.PayrollPeriodId.HasValue && item.PayrollPeriodId.Value > 0)
            {
                var period = item.PayrollPeriod ?? await repo.PeriodAsync(item.PayrollPeriodId.Value, null, ct);
                if (period != null)
                {
                    CheckReviewPeriod(period, item, approve: true);
                    if (period.BranchId != staffBranchId)
                        throw new ArgumentException("The payroll period does not belong to the employee's branch.");

                    if (isRevision)
                    {
                        if (string.Equals(period.Status, "REVISION_REQUIRED", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!item.PayrollCorrectionRequestId.HasValue)
                                throw new InvalidOperationException("Compensation adjustment must reference a valid Payroll Correction Request.");
                            var correction = await repo.FindCorrectionRequestAsync(item.PayrollCorrectionRequestId.Value, ct)
                                ?? throw new InvalidOperationException("Linked Payroll Correction Request was not found.");
                            if (correction.InversePreviousRequest != null
                                || !string.Equals(correction.Status, "OPEN", StringComparison.OrdinalIgnoreCase)
                                || correction.ExpiredAt.HasValue
                                || correction.Payroll.UserId != item.UserId
                                || correction.Payroll.PayrollPeriodId != item.PayrollPeriodId.Value)
                                throw new InvalidOperationException("Linked Payroll Correction Request is no longer OPEN or has expired.");
                            if (item.CreatedAt >= correction.ResponseDeadlineAt)
                                throw new InvalidOperationException("Compensation adjustment was submitted after the Correction Request deadline and cannot be approved.");
                        }
                        else if (item.PayrollCorrectionRequestId.HasValue)
                        {
                            throw new InvalidOperationException("Payroll Correction Request reference is invalid for a DRAFT or OPEN period.");
                        }
                    }
                }
                else if (isPenalty)
                {
                    throw new InvalidOperationException("The payroll period associated with this compensation was not found.");
                }
            }
            else if (isPenalty)
            {
                throw new InvalidOperationException("Compensation must be linked to a valid payroll period before approval.");
            }
        }

        item.ApprovalStatus = approve ? "APPROVED" : "REJECTED";
        item.ReviewNote = string.IsNullOrWhiteSpace(r.ReviewNote) ? null : r.ReviewNote.Trim();
        item.ApprovedBy = approve ? id : null; item.ApprovedAt = approve ? now : null;
        item.RejectedBy = approve ? null : id; item.RejectedAt = approve ? null : now;
        var auditAction = isRevision
            ? (approve ? "APPROVE_COMPENSATION_ADJUSTMENT" : "REJECT_COMPENSATION_ADJUSTMENT")
            : ((approve ? "APPROVE_EMPLOYEE_" : "REJECT_EMPLOYEE_") + type);
        repo.Audit(id, auditAction, item, old); await repo.SaveAsync(ct);
        var updated = await Item(itemId, type, actor, false, ct);
        var updatedFamily = isPenalty
            ? await repo.GetCompensationFamilyAsync(updated.RootCompensationId ?? updated.RewardCompensationId, null, false, ct)
            : null;
        var response = Map(updated, actor, updatedFamily);
        await tx.CommitAsync(ct); return response;
    }
}
