using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.DTOs.Manager.Request;
using WorkShiftManagement.BLL.DTOs.Manager.Response;
using WorkShiftManagement.BLL.DTOs.Staff.Response;
using WorkShiftManagement.BLL.Helpers;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.BLL.Interfaces.Realtime;
using WorkShiftManagement.BLL.Interfaces.Upload;
using WorkShiftManagement.BLL.Policies;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.BLL.Services.Manager;

public class ManagerContractAddendumService(
    IContractAddendumRepo repository,
    IContractAddendumPdfGenerator? pdfGenerator = null,
    ICloudinaryService? cloudinaryService = null,
    INotificationRealtimePublisher? realtimePublisher = null,
    IAdminRealtimePublisher? adminRealtimePublisher = null) : IManagerContractAddendumService
{
    private readonly IContractAddendumPdfGenerator _pdfGenerator = pdfGenerator ?? new ContractAddendumPdfGenerator();
    private static readonly TimeZoneInfo VietnamTimeZone = ResolveVietnamTimeZone();

    private static TimeZoneInfo ResolveVietnamTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
            catch { return TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "Vietnam", "Vietnam"); }
        }
    }

    private static DateOnly GetTodayVn()
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, VietnamTimeZone));

    public async Task<IReadOnlyList<ManagerContractAddendumResponse>> GetByContractIdAsync(Guid managerId, int contractId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var contract = await repository.GetContractForAddendumAsync(contractId, cancellationToken)
            ?? throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        var items = await repository.GetByContractIdAsync(contractId, cancellationToken);
        return items.Select(MapToManagerResponse).ToList();
    }

    public async Task<ManagerContractAddendumResponse> GetByIdAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");

        return MapToManagerResponse(addendum);
    }

    public async Task<IReadOnlyList<RegionalWageOptionResponse>> GetRegionalWageOptionsAsync(Guid managerId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var regionWageId = manager.Branch?.Region?.RegionalMinimumWageId;
        var allWages = await repository.GetAllRegionalMinimumWagesAsync(cancellationToken);
        var allWagesById = allWages.ToDictionary(w => w.RegionalMinimumWageId);
        var wages = allWages
            .Where(w => RegionalMinimumWageChangePolicy.IsActiveOrPendingChangeStatus(w.Status))
            .ToList();

        if (regionWageId.HasValue)
        {
            wages = wages.Where(w =>
            {
                var visited = new HashSet<int>();
                var cursor = (int?)w.RegionalMinimumWageId;
                while (cursor.HasValue && visited.Add(cursor.Value))
                {
                    if (cursor.Value == regionWageId.Value)
                        return true;
                    cursor = allWagesById.TryGetValue(cursor.Value, out var node) ? node.ReplacedWageId : null;
                }
                return false;
            }).ToList();
        }

        var todayVn = GetTodayVn();
        var branchId = manager.BranchId ?? 0;
        var eligibleWages = new List<RegionalWageOptionResponse>();

        foreach (var w in wages)
        {
            var replacedWage = w.ReplacedWageId.HasValue && allWagesById.TryGetValue(w.ReplacedWageId.Value, out var rw)
                ? rw
                : null;

            bool hasBranchNeed = true;
            if (RegionalMinimumWageChangePolicy.IsActiveStatus(w.Status))
            {
                if (!w.ReplacedWageId.HasValue)
                    continue;

                var targetDate = w.EffectiveFrom ?? todayVn;
                hasBranchNeed = await repository.HasBranchUnresolvedWageImpactAsync(branchId, w, targetDate, cancellationToken);
            }

            if (!RegionalMinimumWageChangePolicy.IsEligibleNewWageChange(w, replacedWage, todayVn, hasBranchNeed))
                continue;

            eligibleWages.Add(new RegionalWageOptionResponse
            {
                RegionalMinimumWageId = w.RegionalMinimumWageId,
                WageName = w.WageName,
                MinimumHourlyRate = w.MinimumHourlyRate,
                Status = w.Status,
                EffectiveFrom = w.EffectiveFrom,
                EffectiveTo = w.EffectiveTo
            });
        }

        return eligibleWages;
    }

    public async Task<MinimumWageAddendumPreviewResponse> PreviewMinimumWageAdjustmentAsync(
        Guid managerId,
        int contractId,
        int regionalMinimumWageId,
        DateOnly? effectiveFrom = null,
        CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var contract = await repository.GetContractForAddendumAsync(contractId, cancellationToken)
            ?? throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");
        if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Minimum wage addendums can only be evaluated for ACTIVE contracts.");

        var wage = await repository.GetRegionalMinimumWageByIdAsync(regionalMinimumWageId, cancellationToken)
            ?? throw new KeyNotFoundException("Regional minimum wage was not found.");
        var replacedWage = wage.ReplacedWageId.HasValue
            ? await repository.GetRegionalMinimumWageByIdAsync(wage.ReplacedWageId.Value, cancellationToken)
            : null;
        if (!RegionalMinimumWageChangePolicy.IsEligibleNewWageChange(wage, replacedWage, GetTodayVn(), true))
            throw new InvalidOperationException(RegionalMinimumWageChangePolicy.NoNewWageChangeMessage);

        var targetDate = effectiveFrom ?? wage.EffectiveFrom ?? GetTodayVn();
        var (eligible, caseType, message, effectiveContractualRate, actualRate, suggestedNewRate) =
            await EvaluateMinimumWageCaseAsync(contract, wage, targetDate, cancellationToken);

        return new MinimumWageAddendumPreviewResponse
        {
            IsEligible = eligible,
            CaseType = caseType,
            Message = message,
            RegionalMinimumWageId = wage.RegionalMinimumWageId,
            WageName = wage.WageName,
            WageStatus = wage.Status,
            WageEffectiveFrom = wage.EffectiveFrom,
            EffectiveContractualHourlyRate = effectiveContractualRate,
            ActualHourlyRate = actualRate,
            NewMinimumHourlyRate = wage.MinimumHourlyRate,
            SuggestedNewHourlyRate = suggestedNewRate
        };
    }

    public async Task<ManagerContractAddendumResponse> CreateDraftAsync(
        Guid managerId,
        int contractId,
        CreateContractAddendumRequest request,
        CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var contract = await repository.GetContractForAddendumAsync(contractId, cancellationToken)
            ?? throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");
        if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Addendums can only be created for ACTIVE employment contracts.");

        var normalizedType = request.AddendumType?.Trim().ToUpperInvariant() ?? string.Empty;
        if (normalizedType is not ("MINIMUM_WAGE_ADJUSTMENT" or "OTHER"))
            throw new ArgumentException("AddendumType must be either MINIMUM_WAGE_ADJUSTMENT or OTHER.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new ArgumentException("Reason is required.");

        ValidateEffectiveDateWithinContract(contract, request.EffectiveFrom);
        await ValidatePreviousAddendumAsync(contractId, request.PreviousAddendumId, null, normalizedType, cancellationToken);

        int? wageId = null;
        decimal? oldRate = null;
        decimal? newRate = null;
        decimal? minSnapshot = null;
        string? resolvedTerms = string.IsNullOrWhiteSpace(request.Terms) ? null : request.Terms.Trim();

        if (normalizedType == "MINIMUM_WAGE_ADJUSTMENT")
        {
            if (!request.RegionalMinimumWageId.HasValue || request.RegionalMinimumWageId.Value <= 0)
                throw new ArgumentException("RegionalMinimumWageId is required for MINIMUM_WAGE_ADJUSTMENT addendums.");

            var wage = await repository.GetRegionalMinimumWageByIdAsync(request.RegionalMinimumWageId.Value, cancellationToken)
                ?? throw new KeyNotFoundException("Regional minimum wage was not found.");

            var evaluation = await ValidateMinimumWageRulesAsync(contract, wage, request.EffectiveFrom, null, cancellationToken);
            wageId = wage.RegionalMinimumWageId;
            oldRate = evaluation.EffectiveContractualRate;
            newRate = evaluation.SuggestedNewRate;
            minSnapshot = wage.MinimumHourlyRate;

            if (resolvedTerms == null)
            {
                resolvedTerms = ContractAddendumTermsHelper.BuildDefaultMinimumWageTermsVi(
                    contract.ContractNumber,
                    oldRate.Value,
                    newRate.Value,
                    request.EffectiveFrom,
                    wage.WageName);
            }
        }
        else
        {
            if (request.RegionalMinimumWageId.HasValue)
                throw new ArgumentException("OTHER addendums cannot specify RegionalMinimumWageId or wage fields.");
            if (request.EffectiveFrom < GetTodayVn())
                throw new ArgumentException("EffectiveFrom for OTHER addendums cannot be in the past.");
        }

        var now = DateTime.UtcNow;
        var addendumNumber = BuildAddendumNumber(contract.ContractNumber);
        var addendum = new ContractAddendum
        {
            ContractId = contractId,
            AddendumNumber = addendumNumber,
            AddendumType = normalizedType,
            PreviousAddendumId = request.PreviousAddendumId,
            RegionalMinimumWageId = wageId,
            OldHourlyRate = oldRate,
            NewHourlyRate = newRate,
            MinimumHourlyRateSnapshot = minSnapshot,
            EffectiveFrom = request.EffectiveFrom,
            Reason = request.Reason.Trim(),
            Terms = resolvedTerms,
            Status = "DRAFT",
            CreatedBy = managerId,
            CreatedAt = now,
            UpdatedAt = now
        };

        await repository.CreateDraftAsync(addendum, managerId, cancellationToken);
        return await GetByIdAsync(managerId, addendum.AddendumId, cancellationToken);
    }

    public async Task<ManagerContractAddendumResponse> UpdateDraftAsync(
        Guid managerId,
        int addendumId,
        UpdateContractAddendumRequest request,
        CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var existing = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (existing.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");
        if (!string.Equals(existing.Status, "DRAFT", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only DRAFT addendums can be updated.");
        if (!string.Equals(existing.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot update addendum because the parent contract is no longer ACTIVE.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new ArgumentException("Reason is required.");

        ValidateEffectiveDateWithinContract(existing.Contract, request.EffectiveFrom);
        await ValidatePreviousAddendumAsync(existing.ContractId, request.PreviousAddendumId, addendumId, existing.AddendumType, cancellationToken);

        var oldSnapshot = new
        {
            existing.PreviousAddendumId,
            existing.RegionalMinimumWageId,
            existing.OldHourlyRate,
            existing.NewHourlyRate,
            existing.MinimumHourlyRateSnapshot,
            existing.EffectiveFrom,
            existing.Reason,
            existing.Terms
        };

        int? wageId = null;
        decimal? oldRate = null;
        decimal? newRate = null;
        decimal? minSnapshot = null;
        string? resolvedTerms = string.IsNullOrWhiteSpace(request.Terms) ? null : request.Terms.Trim();

        if (string.Equals(existing.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase))
        {
            var targetWageId = request.RegionalMinimumWageId ?? existing.RegionalMinimumWageId;
            if (!targetWageId.HasValue || targetWageId.Value <= 0)
                throw new ArgumentException("RegionalMinimumWageId is required for MINIMUM_WAGE_ADJUSTMENT addendums.");

            var wage = await repository.GetRegionalMinimumWageByIdAsync(targetWageId.Value, cancellationToken)
                ?? throw new KeyNotFoundException("Regional minimum wage was not found.");

            var evaluation = await ValidateMinimumWageRulesAsync(existing.Contract, wage, request.EffectiveFrom, addendumId, cancellationToken);
            wageId = wage.RegionalMinimumWageId;
            oldRate = evaluation.EffectiveContractualRate;
            newRate = evaluation.SuggestedNewRate;
            minSnapshot = wage.MinimumHourlyRate;

            if (resolvedTerms == null)
            {
                resolvedTerms = ContractAddendumTermsHelper.BuildDefaultMinimumWageTermsVi(
                    existing.Contract.ContractNumber,
                    oldRate.Value,
                    newRate.Value,
                    request.EffectiveFrom,
                    wage.WageName);
            }
        }
        else
        {
            if (request.RegionalMinimumWageId.HasValue)
                throw new ArgumentException("OTHER addendums cannot specify RegionalMinimumWageId or wage fields.");
            if (request.EffectiveFrom < GetTodayVn())
                throw new ArgumentException("EffectiveFrom for OTHER addendums cannot be in the past.");
        }

        existing.PreviousAddendumId = request.PreviousAddendumId;
        existing.RegionalMinimumWageId = wageId;
        existing.OldHourlyRate = oldRate;
        existing.NewHourlyRate = newRate;
        existing.MinimumHourlyRateSnapshot = minSnapshot;
        existing.EffectiveFrom = request.EffectiveFrom;
        existing.Reason = request.Reason.Trim();
        existing.Terms = resolvedTerms;

        await repository.UpdateDraftAsync(existing, managerId, oldSnapshot, cancellationToken);
        return await GetByIdAsync(managerId, addendumId, cancellationToken);
    }

    public async Task<ManagerContractAddendumResponse> SendToStaffAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");
        if (!string.Equals(addendum.Status, "DRAFT", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only DRAFT addendums can be sent to staff.");
        if (!string.Equals(addendum.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot send addendum because the parent contract is not ACTIVE.");

        ValidateEffectiveDateWithinContract(addendum.Contract, addendum.EffectiveFrom);
        await ValidatePreviousAddendumAsync(addendum.ContractId, addendum.PreviousAddendumId, addendumId, addendum.AddendumType, cancellationToken);

        if (string.Equals(addendum.AddendumType, "OTHER", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(addendum.Terms))
                throw new ArgumentException("Terms are required before sending an OTHER addendum to staff.");
            if (addendum.EffectiveFrom < GetTodayVn())
                throw new ArgumentException("EffectiveFrom for OTHER addendums cannot be in the past.");
        }
        else
        {
            var wage = await repository.GetRegionalMinimumWageByIdAsync(addendum.RegionalMinimumWageId ?? 0, cancellationToken)
                ?? throw new KeyNotFoundException("Regional minimum wage was not found.");
            await ValidateMinimumWageRulesAsync(addendum.Contract, wage, addendum.EffectiveFrom, addendumId, cancellationToken);
        }

        if (cloudinaryService == null)
            throw new InvalidOperationException("Addendum storage is not configured. PDF must be generated and uploaded before sending.");

        var now = DateTime.UtcNow;
        var templateVersion = string.IsNullOrWhiteSpace(addendum.TemplateVersion) ? "1.0" : IncrementVersion(addendum.TemplateVersion);
        var oldFilePath = addendum.FilePath;
        var uploadKey = $"{addendum.AddendumNumber}_v{templateVersion}_{Guid.NewGuid().ToString("N")[..8]}";

        addendum.Status = "PENDING_STAFF";
        addendum.SentToStaffAt = now;
        addendum.StaffAcceptedAt = null;
        addendum.ApprovedBy = null;
        addendum.ApprovedAt = null;

        var pdfBytes = _pdfGenerator.GeneratePdf(addendum, addendum.Contract, isPreview: false);
        string publicId;
        try
        {
            publicId = await cloudinaryService.UploadContractPdfAsync(uploadKey, pdfBytes);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Unable to upload the addendum PDF: {ex.Message}", ex);
        }

        try
        {
            await repository.SendToStaffAsync(addendumId, managerId, publicId, templateVersion, now, now, cancellationToken);
        }
        catch
        {
            if (!string.Equals(publicId, oldFilePath, StringComparison.OrdinalIgnoreCase))
            {
                try { await cloudinaryService.DeleteRawFileAsync(publicId); } catch { }
            }
            throw;
        }

        await TryNotifyAsync(
            senderId: managerId,
            recipientIds: new[] { addendum.Contract.UserId },
            branchId: addendum.Contract.BranchId,
            contractId: addendum.ContractId,
            addendumId: addendum.AddendumId,
            wageId: addendum.RegionalMinimumWageId,
            notificationType: "CONTRACT_ADDENDUM_SENT",
            title: "New Employment Contract Addendum",
            content: $"You have received contract addendum {addendum.AddendumNumber} for contract {addendum.Contract.ContractNumber}. Please review and respond.",
            action: "SendAddendum",
            status: "PENDING_STAFF",
            nowUtc: now,
            cancellationToken: cancellationToken);

        return await GetByIdAsync(managerId, addendumId, cancellationToken);
    }

    public async Task<ManagerContractAddendumResponse> ApproveAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");
        if (!string.Equals(addendum.Status, "PENDING_MANAGER_APPROVAL", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only addendums in PENDING_MANAGER_APPROVAL status can be approved.");
        if (!addendum.StaffAcceptedAt.HasValue)
            throw new InvalidOperationException("The employee has not accepted this addendum yet.");
        if (!string.Equals(addendum.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot approve addendum because the parent contract is no longer ACTIVE.");

        ValidateEffectiveDateWithinContract(addendum.Contract, addendum.EffectiveFrom);
        await ValidatePreviousAddendumAsync(addendum.ContractId, addendum.PreviousAddendumId, addendumId, addendum.AddendumType, cancellationToken);

        var todayVn = GetTodayVn();
        var newStatus = addendum.EffectiveFrom > todayVn ? "SCHEDULED" : "ACTIVE";
        var createStatutorySalaryHistory = false;

        if (string.Equals(addendum.AddendumType, "OTHER", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(addendum.Terms))
                throw new ArgumentException("Terms are required for OTHER addendums.");
            if (addendum.EffectiveFrom < todayVn)
                throw new InvalidOperationException("EffectiveFrom for OTHER addendums has passed. Please return to DRAFT and update the effective date.");
        }
        else
        {
            var wage = await repository.GetRegionalMinimumWageByIdAsync(addendum.RegionalMinimumWageId ?? 0, cancellationToken)
                ?? throw new KeyNotFoundException("Regional minimum wage was not found.");
            if (newStatus == "ACTIVE" && !string.Equals(wage.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Cannot approve this addendum as ACTIVE because regional minimum wage '{wage.WageName}' has status '{wage.Status}' and is not yet ACTIVE.");

            var eval = await ValidateMinimumWageRulesAsync(addendum.Contract, wage, addendum.EffectiveFrom, addendumId, cancellationToken);
            if (addendum.OldHourlyRate != eval.EffectiveContractualRate || addendum.NewHourlyRate != eval.SuggestedNewRate)
                throw new InvalidOperationException("Wage figures on this addendum are outdated relative to current effective rates. Please return to DRAFT and update before approving.");

            createStatutorySalaryHistory = eval.ActualRate < wage.MinimumHourlyRate;
        }

        if (cloudinaryService == null)
            throw new InvalidOperationException("Addendum storage is not configured. PDF must be generated and uploaded upon approval.");

        var now = DateTime.UtcNow;
        var templateVersion = string.IsNullOrWhiteSpace(addendum.TemplateVersion) ? "1.0" : IncrementVersion(addendum.TemplateVersion);
        var oldFilePath = addendum.FilePath;
        var uploadKey = $"{addendum.AddendumNumber}_v{templateVersion}_{Guid.NewGuid().ToString("N")[..8]}";

        addendum.Status = newStatus;
        addendum.ApprovedBy = managerId;
        addendum.ApprovedByNavigation = manager;
        addendum.ApprovedAt = now;

        var pdfBytes = _pdfGenerator.GeneratePdf(addendum, addendum.Contract, isPreview: false);
        string publicId;
        try
        {
            publicId = await cloudinaryService.UploadContractPdfAsync(uploadKey, pdfBytes);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Unable to upload the approved addendum PDF: {ex.Message}", ex);
        }

        try
        {
            await repository.ApproveAsync(
                addendumId, managerId, newStatus, now, publicId, templateVersion, now,
                createStatutorySalaryHistory, cancellationToken);
        }
        catch
        {
            if (!string.Equals(publicId, oldFilePath, StringComparison.OrdinalIgnoreCase))
            {
                try { await cloudinaryService.DeleteRawFileAsync(publicId); } catch { }
            }
            throw;
        }

        var statusDesc = newStatus == "ACTIVE"
            ? "is now ACTIVE"
            : $"is SCHEDULED to take effect on {addendum.EffectiveFrom:dd/MM/yyyy}";

        await TryNotifyAsync(
            senderId: managerId,
            recipientIds: new[] { addendum.Contract.UserId },
            branchId: addendum.Contract.BranchId,
            contractId: addendum.ContractId,
            addendumId: addendum.AddendumId,
            wageId: addendum.RegionalMinimumWageId,
            notificationType: "CONTRACT_ADDENDUM_APPROVED",
            title: "Contract Addendum Approved",
            content: $"Contract addendum {addendum.AddendumNumber} has been approved by {manager.FullName} and {statusDesc}.",
            action: "ApproveAddendum",
            status: newStatus,
            nowUtc: now,
            cancellationToken: cancellationToken);

        return await GetByIdAsync(managerId, addendumId, cancellationToken);
    }

    public async Task<ManagerContractAddendumResponse> ReturnToDraftAsync(Guid managerId, int addendumId, string? reason = null, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");

        var now = DateTime.UtcNow;
        await repository.ReturnToDraftAsync(addendumId, managerId, reason, now, cancellationToken);

        await TryNotifyAsync(
            senderId: managerId,
            recipientIds: new[] { addendum.Contract.UserId },
            branchId: addendum.Contract.BranchId,
            contractId: addendum.ContractId,
            addendumId: addendum.AddendumId,
            wageId: addendum.RegionalMinimumWageId,
            notificationType: "CONTRACT_ADDENDUM_RETURNED_TO_DRAFT",
            title: "Contract Addendum Returned for Revision",
            content: $"Contract addendum {addendum.AddendumNumber} has been returned to draft by {manager.FullName} for revision. You will be asked to confirm again after it is resent.",
            action: "ReturnAddendumToDraft",
            status: "DRAFT",
            nowUtc: now,
            cancellationToken: cancellationToken);

        return await GetByIdAsync(managerId, addendumId, cancellationToken);
    }

    public async Task<ManagerContractAddendumResponse> CancelAsync(Guid managerId, int addendumId, CancelContractAddendumRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (string.IsNullOrWhiteSpace(request?.Reason))
            throw new ArgumentException("Cancellation reason is required.");

        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");

        var wasSent = !string.Equals(addendum.Status, "DRAFT", StringComparison.OrdinalIgnoreCase);
        var now = DateTime.UtcNow;
        await repository.CancelAsync(addendumId, managerId, request.Reason.Trim(), now, cancellationToken);

        if (wasSent)
        {
            await TryNotifyAsync(
                senderId: managerId,
                recipientIds: new[] { addendum.Contract.UserId },
                branchId: addendum.Contract.BranchId,
                contractId: addendum.ContractId,
                addendumId: addendum.AddendumId,
                wageId: addendum.RegionalMinimumWageId,
                notificationType: "CONTRACT_ADDENDUM_CANCELLED",
                title: "Contract Addendum Cancelled",
                content: $"Contract addendum {addendum.AddendumNumber} has been cancelled. Reason: {request.Reason.Trim()}",
                action: "CancelAddendum",
                status: "CANCELLED",
                nowUtc: now,
                cancellationToken: cancellationToken);
        }

        return await GetByIdAsync(managerId, addendumId, cancellationToken);
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(Guid managerId, int addendumId, bool isDownload, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var addendum = await repository.GetByIdAsync(addendumId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found.");
        if (addendum.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract addendum does not belong to the Manager's branch.");

        if (string.IsNullOrWhiteSpace(addendum.FilePath))
        {
            if (string.Equals(addendum.Status, "DRAFT", StringComparison.OrdinalIgnoreCase))
            {
                var previewBytes = _pdfGenerator.GeneratePdf(addendum, addendum.Contract, isPreview: true);
                return (previewBytes, "application/pdf", $"{addendum.AddendumNumber}_preview.pdf");
            }
            throw new InvalidOperationException("Addendum PDF has not been generated yet.");
        }

        if (cloudinaryService == null)
            throw new InvalidOperationException("Addendum storage is not configured.");

        var bytes = await cloudinaryService.DownloadRawFileAsync(addendum.FilePath);
        return (bytes, "application/pdf", $"{addendum.AddendumNumber}.pdf");
    }

    public Task<int> ActivateDueAddendumsAsync(CancellationToken cancellationToken = default)
    {
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        return repository.ActivateDueAddendumsAsync(todayVn, cancellationToken);
    }

    private async Task<(decimal EffectiveContractualRate, decimal ActualRate, decimal SuggestedNewRate)> ValidateMinimumWageRulesAsync(
        EmploymentContract contract,
        RegionalMinimumWage wage,
        DateOnly effectiveFrom,
        int? excludeAddendumId,
        CancellationToken cancellationToken)
    {
        var replacedWage = wage.ReplacedWageId.HasValue
            ? await repository.GetRegionalMinimumWageByIdAsync(wage.ReplacedWageId.Value, cancellationToken)
            : null;
        if (!RegionalMinimumWageChangePolicy.IsEligibleNewWageChange(wage, replacedWage, GetTodayVn(), true))
            throw new InvalidOperationException(RegionalMinimumWageChangePolicy.NoNewWageChangeMessage);
        if (wage.MinimumHourlyRate <= 0)
            throw new InvalidOperationException("Regional minimum wage must be greater than 0.");
        if (wage.EffectiveFrom.HasValue && effectiveFrom < wage.EffectiveFrom.Value)
            throw new ArgumentException($"EffectiveFrom ({effectiveFrom:yyyy-MM-dd}) cannot be earlier than the regional minimum wage effective date ({wage.EffectiveFrom.Value:yyyy-MM-dd}).");
        if (wage.EffectiveTo.HasValue && effectiveFrom > wage.EffectiveTo.Value)
            throw new ArgumentException($"EffectiveFrom ({effectiveFrom:yyyy-MM-dd}) cannot be later than the regional minimum wage end date ({wage.EffectiveTo.Value:yyyy-MM-dd}).");

        if (await repository.HasDuplicateMinWageAddendumAsync(contract.ContractId, wage.RegionalMinimumWageId, effectiveFrom, excludeAddendumId, cancellationToken))
            throw new InvalidOperationException("An active or pending minimum wage adjustment addendum already exists for this contract, minimum wage rule, and effective date.");

        var (eligible, caseType, message, effectiveContractualRate, actualRate, suggestedNewRate) =
            await EvaluateMinimumWageCaseAsync(contract, wage, effectiveFrom, cancellationToken);

        if (!eligible || !suggestedNewRate.HasValue)
            throw new InvalidOperationException($"[{caseType}] {message}");

        return (effectiveContractualRate, actualRate, suggestedNewRate.Value);
    }

    private async Task<(bool IsEligible, string CaseType, string Message, decimal EffectiveContractualRate, decimal ActualRate, decimal? SuggestedNewRate)> EvaluateMinimumWageCaseAsync(
        EmploymentContract contract,
        RegionalMinimumWage wage,
        DateOnly targetDate,
        CancellationToken cancellationToken)
    {
        var effectiveContractualRate = await repository.GetEffectiveContractualHourlyRateAsync(contract.ContractId, targetDate, cancellationToken);
        var actualRateNullable = await repository.GetActualSalaryHourlyRateAtDateAsync(contract.UserId, contract.ContractId, targetDate, cancellationToken);
        if (!actualRateNullable.HasValue)
        {
            return (false, "Case D",
                $"Missing valid Salary History for contract {contract.ContractNumber} at effective date {targetDate:yyyy-MM-dd}. Cannot silently substitute contract rate.",
                effectiveContractualRate, 0m, null);
        }

        var actualRate = actualRateNullable.Value;

        // Case D: Anomaly — actual salary history is lower than effective contractual hourly rate
        if (actualRate < effectiveContractualRate)
        {
            return (false, "Case D",
                $"Data anomaly detected: actual salary history rate ({actualRate:N0} VND/hour) is lower than effective contractual rate ({effectiveContractualRate:N0} VND/hour). Please resolve this salary history anomaly before creating an addendum.",
                effectiveContractualRate, actualRate, null);
        }

        // Case A: New minimum wage <= effective contractual hourly rate
        if (wage.MinimumHourlyRate <= effectiveContractualRate)
        {
            return (false, "Case A",
                $"The regional minimum wage ({wage.MinimumHourlyRate:N0} VND/hour) does not exceed the effective contractual rate ({effectiveContractualRate:N0} VND/hour). No minimum wage adjustment addendum is required.",
                effectiveContractualRate, actualRate, null);
        }

        // Case B: New minimum wage > effective contractual rate AND <= actual rate
        if (wage.MinimumHourlyRate <= actualRate)
        {
            return (true, "Case B",
                $"Eligible (Case B): Contractual rate ({effectiveContractualRate:N0} VND/hour) is below new minimum wage ({wage.MinimumHourlyRate:N0} VND/hour), while actual salary ({actualRate:N0} VND/hour) already meets it. Addendum will align contractual rate to {actualRate:N0} VND/hour.",
                effectiveContractualRate, actualRate, actualRate);
        }

        // Case C: New minimum wage > effective contractual rate AND > actual rate
        return (true, "Case C",
            $"Eligible (Case C): Both contractual rate ({effectiveContractualRate:N0} VND/hour) and actual salary ({actualRate:N0} VND/hour) are below new minimum wage ({wage.MinimumHourlyRate:N0} VND/hour). Addendum will adjust contractual rate to {wage.MinimumHourlyRate:N0} VND/hour.",
            effectiveContractualRate, actualRate, wage.MinimumHourlyRate);
    }

    private static void ValidateEffectiveDateWithinContract(EmploymentContract contract, DateOnly effectiveFrom)
    {
        if (effectiveFrom == default)
            throw new ArgumentException("EffectiveFrom is required.");
        if (effectiveFrom < contract.StartDate)
            throw new ArgumentException($"EffectiveFrom ({effectiveFrom:yyyy-MM-dd}) cannot be earlier than contract start date ({contract.StartDate:yyyy-MM-dd}).");
        if (contract.EndDate.HasValue && effectiveFrom > contract.EndDate.Value)
            throw new ArgumentException($"EffectiveFrom ({effectiveFrom:yyyy-MM-dd}) cannot be later than contract end date ({contract.EndDate.Value:yyyy-MM-dd}).");
    }

    private async Task ValidatePreviousAddendumAsync(
        int contractId,
        int? previousAddendumId,
        int? currentAddendumId,
        string addendumType,
        CancellationToken cancellationToken)
    {
        if (!previousAddendumId.HasValue)
            return;

        if (currentAddendumId.HasValue && previousAddendumId.Value == currentAddendumId.Value)
            throw new ArgumentException("PreviousAddendumId cannot reference the addendum itself.");

        var prev = await repository.GetByIdAsync(previousAddendumId.Value, cancellationToken)
            ?? throw new KeyNotFoundException("Previous addendum was not found.");
        if (prev.ContractId != contractId)
            throw new ArgumentException("PreviousAddendumId must belong to the same employment contract.");
        if (!string.Equals(prev.AddendumType, addendumType, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("PreviousAddendumId must have the same AddendumType as the new addendum.");
        if (prev.Status is "CANCELLED" or "REJECTED" or "SUPERSEDED")
            throw new InvalidOperationException($"Cannot supersede a previous addendum with status '{prev.Status}'.");
        if (await repository.HasPreviousAddendumCycleAsync(previousAddendumId, currentAddendumId, cancellationToken))
            throw new InvalidOperationException("Circular PreviousAddendumId reference detected.");
    }

    private async Task<User> RequireManagerAsync(Guid managerId, CancellationToken cancellationToken)
    {
        var manager = await repository.GetActorUserAsync(managerId, cancellationToken);
        if (manager == null || manager.DeletedAt != null)
            throw new UnauthorizedAccessException("Manager does not exist.");
        if (!string.Equals(manager.Role?.RoleName, "MANAGER", StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Actor does not have the MANAGER role.");
        if (manager.Status != "ACTIVE")
            throw new UnauthorizedAccessException("Manager account is not active.");
        if (!manager.BranchId.HasValue)
            throw new UnauthorizedAccessException("Manager must be assigned to an active branch.");
        return manager;
    }

    private async Task TryNotifyAsync(
        Guid senderId,
        IEnumerable<Guid> recipientIds,
        int branchId,
        int contractId,
        int addendumId,
        int? wageId,
        string notificationType,
        string title,
        string content,
        string action,
        string status,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            var recipients = recipientIds.Distinct().ToList();
            if (recipients.Count == 0) return;

            var notification = new NotificationEntity
            {
                NotificationType = notificationType,
                Title = title,
                Content = content,
                CreatedBy = senderId,
                TargetBranchId = branchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                ContractId = contractId,
                AddendumId = addendumId,
                RegionalMinimumWageId = wageId,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                IsDeleted = false
            };

            await repository.AddNotificationAsync(notification, recipients, cancellationToken);

            if (realtimePublisher != null)
            {
                foreach (var recipientId in recipients)
                {
                    try
                    {
                        await realtimePublisher.PublishAsync(recipientId, new RealtimeNotificationResponse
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

            if (adminRealtimePublisher != null)
            {
                try
                {
                    await adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "ContractAddendums",
                        action,
                        contractId,
                        addendumId,
                        status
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

    private static string BuildAddendumNumber(string contractNumber)
    {
        var prefix = contractNumber.Length > 30 ? contractNumber[..30] : contractNumber;
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"ADD-{prefix}-{suffix}";
    }

    private static string IncrementVersion(string currentVersion)
    {
        if (decimal.TryParse(currentVersion, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v))
            return (v + 1.0m).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        return "2.0";
    }

    public async Task<BulkAddendumOperationResponse> BulkCreateDraftsAsync(
        Guid managerId,
        BulkCreateContractAddendumsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null || request.ContractIds == null || request.ContractIds.Count == 0)
            throw new ArgumentException("At least one contract ID must be selected.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new ArgumentException("Reason is required.");

        await RequireManagerAsync(managerId, cancellationToken);
        var wage = await repository.GetRegionalMinimumWageByIdAsync(request.RegionalMinimumWageId, cancellationToken)
            ?? throw new KeyNotFoundException("Regional minimum wage was not found.");
        var replacedWage = wage.ReplacedWageId.HasValue
            ? await repository.GetRegionalMinimumWageByIdAsync(wage.ReplacedWageId.Value, cancellationToken)
            : null;
        if (!RegionalMinimumWageChangePolicy.IsEligibleNewWageChange(wage, replacedWage, GetTodayVn(), true))
            throw new InvalidOperationException(RegionalMinimumWageChangePolicy.NoNewWageChangeMessage);

        var effectiveFrom = request.EffectiveFrom ?? wage.EffectiveFrom ?? GetTodayVn();
        var distinctContractIds = request.ContractIds.Where(id => id > 0).Distinct().ToList();

        return await ExecuteBulkAsync(distinctContractIds, async contractId =>
        {
            var contract = await repository.GetContractForAddendumAsync(contractId, cancellationToken);
            var staffName = contract?.EmployeeFullNameSnapshot ?? string.Empty;
            try
            {
                var created = await CreateDraftAsync(managerId, contractId, new CreateContractAddendumRequest
                {
                    AddendumType = "MINIMUM_WAGE_ADJUSTMENT",
                    RegionalMinimumWageId = request.RegionalMinimumWageId,
                    EffectiveFrom = effectiveFrom,
                    Reason = request.Reason,
                    Terms = request.Terms
                }, cancellationToken);

                return new BulkAddendumOperationItemResult
                {
                    ContractId = contractId,
                    AddendumId = created.AddendumId,
                    AddendumNumber = created.AddendumNumber,
                    StaffFullName = staffName,
                    Result = "CREATED",
                    Message = $"Created draft addendum {created.AddendumNumber}."
                };
            }
            catch (InvalidOperationException ex)
            {
                return new BulkAddendumOperationItemResult
                {
                    ContractId = contractId,
                    StaffFullName = staffName,
                    Result = "SKIPPED",
                    Message = ex.Message
                };
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or KeyNotFoundException or ArgumentException)
            {
                return new BulkAddendumOperationItemResult
                {
                    ContractId = contractId,
                    StaffFullName = staffName,
                    Result = "FAILED",
                    Message = ex.Message
                };
            }
        });
    }

    public Task<BulkAddendumOperationResponse> BulkSendToStaffAsync(
        Guid managerId,
        BulkAddendumActionRequest request,
        CancellationToken cancellationToken = default)
        => ExecuteBulkAddendumActionAsync(managerId, request, "SENT",
            id => SendToStaffAsync(managerId, id, cancellationToken), cancellationToken);

    public Task<BulkAddendumOperationResponse> BulkApproveAsync(
        Guid managerId,
        BulkAddendumActionRequest request,
        CancellationToken cancellationToken = default)
        => ExecuteBulkAddendumActionAsync(managerId, request, "APPROVED",
            id => ApproveAsync(managerId, id, cancellationToken), cancellationToken);

    private async Task<BulkAddendumOperationResponse> ExecuteBulkAddendumActionAsync(
        Guid managerId,
        BulkAddendumActionRequest request,
        string successResult,
        Func<int, Task<ManagerContractAddendumResponse>> action,
        CancellationToken cancellationToken)
    {
        if (request == null || request.AddendumIds == null || request.AddendumIds.Count == 0)
            throw new ArgumentException("At least one addendum ID must be selected.");

        await RequireManagerAsync(managerId, cancellationToken);
        var distinctIds = request.AddendumIds.Where(id => id > 0).Distinct().ToList();

        return await ExecuteBulkAsync(distinctIds, async addendumId =>
        {
            var existing = await repository.GetByIdAsync(addendumId, cancellationToken);
            var staffName = existing?.Contract?.EmployeeFullNameSnapshot ?? string.Empty;
            try
            {
                var updated = await action(addendumId);
                return new BulkAddendumOperationItemResult
                {
                    ContractId = updated.ContractId,
                    AddendumId = updated.AddendumId,
                    AddendumNumber = updated.AddendumNumber,
                    StaffFullName = staffName,
                    Result = successResult,
                    Message = $"{successResult} ({updated.Status})."
                };
            }
            catch (InvalidOperationException ex)
            {
                return new BulkAddendumOperationItemResult
                {
                    ContractId = existing?.ContractId,
                    AddendumId = addendumId,
                    AddendumNumber = existing?.AddendumNumber,
                    StaffFullName = staffName,
                    Result = "SKIPPED",
                    Message = ex.Message
                };
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or KeyNotFoundException or ArgumentException)
            {
                return new BulkAddendumOperationItemResult
                {
                    ContractId = existing?.ContractId,
                    AddendumId = addendumId,
                    AddendumNumber = existing?.AddendumNumber,
                    StaffFullName = staffName,
                    Result = "FAILED",
                    Message = ex.Message
                };
            }
        });
    }

    private static async Task<BulkAddendumOperationResponse> ExecuteBulkAsync(
        IReadOnlyCollection<int> ids,
        Func<int, Task<BulkAddendumOperationItemResult>> worker)
    {
        var results = new List<BulkAddendumOperationItemResult>(ids.Count);
        foreach (var id in ids)
        {
            results.Add(await worker(id));
        }

        return new BulkAddendumOperationResponse
        {
            RequestedCount = ids.Count,
            SucceededCount = results.Count(r => r.Result is "CREATED" or "SENT" or "APPROVED"),
            SkippedCount = results.Count(r => r.Result == "SKIPPED"),
            FailedCount = results.Count(r => r.Result == "FAILED"),
            Results = results
        };
    }

    private static ManagerContractAddendumResponse MapToManagerResponse(ContractAddendum a)
    {
        var st = a.Status?.ToUpperInvariant() ?? "DRAFT";
        return new ManagerContractAddendumResponse
        {
            AddendumId = a.AddendumId,
            ContractId = a.ContractId,
            ContractNumber = a.Contract?.ContractNumber ?? string.Empty,
            AddendumNumber = a.AddendumNumber,
            AddendumType = a.AddendumType,
            PreviousAddendumId = a.PreviousAddendumId,
            PreviousAddendumNumber = a.PreviousAddendum?.AddendumNumber,
            RegionalMinimumWageId = a.RegionalMinimumWageId,
            RegionalMinimumWageName = a.RegionalMinimumWage?.WageName,
            OldHourlyRate = a.OldHourlyRate,
            NewHourlyRate = a.NewHourlyRate,
            MinimumHourlyRateSnapshot = a.MinimumHourlyRateSnapshot,
            EffectiveFrom = a.EffectiveFrom,
            Reason = a.Reason,
            Terms = a.Terms,
            Status = a.Status ?? "DRAFT",
            HasPdf = !string.IsNullOrWhiteSpace(a.FilePath),
            TemplateVersion = a.TemplateVersion,
            PdfGeneratedAt = a.PdfGeneratedAt,
            CreatedBy = a.CreatedBy,
            CreatedByManagerName = a.CreatedByNavigation?.FullName,
            CreatedAt = a.CreatedAt,
            UpdatedAt = a.UpdatedAt,
            SentToStaffAt = a.SentToStaffAt,
            StaffAcceptedAt = a.StaffAcceptedAt,
            StaffRejectedAt = a.StaffRejectedAt,
            StaffRejectionReason = a.StaffRejectionReason,
            ApprovedBy = a.ApprovedBy,
            ApprovedByManagerName = a.ApprovedByNavigation?.FullName,
            ApprovedAt = a.ApprovedAt,
            CancelledBy = a.CancelledBy,
            CancelledByManagerName = a.CancelledByNavigation?.FullName,
            CancelledAt = a.CancelledAt,
            CancellationReason = a.CancellationReason,
            CanEdit = st == "DRAFT",
            CanSend = st == "DRAFT",
            CanApprove = st == "PENDING_MANAGER_APPROVAL" && a.StaffAcceptedAt.HasValue,
            CanReturnToDraft = st == "PENDING_MANAGER_APPROVAL",
            CanCancel = st is "DRAFT" or "PENDING_STAFF" or "PENDING_MANAGER_APPROVAL" or "SCHEDULED"
        };
    }
}
