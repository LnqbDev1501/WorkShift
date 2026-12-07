using Microsoft.EntityFrameworkCore.Storage;
using WorkShiftManagement.DAL.Entities;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.DAL.Interfaces.Admin;

public interface IRoleTransferRepo
{
    Task<(IReadOnlyList<User> Items, int TotalCount)> GetInactiveCandidatesPagedAsync(
        int pageNumber,
        int pageSize,
        string? search,
        int? roleId,
        CancellationToken cancellationToken = default);

    Task<User?> GetUserForTransferAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Role>> GetTransferableRolesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Branch>> GetActiveBranchesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EmployeeType>> GetActiveEmployeeTypesAsync(CancellationToken cancellationToken = default);

    Task<Role?> GetActiveRoleByIdAsync(int roleId, CancellationToken cancellationToken = default);
    Task<bool> ActiveBranchExistsAsync(int branchId, CancellationToken cancellationToken = default);
    Task<bool> ActiveEmployeeTypeExistsAsync(int employeeTypeId, CancellationToken cancellationToken = default);
    Task<bool> IsRoleOccupiedInBranchAsync(int branchId, int roleId, Guid excludeUserId, CancellationToken cancellationToken = default);
    Task<bool> HasPendingPayrollAsync(int branchId, CancellationToken cancellationToken = default);
    Task<bool> HasOpenStaffContractsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> HasUpcomingStaffShiftsAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default);
    Task<bool> HasPendingStaffRequestsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetActiveBranchManagerIdsAsync(int branchId, CancellationToken cancellationToken = default);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
    void AddNotification(NotificationEntity notification);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
