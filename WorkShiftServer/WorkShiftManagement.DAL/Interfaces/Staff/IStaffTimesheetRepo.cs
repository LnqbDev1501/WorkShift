using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.ReadModels.Staff;

namespace WorkShiftManagement.DAL.Interfaces.Staff;

public interface IStaffTimesheetRepo
{
    Task<User?> GetActiveStaffAsync(Guid staffId, CancellationToken cancellationToken = default);

    Task<List<StaffTimesheetWeekOptionReadModel>> GetAvailableWeeksForStaffAsync(int branchId, Guid staffId, CancellationToken cancellationToken = default);

    Task<StaffTimesheetWeekReadModel?> GetWeeklyScheduleWithStaffShiftsAsync(int scheduleWeekId, int branchId, Guid staffId, CancellationToken cancellationToken = default);

    Task<Timesheet?> GetStaffTimesheetForWeekAsync(int scheduleWeekId, Guid staffId, CancellationToken cancellationToken = default);

    Task<Timesheet?> GetTimesheetForConfirmationAsync(int timesheetId, Guid staffId, CancellationToken cancellationToken = default);

    Task<bool> SubmitAdjustmentRequestsAsync(
        int scheduleWeekId,
        Guid staffId,
        List<StaffAdjustmentSubmissionItem> items,
        CancellationToken cancellationToken = default);

    Task<TimesheetAdjustmentRequest?> GetAdjustmentRequestForCancellationAsync(
        int adjustmentRequestId,
        Guid staffId,
        CancellationToken cancellationToken = default);

    Task<List<ShiftAssignment>> GetActiveAssignmentsForWeekUserAsync(
        int scheduleWeekId,
        Guid staffId,
        CancellationToken cancellationToken = default);

    Task<bool> HasOtherPendingAdjustmentsAsync(
        int timesheetId,
        int excludeAdjustmentRequestId,
        CancellationToken cancellationToken = default);

    Task<List<Guid>> GetActiveManagerIdsByBranchAsync(
        int branchId,
        CancellationToken cancellationToken = default);

    void AddNotification(WorkShiftManagement.DAL.Entities.Notification notification);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<AttendanceRule?> GetActiveAttendanceRuleAsync(CancellationToken cancellationToken = default);
}

public sealed class StaffAdjustmentSubmissionItem
{
    public int AssignmentId { get; set; }
    public int? AttendanceId { get; set; }
    public bool AdjustCheckIn { get; set; }
    public DateTime? RequestedCheckInTime { get; set; }
    public bool AdjustCheckOut { get; set; }
    public DateTime? RequestedCheckOutTime { get; set; }
    public string Reason { get; set; } = null!;
}
