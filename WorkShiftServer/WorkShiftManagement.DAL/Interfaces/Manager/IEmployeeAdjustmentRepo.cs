using Microsoft.EntityFrameworkCore.Storage;
using WorkShiftManagement.DAL.Entities;
namespace WorkShiftManagement.DAL.Interfaces.Manager;

public sealed record EmployeeAdjustmentFilter(string? Keyword, Guid? UserId, int? PeriodId, int? BranchId,
    string? Status, DateTime? From, DateTime? ToExclusive, int Page, int PageSize);
public interface IEmployeeAdjustmentRepo
{
    Task<User?> ActorAsync(Guid id, CancellationToken ct);
    Task<User?> StaffAsync(Guid id, int branchId, CancellationToken ct);
    Task<bool> StaffHasContractAsync(Guid userId, int branchId, DateOnly applicableDate, CancellationToken ct);
    Task<bool> StaffHasValidShiftOnDateAsync(Guid userId, int branchId, DateOnly date, CancellationToken ct);
    Task<PayrollPeriod?> PeriodAsync(int id, int? branchId, CancellationToken ct);
    Task<PayrollPeriod?> FindPeriodByDateAsync(int branchId, DateOnly date, CancellationToken ct);
    Task<List<PayrollPeriod>> PeriodsAsync(int branchId, IReadOnlyCollection<string> statuses, CancellationToken ct);
    Task<EmployeeRewardCompensation?> FindAsync(int id, string type, int? branchId, bool tracking, CancellationToken ct);
    Task<List<EmployeeRewardCompensation>> GetCompensationFamilyAsync(int rootId, int? branchId, bool tracking, CancellationToken ct);
    async Task<List<EmployeeRewardCompensation>> GetCompensationFamiliesAsync(IReadOnlyCollection<int> rootIds, int? branchId, CancellationToken ct)
    {
        var list = new List<EmployeeRewardCompensation>();
        foreach (var rootId in rootIds.Where(id => id > 0).Distinct())
            list.AddRange(await GetCompensationFamilyAsync(rootId, branchId, false, ct));
        return list;
    }
    Task<PayrollCorrectionRequest?> FindCorrectionRequestAsync(int correctionRequestId, CancellationToken ct);
    Task<List<PayrollCorrectionRequest>> GetOpenCorrectionRequestsAsync(Guid userId, int payrollPeriodId, DateTime nowUtc, CancellationToken ct);
    Task<(List<EmployeeRewardCompensation> Items, int Count)> ListAsync(string type, EmployeeAdjustmentFilter filter, CancellationToken ct);
    Task<bool> HasPayrollSourceAsync(int id, CancellationToken ct);
    Task<IDbContextTransaction> BeginChangeAsync(CancellationToken ct);
    Task LockScopeAsync(int? periodId, int? correctionRequestId, Guid? userId, IReadOnlyCollection<int> compensationIds, CancellationToken ct);
    void Add(EmployeeRewardCompensation item);
    void Audit(Guid actor, string action, EmployeeRewardCompensation item, string? oldValue);
    Task SaveAsync(CancellationToken ct);
}
