using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WorkShiftManagement.DAL.Data;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Admin;
using NotificationEntity = WorkShiftManagement.DAL.Entities.Notification;

namespace WorkShiftManagement.DAL.Repositories.Admin;

public class RoleTransferRepo : IRoleTransferRepo
{
    private readonly AppDbContext _context;

    public RoleTransferRepo(AppDbContext context)
    {
        _context = context;
    }

    public async Task<(IReadOnlyList<User> Items, int TotalCount)> GetInactiveCandidatesPagedAsync(
        int pageNumber,
        int pageSize,
        string? search,
        int? roleId,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Users
            .AsNoTracking()
            .Where(u => u.Status == "INACTIVE"
                        && (u.Role.RoleName.ToUpper() == "STAFF"
                            || u.Role.RoleName.ToUpper() == "MANAGER"
                            || u.Role.RoleName.ToUpper() == "ACCOUNTANT"));

        if (roleId.HasValue)
        {
            query = query.Where(u => u.RoleId == roleId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, pattern)
                || EF.Functions.ILike(u.Email, pattern)
                || EF.Functions.ILike(u.Phone, pattern));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Include(u => u.Role)
            .Include(u => u.Branch)
            .Include(u => u.PreviousBranch)
            .Include(u => u.EmployeeType)
            .OrderByDescending(u => u.UpdatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<User?> GetUserForTransferAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .Include(u => u.Role)
            .Include(u => u.Branch)
            .Include(u => u.EmployeeType)
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
    }

    public async Task<IReadOnlyList<Role>> GetTransferableRolesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Roles
            .AsNoTracking()
            .Where(r => r.Status == "ACTIVE"
                     && (r.RoleName.ToUpper() == "STAFF"
                         || r.RoleName.ToUpper() == "MANAGER"
                         || r.RoleName.ToUpper() == "ACCOUNTANT"))
            .OrderBy(r => r.RoleId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Branch>> GetActiveBranchesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Branches
            .AsNoTracking()
            .Where(b => b.Status == "ACTIVE")
            .OrderBy(b => b.BranchName)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeType>> GetActiveEmployeeTypesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.EmployeeTypes
            .AsNoTracking()
            .Where(e => e.Status == "ACTIVE")
            .OrderBy(e => e.TypeName)
            .ToListAsync(cancellationToken);
    }

    public async Task<Role?> GetActiveRoleByIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        return await _context.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.RoleId == roleId && r.Status == "ACTIVE", cancellationToken);
    }

    public async Task<bool> ActiveBranchExistsAsync(int branchId, CancellationToken cancellationToken = default)
    {
        return await _context.Branches
            .AsNoTracking()
            .AnyAsync(b => b.BranchId == branchId && b.Status == "ACTIVE", cancellationToken);
    }

    public async Task<bool> ActiveEmployeeTypeExistsAsync(int employeeTypeId, CancellationToken cancellationToken = default)
    {
        return await _context.EmployeeTypes
            .AsNoTracking()
            .AnyAsync(e => e.EmployeeTypeId == employeeTypeId && e.Status == "ACTIVE", cancellationToken);
    }

    public async Task<bool> IsRoleOccupiedInBranchAsync(int branchId, int roleId, Guid excludeUserId, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .AnyAsync(u => u.UserId != excludeUserId
                        && u.BranchId == branchId
                        && u.RoleId == roleId
                        && u.Status != "INACTIVE"
                        && u.DeletedAt == null, cancellationToken);
    }

    public async Task<bool> HasPendingPayrollAsync(int branchId, CancellationToken cancellationToken = default)
    {
        var hasPeriods = await _context.PayrollPeriods
            .AsNoTracking()
            .AnyAsync(p => p.BranchId == branchId
                        && (p.Status == "CALCULATED" || p.Status == "SUBMITTED" || p.Status == "REVISION_REQUIRED"), cancellationToken);

        var hasPayrolls = await _context.Payrolls
            .AsNoTracking()
            .AnyAsync(p => p.BranchId == branchId
                        && (p.Status == "CALCULATED" || p.Status == "SUBMITTED" || p.Status == "REJECTED"), cancellationToken);

        return hasPeriods || hasPayrolls;
    }

    public async Task<bool> HasOpenStaffContractsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.EmploymentContracts
            .AsNoTracking()
            .AnyAsync(c => c.UserId == userId
                        && (c.Status == "DRAFT"
                            || c.Status == "PENDING_STAFF"
                            || c.Status == "PENDING_MANAGER_APPROVAL"
                            || c.Status == "SCHEDULED"
                            || c.Status == "ACTIVE"), cancellationToken);
    }

    public async Task<bool> HasUpcomingStaffShiftsAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        return await _context.ShiftAssignments
            .AsNoTracking()
            .AnyAsync(sa => sa.UserId == userId
                         && sa.Status != "CANCELLED"
                         && sa.Shift.Status != "CANCELLED"
                         && sa.Shift.ScheduledEndAt >= utcNow, cancellationToken);
    }

    public async Task<bool> HasPendingStaffRequestsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var hasEmpRequests = await _context.EmployeeRequests
            .AsNoTracking()
            .AnyAsync(r => r.UserId == userId && r.Status == "PENDING", cancellationToken);

        if (hasEmpRequests)
            return true;

        return await _context.ShiftSwapRequests
            .AsNoTracking()
            .AnyAsync(s => (s.RequesterId == userId || s.TargetUserId == userId) && s.Status == "PENDING", cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetActiveBranchManagerIdsAsync(int branchId, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.BranchId == branchId
                     && u.Role.RoleName.ToUpper() == "MANAGER"
                     && u.Status == "ACTIVE"
                     && u.DeletedAt == null)
            .Select(u => u.UserId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
        => await _context.Database.BeginTransactionAsync(cancellationToken);

    public void AddNotification(NotificationEntity notification)
        => _context.Notifications.Add(notification);

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => await _context.SaveChangesAsync(cancellationToken);
}
