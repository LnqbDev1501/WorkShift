using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.DAL.Interfaces.Admin;

public interface IContractAddendumRepo
{
    Task<User?> GetActorUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<EmploymentContract?> GetContractForAddendumAsync(int contractId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContractAddendum>> GetByContractIdAsync(int contractId, CancellationToken cancellationToken = default);
    Task<ContractAddendum?> GetByIdAsync(int addendumId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContractAddendum>> GetStaffAddendumsByContractIdAsync(int contractId, Guid staffUserId, CancellationToken cancellationToken = default);
    Task<ContractAddendum?> GetStaffAddendumByIdAsync(int addendumId, Guid staffUserId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RegionalMinimumWage>> GetActiveOrPublishedRegionalWagesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RegionalMinimumWage>> GetAllRegionalMinimumWagesAsync(CancellationToken cancellationToken = default);
    Task<bool> HasBranchUnresolvedWageImpactAsync(int branchId, RegionalMinimumWage wage, DateOnly targetDate, CancellationToken cancellationToken = default);
    Task<RegionalMinimumWage?> GetRegionalMinimumWageByIdAsync(int regionalMinimumWageId, CancellationToken cancellationToken = default);

    Task<decimal> GetEffectiveContractualHourlyRateAsync(int contractId, DateOnly effectiveDate, CancellationToken cancellationToken = default);
    Task<decimal?> GetActualSalaryHourlyRateAtDateAsync(Guid userId, int contractId, DateOnly effectiveDate, CancellationToken cancellationToken = default);

    Task<bool> HasDuplicateMinWageAddendumAsync(int contractId, int regionalMinimumWageId, DateOnly effectiveFrom, int? excludeAddendumId = null, CancellationToken cancellationToken = default);
    Task<bool> HasPreviousAddendumCycleAsync(int? previousAddendumId, int? currentAddendumId, CancellationToken cancellationToken = default);

    Task CreateDraftAsync(ContractAddendum addendum, Guid managerId, CancellationToken cancellationToken = default);
    Task UpdateDraftAsync(ContractAddendum addendum, Guid managerId, object oldValue, CancellationToken cancellationToken = default);
    Task SendToStaffAsync(int addendumId, Guid managerId, string filePath, string templateVersion, DateTime pdfGeneratedAtUtc, DateTime sentAtUtc, CancellationToken cancellationToken = default);
    Task StaffAcceptAsync(int addendumId, Guid staffUserId, DateTime acceptedAtUtc, CancellationToken cancellationToken = default);
    Task StaffRejectAsync(int addendumId, Guid staffUserId, string reason, DateTime rejectedAtUtc, CancellationToken cancellationToken = default);
    Task ApproveAsync(int addendumId, Guid managerId, string newStatus, DateTime approvedAtUtc, string filePath, string templateVersion, DateTime pdfGeneratedAtUtc, bool createStatutorySalaryHistory = false, CancellationToken cancellationToken = default);
    Task ReturnToDraftAsync(int addendumId, Guid managerId, string? reason, DateTime returnedAtUtc, CancellationToken cancellationToken = default);
    Task CancelAsync(int addendumId, Guid managerId, string reason, DateTime cancelledAtUtc, CancellationToken cancellationToken = default);

    Task AddNotificationAsync(WorkShiftManagement.DAL.Entities.Notification notification, IEnumerable<Guid> targetUserIds, CancellationToken cancellationToken = default);
    Task<int> ActivateDueAddendumsAsync(DateOnly todayVnDate, CancellationToken cancellationToken = default);
}
