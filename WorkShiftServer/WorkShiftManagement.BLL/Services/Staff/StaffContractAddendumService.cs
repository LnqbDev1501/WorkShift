using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.DTOs.Staff.Response;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Realtime;
using WorkShiftManagement.BLL.Interfaces.Staff;
using WorkShiftManagement.BLL.Interfaces.Upload;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.BLL.Services.Staff;

public class StaffContractAddendumService(
    IContractAddendumRepo repository,
    ICloudinaryService? cloudinaryService = null,
    INotificationRealtimePublisher? realtimePublisher = null,
    IAdminRealtimePublisher? adminRealtimePublisher = null) : IStaffContractAddendumService
{
    public async Task<IReadOnlyList<StaffContractAddendumResponse>> GetByContractIdAsync(Guid staffUserId, int contractId, CancellationToken cancellationToken = default)
    {
        var contract = await repository.GetContractForAddendumAsync(contractId, cancellationToken)
            ?? throw new KeyNotFoundException("Employment contract was not found.");
        if (contract.UserId != staffUserId)
            throw new UnauthorizedAccessException("You do not have permission to view addendums for this contract.");

        var items = await repository.GetStaffAddendumsByContractIdAsync(contractId, staffUserId, cancellationToken);
        return items.Select(MapToStaffResponse).ToList();
    }

    public async Task<StaffContractAddendumResponse> GetByIdAsync(Guid staffUserId, int addendumId, CancellationToken cancellationToken = default)
    {
        var addendum = await repository.GetStaffAddendumByIdAsync(addendumId, staffUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found or has not been sent yet.");
        return MapToStaffResponse(addendum);
    }

    public async Task<StaffContractAddendumResponse> AcceptAsync(Guid staffUserId, int addendumId, CancellationToken cancellationToken = default)
    {
        var addendum = await repository.GetStaffAddendumByIdAsync(addendumId, staffUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found or has not been sent yet.");

        if (addendum.Contract == null || !string.Equals(addendum.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot accept this addendum because the parent employment contract is no longer ACTIVE.");

        if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase)
            && addendum.RegionalMinimumWage != null
            && addendum.RegionalMinimumWage.Status is not ("ACTIVE" or "PUBLISH"))
        {
            throw new InvalidOperationException($"Cannot accept this addendum because the related regional minimum wage has status '{addendum.RegionalMinimumWage.Status}'.");
        }

        var now = DateTime.UtcNow;
        await repository.StaffAcceptAsync(addendumId, staffUserId, now, cancellationToken);

        await TryNotifyManagerAsync(
            staffUserId: staffUserId,
            addendum: addendum,
            notificationType: "CONTRACT_ADDENDUM_ACCEPTED",
            title: "Staff Accepted Contract Addendum",
            content: $"{addendum.Contract.EmployeeFullNameSnapshot} has accepted contract addendum {addendum.AddendumNumber}. Please review and give final approval.",
            action: "StaffAcceptAddendum",
            status: "PENDING_MANAGER_APPROVAL",
            nowUtc: now,
            cancellationToken: cancellationToken);

        return await GetByIdAsync(staffUserId, addendumId, cancellationToken);
    }

    public async Task<StaffContractAddendumResponse> RejectAsync(Guid staffUserId, int addendumId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Rejection reason is required.");

        var addendum = await repository.GetStaffAddendumByIdAsync(addendumId, staffUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found or has not been sent yet.");

        if (addendum.Contract == null || !string.Equals(addendum.Contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot reject this addendum because the parent employment contract is no longer ACTIVE.");

        var cleanReason = reason.Trim();
        var now = DateTime.UtcNow;
        await repository.StaffRejectAsync(addendumId, staffUserId, cleanReason, now, cancellationToken);

        await TryNotifyManagerAsync(
            staffUserId: staffUserId,
            addendum: addendum,
            notificationType: "CONTRACT_ADDENDUM_REJECTED",
            title: "Staff Rejected Contract Addendum",
            content: $"{addendum.Contract.EmployeeFullNameSnapshot} has rejected contract addendum {addendum.AddendumNumber}. Reason: {cleanReason}",
            action: "StaffRejectAddendum",
            status: "REJECTED",
            nowUtc: now,
            cancellationToken: cancellationToken);

        return await GetByIdAsync(staffUserId, addendumId, cancellationToken);
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(Guid staffUserId, int addendumId, bool isDownload, CancellationToken cancellationToken = default)
    {
        var addendum = await repository.GetStaffAddendumByIdAsync(addendumId, staffUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Contract addendum was not found or has not been sent yet.");
        if (string.IsNullOrWhiteSpace(addendum.FilePath))
            throw new InvalidOperationException("Addendum PDF is not available.");
        if (cloudinaryService == null)
            throw new InvalidOperationException("Addendum storage is not configured.");

        var bytes = await cloudinaryService.DownloadRawFileAsync(addendum.FilePath);
        return (bytes, "application/pdf", $"{addendum.AddendumNumber}.pdf");
    }

    private async Task TryNotifyManagerAsync(
        Guid staffUserId,
        ContractAddendum addendum,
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
            var managerRecipientId = addendum.CreatedBy;
            var notification = new NotificationEntity
            {
                NotificationType = notificationType,
                Title = title,
                Content = content,
                CreatedBy = staffUserId,
                TargetBranchId = addendum.Contract.BranchId,
                TargetType = "Branch",
                Channels = new() { "InApp" },
                TargetRoles = new(),
                ContractId = addendum.ContractId,
                AddendumId = addendum.AddendumId,
                RegionalMinimumWageId = addendum.RegionalMinimumWageId,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                IsDeleted = false
            };

            await repository.AddNotificationAsync(notification, new[] { managerRecipientId }, cancellationToken);

            if (realtimePublisher != null)
            {
                try
                {
                    await realtimePublisher.PublishAsync(managerRecipientId, new RealtimeNotificationResponse
                    {
                        NotificationId = notification.NotificationId,
                        Title = notification.Title,
                        Message = notification.Content,
                        CreatedAt = notification.CreatedAt
                    });
                }
                catch { }
            }

            if (adminRealtimePublisher != null)
            {
                try
                {
                    await adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new
                    {
                        resource = "ContractAddendums",
                        action,
                        contractId = addendum.ContractId,
                        addendumId = addendum.AddendumId,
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

    private static StaffContractAddendumResponse MapToStaffResponse(ContractAddendum a)
    {
        var isPendingStaff = string.Equals(a.Status, "PENDING_STAFF", StringComparison.OrdinalIgnoreCase);
        return new StaffContractAddendumResponse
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
            Status = a.Status,
            HasPdf = !string.IsNullOrWhiteSpace(a.FilePath),
            TemplateVersion = a.TemplateVersion,
            CreatedByManagerName = a.CreatedByNavigation?.FullName,
            CreatedAt = a.CreatedAt,
            SentToStaffAt = a.SentToStaffAt,
            StaffAcceptedAt = a.StaffAcceptedAt,
            StaffRejectedAt = a.StaffRejectedAt,
            StaffRejectionReason = a.StaffRejectionReason,
            ApprovedByManagerName = a.ApprovedByNavigation?.FullName,
            ApprovedAt = a.ApprovedAt,
            CancelledAt = a.CancelledAt,
            CancellationReason = a.CancellationReason,
            CanAccept = isPendingStaff,
            CanReject = isPendingStaff
        };
    }
}
