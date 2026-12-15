using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using WorkShiftManagement.BLL.Caching;
using WorkShiftManagement.BLL.DTOs.Admin.Request;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Auth;
using WorkShiftManagement.BLL.Interfaces.Common;
using WorkShiftManagement.BLL.Interfaces.Realtime;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.BLL.Services.Admin;

public class RoleTransferService : IRoleTransferService
{
    private const string StaffRole = "STAFF";
    private const string ManagerRole = "MANAGER";
    private const string AccountantRole = "ACCOUNTANT";
    private const string ActiveStatus = "ACTIVE";
    private const string PendingStatus = "PENDING";
    private const string InactiveStatus = "INACTIVE";

    private static readonly HashSet<string> TransferableRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        StaffRole, ManagerRole, AccountantRole
    };

    private readonly IRoleTransferRepo _repo;
    private readonly IAuthService _authService;
    private readonly ILogger<RoleTransferService> _logger;
    private readonly IAdminRealtimePublisher _adminRealtimePublisher;
    private readonly INotificationRealtimePublisher _notificationRealtimePublisher;
    private readonly IAuditLogHelper? _auditLogHelper;
    private readonly IMemoryCache? _memoryCache;
    private readonly IUserSessionRevoker? _sessionRevoker;

    public RoleTransferService(
        IRoleTransferRepo repo,
        IAuthService authService,
        ILogger<RoleTransferService> logger,
        IAdminRealtimePublisher adminRealtimePublisher,
        INotificationRealtimePublisher notificationRealtimePublisher,
        IAuditLogHelper? auditLogHelper = null,
        IMemoryCache? memoryCache = null,
        IUserSessionRevoker? sessionRevoker = null)
    {
        _repo = repo;
        _authService = authService;
        _logger = logger;
        _adminRealtimePublisher = adminRealtimePublisher;
        _notificationRealtimePublisher = notificationRealtimePublisher;
        _auditLogHelper = auditLogHelper;
        _memoryCache = memoryCache;
        _sessionRevoker = sessionRevoker;
    }

    public async Task<RoleTransferCandidatePagedResponse> GetCandidatesAsync(
        GetRoleTransferCandidatesRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pageNumber = request.PageNumber < 1 ? 1 : request.PageNumber;
        var pageSize = request.PageSize is < 1 or > 100 ? 20 : request.PageSize;

        var (items, totalItems) = await _repo.GetInactiveCandidatesPagedAsync(
            pageNumber,
            pageSize,
            request.Search,
            request.RoleId,
            cancellationToken);

        return new RoleTransferCandidatePagedResponse
        {
            Items = items.Select(u => new RoleTransferCandidateItemResponse
            {
                UserId = u.UserId,
                FullName = u.FullName,
                Email = u.Email,
                Phone = u.Phone,
                AvatarUrl = u.AvatarUrl,
                CurrentRoleId = u.RoleId,
                CurrentRoleName = u.Role.RoleName,
                CurrentBranchId = u.BranchId,
                CurrentBranchName = u.Branch?.BranchName,
                EmployeeTypeId = u.EmployeeTypeId,
                EmployeeTypeName = u.EmployeeType?.TypeName,
                Status = u.Status,
                PreviousStatus = u.PreviousStatus,
                UpdatedAt = u.UpdatedAt
            }).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = totalItems,
            TotalPages = totalItems == 0 ? 0 : (int)Math.Ceiling(totalItems / (double)pageSize)
        };
    }

    public async Task<RoleTransferMetadataResponse> GetMetadataAsync(CancellationToken cancellationToken = default)
    {
        var roles = await _repo.GetTransferableRolesAsync(cancellationToken);
        var branches = await _repo.GetActiveBranchesAsync(cancellationToken);
        var employeeTypes = await _repo.GetActiveEmployeeTypesAsync(cancellationToken);

        return new RoleTransferMetadataResponse
        {
            Roles = roles.Select(r => new RoleResponse
            {
                RoleId = r.RoleId,
                RoleName = r.RoleName,
                Description = r.Description
            }).ToList(),
            Branches = branches.Select(b => new RoleTransferOptionResponse
            {
                Id = b.BranchId,
                Name = b.BranchName
            }).ToList(),
            EmployeeTypes = employeeTypes.Select(e => new RoleTransferOptionResponse
            {
                Id = e.EmployeeTypeId,
                Name = e.TypeName
            }).ToList()
        };
    }

    public async Task<ExecuteRoleTransferResponse> TransferRoleAsync(
        Guid userId,
        ExecuteRoleTransferRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("UserId is required.");
        ArgumentNullException.ThrowIfNull(request);

        var user = await _repo.GetUserForTransferAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("User not found.");

        if (!user.Status.Equals(InactiveStatus, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only INACTIVE accounts can be transferred between roles.");

        var currentRoleName = user.Role.RoleName.Trim().ToUpperInvariant();
        if (!TransferableRoles.Contains(currentRoleName))
            throw new InvalidOperationException("Only Staff, Manager, or Accountant accounts can be transferred.");

        var targetRole = await _repo.GetActiveRoleByIdAsync(request.TargetRoleId, cancellationToken)
            ?? throw new ArgumentException("Target role does not exist or is inactive.");

        var targetRoleName = targetRole.RoleName.Trim().ToUpperInvariant();
        if (!TransferableRoles.Contains(targetRoleName))
            throw new ArgumentException("Target role must be Staff, Manager, or Accountant.");

        if (targetRole.RoleId == user.RoleId)
            throw new ArgumentException("Target role must be different from the current role.");

        if (!await _repo.ActiveBranchExistsAsync(request.TargetBranchId, cancellationToken))
            throw new ArgumentException("Target branch does not exist or is inactive.");

        // Direction-specific validations
        if (targetRoleName == StaffRole)
        {
            if (currentRoleName == AccountantRole && user.BranchId.HasValue
                && await _repo.HasPendingPayrollAsync(user.BranchId.Value, cancellationToken))
            {
                throw new InvalidOperationException("Cannot transfer this Accountant because their previous branch still has pending payroll processing.");
            }

            if (!request.EmployeeTypeId.HasValue || request.EmployeeTypeId.Value <= 0)
                throw new ArgumentException("EmployeeTypeId is required when transferring to Staff.");

            if (!await _repo.ActiveEmployeeTypeExistsAsync(request.EmployeeTypeId.Value, cancellationToken))
                throw new ArgumentException("Selected Employee Type does not exist or is inactive.");
        }
        else
        {
            if (await _repo.HasOpenStaffContractsAsync(userId, cancellationToken))
                throw new InvalidOperationException("Cannot transfer this Staff account while open employment contracts (DRAFT, PENDING, SCHEDULED, or ACTIVE) still exist.");

            if (await _repo.HasUpcomingStaffShiftsAsync(userId, DateTime.UtcNow, cancellationToken))
                throw new InvalidOperationException("Cannot transfer this Staff account while upcoming scheduled shifts remain active.");

            if (await _repo.HasPendingStaffRequestsAsync(userId, cancellationToken))
                throw new InvalidOperationException("Cannot transfer this Staff account while pending employee or shift swap requests still exist.");
        }

        // Determine restored status safely: keep PENDING if account never set up password yet
        var prevStatus = user.PreviousStatus?.Trim().ToUpperInvariant();
        var nextStatus = prevStatus == PendingStatus ? PendingStatus : ActiveStatus;

        var oldBranchId = user.BranchId;
        var now = DateTime.UtcNow;

        using var transaction = await _repo.BeginTransactionAsync(cancellationToken);

        // Re-check branch role occupancy inside transaction to prevent concurrent double-assignment
        if (targetRoleName is ManagerRole or AccountantRole
            && await _repo.IsRoleOccupiedInBranchAsync(request.TargetBranchId, targetRole.RoleId, userId, cancellationToken))
        {
            throw new InvalidOperationException($"The target branch already has an active {targetRole.RoleName}.");
        }

        var unbannedOnSupabase = false;
        try
        {
            await _authService.UnbanUserAsync(userId);
            unbannedOnSupabase = true;

            user.PreviousBranchId = oldBranchId;
            user.BranchId = request.TargetBranchId;
            user.RoleId = targetRole.RoleId;
            user.EmployeeTypeId = targetRoleName == StaffRole ? request.EmployeeTypeId : null;
            user.Status = nextStatus;
            user.PreviousStatus = null;
            user.DeletedAt = null;
            user.UpdatedAt = now;

            // InApp notification for transferred user
            var userNotification = new NotificationEntity
            {
                Title = "Role Transferred",
                Content = $"Your account has been transferred from {user.Role.RoleName} to {targetRole.RoleName} and set to {nextStatus}.",
                NotificationType = "SYSTEM",
                CreatedBy = adminUserId != Guid.Empty ? adminUserId : userId,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false,
                TargetType = "Custom",
                TargetBranchId = null,
                Channels = new List<string> { "InApp" },
                TargetRoles = new List<string> { targetRoleName }
            };
            userNotification.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                IsRead = false,
                IsDeleted = false,
                CreatedAt = now
            });
            _repo.AddNotification(userNotification);

            // Also notify active Manager(s) at target branch when transferring to STAFF
            var notifiedManagers = new List<(Guid ManagerId, NotificationEntity Entity)>();
            if (targetRoleName == StaffRole)
            {
                var managerIds = await _repo.GetActiveBranchManagerIdsAsync(request.TargetBranchId, cancellationToken);
                if (managerIds.Count > 0)
                {
                    var mgrNotif = new NotificationEntity
                    {
                        Title = "New Staff Transferred to Branch",
                        Content = $"{user.FullName} has been transferred to Staff in your branch and is ready for contract assignment.",
                        NotificationType = "SYSTEM",
                        CreatedBy = adminUserId != Guid.Empty ? adminUserId : userId,
                        CreatedAt = now,
                        UpdatedAt = now,
                        IsDeleted = false,
                        TargetType = "Custom",
                        TargetBranchId = request.TargetBranchId,
                        Channels = new List<string> { "InApp" },
                        TargetRoles = new List<string> { ManagerRole }
                    };
                    foreach (var mgrId in managerIds)
                    {
                        mgrNotif.UserNotifications.Add(new UserNotification
                        {
                            UserId = mgrId,
                            IsRead = false,
                            IsDeleted = false,
                            CreatedAt = now
                        });
                        notifiedManagers.Add((mgrId, mgrNotif));
                    }
                    _repo.AddNotification(mgrNotif);
                }
            }

            await _repo.SaveChangesAsync(cancellationToken);

            if (_auditLogHelper is not null)
            {
                await _auditLogHelper.LogAsync(
                    action: "TRANSFER_USER_ROLE",
                    tableName: "users",
                    recordId: userId.ToString(),
                    oldValue: new { Role = currentRoleName, BranchId = oldBranchId, Status = InactiveStatus },
                    newValue: new { Role = targetRoleName, BranchId = request.TargetBranchId, EmployeeTypeId = user.EmployeeTypeId, Status = nextStatus });
            }

            await transaction.CommitAsync(cancellationToken);

            // Post-commit cache & session invalidation + realtime events
            _memoryCache?.Remove(WorkShiftCacheKeys.UserRole(userId));

            if (_sessionRevoker is not null)
            {
                await _sessionRevoker.RevokeAsync(userId, "USER_ROLE_TRANSFERRED");
            }

            try
            {
                await _notificationRealtimePublisher.PublishAsync(userId, new RealtimeNotificationResponse
                {
                    NotificationId = userNotification.NotificationId,
                    Title = userNotification.Title,
                    Message = userNotification.Content,
                    CreatedAt = userNotification.CreatedAt
                });
                foreach (var (mgrId, mgrNotif) in notifiedManagers)
                {
                    await _notificationRealtimePublisher.PublishAsync(mgrId, new RealtimeNotificationResponse
                    {
                        NotificationId = mgrNotif.NotificationId,
                        Title = mgrNotif.Title,
                        Message = mgrNotif.Content,
                        CreatedAt = mgrNotif.CreatedAt
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish realtime notification for role transfer of user {UserId}", userId);
            }

            try
            {
                await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new { action = "ROLE_TRANSFERRED", userId });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish admin data changed event for role transfer of user {UserId}", userId);
            }

            return new ExecuteRoleTransferResponse
            {
                UserId = user.UserId,
                FullName = user.FullName,
                PreviousRoleName = currentRoleName,
                NewRoleName = targetRole.RoleName,
                PreviousBranchId = oldBranchId,
                NewBranchId = request.TargetBranchId,
                NewStatus = nextStatus,
                TransferredAt = now
            };
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (unbannedOnSupabase)
            {
                try
                {
                    await _authService.BanUserAsync(userId);
                }
                catch (Exception rebanEx)
                {
                    _logger.LogError(rebanEx, "Failed to re-ban Supabase user {UserId} after role transfer failure", userId);
                }
            }
            throw;
        }
    }

    public async Task<ExecuteRoleTransferResponse> TransferStaffBranchAsync(
        Guid userId,
        ExecuteBranchTransferRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("UserId is required.");
        ArgumentNullException.ThrowIfNull(request);
        if (request.TargetBranchId <= 0)
            throw new ArgumentException("TargetBranchId is required.");

        var user = await _repo.GetUserForTransferAsync(userId, cancellationToken)
            ?? throw new KeyNotFoundException("User not found.");

        if (!user.Status.Equals(InactiveStatus, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only INACTIVE Staff accounts can be transferred to another branch.");

        var currentRoleName = user.Role.RoleName.Trim().ToUpperInvariant();
        if (currentRoleName != StaffRole)
            throw new InvalidOperationException("Branch transfer is only available for Staff accounts.");

        if (user.BranchId == request.TargetBranchId)
            throw new ArgumentException("Target branch must be different from the current branch.");

        if (!await _repo.ActiveBranchExistsAsync(request.TargetBranchId, cancellationToken))
            throw new ArgumentException("Target branch does not exist or is inactive.");

        int? targetEmployeeTypeId = request.EmployeeTypeId is > 0
            ? request.EmployeeTypeId.Value
            : user.EmployeeTypeId;

        if (!targetEmployeeTypeId.HasValue || targetEmployeeTypeId.Value <= 0)
            throw new ArgumentException("EmployeeTypeId is required for Staff branch transfer.");

        if (!await _repo.ActiveEmployeeTypeExistsAsync(targetEmployeeTypeId.Value, cancellationToken))
            throw new ArgumentException("Selected Employee Type does not exist or is inactive.");

        if (await _repo.HasOpenStaffContractsAsync(userId, cancellationToken))
            throw new InvalidOperationException("Cannot transfer this Staff account while open employment contracts (DRAFT, PENDING, SCHEDULED, or ACTIVE) still exist.");

        if (await _repo.HasUpcomingStaffShiftsAsync(userId, DateTime.UtcNow, cancellationToken))
            throw new InvalidOperationException("Cannot transfer this Staff account while upcoming scheduled shifts remain active.");

        if (await _repo.HasPendingStaffRequestsAsync(userId, cancellationToken))
            throw new InvalidOperationException("Cannot transfer this Staff account while pending employee or shift swap requests still exist.");

        var prevStatus = user.PreviousStatus?.Trim().ToUpperInvariant();
        var nextStatus = prevStatus == PendingStatus ? PendingStatus : ActiveStatus;

        var oldBranchId = user.BranchId;
        var now = DateTime.UtcNow;

        using var transaction = await _repo.BeginTransactionAsync(cancellationToken);

        var unbannedOnSupabase = false;
        try
        {
            await _authService.UnbanUserAsync(userId);
            unbannedOnSupabase = true;

            user.PreviousBranchId = oldBranchId;
            user.BranchId = request.TargetBranchId;
            user.EmployeeTypeId = targetEmployeeTypeId;
            user.Status = nextStatus;
            user.PreviousStatus = null;
            user.DeletedAt = null;
            user.UpdatedAt = now;

            var userNotification = new NotificationEntity
            {
                Title = "Branch Transferred",
                Content = $"Your Staff account has been transferred to a new branch and set to {nextStatus}.",
                NotificationType = "SYSTEM",
                CreatedBy = adminUserId != Guid.Empty ? adminUserId : userId,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false,
                TargetType = "Custom",
                TargetBranchId = null,
                Channels = new List<string> { "InApp" },
                TargetRoles = new List<string> { StaffRole }
            };
            userNotification.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                IsRead = false,
                IsDeleted = false,
                CreatedAt = now
            });
            _repo.AddNotification(userNotification);

            var notifiedManagers = new List<(Guid ManagerId, NotificationEntity Entity)>();
            var managerIds = await _repo.GetActiveBranchManagerIdsAsync(request.TargetBranchId, cancellationToken);
            if (managerIds.Count > 0)
            {
                var mgrNotif = new NotificationEntity
                {
                    Title = "New Staff Transferred to Branch",
                    Content = $"{user.FullName} has been transferred to Staff in your branch and is ready for contract assignment.",
                    NotificationType = "SYSTEM",
                    CreatedBy = adminUserId != Guid.Empty ? adminUserId : userId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    IsDeleted = false,
                    TargetType = "Custom",
                    TargetBranchId = request.TargetBranchId,
                    Channels = new List<string> { "InApp" },
                    TargetRoles = new List<string> { ManagerRole }
                };
                foreach (var mgrId in managerIds)
                {
                    mgrNotif.UserNotifications.Add(new UserNotification
                    {
                        UserId = mgrId,
                        IsRead = false,
                        IsDeleted = false,
                        CreatedAt = now
                    });
                    notifiedManagers.Add((mgrId, mgrNotif));
                }
                _repo.AddNotification(mgrNotif);
            }

            await _repo.SaveChangesAsync(cancellationToken);

            if (_auditLogHelper is not null)
            {
                await _auditLogHelper.LogAsync(
                    action: "TRANSFER_STAFF_BRANCH",
                    tableName: "users",
                    recordId: userId.ToString(),
                    oldValue: new { Role = currentRoleName, BranchId = oldBranchId, Status = InactiveStatus },
                    newValue: new { Role = currentRoleName, BranchId = request.TargetBranchId, EmployeeTypeId = user.EmployeeTypeId, Status = nextStatus });
            }

            await transaction.CommitAsync(cancellationToken);

            _memoryCache?.Remove(WorkShiftCacheKeys.UserRole(userId));

            if (_sessionRevoker is not null)
            {
                await _sessionRevoker.RevokeAsync(userId, "STAFF_BRANCH_TRANSFERRED");
            }

            try
            {
                await _notificationRealtimePublisher.PublishAsync(userId, new RealtimeNotificationResponse
                {
                    NotificationId = userNotification.NotificationId,
                    Title = userNotification.Title,
                    Message = userNotification.Content,
                    CreatedAt = userNotification.CreatedAt
                });
                foreach (var (mgrId, mgrNotif) in notifiedManagers)
                {
                    await _notificationRealtimePublisher.PublishAsync(mgrId, new RealtimeNotificationResponse
                    {
                        NotificationId = mgrNotif.NotificationId,
                        Title = mgrNotif.Title,
                        Message = mgrNotif.Content,
                        CreatedAt = mgrNotif.CreatedAt
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish realtime notification for branch transfer of staff {UserId}", userId);
            }

            try
            {
                await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged, new { action = "STAFF_BRANCH_TRANSFERRED", userId });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish admin data changed event for branch transfer of staff {UserId}", userId);
            }

            return new ExecuteRoleTransferResponse
            {
                UserId = user.UserId,
                FullName = user.FullName,
                PreviousRoleName = currentRoleName,
                NewRoleName = user.Role.RoleName,
                PreviousBranchId = oldBranchId,
                NewBranchId = request.TargetBranchId,
                NewStatus = nextStatus,
                TransferredAt = now
            };
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (unbannedOnSupabase)
            {
                try
                {
                    await _authService.BanUserAsync(userId);
                }
                catch (Exception rebanEx)
                {
                    _logger.LogError(rebanEx, "Failed to re-ban Supabase user {UserId} after branch transfer failure", userId);
                }
            }
            throw;
        }
    }
}
