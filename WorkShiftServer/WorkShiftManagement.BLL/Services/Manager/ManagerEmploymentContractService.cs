using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.DTOs.Manager.Request;
using WorkShiftManagement.BLL.DTOs.Manager.Response;
using WorkShiftManagement.BLL.DTOs.Staff.Response;
using WorkShiftManagement.BLL.Helpers;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.BLL.Interfaces.Upload;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Realtime;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.BLL.Services.Manager;

public class ManagerEmploymentContractService(
    IEmploymentContractRepo repository,
    ICloudinaryService? cloudinaryService = null,
    IContractPdfGenerator? pdfGenerator = null,
    INotificationRealtimePublisher? realtimePublisher = null,
    IAdminRealtimePublisher? adminRealtimePublisher = null) : IManagerEmploymentContractService
{
    private readonly IContractPdfGenerator _pdfGenerator = pdfGenerator ?? new ContractPdfGenerator();
    private readonly ICloudinaryService? _cloudinaryService = cloudinaryService;
    private readonly INotificationRealtimePublisher? _realtimePublisher = realtimePublisher;
    private readonly IAdminRealtimePublisher? _adminRealtimePublisher = adminRealtimePublisher;

    private static readonly TimeZoneInfo VietnamTimeZone = ResolveVietnamTimeZone();

    private static TimeZoneInfo ResolveVietnamTimeZone()
    {
        try 
        { 
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); 
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        { 
            // Fallback for Windows platform
        }

        try 
        { 
            return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); 
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        { 
            // Fallback to custom offset
        }

        return TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "Indochina Time", "Indochina Time");
    }

    private static DateOnly GetTodayVn()
    {
        var vnNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTimeZone);
        return DateOnly.FromDateTime(vnNow.DateTime);
    }

    public async Task<CreateEmploymentContractResponse> CreateAsync(Guid managerId,
        CreateEmploymentContractRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (request.StaffUserId == Guid.Empty)
            throw new ArgumentException("StaffUserId is required.");
        if (request.StartDate == default || (request.EndDate != null && request.EndDate <= request.StartDate))
            throw new ArgumentException("StartDate is required and EndDate must be later than StartDate.");

        var todayVn = GetTodayVn();
        if (request.StartDate < todayVn)
            throw new ArgumentException("The contract start date cannot be in the past. It must be today or a future date.");

        var staff = await repository.GetCreationUserAsync(request.StaffUserId, cancellationToken);
        if (staff == null || staff.DeletedAt != null)
            throw new KeyNotFoundException("Staff does not exist.");

        var position = (string.IsNullOrWhiteSpace(request.EmployeePosition)
            ? staff.EmployeeType?.TypeName
            : request.EmployeePosition)?.Trim();

        if (string.IsNullOrWhiteSpace(position) || position.Length > 100)
            throw new ArgumentException("EmployeePosition is required and must not exceed 100 characters.");

        if (!string.Equals(staff.Role?.RoleName, "STAFF", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The selected user must have the STAFF role.");
        if (staff.Status != "ACTIVE")
            throw new ArgumentException("Staff must be ACTIVE.");
        if (staff.BranchId == null)
            throw new ArgumentException("Staff must have an assigned branch.");
        if (staff.BranchId != manager.BranchId)
            throw new UnauthorizedAccessException("Staff does not belong to the Manager's branch.");

        bool isRenewal = string.Equals(request.ContractType, "RENEWAL", StringComparison.OrdinalIgnoreCase) ||
                         (request.ReplacesContractId.HasValue && request.ReplacesContractId.Value > 0);

        int? replacesContractId = null;
        if (isRenewal)
        {



            EmploymentContract? oldContract;
            if (request.ReplacesContractId.HasValue && request.ReplacesContractId.Value > 0)
            {
                oldContract = await repository.GetByIdAsync(request.ReplacesContractId.Value, cancellationToken);
                if (oldContract == null || oldContract.UserId != staff.UserId || oldContract.BranchId != manager.BranchId!.Value || oldContract.Status == "CANCELLED")
                    throw new ArgumentException("Cannot renew a cancelled contract. For this staff, please create a new contract instead.");
            }
            else
            {
                oldContract = await repository.GetLatestContractForStaffInBranchAsync(staff.UserId, manager.BranchId!.Value, cancellationToken);
                if (oldContract == null || oldContract.Status == "CANCELLED")
                    throw new ArgumentException("Staff has no prior active or expired contract in this branch to renew. Please use 'New Staff' contract creation instead.");
            }

            replacesContractId = oldContract.ContractId;

            if (request.StartDate < oldContract.StartDate)
            {
                throw new ArgumentException($"The new contract start date ({request.StartDate:yyyy-MM-dd}) cannot be earlier than the current contract start date ({oldContract.StartDate:yyyy-MM-dd}).");
            }
        }
        else
        {
            if (await repository.HasActiveOrScheduledContractAsync(staff.UserId, cancellationToken))
                throw new InvalidOperationException("Staff already has an active or scheduled employment contract. For existing active staff, please use contract renewal instead.");
        }

        var branch = manager.Branch ?? staff.Branch;
        if (branch == null || branch.Status != "ACTIVE")
            throw new ArgumentException("Manager branch must be ACTIVE.");
        var region = branch.Region;
        var minimumHourlyRate = await ValidateAndGetMinimumWageAsync(region, request.StartDate, cancellationToken);

        decimal finalHourlyRate = minimumHourlyRate;
        if (request.HourlyRate.HasValue && request.HourlyRate.Value > 0)
        {
            if (request.HourlyRate.Value < minimumHourlyRate)
            {
                throw new ArgumentException($"Hourly rate ({request.HourlyRate.Value:N0} VND/hour) cannot be lower than the regional minimum wage ({minimumHourlyRate:N0} VND/hour).");
            }
            finalHourlyRate = request.HourlyRate.Value;
        }

        var maxDailyMinutes = ContractWorkingTimeHelper.ToMinutes(request.MaxDailyWorkingHours, "Maximum Daily Working Hours", isWeekly: false);
        var maxWeeklyMinutes = ContractWorkingTimeHelper.ToMinutes(request.MaxWeeklyWorkingHours, "Maximum Weekly Working Hours", isWeekly: true);
        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, request.StartDate);
        ContractWorkingTimeHelper.ValidateContractWorkingTime(maxDailyMinutes, maxWeeklyMinutes, applicableRule, request.StartDate);

        if (await repository.HasPendingContractAsync(staff.UserId, cancellationToken))
            throw new InvalidOperationException("Staff already has a draft or pending employment contract.");

        var now = DateTime.UtcNow;
        var contract = new EmploymentContract
        {
            UserId = staff.UserId,
            ContractNumber = $"EC-{Guid.NewGuid():N}",
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            HourlyRate = finalHourlyRate,
            MaxDailyWorkingMinutes = maxDailyMinutes,
            MaxWeeklyWorkingMinutes = maxWeeklyMinutes,
            EmployeePositionSnapshot = position,
            BranchId = manager.BranchId!.Value,
            RegionId = region!.RegionId,
            EmployeeFullNameSnapshot = staff.FullName,
            EmployeePhoneSnapshot = staff.Phone,
            EmployeeAddressSnapshot = staff.Address,
            EmployeeIdentityNoSnapshot = staff.IdentityNo,
            BranchNameSnapshot = branch.BranchName,
            BranchAddressSnapshot = branch.Address,
            RegionNameSnapshot = region.RegionName,
            ContractTerms = request.ContractTerms,
            Status = "DRAFT",
            ReplacesContractId = replacesContractId,
            CreatedBy = managerId,
            CreatedAt = now,
            UpdatedAt = now
        };
        await repository.CreateDraftAsync(contract, cancellationToken);
        return new(contract.ContractId, contract.ContractNumber, contract.UserId, contract.EmployeeFullNameSnapshot,
            contract.BranchId, contract.BranchNameSnapshot, contract.RegionId, contract.RegionNameSnapshot,
            contract.StartDate, contract.EndDate, contract.HourlyRate, contract.EmployeePositionSnapshot,
            contract.ContractTerms, contract.Status, contract.CreatedBy, contract.CreatedAt,
            ContractWorkingTimeHelper.ToHours(contract.MaxDailyWorkingMinutes),
            ContractWorkingTimeHelper.ToHours(contract.MaxWeeklyWorkingMinutes));
    }

    public async Task<IReadOnlyList<ContractStaffOptionResponse>> GetStaffOptionsAsync(Guid managerId, string? mode = null, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (string.Equals(mode, "RENEWAL", StringComparison.OrdinalIgnoreCase))
        {
            var renewalStaff = await repository.GetStaffForRenewalAsync(manager.BranchId!.Value, cancellationToken);
            var todayVn = GetTodayVn();

            return renewalStaff
                .Select(x =>
                {
                    var contract = x.Contract;
                    int? daysLeft = null;
                    string category;

                    if (!contract.EndDate.HasValue)
                    {
                        category = "INDEFINITE";
                    }
                    else
                    {
                        daysLeft = contract.EndDate.Value.DayNumber - todayVn.DayNumber;
                        if (daysLeft < 0)
                        {
                            category = "EXPIRED";
                        }
                        else if (daysLeft <= 7)
                        {
                            category = "URGENT"; // Sắp hết hạn gấp (<= 7 ngày) - Ưu tiên tạo
                        }
                        else if (daysLeft <= 30)
                        {
                            category = "UPCOMING"; // Chuẩn bị gia hạn (8 - 30 ngày)
                        }
                        else
                        {
                            category = "LONG_TERM"; // Còn hạn dài (> 30 ngày) - Thay thế / Thăng chức
                        }
                    }

                    return new ContractStaffOptionResponse(
                        x.User.UserId,
                        x.User.FullName,
                        contract.ContractId,
                        contract.ContractNumber,
                        contract.EmployeePositionSnapshot ?? x.User.EmployeeType?.TypeName,
                        contract.StartDate,
                        contract.EndDate,
                        x.LatestSalary ?? contract.HourlyRate,
                        contract.Status,
                        daysLeft,
                        category,
                        contract.ContractTerms,
                        ContractWorkingTimeHelper.ToHours(contract.MaxDailyWorkingMinutes),
                        ContractWorkingTimeHelper.ToHours(contract.MaxWeeklyWorkingMinutes)
                    );
                })
                .OrderBy(x => x.ExpirationCategory switch
                {
                    "EXPIRED" => 1,
                    "URGENT" => 2,
                    "UPCOMING" => 3,
                    "LONG_TERM" => 4,
                    _ => 5 // INDEFINITE
                })
                .ThenBy(x => x.DaysUntilExpiration ?? int.MaxValue)
                .ThenBy(x => x.FullName)
                .ToList();
        }

        var regionalMinWage = manager.Branch?.Region?.RegionalMinimumWage?.MinimumHourlyRate;
        var staff = await repository.GetStaffWithoutContractAsync(manager.BranchId!.Value, cancellationToken);
        return staff.Select(u => new ContractStaffOptionResponse(
            u.UserId,
            u.FullName,
            CurrentPosition: u.EmployeeType?.TypeName,
            CurrentHourlyRate: regionalMinWage
        )).ToList();
    }

    public async Task<decimal> GetBranchMinimumWageAsync(Guid managerId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        var wage = manager.Branch?.Region?.RegionalMinimumWage;
        return wage != null && wage.Status == "ACTIVE" && wage.MinimumHourlyRate > 0
            ? wage.MinimumHourlyRate
            : 0m;
    }

    public async Task<WorkingTimeRuleResponse> GetApplicableWorkingTimeRuleAsync(Guid managerId, DateOnly? startDate = null, CancellationToken cancellationToken = default)
    {
        await RequireManagerAsync(managerId, cancellationToken);
        var targetDate = startDate ?? GetTodayVn();
        var rules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var rule = ContractWorkingTimeHelper.ResolveApplicableRule(rules, targetDate)
            ?? throw new KeyNotFoundException($"No applicable working time rule is effective on {targetDate:yyyy-MM-dd}.");

        return new WorkingTimeRuleResponse
        {
            WorkingTimeRuleId = rule.WorkingTimeRuleId,
            RuleName = rule.RuleName,
            MaxDailyHours = ContractWorkingTimeHelper.ToHours(rule.MaxDailyMinutes) ?? 0m,
            MaxWeeklyHours = ContractWorkingTimeHelper.ToHours(rule.MaxWeeklyMinutes) ?? 0m,
            Status = rule.Status,
            CreatedBy = rule.CreatedBy,
            CreatedAt = rule.CreatedAt,
            EffectiveFrom = rule.EffectiveFrom,
            EffectiveTo = rule.EffectiveTo
        };
    }

    public async Task<PagedResponse<ManagerEmploymentContractListItemResponse>> GetPagedAsync(Guid managerId,
        ManagerEmploymentContractListRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (request.PageNumber < 1)
            throw new ArgumentException("PageNumber must be greater than 0.");
        if (request.PageSize < 1 || request.PageSize > 100)
            throw new ArgumentException("PageSize must be between 1 and 100.");

        var (items, totalCount) = await repository.GetManagerPagedAsync(
            manager.BranchId!.Value,
            request.StaffUserId,
            request.Status,
            request.ContractNumber,
            request.Search,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        var contractIds = items.Select(c => c.ContractId).ToList();
        var warningCounts = await repository.GetTerminationWarningCountsAsync(contractIds, cancellationToken);

        var mapped = items.Select(c =>
        {
            var item = MapToListItemResponse(c);
            var count = warningCounts.TryGetValue(c.ContractId, out var cnt) ? cnt : 0;
            item.TerminationWarningCount = count;
            // WS-02: Early termination is a manual Manager confirmation for ACTIVE contracts,
            // decoupled from internal violation warning counts.
            item.CanTerminateEarly = string.Equals(c.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase);
            return item;
        }).ToList();
        return new PagedResponse<ManagerEmploymentContractListItemResponse>
        {
            Items = mapped,
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalItems = totalCount
        };
    }

    public async Task<ManagerEmploymentContractDetailResponse> GetByIdAsync(Guid managerId, int contractId,
        CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        var warnings = await repository.GetTerminationWarningsByContractIdAsync(contractId, cancellationToken);
        var inShiftCheck = await repository.IsStaffCurrentlyInShiftAsync(contract.UserId, cancellationToken: cancellationToken);
        var pendingCr = await repository.GetPendingChangeRequestByContractIdAsync(contractId, cancellationToken);
        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, contract.StartDate);
        var detail = MapToDetailResponse(contract);
        detail.ApplicableRuleMaxDailyHours = ContractWorkingTimeHelper.ToHours(applicableRule?.MaxDailyMinutes);
        detail.ApplicableRuleMaxWeeklyHours = ContractWorkingTimeHelper.ToHours(applicableRule?.MaxWeeklyMinutes);
        detail.ApplicableWorkingTimeRuleName = applicableRule?.RuleName;
        detail.HasPendingChangeRequest = pendingCr != null;
        if (pendingCr != null)
        {
            detail.OpenChangeRequestId = pendingCr.ChangeRequestId;
            detail.OpenChangeRequestStatus = pendingCr.Status;
        }

        if (string.Equals(contract.Status, "PENDING_MANAGER_APPROVAL", StringComparison.OrdinalIgnoreCase))
        {
            var todayVn = GetTodayVn();
            if (pendingCr != null)
            {
                detail.CanApprove = false;
                detail.CannotApproveReason = "A contract change request is pending review. Please review the change request first.";
                detail.CanReturnToDraft = false;
            }
            else if (!contract.StaffAcceptedAt.HasValue)
            {
                detail.CanApprove = false;
                detail.CannotApproveReason = "The employee has not accepted this contract yet.";
                detail.CanReturnToDraft = true;
            }
            else if (todayVn > contract.StartDate)
            {
                detail.CanApprove = false;
                detail.CannotApproveReason = "The contract start date has passed. Please return to draft, update the start date, and resend to staff.";
                detail.CanReturnToDraft = true;
            }
            else
            {
                try
                {
                    ContractWorkingTimeHelper.ValidateContractWorkingTime(
                        contract.MaxDailyWorkingMinutes,
                        contract.MaxWeeklyWorkingMinutes,
                        applicableRule,
                        contract.StartDate,
                        isApprovalOrSend: true);
                    detail.CanApprove = true;
                    detail.CanReturnToDraft = true;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    detail.CanApprove = false;
                    detail.CannotApproveReason = ex.Message;
                    detail.CanReturnToDraft = true;
                }
            }
        }

        detail.TerminationWarningCount = warnings.Count;
        detail.IsStaffCurrentlyInShift = inShiftCheck.IsInShift;
        detail.StaffInShiftMessage = inShiftCheck.ShiftInfo;
        detail.CanTerminateEarly = string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase)
            && !inShiftCheck.IsInShift;
        detail.TerminationWarnings = warnings.Select(w => new ContractTerminationWarningDto
        {
            NotificationId = w.NotificationId,
            ContractId = contract.ContractId,
            WarningNo = w.TerminationNoticeNo ?? 0,
            Title = w.Title,
            Content = w.Content,
            SentAt = w.CreatedAt,
            SentByManagerId = w.CreatedBy,
            SentByManagerName = w.CreatedByNavigation?.FullName ?? "Manager"
        }).ToList();

        return detail;
    }

    public async Task<ManagerEmploymentContractDetailResponse> UpdateDraftAsync(Guid managerId, int contractId,
        UpdateEmploymentContractRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");
        if (contract.Status != "DRAFT")
            throw new InvalidOperationException("Only draft contracts can be edited.");

        if (request.StartDate == default || (request.EndDate != null && request.EndDate <= request.StartDate))
            throw new ArgumentException("StartDate is required and EndDate must be later than StartDate.");
        if (string.IsNullOrWhiteSpace(request.EmployeePosition) || request.EmployeePosition.Length > 100)
            throw new ArgumentException("EmployeePosition is required and must not exceed 100 characters.");

        var region = contract.Region;
        var minimumHourlyRate = await ValidateAndGetMinimumWageAsync(region, request.StartDate, cancellationToken);

        var maxDailyMinutes = ContractWorkingTimeHelper.ToMinutes(request.MaxDailyWorkingHours, "Maximum Daily Working Hours", isWeekly: false);
        var maxWeeklyMinutes = ContractWorkingTimeHelper.ToMinutes(request.MaxWeeklyWorkingHours, "Maximum Weekly Working Hours", isWeekly: true);
        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, request.StartDate);
        ContractWorkingTimeHelper.ValidateContractWorkingTime(maxDailyMinutes, maxWeeklyMinutes, applicableRule, request.StartDate);

        var oldSnapshot = new
        {
            contract.StartDate,
            contract.EndDate,
            contract.HourlyRate,
            contract.EmployeePositionSnapshot,
            contract.ContractTerms,
            contract.MaxDailyWorkingMinutes,
            contract.MaxWeeklyWorkingMinutes,
            MaxDailyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxDailyWorkingMinutes),
            MaxWeeklyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxWeeklyWorkingMinutes),
            contract.UpdatedAt
        };

        contract.StartDate = request.StartDate;
        contract.EndDate = request.EndDate;
        contract.HourlyRate = Math.Max(contract.HourlyRate, minimumHourlyRate);
        contract.EmployeePositionSnapshot = request.EmployeePosition.Trim();
        contract.ContractTerms = request.ContractTerms;
        contract.MaxDailyWorkingMinutes = maxDailyMinutes;
        contract.MaxWeeklyWorkingMinutes = maxWeeklyMinutes;
        contract.StaffRespondedAt = null;
        contract.StaffAcceptedAt = null;
        contract.ApprovedBy = null;
        contract.ApprovedAt = null;

        await repository.UpdateDraftAsync(contract, managerId, oldSnapshot, cancellationToken);
        return MapToDetailResponse(contract);
    }

    public Task<ManagerEmploymentContractDetailResponse> CancelDraftAsync(Guid managerId, int contractId,
        CancelEmploymentContractRequest request, CancellationToken cancellationToken = default)
        => CancelContractAsync(managerId, contractId, request, cancellationToken);

    public async Task<ManagerEmploymentContractDetailResponse> CancelContractAsync(Guid managerId, int contractId,
        CancelEmploymentContractRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
            throw new ArgumentException("Reason is required and must not exceed 500 characters.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        var reason = request.Reason.Trim();
        var wasSent = !string.Equals(contract.Status, "DRAFT", StringComparison.OrdinalIgnoreCase);

        var inShiftCheck = await repository.IsStaffCurrentlyInShiftAsync(contract.UserId, cancellationToken: cancellationToken);
        if (inShiftCheck.IsInShift)
            throw new InvalidOperationException($"Cannot cancel contract {contract.ContractNumber}. The employee is currently working in shift {inShiftCheck.ShiftInfo}. The contract can only be cancelled after the employee finishes their shift.");

        await repository.CancelContractAsync(contractId, managerId, reason, cancellationToken);

        contract.Status = "CANCELLED";
        contract.TerminationReason = reason;
        contract.TerminatedBy = managerId;
        contract.TerminatedAt = DateTime.UtcNow;
        contract.UpdatedAt = DateTime.UtcNow;

        if (wasSent)
        {
            try
            {
                var notification = new NotificationEntity
                {
                    NotificationType = "SYSTEM",
                    Title = "Employment Contract Cancelled",
                    Content = $"Employment contract {contract.ContractNumber} was cancelled by your manager before the start date. Reason: {reason}.",
                    CreatedBy = managerId,
                    TargetBranchId = contract.BranchId,
                    TargetType = "Branch",
                    Channels = new() { "InApp" },
                    TargetRoles = new(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    IsDeleted = false
                };
                await repository.AddNotificationAsync(notification, new[] { contract.UserId }, cancellationToken);

                if (_realtimePublisher != null)
                {
                    try
                    {
                        await _realtimePublisher.PublishAsync(contract.UserId, new RealtimeNotificationResponse
                        {
                            NotificationId = notification.NotificationId,
                            Title = notification.Title,
                            Message = notification.Content,
                            CreatedAt = notification.CreatedAt
                        });
                    }
                    catch { }
                }

                if (_adminRealtimePublisher != null)
                {
                    try
                    {
                        await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                        {
                            resource = "EmploymentContracts",
                            action = "CancelContract",
                            contractId = contract.ContractId,
                            contractNumber = contract.ContractNumber,
                            status = contract.Status,
                            userId = contract.UserId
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

        return MapToDetailResponse(contract);
    }

    public async Task<SendContractTerminationWarningResponse> SendTerminationWarningAsync(
        Guid managerId, int contractId, SendContractTerminationWarningRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length < 3 || request.Title.Trim().Length > 150)
            throw new ArgumentException("Warning notification title must be between 3 and 150 characters.");
        if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Trim().Length < 5 || request.Content.Trim().Length > 1000)
            throw new ArgumentException("Warning notification content must be between 5 and 1000 characters.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Termination warnings can only be sent for contracts with ACTIVE status.");

        var currentWarningCount = await repository.GetTerminationWarningCountAsync(contractId, cancellationToken);
        if (currentWarningCount >= 3)
            throw new InvalidOperationException("All 3 internal violation warning tracking slots have already been recorded for this contract.");

        short nextWarningNo = (short)(currentWarningCount + 1);

        var warningNotification = await repository.AddTerminationWarningAsync(
            contractId, managerId, request.Title.Trim(), request.Content.Trim(), nextWarningNo, cancellationToken);

        if (_realtimePublisher != null)
        {
            try
            {
                await _realtimePublisher.PublishAsync(contract.UserId, new RealtimeNotificationResponse
                {
                    NotificationId = warningNotification.NotificationId,
                    Title = warningNotification.Title,
                    Message = warningNotification.Content,
                    CreatedAt = warningNotification.CreatedAt
                });
            }
            catch { }
        }

        if (_adminRealtimePublisher != null)
        {
            try
            {
                await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                {
                    resource = "EmploymentContracts",
                    action = "TerminationWarning",
                    contractId = contract.ContractId,
                    contractNumber = contract.ContractNumber,
                    warningNo = nextWarningNo,
                    userId = contract.UserId
                });
            }
            catch { }
        }

        return new SendContractTerminationWarningResponse
        {
            NotificationId = warningNotification.NotificationId,
            ContractId = contractId,
            TerminationNoticeNo = nextWarningNo,
            Title = warningNotification.Title,
            Content = warningNotification.Content,
            CreatedAt = warningNotification.CreatedAt,
            SentWarningCount = nextWarningNo,
            CanRequestTermination = true
        };
    }

    public async Task<IReadOnlyList<ContractTerminationWarningDto>> GetTerminationWarningsAsync(
        Guid managerId, int contractId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        var warnings = await repository.GetTerminationWarningsByContractIdAsync(contractId, cancellationToken);

        return warnings.Select(w => new ContractTerminationWarningDto
        {
            NotificationId = w.NotificationId,
            ContractId = contract.ContractId,
            WarningNo = w.TerminationNoticeNo ?? 0,
            Title = w.Title,
            Content = w.Content,
            SentAt = w.CreatedAt,
            SentByManagerId = w.CreatedBy,
            SentByManagerName = w.CreatedByNavigation?.FullName ?? "Manager"
        }).ToList();
    }

    public async Task<ManagerEmploymentContractDetailResponse> TerminateContractAsync(Guid managerId, int contractId,
        TerminateEmploymentContractRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
            throw new ArgumentException("Reason is required and must not exceed 500 characters.");
        if (!request.LegalComplianceConfirmed)
            throw new ArgumentException("Manager must manually confirm compliance with Articles 34, 36, 122, and 125 of the Labor Code outside the system before recording contract termination.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only ACTIVE contracts can be terminated. Use Cancel contract for contracts that are not yet active.");

        // WS-02: Early termination is executed manually by the Manager after external compliance with
        // Articles 34, 36, 122, and 125 of the Labor Code; internal warning counts do not trigger or block termination.
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var effectiveDate = request.TerminationEffectiveDate ?? todayVn;
        if (effectiveDate < contract.StartDate)
            throw new ArgumentException("The termination date cannot precede the contract start date.");

        var nowUtc = DateTime.UtcNow;
        var effectiveDateTimeUtc = effectiveDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var reason = request.Reason.Trim();

        var inShiftCheck = await repository.IsStaffCurrentlyInShiftAsync(contract.UserId, cancellationToken: cancellationToken);
        if (inShiftCheck.IsInShift)
            throw new InvalidOperationException($"Cannot terminate contract {contract.ContractNumber}. The employee is currently working in shift {inShiftCheck.ShiftInfo}. The contract can only be terminated after the employee finishes their shift.");

        await repository.TerminateContractAsync(contractId, managerId, reason, effectiveDateTimeUtc, cancellationToken);

        contract.Status = "TERMINATED";
        contract.TerminationReason = reason;
        contract.TerminatedBy = managerId;
        contract.TerminatedAt = nowUtc;
        contract.TerminationEffectiveAt = effectiveDateTimeUtc;
        contract.UpdatedAt = nowUtc;

        try
        {
            var notification = new NotificationEntity
            {
                NotificationType = "SYSTEM",
                Title = "Employment Contract Terminated",
                Content = $"Employment contract {contract.ContractNumber} has been terminated by your manager. Effective date: {effectiveDate:dd/MM/yyyy}. Reason: {reason}.",
                CreatedBy = managerId,
                TargetBranchId = contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                IsDeleted = false
            };
            await repository.AddNotificationAsync(notification, new[] { contract.UserId }, cancellationToken);

            if (_realtimePublisher != null)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(contract.UserId, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "EmploymentContracts",
                        action = "TerminateContract",
                        contractId = contract.ContractId,
                        contractNumber = contract.ContractNumber,
                        status = contract.Status,
                        userId = contract.UserId
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }

        return MapToDetailResponse(contract);
    }

    public async Task<byte[]> GetPdfPreviewAsync(Guid managerId, int contractId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        return _pdfGenerator.GeneratePdf(contract, isPreview: true);
    }

    public async Task<ManagerEmploymentContractDetailResponse> SendContractAsync(Guid managerId, int contractId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");
        if (contract.Status != "DRAFT")
            throw new InvalidOperationException("Only draft contracts can be sent to staff.");

        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, contract.StartDate);
        ContractWorkingTimeHelper.ValidateContractWorkingTime(
            contract.MaxDailyWorkingMinutes,
            contract.MaxWeeklyWorkingMinutes,
            applicableRule,
            contract.StartDate,
            isApprovalOrSend: true);

        if (_cloudinaryService == null)
        {
            throw new InvalidOperationException("Contract storage is not configured. The contract PDF must be generated and uploaded before sending.");
        }

        var now = DateTime.UtcNow;
        var officialPdfBytes = _pdfGenerator.GeneratePdf(contract, isPreview: false);
        var templateVersion = string.IsNullOrWhiteSpace(contract.ContractTemplateVersion) ? "1.0" : IncrementVersion(contract.ContractTemplateVersion);
        var oldPdfPath = contract.ContractFilePath;
        var uploadKey = string.IsNullOrWhiteSpace(oldPdfPath)
            ? contract.ContractNumber
            : $"{contract.ContractNumber}_v{templateVersion}_{Guid.NewGuid().ToString("N")[..8]}";

        string publicId;
        try
        {
            publicId = await _cloudinaryService.UploadContractPdfAsync(uploadKey, officialPdfBytes);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Unable to upload the contract PDF: {ex.Message}", ex);
        }

        try
        {
            await repository.SendContractPdfAsync(contractId, publicId, templateVersion, now, now, managerId, cancellationToken);
        }
        catch (Exception)
        {
            if (!string.Equals(publicId, oldPdfPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _cloudinaryService.DeleteRawFileAsync(publicId);
                }
                catch (Exception cleanupEx)
                {
                    Console.WriteLine($"[Cloudinary Cleanup Error] Failed to delete orphan raw file '{publicId}': {cleanupEx.Message}");
                }
            }
            throw;
        }

        contract.ContractFilePath = publicId;
        contract.ContractTemplateVersion = templateVersion;
        contract.PdfGeneratedAt = now;
        contract.SentToStaffAt = now;
        contract.ApprovedBy = null;
        contract.ApprovedAt = null;
        contract.StaffRespondedAt = null;
        contract.StaffAcceptedAt = null;
        contract.Status = "PENDING_STAFF";
        contract.UpdatedAt = now;

        try
        {
            var notification = new NotificationEntity
            {
                NotificationType = "SYSTEM",
                Title = "New Employment Contract",
                Content = $"You have received a new employment contract {contract.ContractNumber}. Please review and respond to accept.",
                CreatedBy = managerId,
                TargetBranchId = contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false
            };
            await repository.AddNotificationAsync(notification, new[] { contract.UserId }, cancellationToken);

            if (_realtimePublisher != null)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(contract.UserId, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "EmploymentContracts",
                        action = "SendContract",
                        contractId = contract.ContractId,
                        contractNumber = contract.ContractNumber,
                        status = contract.Status,
                        userId = contract.UserId
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }

        return MapToDetailResponse(contract);
    }

    public async Task<ManagerEmploymentContractDetailResponse> ApproveContractAsync(Guid managerId, int contractId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");
        if (!string.Equals(contract.Status, "PENDING_MANAGER_APPROVAL", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only contracts in PENDING_MANAGER_APPROVAL status can be approved.");
        if (!contract.StaffAcceptedAt.HasValue)
            throw new InvalidOperationException("The employee has not accepted this contract yet.");

        var pendingCr = await repository.GetPendingChangeRequestByContractIdAsync(contractId, cancellationToken);
        if (pendingCr != null)
            throw new InvalidOperationException("Cannot approve the contract while a change request is pending review. Please review the change request first.");

        var todayVn = GetTodayVn();
        if (todayVn > contract.StartDate)
            throw new InvalidOperationException("The contract start date has passed. Please return the contract to draft, update the start date, and resend to staff.");

        var region = contract.Region ?? contract.Branch?.Region ?? manager.Branch?.Region;
        var minimumHourlyRate = await ValidateAndGetMinimumWageAsync(region, contract.StartDate, cancellationToken);
        if (contract.HourlyRate < minimumHourlyRate)
            throw new ArgumentException($"Hourly rate ({contract.HourlyRate:N0} VND/hour) cannot be lower than the regional minimum wage ({minimumHourlyRate:N0} VND/hour) effective on {contract.StartDate:yyyy-MM-dd}.");

        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, contract.StartDate);
        ContractWorkingTimeHelper.ValidateContractWorkingTime(
            contract.MaxDailyWorkingMinutes,
            contract.MaxWeeklyWorkingMinutes,
            applicableRule,
            contract.StartDate,
            isApprovalOrSend: true);

        if (!contract.ReplacesContractId.HasValue && await repository.HasActiveOrScheduledContractAsync(contract.UserId, cancellationToken))
            throw new InvalidOperationException("Staff already has an active or scheduled employment contract.");

        if (_cloudinaryService == null)
            throw new InvalidOperationException("Contract storage is not configured. The contract PDF must be generated and uploaded upon approval.");

        var now = DateTime.UtcNow;
        var newStatus = (todayVn == contract.StartDate) ? "ACTIVE" : "SCHEDULED";
        var templateVersion = string.IsNullOrWhiteSpace(contract.ContractTemplateVersion) ? "1.0" : IncrementVersion(contract.ContractTemplateVersion);
        var oldPdfPath = contract.ContractFilePath;
        var uploadKey = $"{contract.ContractNumber}_v{templateVersion}_{Guid.NewGuid().ToString("N")[..8]}";

        contract.ApprovedBy = managerId;
        contract.ApprovedByNavigation = manager;
        contract.ApprovedAt = now;
        contract.Status = newStatus;

        var officialPdfBytes = _pdfGenerator.GeneratePdf(contract, isPreview: false);

        string publicId;
        try
        {
            publicId = await _cloudinaryService.UploadContractPdfAsync(uploadKey, officialPdfBytes);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Unable to upload the approved contract PDF: {ex.Message}", ex);
        }

        try
        {
            await repository.ApproveContractAsync(contractId, managerId, newStatus, now, publicId, templateVersion, now, cancellationToken);
        }
        catch (Exception)
        {
            if (!string.Equals(publicId, oldPdfPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _cloudinaryService.DeleteRawFileAsync(publicId);
                }
                catch (Exception cleanupEx)
                {
                    Console.WriteLine($"[Cloudinary Cleanup Error] Failed to delete orphan raw file '{publicId}': {cleanupEx.Message}");
                }
            }
            throw;
        }

        try
        {
            var statusMsg = newStatus == "ACTIVE"
                ? "is now ACTIVE"
                : $"is SCHEDULED to take effect on {contract.StartDate:dd/MM/yyyy}";
            var notification = new NotificationEntity
            {
                NotificationType = "SYSTEM",
                Title = "Employment Contract Approved",
                Content = $"Your employment contract {contract.ContractNumber} has been approved by {manager.FullName} and {statusMsg}.",
                CreatedBy = managerId,
                TargetBranchId = contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false
            };
            await repository.AddNotificationAsync(notification, new[] { contract.UserId }, cancellationToken);

            if (_realtimePublisher != null)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(contract.UserId, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "EmploymentContracts",
                        action = "ApproveContract",
                        contractId = contract.ContractId,
                        contractNumber = contract.ContractNumber,
                        status = newStatus,
                        userId = contract.UserId
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }

        return await GetByIdAsync(managerId, contractId, cancellationToken);
    }

    public async Task<ManagerEmploymentContractDetailResponse> ReturnToDraftAsync(Guid managerId, int contractId, string? reason = null, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        await repository.ReturnToDraftAsync(contractId, managerId, reason, cancellationToken);

        if (_adminRealtimePublisher != null)
        {
            try
            {
                await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                {
                    resource = "EmploymentContracts",
                    action = "ReturnToDraft",
                    contractId = contract.ContractId,
                    contractNumber = contract.ContractNumber,
                    status = "DRAFT",
                    userId = contract.UserId
                });
            }
            catch { }
        }

        return await GetByIdAsync(managerId, contractId, cancellationToken);
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(Guid managerId, int contractId, bool isDownload, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("Contract does not belong to the Manager's branch.");

        if (string.IsNullOrWhiteSpace(contract.ContractFilePath))
            throw new KeyNotFoundException("The requested contract PDF file was not found.");

        if (_cloudinaryService == null)
            throw new InvalidOperationException("Cloudinary service is not configured.");

        var bytes = await _cloudinaryService.DownloadRawFileAsync(contract.ContractFilePath);
        var fileName = $"{contract.ContractNumber}.pdf";
        return (bytes, "application/pdf", fileName);
    }

    public async Task<PagedResponse<ManagerContractChangeRequestResponse>> GetChangeRequestsAsync(
        Guid managerId, string? status, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (pageNumber < 1)
            throw new ArgumentException("PageNumber must be greater than 0.");
        if (pageSize < 1 || pageSize > 100)
            throw new ArgumentException("PageSize must be between 1 and 100.");

        var (items, totalCount) = await repository.GetManagerChangeRequestsPagedAsync(
            manager.BranchId!.Value, status, pageNumber, pageSize, cancellationToken);

        var rules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var mapped = items.Select(cr => MapToManagerChangeRequestResponse(cr, rules)).ToList();
        return new PagedResponse<ManagerContractChangeRequestResponse>
        {
            Items = mapped,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = totalCount
        };
    }

    public async Task<ManagerContractChangeRequestResponse> GetChangeRequestByIdAsync(
        Guid managerId, int changeRequestId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (changeRequestId <= 0)
            throw new ArgumentException("ChangeRequestId must be greater than 0.");

        var cr = await repository.GetChangeRequestByIdAsync(changeRequestId, cancellationToken);
        if (cr == null)
            throw new KeyNotFoundException("Contract change request not found.");
        if (cr.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("The change request does not belong to your branch.");

        var rules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        return MapToManagerChangeRequestResponse(cr, rules);
    }

    public async Task<ManagerContractChangeRequestResponse> ApproveChangeRequestAsync(
        Guid managerId, int changeRequestId, ApproveContractChangeRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (changeRequestId <= 0)
            throw new ArgumentException("ChangeRequestId must be greater than 0.");

        var cr = await repository.GetChangeRequestByIdAsync(changeRequestId, cancellationToken);
        if (cr == null)
            throw new KeyNotFoundException("Contract change request not found.");
        if (cr.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("The change request does not belong to your branch.");
        if (cr.Status != "SUBMITTED")
            throw new InvalidOperationException("Only SUBMITTED change requests can be approved.");

        var contract = cr.Contract;
        var now = DateTime.UtcNow;

        var managerItemOverrides = request.Items?
            .Where(i => !string.IsNullOrWhiteSpace(i.FieldName) && !string.IsNullOrWhiteSpace(i.FinalValue))
            .GroupBy(i => i.FieldName.Trim().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last().FinalValue.Trim(), StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var appliedValues = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        var candidateStartDate = contract.StartDate;
        var candidateEndDate = contract.EndDate;
        var hasEndDateChange = false;
        var candidateHourlyRate = contract.HourlyRate;
        var candidatePosition = contract.EmployeePositionSnapshot;
        var candidateTerms = contract.ContractTerms;
        int? candidateDailyMinutes = contract.MaxDailyWorkingMinutes;
        int? candidateWeeklyMinutes = contract.MaxWeeklyWorkingMinutes;
        bool hasDailyChange = false;
        bool hasWeeklyChange = false;

        foreach (var item in cr.ContractChangeRequestItems)
        {
            var cleanField = item.FieldName.Trim().ToLowerInvariant();
            var staffProposed = DeserializeJsonString(item.ProposedValue) ?? item.ProposedValue;
            var finalValStr = managerItemOverrides.TryGetValue(cleanField, out var mgrVal) ? mgrVal : staffProposed;

            switch (cleanField)
            {
                case "startdate" or "start_date":
                    if (!DateOnly.TryParse(finalValStr, out var newStartDate))
                        throw new ArgumentException("StartDate must be a valid date.");
                    candidateStartDate = newStartDate;
                    appliedValues["StartDate"] = newStartDate.ToString("yyyy-MM-dd");
                    break;

                case "enddate" or "end_date":
                    hasEndDateChange = true;
                    if (string.IsNullOrWhiteSpace(finalValStr) || string.Equals(finalValStr, "null", StringComparison.OrdinalIgnoreCase))
                    {
                        candidateEndDate = null;
                        appliedValues["EndDate"] = null;
                    }
                    else if (DateOnly.TryParse(finalValStr, out var newEndDate))
                    {
                        candidateEndDate = newEndDate;
                        appliedValues["EndDate"] = newEndDate.ToString("yyyy-MM-dd");
                    }
                    else
                    {
                        throw new ArgumentException("EndDate must be a valid date.");
                    }
                    break;

                case "hourlyrate" or "hourly_rate":
                    if (decimal.TryParse(finalValStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var newRate) ||
                        decimal.TryParse(finalValStr, out newRate))
                    {
                        candidateHourlyRate = newRate;
                        appliedValues["HourlyRate"] = newRate;
                    }
                    else
                    {
                        throw new ArgumentException("HourlyRate must be a valid number.");
                    }
                    break;

                case "maxdailyworkinghours" or "max_daily_working_hours":
                    candidateDailyMinutes = ContractWorkingTimeHelper.ParseHoursToMinutes(finalValStr, "Maximum Daily Working Hours", isWeekly: false);
                    hasDailyChange = true;
                    appliedValues["MaxDailyWorkingHours"] = ContractWorkingTimeHelper.ToHours(candidateDailyMinutes);
                    break;

                case "maxweeklyworkinghours" or "max_weekly_working_hours":
                    candidateWeeklyMinutes = ContractWorkingTimeHelper.ParseHoursToMinutes(finalValStr, "Maximum Weekly Working Hours", isWeekly: true);
                    hasWeeklyChange = true;
                    appliedValues["MaxWeeklyWorkingHours"] = ContractWorkingTimeHelper.ToHours(candidateWeeklyMinutes);
                    break;

                case "employeeposition" or "position":
                    if (!string.IsNullOrWhiteSpace(finalValStr))
                    {
                        if (finalValStr.Length > 100)
                            throw new ArgumentException("The job title or position cannot exceed 100 characters.");
                        candidatePosition = finalValStr.Trim();
                        appliedValues["EmployeePosition"] = candidatePosition;
                    }
                    break;

                case "contractterms" or "terms":
                    candidateTerms = finalValStr.Trim();
                    appliedValues["ContractTerms"] = candidateTerms;
                    break;
            }
        }

        if (candidateEndDate.HasValue && candidateEndDate.Value <= candidateStartDate)
            throw new ArgumentException("The contract end date must be after the start date.");

        if (appliedValues.ContainsKey("HourlyRate") || appliedValues.ContainsKey("StartDate"))
        {
            var minWage = await repository.GetEffectiveRegionalMinimumWageAsync(contract.RegionId, candidateStartDate, cancellationToken)
                ?? await repository.GetRegionalMinimumWageAsync(contract.RegionId, candidateStartDate, cancellationToken)
                ?? await repository.GetBranchRegionalMinimumWageAsync(contract.BranchId, candidateStartDate, cancellationToken);

            if (minWage.HasValue && minWage.Value > 0 && candidateHourlyRate < minWage.Value)
            {
                throw new ArgumentException($"The hourly rate ({candidateHourlyRate:#,##0} VND/hour) cannot be below the regional minimum ({minWage.Value:#,##0} VND/hour) effective on {candidateStartDate:yyyy-MM-dd}.");
            }
        }

        var workingTimeRules = await repository.GetWorkingTimeRulesAsync(cancellationToken);
        var applicableRule = ContractWorkingTimeHelper.ResolveApplicableRule(workingTimeRules, candidateStartDate);
        if (hasDailyChange || hasWeeklyChange || candidateDailyMinutes.HasValue || candidateWeeklyMinutes.HasValue)
        {
            ContractWorkingTimeHelper.ValidateContractWorkingTime(
                candidateDailyMinutes,
                candidateWeeklyMinutes,
                applicableRule,
                candidateStartDate);
        }

        contract.StartDate = candidateStartDate;
        if (hasEndDateChange) contract.EndDate = candidateEndDate;
        contract.HourlyRate = candidateHourlyRate;
        contract.EmployeePositionSnapshot = candidatePosition;
        contract.ContractTerms = candidateTerms;
        contract.MaxDailyWorkingMinutes = candidateDailyMinutes;
        contract.MaxWeeklyWorkingMinutes = candidateWeeklyMinutes;

        var templateVersion = string.IsNullOrWhiteSpace(contract.ContractTemplateVersion) ? "1.0" : IncrementVersion(contract.ContractTemplateVersion);

        var oldPdfPath = contract.ContractFilePath;
        var officialPdfBytes = _pdfGenerator.GeneratePdf(contract, isPreview: false);
        string? newPdfPublicId = oldPdfPath;

        if (_cloudinaryService != null)
        {
            var uploadKey = string.IsNullOrWhiteSpace(oldPdfPath)
                ? contract.ContractNumber
                : $"{contract.ContractNumber}_v{templateVersion}_{Guid.NewGuid().ToString("N")[..8]}";
            try
            {
                newPdfPublicId = await _cloudinaryService.UploadContractPdfAsync(uploadKey, officialPdfBytes);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Unable to upload the revised contract PDF: {ex.Message}", ex);
            }
        }

        contract.ContractFilePath = newPdfPublicId;
        contract.ContractTemplateVersion = templateVersion;
        contract.PdfGeneratedAt = now;
        contract.SentToStaffAt = now;
        contract.ApprovedBy = null;
        contract.ApprovedAt = null;
        contract.StaffRespondedAt = null;
        contract.StaffAcceptedAt = null;
        contract.Status = "PENDING_STAFF";
        contract.UpdatedAt = now;

        var auditDetails = new
        {
            contractId = contract.ContractId,
            changeRequestId = changeRequestId,
            fromStatus = "PENDING_MANAGER_APPROVAL",
            toStatus = "PENDING_STAFF",
            reviewComment = request.ReviewComment?.Trim(),
            contractTemplateVersion = templateVersion,
            oldPdfPath = oldPdfPath,
            newPdfPath = newPdfPublicId,
            appliedFinalValues = appliedValues,
            note = $"The manager approved the change request. Version {templateVersion} was sent to the employee for acceptance."
        };

        await repository.ApproveChangeRequestWithContractUpdateAsync(
            changeRequestId, managerId, request.ReviewComment?.Trim(), contract, auditDetails, cancellationToken);

        cr.Status = "APPROVED";
        cr.ReviewedBy = managerId;
        cr.ReviewedAt = now;
        cr.ReviewComment = request.ReviewComment?.Trim();

        try
        {
            var notification = new NotificationEntity
            {
                NotificationType = "SYSTEM",
                Title = "Contract Change Request Approved",
                Content = $"Your adjustment request for contract {contract.ContractNumber} has been approved. Please review and accept version {templateVersion}.",
                CreatedBy = managerId,
                TargetBranchId = contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false
            };
            await repository.AddNotificationAsync(notification, new[] { cr.RequestedBy }, cancellationToken);

            if (_realtimePublisher != null)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(cr.RequestedBy, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "EmploymentContracts",
                        action = "ApproveChangeRequest",
                        contractId = contract.ContractId,
                        changeRequestId = changeRequestId,
                        contractNumber = contract.ContractNumber,
                        requestedBy = cr.RequestedBy
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }

        return MapToManagerChangeRequestResponse(cr, workingTimeRules);
    }

    public async Task<ManagerContractChangeRequestResponse> RejectChangeRequestAsync(
        Guid managerId, int changeRequestId, RejectContractChangeRequest request, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (changeRequestId <= 0)
            throw new ArgumentException("ChangeRequestId must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new ArgumentException("A rejection reason is required.");

        var cr = await repository.GetChangeRequestByIdAsync(changeRequestId, cancellationToken);
        if (cr == null)
            throw new KeyNotFoundException("Contract change request not found.");
        if (cr.Contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("The change request does not belong to your branch.");
        if (cr.Status != "SUBMITTED")
            throw new InvalidOperationException("Only SUBMITTED change requests can be rejected.");

        var reason = request.Reason.Trim();
        await repository.RejectChangeRequestAsync(changeRequestId, managerId, reason, cancellationToken);

        cr.Status = "REJECTED";
        cr.ReviewedBy = managerId;
        cr.ReviewedAt = DateTime.UtcNow;
        cr.ReviewComment = reason;

        try
        {
            var notification = new NotificationEntity
            {
                NotificationType = "SYSTEM",
                Title = "Contract Change Request Rejected",
                Content = $"Your adjustment request for contract {cr.Contract.ContractNumber} has been rejected. Reason: {reason}.",
                CreatedBy = managerId,
                TargetBranchId = cr.Contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                IsDeleted = false
            };
            await repository.AddNotificationAsync(notification, new[] { cr.RequestedBy }, cancellationToken);

            if (_realtimePublisher != null)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(cr.RequestedBy, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (_adminRealtimePublisher != null)
            {
                try
                {
                    await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "EmploymentContracts",
                        action = "RejectChangeRequest",
                        contractId = cr.Contract.ContractId,
                        changeRequestId = changeRequestId,
                        contractNumber = cr.Contract.ContractNumber,
                        requestedBy = cr.RequestedBy
                    });
                }
                catch { }
            }
        }
        catch
        {
            // Fail-safe notification logging
        }

        return MapToManagerChangeRequestResponse(cr);
    }

    public async Task<ManagerContractHistoryResponse> GetContractHistoryAsync(
        Guid managerId, int contractId, int pageNumber = 1, int pageSize = 20, string? sortOrder = "desc", CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (contractId <= 0)
            throw new ArgumentException("ContractId must be greater than 0.");

        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var contract = await repository.GetByIdAsync(contractId, cancellationToken);
        if (contract == null)
            throw new KeyNotFoundException("Employment contract not found.");
        if (contract.BranchId != manager.BranchId!.Value)
            throw new UnauthorizedAccessException("The contract does not belong to your branch.");

        var successor = await repository.GetSuccessorContractAsync(contractId, cancellationToken);
        EmploymentContract? predecessor = null;
        if (contract.ReplacesContractId.HasValue)
        {
            predecessor = await repository.GetByIdAsync(contract.ReplacesContractId.Value, cancellationToken);
        }

        var (auditLogs, totalCount) = await repository.GetContractAuditLogsPagedAsync(contractId, pageNumber, pageSize, sortOrder, cancellationToken);

        var items = auditLogs.Select(MapAuditLogToEntry).ToList();

        return new ManagerContractHistoryResponse
        {
            ContractId = contract.ContractId,
            ContractNumber = contract.ContractNumber,
            CurrentStatus = contract.Status,
            StaffUserId = contract.UserId,
            StaffFullName = contract.EmployeeFullNameSnapshot,
            BranchId = contract.BranchId,
            BranchName = contract.BranchNameSnapshot,
            ReplacesContractId = contract.ReplacesContractId,
            ReplacesContractNumber = predecessor?.ContractNumber,
            ReplacedByContractId = successor?.ContractId,
            ReplacedByContractNumber = successor?.ContractNumber,
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = totalCount
        };
    }

    private static ContractHistoryEntryDto MapAuditLogToEntry(AuditLog log) =>
        EmploymentContractAuditLogMapper.MapAuditLogToEntry(log);

    public async Task<IReadOnlyList<StaffContractHistoryItemResponse>> GetStaffContractHistoryAsync(
        Guid managerId, Guid staffUserId, CancellationToken cancellationToken = default)
    {
        var manager = await RequireManagerAsync(managerId, cancellationToken);
        if (staffUserId == Guid.Empty)
            throw new ArgumentException("StaffUserId is required.");

        var contracts = await repository.GetStaffContractsInBranchAsync(staffUserId, manager.BranchId!.Value, cancellationToken);
        return contracts.Select(c => new StaffContractHistoryItemResponse
        {
            ContractId = c.ContractId,
            ContractNumber = c.ContractNumber,
            Status = c.Status,
            StartDate = c.StartDate,
            EndDate = c.EndDate,
            HourlyRate = c.HourlyRate,
            EmployeePosition = c.EmployeePositionSnapshot,
            ReplacesContractId = c.ReplacesContractId,
            CreatedAt = c.CreatedAt,
            SentToStaffAt = c.SentToStaffAt,
            StaffAcceptedAt = c.StaffAcceptedAt,
            TerminatedAt = c.TerminatedAt,
            TerminationReason = c.TerminationReason,
            TerminationEffectiveAt = c.TerminationEffectiveAt
        }).ToList();
    }

    private async Task<decimal> ValidateAndGetMinimumWageAsync(Region? region, DateOnly startDate, CancellationToken cancellationToken)
    {
        if (region == null || !region.IsActive)
            throw new ArgumentException("Branch region must be active.");
        if (region.RegionalMinimumWageId == null)
            throw new ArgumentException("Region has no assigned minimum wage configuration.");

        var effectiveMinWage = await repository.GetEffectiveRegionalMinimumWageAsync(region.RegionId, startDate, cancellationToken);
        if (!effectiveMinWage.HasValue || effectiveMinWage.Value <= 0)
            throw new ArgumentException("Regional minimum wage must be ACTIVE or PUBLISH and effective on the contract start date.");

        return effectiveMinWage.Value;
    }

    private async Task<User> RequireManagerAsync(Guid managerId, CancellationToken cancellationToken)
    {
        var manager = await repository.GetCreationUserAsync(managerId, cancellationToken);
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

    private static ManagerEmploymentContractListItemResponse MapToListItemResponse(EmploymentContract contract) =>
        new()
        {
            ContractId = contract.ContractId,
            ContractNumber = contract.ContractNumber,
            Status = contract.Status,
            StartDate = contract.StartDate,
            EndDate = contract.EndDate,
            HourlyRate = contract.HourlyRate,
            MaxDailyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxDailyWorkingMinutes),
            MaxWeeklyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxWeeklyWorkingMinutes),
            EmployeePosition = contract.EmployeePositionSnapshot,
            BranchId = contract.BranchId,
            BranchName = contract.BranchNameSnapshot,
            RegionId = contract.RegionId,
            RegionName = contract.RegionNameSnapshot,
            StaffUserId = contract.UserId,
            EmployeeFullName = contract.EmployeeFullNameSnapshot,
            EmployeePhone = contract.EmployeePhoneSnapshot,
            EmployeeIdentityNo = contract.EmployeeIdentityNoSnapshot,
            CreatedAt = contract.CreatedAt,
            UpdatedAt = contract.UpdatedAt,
            TerminationReason = contract.TerminationReason,
            HasPdf = !string.IsNullOrWhiteSpace(contract.ContractFilePath)
        };

    private static ManagerEmploymentContractDetailResponse MapToDetailResponse(EmploymentContract contract)
    {
        var isCrPending = contract.ContractChangeRequest != null &&
                          (string.Equals(contract.ContractChangeRequest.Status, "SUBMITTED", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(contract.ContractChangeRequest.Status, "DRAFT", StringComparison.OrdinalIgnoreCase));

        return new()
        {
            ContractId = contract.ContractId,
            ContractNumber = contract.ContractNumber,
            Status = contract.Status,
            StartDate = contract.StartDate,
            EndDate = contract.EndDate,
            HourlyRate = contract.HourlyRate,
            MaxDailyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxDailyWorkingMinutes),
            MaxWeeklyWorkingHours = ContractWorkingTimeHelper.ToHours(contract.MaxWeeklyWorkingMinutes),
            ContractTerms = contract.ContractTerms,
            ReplacesContractId = contract.ReplacesContractId,
            StaffUserId = contract.UserId,
            EmployeeFullName = contract.EmployeeFullNameSnapshot,
            EmployeePhone = contract.EmployeePhoneSnapshot,
            EmployeeAddress = contract.EmployeeAddressSnapshot,
            EmployeeIdentityNo = contract.EmployeeIdentityNoSnapshot,
            EmployeePosition = contract.EmployeePositionSnapshot,
            BranchId = contract.BranchId,
            BranchName = contract.BranchNameSnapshot,
            BranchAddress = contract.BranchAddressSnapshot,
            RegionId = contract.RegionId,
            RegionName = contract.RegionNameSnapshot,
            CreatedBy = contract.CreatedBy,
            CreatedByManagerName = contract.CreatedByNavigation?.FullName,
            CreatedAt = contract.CreatedAt,
            UpdatedAt = contract.UpdatedAt,
            SentToStaffAt = contract.SentToStaffAt,
            StaffAcceptedAt = contract.StaffAcceptedAt,
            ApprovedBy = contract.ApprovedBy,
            ApprovedByManagerName = contract.ApprovedByNavigation?.FullName,
            ApprovedAt = contract.ApprovedAt,
            TerminationReason = contract.TerminationReason,
            TerminationEffectiveAt = contract.TerminationEffectiveAt,
            TerminatedBy = contract.TerminatedBy,
            TerminatedAt = contract.TerminatedAt,
            CancellationReason = contract.CancellationReason,
            CancelledAt = contract.CancelledAt,
            CancelledBy = contract.CancelledBy,
            ManagerRejectionComment = contract.ManagerRejectionComment,
            HasPdf = !string.IsNullOrWhiteSpace(contract.ContractFilePath),
            ContractTemplateVersion = contract.ContractTemplateVersion,
            OpenChangeRequestId = isCrPending ? contract.ContractChangeRequest!.ChangeRequestId : null,
            OpenChangeRequestStatus = isCrPending ? contract.ContractChangeRequest!.Status : null,
            HasPendingChangeRequest = isCrPending
        };
    }

    private static ManagerContractChangeRequestResponse MapToManagerChangeRequestResponse(
        ContractChangeRequest cr,
        IReadOnlyList<WorkingTimeRule>? rules = null)
    {
        var applicableRule = cr.Contract != null && rules != null
            ? ContractWorkingTimeHelper.ResolveApplicableRule(rules, cr.Contract.StartDate)
            : null;

        return new ManagerContractChangeRequestResponse
        {
            ChangeRequestId = cr.ChangeRequestId,
            ContractId = cr.ContractId,
            ContractNumber = cr.Contract?.ContractNumber ?? string.Empty,
            StaffUserId = cr.RequestedBy,
            StaffFullName = cr.RequestedByNavigation?.FullName ?? cr.Contract?.EmployeeFullNameSnapshot ?? string.Empty,
            RequestType = cr.RequestType,
            StaffComment = cr.StaffComment,
            Status = cr.Status,
            SubmittedAt = cr.SubmittedAt,
            ReviewedBy = cr.ReviewedBy,
            ReviewedByName = cr.ReviewedByNavigation?.FullName,
            ReviewedAt = cr.ReviewedAt,
            ReviewComment = cr.ReviewComment,
            CreatedAt = cr.CreatedAt,
            ContractStatus = cr.Contract?.Status,
            CurrentStartDate = cr.Contract?.StartDate,
            CurrentEndDate = cr.Contract?.EndDate,
            CurrentHourlyRate = cr.Contract?.HourlyRate,
            CurrentMaxDailyWorkingHours = ContractWorkingTimeHelper.ToHours(cr.Contract?.MaxDailyWorkingMinutes),
            CurrentMaxWeeklyWorkingHours = ContractWorkingTimeHelper.ToHours(cr.Contract?.MaxWeeklyWorkingMinutes),
            ApplicableMaxDailyHours = ContractWorkingTimeHelper.ToHours(applicableRule?.MaxDailyMinutes),
            ApplicableMaxWeeklyHours = ContractWorkingTimeHelper.ToHours(applicableRule?.MaxWeeklyMinutes),
            ApplicableWorkingTimeRuleName = applicableRule?.RuleName,
            CurrentEmployeePosition = cr.Contract?.EmployeePositionSnapshot,
            CurrentContractTerms = cr.Contract?.ContractTerms,
            BranchName = cr.Contract?.Branch?.BranchName ?? cr.Contract?.BranchNameSnapshot,
            ContractTemplateVersion = cr.Contract?.ContractTemplateVersion,
            RegionalMinimumWage = cr.Contract?.Region?.RegionalMinimumWage?.MinimumHourlyRate 
                ?? cr.Contract?.Branch?.Region?.RegionalMinimumWage?.MinimumHourlyRate,
            Items = cr.ContractChangeRequestItems.Select(i => new ContractChangeRequestItemDetailDto
            {
                ChangeRequestItemId = i.ChangeRequestItemId,
                FieldName = i.FieldName,
                OriginalValue = CleanRateString(i.FieldName, DeserializeJsonString(i.OriginalValue)),
                ProposedValue = CleanRateString(i.FieldName, DeserializeJsonString(i.ProposedValue) ?? i.ProposedValue) ?? string.Empty,
                Reason = i.Reason
            }).ToList()
        };
    }

    private static string? CleanRateString(string? fieldName, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        if (string.Equals(fieldName, "HourlyRate", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fieldName, "hourly_rate", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fieldName, "MaxDailyWorkingHours", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fieldName, "max_daily_working_hours", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fieldName, "MaxWeeklyWorkingHours", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fieldName, "max_weekly_working_hours", StringComparison.OrdinalIgnoreCase))
        {
            if (decimal.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d) ||
                decimal.TryParse(value, out d))
            {
                return d % 1 == 0 ? d.ToString("0") : d.ToString("0.##");
            }
        }
        return value;
    }

    private static string? DeserializeJsonString(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<string>(json);
        }
        catch
        {
            return json;
        }
    }

    private static string IncrementVersion(string currentVersion)
    {
        if (decimal.TryParse(currentVersion, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var ver))
        {
            return (ver + 0.1m).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
        return "1.1";
    }
}
