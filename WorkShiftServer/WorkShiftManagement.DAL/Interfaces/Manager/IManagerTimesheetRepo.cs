using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.DAL.Interfaces.Manager;

public interface IManagerTimesheetRepo
{
    Task<User?> GetActiveManagerAsync(Guid managerId, CancellationToken cancellationToken = default);
    Task<(List<WorkScheduleWeek> Items, int TotalCount)> GetWeeklyTimesheetsAsync(
        int branchId,
        string? search,
        int? scheduleWeekId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<List<WorkScheduleWeek>> GetAvailableWeeksForBranchAsync(int branchId, CancellationToken cancellationToken = default);
    Task<WorkScheduleWeek?> GetWeeklyTimesheetDetailAsync(int scheduleWeekId, int branchId, CancellationToken cancellationToken = default);
    Task<WorkScheduleWeek?> GetScheduleWeekForGenerationAsync(
        int scheduleWeekId,
        int branchId,
        CancellationToken cancellationToken = default);

    Task GenerateWeeklyTimesheetAsync(
        IEnumerable<Attendance> newAttendances,
        IEnumerable<Timesheet> newTimesheets,
        WorkShiftManagement.DAL.Entities.Notification? notification,
        CancellationToken cancellationToken = default);

    Task<(WorkScheduleWeek Week, List<Timesheet> LockedTimesheets, List<Guid> StaffUserIds, List<Guid> AccountantUserIds, int NotificationId, int AccountantNotificationId, string NotificationContent, string AccountantNotificationContent)> LockWeeklyTimesheetAsync(
        int scheduleWeekId,
        int branchId,
        Guid managerId,
        CancellationToken cancellationToken = default);

    Task<(List<TimesheetAdjustmentRequest> Items, int TotalCount, int PendingCount, int ApprovedCount, int RejectedCount)> GetTimesheetAdjustmentsAsync(
        int branchId,
        string? search,
        string? status,
        int? scheduleWeekId,
        Guid? staffId,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<TimesheetAdjustmentRequest?> GetAdjustmentDetailAsync(
        int adjustmentRequestId,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<TimesheetAdjustmentRequest?> GetAdjustmentRequestForResolutionAsync(
        int adjustmentRequestId,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<TimeAdjustmentRequestDetail?> GetApprovedTimeAdjustmentDetailAsync(
        int assignmentId,
        string requestType,
        CancellationToken cancellationToken = default);

    Task<List<ShiftAssignment>> GetActiveAssignmentsForWeekUserAsync(
        int scheduleWeekId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOtherPendingAdjustmentsAsync(
        int timesheetId,
        int excludeAdjustmentRequestId,
        CancellationToken cancellationToken = default);

    Task ApproveAdjustmentRequestAsync(
        AttendanceAdjustmentHistory? historyRecord,
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default);

    Task RejectAdjustmentRequestAsync(
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default);

    Task<List<(WorkScheduleWeek Week, List<Timesheet> LockedTimesheets, List<Guid> StaffUserIds, int NotificationId, string NotificationContent)>> AutoLockExpiredTimesheetsAsync(CancellationToken cancellationToken = default);

    Task<Timesheet?> GetTimesheetForReopenAsync(
        int timesheetId,
        CancellationToken cancellationToken = default);

    Task ReopenStaffTimesheetAsync(
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default);

    Task<AttendanceRule?> GetActiveAttendanceRuleAsync(CancellationToken cancellationToken = default);
    Task<string?> GetUserNameByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<string?> GetDefaultDirectorNameAsync(CancellationToken cancellationToken = default);
}
