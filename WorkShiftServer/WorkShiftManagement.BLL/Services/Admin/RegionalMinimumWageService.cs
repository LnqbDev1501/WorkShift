using WorkShiftManagement.BLL.DTOs.Admin.Request;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Realtime;
using WorkShiftManagement.BLL.Policies;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.BLL.Services.Admin;

/// <summary>
/// Service implementation for managing regional minimum wage business logic.
/// </summary>
public class RegionalMinimumWageService : IRegionalMinimumWageService
{
    private readonly IRegionalMinimumWageRepo _repo;
    private readonly INotificationRealtimePublisher? _realtimePublisher;
    private readonly IAdminRealtimePublisher? _adminRealtimePublisher;

    /// <summary>
    /// Initializes a new instance of <see cref="RegionalMinimumWageService"/>.
    /// </summary>
    /// <param name="repo">The repository instance.</param>
    public RegionalMinimumWageService(
        IRegionalMinimumWageRepo repo,
        INotificationRealtimePublisher? realtimePublisher = null,
        IAdminRealtimePublisher? adminRealtimePublisher = null)
    {
        _repo = repo;
        _realtimePublisher = realtimePublisher;
        _adminRealtimePublisher = adminRealtimePublisher;
    }

    /// <summary>
    /// Helper method to calculate the current business date according to Vietnam Timezone (Asia/Ho_Chi_Minh).
    /// </summary>
    public static DateOnly GetVietnamToday()
    {
        var utcNow = DateTimeOffset.UtcNow;
        TimeZoneInfo vnTimeZone;
        try
        {
            vnTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        }
        catch (TimeZoneNotFoundException)
        {
            vnTimeZone = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
        var vnTime = TimeZoneInfo.ConvertTime(utcNow, vnTimeZone);
        return DateOnly.FromDateTime(vnTime.DateTime);
    }

    private async Task ValidateEffectiveFromAgainstReplacedWageAsync(DateOnly? newEffectiveFrom, int? replacedWageId)
    {
        if (replacedWageId.HasValue && newEffectiveFrom.HasValue)
        {
            var replacedWage = await _repo.GetByIdAsync(replacedWageId.Value);
            if (replacedWage != null && replacedWage.EffectiveFrom.HasValue)
            {
                if (newEffectiveFrom.Value <= replacedWage.EffectiveFrom.Value)
                {
                    throw new ArgumentException("EffectiveFrom must be later than the replaced wage effective date.");
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task<List<RegionalMinimumWageResponse>> GetListAsync(string? status = null, string? search = null)
    {
        var entities = await _repo.GetListAsync(status, search);
        return entities.Select(MapResponse).ToList();
    }

    /// <inheritdoc />
    public async Task<List<RegionalMinimumWageResponse>> GetCurrentWagesAsync()
    {
        return await GetListAsync(status: "ACTIVE");
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageDetailResponse?> GetByIdAsync(int id)
    {
        if (id <= 0)
        {
            return null;
        }

        var entity = await _repo.GetByIdAsync(id);
        if (entity == null)
        {
            return null;
        }

        return MapDetail(entity);
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageDetailResponse> CreateAsync(CreateRegionalMinimumWageRequest request, Guid callerId)
    {
        if (callerId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Admin user identifier is invalid.");
        }

        if (request == null)
        {
            throw new ArgumentException("Request body cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(request.WageName))
        {
            throw new ArgumentException("WageName is required.");
        }

        var normalizedName = request.WageName.Trim();
        if (normalizedName.Length > 150)
        {
            throw new ArgumentException("WageName cannot exceed 150 characters.");
        }

        if (request.MinimumHourlyRate <= 0)
        {
            throw new ArgumentException("Minimum hourly rate must be greater than 0.");
        }

        string? normalizedDesc = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();

        if (request.ReplacedWageId.HasValue)
        {
            if (request.ReplacedWageId.Value <= 0)
            {
                throw new ArgumentException("ReplacedWageId must be greater than 0.");
            }

            if (!await _repo.IsActiveAsync(request.ReplacedWageId.Value))
            {
                throw new InvalidOperationException("The replaced regional minimum wage must be active.");
            }

            await ValidateEffectiveFromAgainstReplacedWageAsync(request.EffectiveFrom, request.ReplacedWageId.Value);
        }

        var entity = new RegionalMinimumWage
        {
            WageName = normalizedName,
            MinimumHourlyRate = request.MinimumHourlyRate,
            Description = normalizedDesc,
            ReplacedWageId = request.ReplacedWageId,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = null,
            Status = "DRAFT",
            CreatedBy = callerId,
            CreatedAt = DateTime.UtcNow
        };

        var created = await _repo.CreateAsync(entity);
        return MapDetail(created);
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageDetailResponse> UpdateDraftAsync(int id, UpdateRegionalMinimumWageRequest request, Guid callerId)
    {
        if (callerId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Admin user identifier is invalid.");
        }

        if (id <= 0)
        {
            throw new ArgumentException("Wage id must be greater than 0.");
        }

        if (request == null)
        {
            throw new ArgumentException("Request body cannot be null.");
        }

        var existing = await _repo.GetByIdAsync(id);
        if (existing == null)
        {
            throw new KeyNotFoundException("Regional minimum wage not found.");
        }

        if (existing.Status != "DRAFT")
        {
            throw new InvalidOperationException("Only draft regional minimum wages can be edited.");
        }

        if (string.IsNullOrWhiteSpace(request.WageName))
        {
            throw new ArgumentException("WageName is required.");
        }

        var normalizedName = request.WageName.Trim();
        if (normalizedName.Length > 150)
        {
            throw new ArgumentException("WageName cannot exceed 150 characters.");
        }

        if (request.MinimumHourlyRate <= 0)
        {
            throw new ArgumentException("Minimum hourly rate must be greater than 0.");
        }

        string? normalizedDesc = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();

        if (request.ReplacedWageId.HasValue)
        {
            if (request.ReplacedWageId.Value <= 0)
            {
                throw new ArgumentException("ReplacedWageId must be greater than 0.");
            }

            if (request.ReplacedWageId.Value == id)
            {
                throw new ArgumentException("A regional minimum wage cannot replace itself.");
            }

            if (!await _repo.IsActiveAsync(request.ReplacedWageId.Value))
            {
                throw new InvalidOperationException("The replaced regional minimum wage must be active.");
            }

            await ValidateEffectiveFromAgainstReplacedWageAsync(request.EffectiveFrom, request.ReplacedWageId.Value);
        }

        existing.WageName = normalizedName;
        existing.MinimumHourlyRate = request.MinimumHourlyRate;
        existing.Description = normalizedDesc;
        existing.ReplacedWageId = request.ReplacedWageId;
        existing.EffectiveFrom = request.EffectiveFrom;

        var updated = await _repo.UpdateAsync(existing);
        return MapDetail(updated);
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageDetailResponse> PublishAsync(int id, Guid callerId)
    {
        if (callerId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Admin user identifier is invalid.");
        }

        if (id <= 0)
        {
            throw new ArgumentException("Wage id must be greater than 0.");
        }

        var existing = await _repo.GetByIdAsync(id);
        if (existing == null)
        {
            throw new KeyNotFoundException("Regional minimum wage not found.");
        }

        if (existing.Status != "DRAFT")
        {
            throw new InvalidOperationException("Only draft regional minimum wages can be published.");
        }

        if (!existing.EffectiveFrom.HasValue)
        {
            throw new ArgumentException("EffectiveFrom date is required before publishing.");
        }

        var today = GetVietnamToday();
        if (existing.EffectiveFrom.Value < today)
        {
            throw new ArgumentException("EffectiveFrom cannot be earlier than today.");
        }

        if (existing.MinimumHourlyRate <= 0)
        {
            throw new ArgumentException("Minimum hourly rate must be greater than 0.");
        }

        if (existing.ReplacedWageId.HasValue)
        {
            if (!await _repo.IsActiveAsync(existing.ReplacedWageId.Value))
            {
                throw new InvalidOperationException("The replaced regional minimum wage must be active.");
            }

            await ValidateEffectiveFromAgainstReplacedWageAsync(existing.EffectiveFrom, existing.ReplacedWageId.Value);

            if (await _repo.HasPublishedReplacementAsync(existing.ReplacedWageId.Value))
            {
                throw new InvalidOperationException("Another published wage is already scheduled to replace this wage.");
            }
        }

        existing.Status = "PUBLISH";
        var updated = await _repo.UpdateAsync(existing);
        await NotifyAffectedBranchesOnPublishAsync(updated, callerId);
        return MapDetail(updated);
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageDetailResponse> CancelAsync(int id, Guid callerId)
    {
        if (callerId == Guid.Empty)
        {
            throw new UnauthorizedAccessException("Admin user identifier is invalid.");
        }

        if (id <= 0)
        {
            throw new ArgumentException("Wage id must be greater than 0.");
        }

        var existing = await _repo.GetByIdAsync(id);
        if (existing == null)
        {
            throw new KeyNotFoundException("Regional minimum wage not found.");
        }

        var normalizedStatus = RegionalMinimumWageChangePolicy.NormalizeStatus(existing.Status);
        if (normalizedStatus is not ("DRAFT" or "PUBLISH" or "PUBLISHED" or "SCHEDULED"))
        {
            throw new InvalidOperationException($"Cannot cancel regional minimum wage with status '{existing.Status}'. Only draft, published, or scheduled wages can be cancelled.");
        }

        var wasPublished = RegionalMinimumWageChangePolicy.IsPublishedOrScheduledStatus(normalizedStatus);
        existing.Status = "CANCEL";
        var updated = await _repo.UpdateAsync(existing);
        if (wasPublished)
        {
            await _repo.CancelPendingOrScheduledAddendumsForWageAsync(updated.RegionalMinimumWageId, callerId, DateTime.UtcNow);
            await NotifyManagersOnCancelAsync(updated, callerId);
        }
        return MapDetail(updated);
    }

    /// <inheritdoc />
    public async Task<int> ActivateDueWagesAsync()
    {
        var today = GetVietnamToday();
        var dueWages = await _repo.GetDuePublishedWagesAsync(today);
        var activatedCount = 0;

        foreach (var wage in dueWages)
        {
            try
            {
                if (await _repo.ActivateDueWageTransactionAsync(wage.RegionalMinimumWageId, today))
                {
                    activatedCount++;
                }
            }
            catch
            {
                // Resilience: error on a single due wage should not prevent processing other due wages
            }
        }

        return activatedCount;
    }

    /// <inheritdoc />
    public async Task<RegionalMinimumWageImpactListResponse> GetManagerImpactListAsync(
        Guid managerId,
        int regionalMinimumWageId,
        CancellationToken cancellationToken = default)
    {
        var manager = await _repo.GetManagerByIdAsync(managerId, cancellationToken);
        if (manager == null || manager.DeletedAt != null)
            throw new UnauthorizedAccessException("Manager does not exist.");
        if (!string.Equals(manager.Role?.RoleName, "MANAGER", StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Actor does not have the MANAGER role.");
        if (manager.Status != "ACTIVE" || !manager.BranchId.HasValue)
            throw new UnauthorizedAccessException("Manager must be ACTIVE and assigned to a branch.");

        var wage = await _repo.GetByIdAsync(regionalMinimumWageId)
            ?? throw new KeyNotFoundException("Regional minimum wage was not found.");

        var replacedWage = wage.ReplacedWageId.HasValue
            ? await _repo.GetByIdAsync(wage.ReplacedWageId.Value)
            : null;

        var todayVn = GetVietnamToday();
        var targetDate = wage.EffectiveFrom ?? todayVn;
        var affectedRegions = await _repo.GetAffectedRegionsByWageChainAsync(regionalMinimumWageId, cancellationToken);
        var regionIds = affectedRegions.Select(r => r.RegionId).ToList();

        var contracts = await _repo.GetEffectiveContractsForWageAsync(regionIds, targetDate, manager.BranchId.Value, cancellationToken);
        var items = await BuildImpactItemsAsync(contracts, wage, targetDate, cancellationToken);

        var hasUnresolvedImpact = items.Any(x =>
            x.RequiresAddendum
            || x.ExistingAddendumStatus is "DRAFT" or "PENDING_STAFF" or "PENDING_MANAGER_APPROVAL");

        var isEligibleChange = RegionalMinimumWageChangePolicy.IsEligibleNewWageChange(
            wage,
            replacedWage,
            todayVn,
            hasUnresolvedImpact);

        var hasHistoricalAddendums = items.Any(x => x.ExistingAddendumId.HasValue);

        if (!isEligibleChange && !hasHistoricalAddendums)
        {
            throw new InvalidOperationException(RegionalMinimumWageChangePolicy.NoNewWageChangeMessage);
        }

        if (!isEligibleChange)
        {
            foreach (var item in items)
            {
                item.CanBulkCreate = false;
                item.CanBulkSend = false;
            }
        }

        return new RegionalMinimumWageImpactListResponse
        {
            RegionalMinimumWageId = wage.RegionalMinimumWageId,
            WageName = wage.WageName,
            PreviousMinimumHourlyRate = replacedWage?.MinimumHourlyRate,
            NewMinimumHourlyRate = wage.MinimumHourlyRate,
            WageStatus = wage.Status,
            EffectiveFrom = wage.EffectiveFrom,
            RegionId = manager.Branch?.RegionId ?? 0,
            RegionName = manager.Branch?.Region?.RegionName ?? string.Empty,
            BranchId = manager.BranchId.Value,
            BranchName = manager.Branch?.BranchName ?? string.Empty,
            TotalAffectedContracts = items.Count,
            CaseACount = items.Count(x => x.CaseType == "A"),
            CaseBCount = items.Count(x => x.CaseType == "B"),
            CaseCCount = items.Count(x => x.CaseType == "C"),
            CaseDCount = items.Count(x => x.CaseType == "D"),
            RequiresAddendumCount = items.Count(x => x.CaseType is "B" or "C" && x.RequiresAddendum),
            RequiresSalaryHistoryCount = items.Count(x => x.CaseType == "C" && x.RequiresSalaryHistory),
            ExistingAddendumCount = items.Count(x => x.ExistingAddendumId.HasValue),
            PendingAddendumCount = items.Count(x => x.ExistingAddendumStatus is "DRAFT" or "PENDING_STAFF" or "PENDING_MANAGER_APPROVAL"),
            IsCreationLocked = !isEligibleChange,
            LockReason = !isEligibleChange ? RegionalMinimumWageChangePolicy.NoNewWageChangeMessage : null,
            Items = items
        };
    }

    private async Task NotifyAffectedBranchesOnPublishAsync(RegionalMinimumWage wage, Guid callerId)
    {
        try
        {
            var effectiveDate = wage.EffectiveFrom ?? GetVietnamToday();
            var affectedRegions = await _repo.GetAffectedRegionsByWageChainAsync(wage.RegionalMinimumWageId);
            var regionIds = affectedRegions.Select(r => r.RegionId).ToList();
            if (regionIds.Count == 0) return;

            var contracts = await _repo.GetEffectiveContractsForWageAsync(regionIds, effectiveDate);
            if (contracts.Count == 0) return;

            var impactItems = await BuildImpactItemsAsync(contracts, wage, effectiveDate);
            var branchGroups = contracts
                .GroupBy(c => c.BranchId)
                .ToList();
            var branchIds = branchGroups.Select(g => g.Key).ToList();
            var managers = await _repo.GetActiveBranchManagersAsync(branchIds);
            var managersByBranch = managers
                .Where(m => m.BranchId.HasValue)
                .GroupBy(m => m.BranchId!.Value)
                .ToDictionary(g => g.Key, g => g.Select(m => m.UserId).Distinct().ToList());

            var nowUtc = DateTime.UtcNow;
            var itemsByContract = impactItems.ToDictionary(i => i.ContractId);

            foreach (var branchGroup in branchGroups)
            {
                if (!managersByBranch.TryGetValue(branchGroup.Key, out var managerIds) || managerIds.Count == 0)
                    continue;

                var branchItems = branchGroup
                    .Select(c => itemsByContract.TryGetValue(c.ContractId, out var it) ? it : null)
                    .Where(it => it != null)
                    .Cast<RegionalMinimumWageImpactItemResponse>()
                    .ToList();

                var needAddendumCount = branchItems.Count(i => i.RequiresAddendum);
                var anomalyCount = branchItems.Count(i => i.CaseType == "D");
                var branchName = branchGroup.First().BranchNameSnapshot;

                var notification = new NotificationEntity
                {
                    NotificationType = "REGIONAL_MINIMUM_WAGE_PUBLISHED",
                    Title = $"Regional Minimum Wage Published: {wage.WageName}",
                    Content = $"A new regional minimum wage ({wage.MinimumHourlyRate:N0} VND/hour, effective {effectiveDate:dd/MM/yyyy}) has been published for {branchName}. Affected contracts: {branchItems.Count} (Addendum required: {needAddendumCount}, Anomalies: {anomalyCount}). Please review the impact list and create addendums where required.",
                    CreatedBy = callerId,
                    TargetBranchId = branchGroup.Key,
                    TargetRegionId = null,
                    TargetType = "Branch",
                    Channels = new() { "InApp" },
                    TargetRoles = new(),
                    RegionalMinimumWageId = wage.RegionalMinimumWageId,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    IsDeleted = false
                };

                var inserted = await _repo.AddBranchWageNotificationIfAbsentAsync(notification, managerIds);
                if (inserted && _realtimePublisher != null)
                {
                    foreach (var mgrId in managerIds)
                    {
                        try
                        {
                            await _realtimePublisher.PublishAsync(mgrId, new RealtimeNotificationResponse
                            {
                                NotificationId = notification.NotificationId,
                                Title = notification.Title,
                                Message = notification.Content,
                                CreatedAt = notification.CreatedAt
                            });
                        }
                        catch { }
                    }
                }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "RegionalMinimumWages",
                        action = "Publish",
                        regionalMinimumWageId = wage.RegionalMinimumWageId,
                        status = wage.Status
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }
    }

    private async Task NotifyManagersOnCancelAsync(RegionalMinimumWage wage, Guid callerId)
    {
        try
        {
            var managersByBranch = await _repo.GetPublishedWageNotifiedManagersByBranchAsync(wage.RegionalMinimumWageId);
            if (managersByBranch.Count == 0) return;

            var nowUtc = DateTime.UtcNow;
            var effectiveStr = wage.EffectiveFrom.HasValue ? wage.EffectiveFrom.Value.ToString("dd/MM/yyyy") : "N/A";

            foreach (var (branchId, managerIds) in managersByBranch)
            {
                if (managerIds.Count == 0) continue;

                var notification = new NotificationEntity
                {
                    NotificationType = "REGIONAL_MINIMUM_WAGE_CANCELLED",
                    Title = $"Regional Minimum Wage Cancelled: {wage.WageName}",
                    Content = $"The previously published regional minimum wage '{wage.WageName}' ({wage.MinimumHourlyRate:N0} VND/hour, effective {effectiveStr}) has been CANCELLED by Admin before taking effect. Do not send or approve pending addendums referencing this rule.",
                    CreatedBy = callerId,
                    TargetBranchId = branchId,
                    TargetRegionId = null,
                    TargetType = "Branch",
                    Channels = new() { "InApp" },
                    TargetRoles = new(),
                    RegionalMinimumWageId = wage.RegionalMinimumWageId,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    IsDeleted = false
                };

                var inserted = await _repo.AddBranchWageNotificationIfAbsentAsync(notification, managerIds);
                if (inserted && _realtimePublisher != null)
                {
                    foreach (var mgrId in managerIds)
                    {
                        try
                        {
                            await _realtimePublisher.PublishAsync(mgrId, new RealtimeNotificationResponse
                            {
                                NotificationId = notification.NotificationId,
                                Title = notification.Title,
                                Message = notification.Content,
                                CreatedAt = notification.CreatedAt
                            });
                        }
                        catch { }
                    }
                }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "RegionalMinimumWages",
                        action = "Cancel",
                        regionalMinimumWageId = wage.RegionalMinimumWageId,
                        status = wage.Status
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }
    }

    private async Task<List<RegionalMinimumWageImpactItemResponse>> BuildImpactItemsAsync(
        IReadOnlyCollection<EmploymentContract> contracts,
        RegionalMinimumWage wage,
        DateOnly targetDate,
        CancellationToken cancellationToken = default)
    {
        var contractIds = contracts.Select(c => c.ContractId).ToList();
        var addendumRates = await _repo.GetEffectiveAddendumRatesAsync(contractIds, targetDate, cancellationToken);
        var salaryRates = await _repo.GetSalaryRatesAtDateAsync(contractIds, targetDate, cancellationToken);
        var existingAddendums = await _repo.GetAddendumsForWageAsync(contractIds, wage.RegionalMinimumWageId, cancellationToken);
        var statutoryContracts = await _repo.GetStatutorySalaryContractIdsForWageAsync(contractIds, wage.RegionalMinimumWageId, cancellationToken);

        var items = new List<RegionalMinimumWageImpactItemResponse>();
        var m = wage.MinimumHourlyRate;
        var todayVn = GetVietnamToday();
        var isRuleUsable = RegionalMinimumWageChangePolicy.IsActiveOrPendingChangeStatus(wage.Status);

        foreach (var c in contracts)
        {
            var effectiveContractualRate = addendumRates.TryGetValue(c.ContractId, out var addRate)
                ? addRate
                : c.HourlyRate;
            var hasActualRate = salaryRates.TryGetValue(c.ContractId, out var salRate);
            var actualRate = hasActualRate ? salRate : 0m;
            existingAddendums.TryGetValue(c.ContractId, out var existingAddendum);
            var hasExistingStatutory = statutoryContracts.Contains(c.ContractId);

            string caseType;
            bool requiresAddendum;
            bool requiresSalaryHistory;
            decimal? suggestedRate;
            string summary;
            string shortSummary;

            if (!hasActualRate || actualRate < effectiveContractualRate)
            {
                caseType = "D";
                requiresAddendum = false;
                requiresSalaryHistory = false;
                suggestedRate = null;
                shortSummary = !hasActualRate
                    ? "Invalid data: Missing salary history."
                    : "Anomaly: Actual salary below contract rate.";
                summary = !hasActualRate
                    ? $"Data anomaly (Case D): Missing valid Staff Salary History at effective date ({targetDate:yyyy-MM-dd})."
                    : $"Data anomaly (Case D): Actual salary ({actualRate:N0} VND/h) is lower than contractual rate ({effectiveContractualRate:N0} VND/h). Cannot create addendum automatically.";
            }
            else if (m <= effectiveContractualRate)
            {
                caseType = "A";
                requiresAddendum = false;
                requiresSalaryHistory = false;
                suggestedRate = null;
                shortSummary = "Compliant. No addendum required.";
                summary = $"Compliant (Case A): Effective contract rate ({effectiveContractualRate:N0}) and actual salary ({actualRate:N0}) already meet new minimum rate ({m:N0} VND/h).";
            }
            else if (hasExistingStatutory || m > actualRate)
            {
                caseType = "C";
                requiresAddendum = true;
                requiresSalaryHistory = m > actualRate && !hasExistingStatutory;
                suggestedRate = m > actualRate ? m : actualRate;
                shortSummary = hasExistingStatutory
                    ? "Addendum required (legacy salary record exists)."
                    : "Addendum and salary adjustment required.";
                summary = hasExistingStatutory
                    ? $"Case C (legacy statutory salary record exists): Align contract rate {effectiveContractualRate:N0} -> {suggestedRate:N0} VND/h."
                    : $"Case C: Adjust contract rate {effectiveContractualRate:N0} -> {m:N0} VND/h. Staff Salary History will be created after Manager approves the addendum.";
            }
            else
            {
                caseType = "B";
                requiresAddendum = true;
                requiresSalaryHistory = false;
                suggestedRate = actualRate;
                shortSummary = "Addendum required. No salary history adjustment required.";
                summary = $"Case B: Align contract rate {effectiveContractualRate:N0} -> {actualRate:N0} VND/h. Actual salary ({actualRate:N0}) already meets new minimum ({m:N0} VND/h); no salary history adjustment required.";
            }

            var isContractActive = string.Equals(c.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase);
            var canBulkCreate = requiresAddendum
                && isRuleUsable
                && caseType is "B" or "C"
                && existingAddendum == null
                && isContractActive;

            var canBulkSend = isRuleUsable
                && caseType is "B" or "C"
                && existingAddendum != null
                && string.Equals(existingAddendum.Status, "DRAFT", StringComparison.OrdinalIgnoreCase)
                && isContractActive;

            var canBulkApprove = caseType is "B" or "C"
                && existingAddendum != null
                && string.Equals(existingAddendum.Status, "PENDING_MANAGER_APPROVAL", StringComparison.OrdinalIgnoreCase)
                && existingAddendum.StaffAcceptedAt.HasValue
                && isContractActive
                && (existingAddendum.EffectiveFrom > todayVn || string.Equals(wage.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase));

            var eligibilityReason = caseType == "D"
                ? shortSummary
                : existingAddendum != null
                    ? $"{shortSummary} ({existingAddendum.AddendumNumber}: {existingAddendum.Status})"
                    : !isContractActive
                        ? $"Contract status is {c.Status}; must be ACTIVE to create addendum."
                        : shortSummary;

            items.Add(new RegionalMinimumWageImpactItemResponse
            {
                ContractId = c.ContractId,
                ContractNumber = c.ContractNumber,
                ContractStatus = c.Status,
                StaffUserId = c.UserId,
                StaffFullName = c.EmployeeFullNameSnapshot,
                EmployeePosition = c.EmployeePositionSnapshot,
                OriginalContractHourlyRate = c.HourlyRate,
                EffectiveContractualHourlyRate = effectiveContractualRate,
                ActualSalaryHourlyRate = actualRate,
                NewMinimumHourlyRate = m,
                CaseType = caseType,
                RequiresAddendum = requiresAddendum,
                RequiresSalaryHistory = requiresSalaryHistory,
                HasExistingStatutorySalaryHistory = hasExistingStatutory,
                SuggestedAddendumNewRate = suggestedRate,
                ExistingAddendumId = existingAddendum?.AddendumId,
                ExistingAddendumNumber = existingAddendum?.AddendumNumber,
                ExistingAddendumStatus = existingAddendum?.Status,
                ExistingAddendumEffectiveFrom = existingAddendum?.EffectiveFrom,
                ExistingAddendumStaffAccepted = existingAddendum?.StaffAcceptedAt.HasValue ?? false,
                CanBulkCreate = canBulkCreate,
                CanBulkSend = canBulkSend,
                CanBulkApprove = canBulkApprove,
                EligibilityReason = eligibilityReason,
                Summary = summary
            });
        }

        return items;
    }

    private static RegionalMinimumWageResponse MapResponse(RegionalMinimumWage entity) => new()
    {
        RegionalMinimumWageId = entity.RegionalMinimumWageId,
        WageName = entity.WageName,
        MinimumHourlyRate = entity.MinimumHourlyRate,
        Description = entity.Description,
        Status = entity.Status,
        EffectiveFrom = entity.EffectiveFrom,
        EffectiveTo = entity.EffectiveTo,
        ReplacedWageId = entity.ReplacedWageId
    };

    private static RegionalMinimumWageDetailResponse MapDetail(RegionalMinimumWage entity) => new()
    {
        RegionalMinimumWageId = entity.RegionalMinimumWageId,
        WageName = entity.WageName,
        MinimumHourlyRate = entity.MinimumHourlyRate,
        Description = entity.Description,
        ReplacedWageId = entity.ReplacedWageId,
        Status = entity.Status,
        EffectiveFrom = entity.EffectiveFrom,
        EffectiveTo = entity.EffectiveTo,
        CreatedBy = entity.CreatedBy,
        CreatedAt = entity.CreatedAt
    };
}
