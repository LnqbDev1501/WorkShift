using WorkShiftManagement.BLL.Interfaces.Realtime;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.DTOs.Manager.Timesheet.Request;
using WorkShiftManagement.BLL.DTOs.Manager.Timesheet.Response;
using WorkShiftManagement.BLL.Interfaces.Admin;
using WorkShiftManagement.BLL.Interfaces.Common;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Manager;
using WorkShiftManagement.DAL.Models;

namespace WorkShiftManagement.BLL.Services.Manager;

public sealed class ManagerTimesheetService : IManagerTimesheetService
{
    private readonly IAdminRealtimePublisher? _adminRealtimePublisher;
    private readonly IManagerTimesheetRepo _timesheetRepo;
    private readonly INotificationRealtimePublisher _realtimePublisher;
    private readonly ILogger<ManagerTimesheetService> _logger;
    private readonly IAuditLogHelper? _auditLogHelper;

    public ManagerTimesheetService(
        IManagerTimesheetRepo timesheetRepo,
        INotificationRealtimePublisher realtimePublisher,
        ILogger<ManagerTimesheetService> logger,
        IAdminRealtimePublisher? adminRealtimePublisher = null,
        IAuditLogHelper? auditLogHelper = null)
    {
        _timesheetRepo = timesheetRepo;
        _realtimePublisher = realtimePublisher;
        _logger = logger;
        _adminRealtimePublisher = adminRealtimePublisher;
        _auditLogHelper = auditLogHelper;
    }

    public async Task<ManagerTimesheetPagedResponse<ManagerWeeklyTimesheetSummaryResponse>> GetWeeklyTimesheetsAsync(
        Guid managerId,
        ManagerTimesheetListQuery query,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        ArgumentNullException.ThrowIfNull(query);

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        if (query.BranchId.HasValue && query.BranchId.Value != branchId && manager.Role.RoleName != "ADMIN")
        {
            throw new UnauthorizedAccessException("You are only authorized to view timesheets for your assigned branch.");
        }

        int targetBranchId = query.BranchId ?? branchId;

        DateOnly? fromDate = query.FromDate;
        DateOnly? toDate = query.ToDate;

        if (query.Month.HasValue && query.Year.HasValue)
        {
            fromDate = new DateOnly(query.Year.Value, query.Month.Value, 1);
            toDate = fromDate.Value.AddMonths(1).AddDays(-1);
        }

        int pageIndex = Math.Max(1, query.PageIndex);
        int pageSize = Math.Clamp(query.PageSize, 1, 100);

        var (weeks, totalCount) = await _timesheetRepo.GetWeeklyTimesheetsAsync(
            targetBranchId,
            query.Search,
            query.ScheduleWeekId,
            fromDate,
            toDate,
            query.Status,
            pageIndex,
            pageSize,
            cancellationToken);

        var availableWeeks = await _timesheetRepo.GetAvailableWeeksForBranchAsync(targetBranchId, cancellationToken);
        var availablePeriods = availableWeeks.Select(w => new ManagerTimesheetPeriodOptionDto
        {
            ScheduleWeekId = w.ScheduleWeekId,
            Period = $"{w.WeekStartDate:dd/MM} - {w.WeekEndDate:dd/MM}",
            WeekStartDate = w.WeekStartDate,
            WeekEndDate = w.WeekEndDate
        }).ToList();

        var items = weeks.Select(MapWeeklySummary).ToList();

        return new ManagerTimesheetPagedResponse<ManagerWeeklyTimesheetSummaryResponse>
        {
            Items = items,
            AvailablePeriods = availablePeriods,
            TotalItems = totalCount,
            PageIndex = pageIndex,
            PageSize = pageSize
        };
    }

    private static (int TotalStaff, int ConfirmedStaff, int NoResponseStaff, int TotalWorkMinutes, int TotalLateMinutes, int TotalEarlyLeaveMinutes, string Status)
        ComputeSummaryMetrics(WorkScheduleWeek week, List<Timesheet> timesheets)
    {
        if (timesheets.Count > 0)
        {
            int totalStaff = timesheets.Count;
            int confirmedStaff = timesheets.Count(t => string.Equals(t.StaffReviewStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase));
            int noResponseStaff = timesheets.Count(t => string.Equals(t.StaffReviewStatus, "NO_RESPONSE", StringComparison.OrdinalIgnoreCase));
            int totalWorkMinutes = timesheets.Sum(t => t.TotalWorkMinutes);
            int totalLateMinutes = timesheets.Sum(t => t.TotalLateMinutes);
            int totalEarlyLeaveMinutes = timesheets.Sum(t => t.TotalEarlyLeaveMinutes);

            string status = timesheets.All(t => string.Equals(t.Status, "REVIEWED", StringComparison.OrdinalIgnoreCase))
                ? "REVIEWED"
                : (timesheets.All(t => string.Equals(t.Status, "LOCKED", StringComparison.OrdinalIgnoreCase))
                    ? "LOCKED"
                    : (!string.IsNullOrWhiteSpace(week.PayrollPeriod?.Status) ? week.PayrollPeriod.Status : "GENERATED"));

            return (totalStaff, confirmedStaff, noResponseStaff, totalWorkMinutes, totalLateMinutes, totalEarlyLeaveMinutes, status);
        }

        int ungeneratedStaff = (week.WorkShifts ?? Enumerable.Empty<WorkShift>())
            .SelectMany(s => s.ShiftAssignments ?? Enumerable.Empty<ShiftAssignment>())
            .Where(a => a.Status != "CANCELLED")
            .Select(a => a.UserId)
            .Distinct()
            .Count();

        return (ungeneratedStaff, 0, 0, 0, 0, 0, "NOT GENERATED");
    }

    private static ManagerWeeklyTimesheetSummaryResponse MapWeeklySummary(WorkScheduleWeek week)
    {
        var timesheets = week.PayrollPeriod?.Timesheets.ToList() ?? new List<Timesheet>();
        var (totalStaff, confirmedStaff, noResponseStaff, totalWorkMinutes, totalLateMinutes, totalEarlyLeaveMinutes, status) =
            ComputeSummaryMetrics(week, timesheets);

        string staffReview = status == "NOT GENERATED"
            ? "-"
            : (noResponseStaff > 0
                ? $"{confirmedStaff}/{totalStaff} Confirmed ({noResponseStaff} No Response)"
                : $"{confirmedStaff}/{totalStaff} Confirmed");

        decimal confirmationRate = (status != "NOT GENERATED" && totalStaff > 0)
            ? Math.Round((decimal)confirmedStaff / totalStaff * 100m, 2)
            : 0m;

        decimal totalWorkHours = Math.Round((decimal)totalWorkMinutes / 60m, 2);

        return new ManagerWeeklyTimesheetSummaryResponse
        {
            ScheduleWeekId = week.ScheduleWeekId,
            PayrollPeriodId = week.PayrollPeriod?.PayrollPeriodId,
            Period = $"{week.WeekStartDate:dd/MM} - {week.WeekEndDate:dd/MM}",
            WeekStartDate = week.WeekStartDate,
            WeekEndDate = week.WeekEndDate,
            BranchId = week.BranchId,
            BranchName = week.Branch?.BranchName ?? $"Branch {week.BranchId}",
            Status = status,
            TotalStaff = totalStaff,
            ConfirmedStaff = confirmedStaff,
            NoResponseStaff = noResponseStaff,
            StaffReview = staffReview,
            ConfirmationRate = confirmationRate,
            TotalWorkHours = totalWorkHours,
            TotalWorkMinutes = totalWorkMinutes,
            TotalLateMinutes = totalLateMinutes,
            TotalEarlyLeaveMinutes = totalEarlyLeaveMinutes,
            IsLocked = string.Equals(status, "LOCKED", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "REVIEWED", StringComparison.OrdinalIgnoreCase)
        };
    }

    public async Task<ManagerWeeklyTimesheetDetailResponse?> GetWeeklyTimesheetDetailAsync(
        Guid managerId,
        int scheduleWeekId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        if (scheduleWeekId <= 0)
        {
            throw new ArgumentException("Valid schedule week ID is required.");
        }

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var week = await _timesheetRepo.GetWeeklyTimesheetDetailAsync(scheduleWeekId, branchId, cancellationToken);
        if (week == null)
        {
            return null;
        }

        var activeRule = await _timesheetRepo.GetActiveAttendanceRuleAsync(cancellationToken);
        int defaultCheckOutAfterMinutes = activeRule?.CheckOutAfterMinutes ?? 60;
        var nowUtc = DateTime.UtcNow;

        var timesheets = week.PayrollPeriod?.Timesheets.ToList() ?? new List<Timesheet>();
        var (totalStaff, confirmedStaff, noResponseStaff, totalWorkMinutes, totalLateMinutes, totalEarlyLeaveMinutes, status) =
            ComputeSummaryMetrics(week, timesheets);

        var staffItems = new List<ManagerStaffTimesheetItemDto>();

        var assignmentsByUser = (week.WorkShifts ?? Enumerable.Empty<WorkShift>())
            .Where(s => !string.Equals(s.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => (s.ShiftAssignments ?? Enumerable.Empty<ShiftAssignment>()).Select(a => new { Shift = s, Assignment = a }))
            .Where(x => !string.Equals(x.Assignment.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => x.Assignment.UserId)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Shift.ScheduledStartAt).ToList());

        List<ManagerStaffShiftAttendanceDto> MapUserShifts(Guid userId)
        {
            if (!assignmentsByUser.TryGetValue(userId, out var userItems))
                return new List<ManagerStaffShiftAttendanceDto>();

            return userItems.Select(x =>
            {
                var att = x.Assignment.Attendance;
                var approvedLeave = x.Assignment.LeaveRequestAssignments
                    ?.Select(l => l.Request)
                    ?.FirstOrDefault(r => r != null && string.Equals(r.Status, "APPROVED", StringComparison.OrdinalIgnoreCase));

                bool isExcusedLeave = approvedLeave != null || string.Equals(att?.Status, "LEAVE", StringComparison.OrdinalIgnoreCase);
                string? leaveReason = approvedLeave?.Reason;

                string attStatus;
                if (isExcusedLeave)
                {
                    attStatus = "LEAVE";
                }
                else if (att != null)
                {
                    if (att.CheckInTime.HasValue && att.CheckOutTime.HasValue)
                    {
                        attStatus = string.Equals(att.Status, "INCOMPLETE", StringComparison.OrdinalIgnoreCase)
                            ? "ABSENT"
                            : (att.Status ?? "COMPLETED");
                    }
                    else if (string.Equals(att.Status, "ABSENT", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(att.Status, "INCOMPLETE", StringComparison.OrdinalIgnoreCase))
                    {
                        attStatus = "ABSENT";
                    }
                    else if (att.CheckInTime.HasValue && !att.CheckOutTime.HasValue)
                    {
                        var checkOutCutoffUtc = x.Shift.ScheduledEndAt.AddMinutes(GetCheckOutAfterMinutes(att, defaultCheckOutAfterMinutes));
                        attStatus = nowUtc > checkOutCutoffUtc ? "ABSENT" : (att.Status ?? "IN_PROGRESS");
                    }
                    else
                    {
                        attStatus = nowUtc > x.Shift.ScheduledEndAt ? "ABSENT" : (att.Status ?? "SCHEDULED");
                    }
                }
                else
                {
                    attStatus = nowUtc > x.Shift.ScheduledEndAt ? "ABSENT" : "SCHEDULED";
                }

                bool isAbsentStatus = !isExcusedLeave && string.Equals(attStatus, "ABSENT", StringComparison.OrdinalIgnoreCase);

                return new ManagerStaffShiftAttendanceDto
                {
                    AssignmentId = x.Assignment.AssignmentId,
                    ShiftId = x.Shift.ShiftId,
                    ShiftName = x.Shift.ShiftNameSnapshot,
                    ScheduledStartAt = x.Shift.ScheduledStartAt,
                    ScheduledEndAt = x.Shift.ScheduledEndAt,
                    CheckInTime = att?.CheckInTime,
                    CheckOutTime = att?.CheckOutTime,
                    ActualWorkingMinutes = isAbsentStatus ? 0 : (att?.ActualWorkingMinutes ?? 0),
                    TotalLateMinutes = isAbsentStatus ? 0 : (att?.TotalLateMinutes ?? 0),
                    ExcusedLateMinutes = isAbsentStatus ? 0 : (att?.ExcusedLateMinutes ?? 0),
                    ChargeableLateMinutes = isAbsentStatus ? 0 : (att?.ChargeableLateMinutes ?? 0),
                    TotalEarlyLeaveMinutes = isAbsentStatus ? 0 : (att?.TotalEarlyLeaveMinutes ?? 0),
                    ExcusedEarlyLeaveMinutes = isAbsentStatus ? 0 : (att?.ExcusedEarlyLeaveMinutes ?? 0),
                    ChargeableEarlyLeaveMinutes = isAbsentStatus ? 0 : (att?.ChargeableEarlyLeaveMinutes ?? 0),
                    HasApprovedLateArrival = att?.LateArrivalRequestId.HasValue ?? false,
                    HasApprovedEarlyLeave = att?.EarlyLeaveRequestId.HasValue ?? false,
                    AttendanceStatus = attStatus,
                    AssignmentStatus = x.Assignment.Status,
                    IsExcusedLeave = isExcusedLeave,
                    LeaveReason = leaveReason,
                    Penalties = new()
                };
            }).ToList();
        }

        if (timesheets.Count > 0)
        {
            foreach (var t in timesheets.OrderBy(t => t.User.FullName))
            {
                var userShifts = MapUserShifts(t.UserId);
                int lateCount = userShifts.Count(s => s.AttendanceStatus != "ABSENT" && s.TotalLateMinutes > 0);
                int earlyLeaveCount = userShifts.Count(s => s.AttendanceStatus != "ABSENT" && s.TotalEarlyLeaveMinutes > 0);
                int excusedLeaveCount = userShifts.Count(s => s.IsExcusedLeave);
                int unexcusedAbsentCount = userShifts.Count(s => !s.IsExcusedLeave && s.AttendanceStatus == "ABSENT");
                int incompleteCount = 0;

                staffItems.Add(new ManagerStaffTimesheetItemDto
                {
                    TimesheetId = t.TimesheetId,
                    UserId = t.UserId,
                    FullName = t.User.FullName,
                    Email = t.User.Email,
                    Phone = t.User.Phone,
                    RoleName = t.User.Role?.RoleName,
                    TotalAssignedShifts = t.TotalAssignedShifts,
                    CompletedShifts = t.CompletedShiftCount,
                    TotalWorkHours = Math.Round((decimal)t.TotalWorkMinutes / 60m, 2),
                    TotalWorkMinutes = t.TotalWorkMinutes,
                    TotalLateMinutes = t.TotalLateMinutes,
                    TotalEarlyLeaveMinutes = t.TotalEarlyLeaveMinutes,
                    LateCount = lateCount,
                    EarlyLeaveCount = earlyLeaveCount,
                    ExcusedLeaveCount = excusedLeaveCount,
                    UnexcusedAbsentCount = unexcusedAbsentCount,
                    IncompleteCount = incompleteCount,
                    StaffReviewStatus = t.StaffReviewStatus ?? "PENDING",
                    Status = t.Status ?? status,
                    ReviewDeadline = t.ReviewDeadline,
                    Shifts = userShifts
                });
            }
        }
        else
        {
            var ungeneratedUsers = assignmentsByUser.Values
                .Select(list => list[0].Assignment.User)
                .Where(u => u != null)
                .OrderBy(u => u.FullName);

            foreach (var u in ungeneratedUsers)
            {
                var userShifts = MapUserShifts(u.UserId);
                int lateCount = userShifts.Count(s => s.AttendanceStatus != "ABSENT" && s.TotalLateMinutes > 0);
                int earlyLeaveCount = userShifts.Count(s => s.AttendanceStatus != "ABSENT" && s.TotalEarlyLeaveMinutes > 0);
                int excusedLeaveCount = userShifts.Count(s => s.IsExcusedLeave);
                int unexcusedAbsentCount = userShifts.Count(s => !s.IsExcusedLeave && s.AttendanceStatus == "ABSENT");
                int incompleteCount = 0;

                staffItems.Add(new ManagerStaffTimesheetItemDto
                {
                    TimesheetId = null,
                    UserId = u.UserId,
                    FullName = u.FullName,
                    Email = u.Email,
                    Phone = u.Phone,
                    RoleName = u.Role?.RoleName,
                    TotalAssignedShifts = assignmentsByUser[u.UserId].Count,
                    CompletedShifts = 0,
                    TotalWorkHours = 0m,
                    TotalWorkMinutes = 0,
                    TotalLateMinutes = 0,
                    TotalEarlyLeaveMinutes = 0,
                    LateCount = lateCount,
                    EarlyLeaveCount = earlyLeaveCount,
                    ExcusedLeaveCount = excusedLeaveCount,
                    UnexcusedAbsentCount = unexcusedAbsentCount,
                    IncompleteCount = incompleteCount,
                    StaffReviewStatus = "-",
                    Status = "NOT GENERATED",
                    Shifts = userShifts
                });
            }
        }

        string staffReview = status == "NOT GENERATED"
            ? "-"
            : (noResponseStaff > 0
                ? $"{confirmedStaff}/{totalStaff} Confirmed ({noResponseStaff} No Response)"
                : $"{confirmedStaff}/{totalStaff} Confirmed");

        decimal confirmationRate = (status != "NOT GENERATED" && totalStaff > 0)
            ? Math.Round((decimal)confirmedStaff / totalStaff * 100m, 2)
            : 0m;

        decimal totalWorkHours = Math.Round((decimal)totalWorkMinutes / 60m, 2);

        int pendingAdjustmentCount = timesheets
            .SelectMany(t => t.TimesheetAdjustmentRequests ?? Enumerable.Empty<TimesheetAdjustmentRequest>())
            .Count(r => string.Equals(r.Status, "PENDING", StringComparison.OrdinalIgnoreCase));

        DateTime? reviewDeadline = null;
        bool isPastDeadline = false;
        bool canLockTimesheet = false;
        string? lockEligibilityMessage = null;

        if (status != "NOT GENERATED" && status != "LOCKED" && status != "REVIEWED" && timesheets.Any())
        {
            var vnOffset = TimeSpan.FromHours(7);
            var now = DateTime.UtcNow;

            var pendingStaffList = timesheets
                .Where(t => string.Equals(t.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase))
                .ToList();

            reviewDeadline = timesheets
                .Where(t => t.ReviewDeadline.HasValue)
                .Select(t => t.ReviewDeadline)
                .DefaultIfEmpty()
                .Max();

            if (!reviewDeadline.HasValue)
            {
                var latestGeneratedAt = timesheets.Where(t => t.GeneratedAt.HasValue).Max(t => t.GeneratedAt)
                    ?? week.PayrollPeriod?.CreatedAt
                    ?? now;
                var generatedAtVn = latestGeneratedAt + vnOffset;
                var endOfDayVn = generatedAtVn.Date.AddDays(1).AddTicks(-1);
                reviewDeadline = endOfDayVn - vnOffset;
            }

            bool hasActivePendingReview = pendingStaffList.Any(t =>
            {
                var tDeadlineUtc = t.ReviewDeadline ?? (t.GeneratedAt ?? week.PayrollPeriod?.CreatedAt ?? now).AddHours(24);
                return now < tDeadlineUtc;
            });

            isPastDeadline = !hasActivePendingReview && (now >= reviewDeadline.Value);
            bool isAllConfirmed = (totalStaff > 0 && confirmedStaff == totalStaff);
            bool isAllResolved = (totalStaff > 0 && (confirmedStaff + noResponseStaff == totalStaff));

            if (pendingAdjustmentCount > 0)
            {
                canLockTimesheet = false;
                lockEligibilityMessage = $"Cannot review: {pendingAdjustmentCount} pending adjustment request(s) must be resolved first.";
            }
            else if (isAllConfirmed)
            {
                canLockTimesheet = true;
                lockEligibilityMessage = "Ready to review: 100% staff members have confirmed.";
            }
            else if (isAllResolved || !hasActivePendingReview)
            {
                canLockTimesheet = true;
                lockEligibilityMessage = noResponseStaff > 0
                    ? $"Ready to review: {confirmedStaff}/{totalStaff} confirmed, {noResponseStaff} no response (review deadline expired)."
                    : "Ready to review: Review deadline has expired at end of day.";
            }
            else
            {
                canLockTimesheet = false;
                var deadlineVn = reviewDeadline.Value + vnOffset;
                lockEligibilityMessage = $"Waiting for staff confirmation ({confirmedStaff}/{totalStaff} confirmed) or wait until review deadline expires ({deadlineVn:HH:mm dd/MM/yyyy}).";
            }
        }
        else if (status == "REVIEWED" || status == "LOCKED")
        {
            canLockTimesheet = false;
            lockEligibilityMessage = "Timesheet has been reviewed.";
        }
        else
        {
            canLockTimesheet = false;
            lockEligibilityMessage = "Timesheet has not been generated yet.";
        }

        string? reviewedByName = timesheets
            .FirstOrDefault(t => t.ReviewedByNavigation != null)?.ReviewedByNavigation?.FullName;

        if (string.IsNullOrWhiteSpace(reviewedByName))
        {
            var reviewerId = timesheets.FirstOrDefault(t => t.ReviewedBy.HasValue)?.ReviewedBy;
            if (reviewerId.HasValue)
            {
                reviewedByName = await _timesheetRepo.GetUserNameByIdAsync(reviewerId.Value, cancellationToken);
            }
        }

        string? lockedByName = timesheets
            .FirstOrDefault(t => string.Equals(t.LockedByNavigation?.Role?.RoleName, "ADMIN", StringComparison.OrdinalIgnoreCase))?.LockedByNavigation?.FullName
            ?? (string.Equals(week.PayrollPeriod?.ApprovedByNavigation?.Role?.RoleName, "ADMIN", StringComparison.OrdinalIgnoreCase)
                ? week.PayrollPeriod?.ApprovedByNavigation?.FullName
                : null);

        if (string.IsNullOrWhiteSpace(lockedByName))
        {
            var lockerId = timesheets.FirstOrDefault(t => t.LockedBy.HasValue)?.LockedBy
                ?? week.PayrollPeriod?.ApprovedBy;
            if (lockerId.HasValue)
            {
                var userName = await _timesheetRepo.GetUserNameByIdAsync(lockerId.Value, cancellationToken);
                if (!string.IsNullOrWhiteSpace(userName) && !string.Equals(userName, reviewedByName, StringComparison.OrdinalIgnoreCase))
                {
                    lockedByName = userName;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(lockedByName) && string.Equals(status, "LOCKED", StringComparison.OrdinalIgnoreCase))
        {
            lockedByName = await _timesheetRepo.GetDefaultDirectorNameAsync(cancellationToken);
        }

        return new ManagerWeeklyTimesheetDetailResponse
        {
            ScheduleWeekId = week.ScheduleWeekId,
            PayrollPeriodId = week.PayrollPeriod?.PayrollPeriodId,
            Period = $"{week.WeekStartDate:dd/MM} - {week.WeekEndDate:dd/MM}",
            WeekStartDate = week.WeekStartDate,
            WeekEndDate = week.WeekEndDate,
            BranchId = week.BranchId,
            BranchName = week.Branch?.BranchName ?? $"Branch {week.BranchId}",
            Status = status,
            CanLockTimesheet = canLockTimesheet,
            ReviewDeadline = reviewDeadline,
            IsPastDeadline = isPastDeadline,
            PendingAdjustmentCount = pendingAdjustmentCount,
            LockEligibilityMessage = lockEligibilityMessage,
            TotalStaff = totalStaff,
            ConfirmedStaff = confirmedStaff,
            NoResponseStaff = noResponseStaff,
            StaffReview = staffReview,
            ConfirmationRate = confirmationRate,
            TotalWorkHours = totalWorkHours,
            TotalWorkMinutes = totalWorkMinutes,
            TotalLateMinutes = totalLateMinutes,
            TotalEarlyLeaveMinutes = totalEarlyLeaveMinutes,
            ReviewedByName = reviewedByName,
            LockedByName = lockedByName,
            StaffTimesheets = staffItems
        };
    }

    public async Task<ManagerWeeklyTimesheetDetailResponse> GenerateWeeklyTimesheetAsync(
        Guid managerId,
        int scheduleWeekId,
        GenerateWeeklyTimesheetRequestDto? request = null,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        if (scheduleWeekId <= 0)
        {
            throw new ArgumentException("Schedule week ID must be greater than zero.");
        }

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var week = await _timesheetRepo.GetScheduleWeekForGenerationAsync(scheduleWeekId, branchId, cancellationToken)
            ?? throw new KeyNotFoundException($"Schedule week with ID {scheduleWeekId} was not found for your branch.");

        if (!string.Equals(week.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Cannot generate timesheet: The schedule week has not finished yet (current status: {week.Status}). Only COMPLETED schedule weeks can be generated.");
        }

        if (week.PayrollPeriod == null)
        {
            throw new InvalidOperationException("Cannot generate timesheet: No payroll period is associated with this schedule week. Please ensure the payroll period is created first.");
        }

        if (!string.Equals(week.PayrollPeriod.Status, "OPEN", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Cannot generate timesheet: The payroll period is not OPEN (current status: {week.PayrollPeriod.Status}). Only periods with OPEN status can have timesheets generated.");
        }

        if (week.PayrollPeriod.Timesheets.Any())
        {
            throw new InvalidOperationException("Timesheet for this week has already been generated and cannot be re-generated.");
        }

        var activeAssignments = week.WorkShifts
            .Where(s => !string.Equals(s.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => s.ShiftAssignments.Select(a => new { Shift = s, Assignment = a }))
            .Where(x => !string.Equals(x.Assignment.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var staffGroups = activeAssignments.GroupBy(x => x.Assignment.UserId).ToList();
        if (staffGroups.Count == 0)
        {
            throw new InvalidOperationException("Cannot generate timesheet: No active shifts or assigned staff members were found for this schedule week. Please verify the work schedule before generating timesheets.");
        }

        var activeRule = await _timesheetRepo.GetActiveAttendanceRuleAsync(cancellationToken)
            ?? throw new InvalidOperationException("Cannot generate timesheet: No attendance rule is configured in the system.");

        var generatedAttendances = new List<Attendance>();
        var generatedTimesheets = new List<Timesheet>();
        var now = DateTime.UtcNow;
        var vnOffset = TimeSpan.FromHours(7);

        string ruleSnapshotJson = JsonSerializer.Serialize(new
        {
            AttendanceRule = new
            {
                activeRule.AttendanceRuleId,
                activeRule.RuleName,
                activeRule.CheckInBeforeMinutes,
                activeRule.CheckInGraceMinutes,
                activeRule.CheckOutGraceMinutes,
                activeRule.CheckOutAfterMinutes,
                activeRule.MaxAttendanceDistanceMeters,
                activeRule.EffectiveFrom,
                activeRule.EffectiveTo,
                activeRule.Status
            },
            SnapshottedAt = now
        });

        DateTime reviewDeadlineUtc;
        if (request?.ReviewDeadline != null)
        {
            var reqDeadline = request.ReviewDeadline.Value;
            var reqUtc = reqDeadline.Kind == DateTimeKind.Utc
                ? reqDeadline
                : DateTime.SpecifyKind(reqDeadline - vnOffset, DateTimeKind.Utc);

            if (reqUtc < now.AddHours(23).AddMinutes(50))
            {
                throw new ArgumentException("Review deadline must be at least 24 hours from the generation time.");
            }
            if (reqUtc > now.AddHours(72).AddMinutes(10))
            {
                throw new ArgumentException("Review deadline cannot exceed 3 days (72 hours) from the generation time.");
            }
            reviewDeadlineUtc = reqUtc;
        }
        else
        {
            reviewDeadlineUtc = now.AddHours(24);
        }

        foreach (var group in staffGroups)
        {
            var userId = group.Key;
            int totalAssigned = group.Count();
            int completedCount = 0;
            int absentCount = 0;
            int totalScheduledMinutes = 0;
            int totalWorkMinutes = 0;
            int totalLateMinutes = 0;
            int excusedLateMinutes = 0;
            int chargeableLateMinutes = 0;
            int totalEarlyLeaveMinutes = 0;
            int excusedEarlyLeaveMinutes = 0;
            int chargeableEarlyLeaveMinutes = 0;

            foreach (var item in group)
            {
                var shift = item.Shift;
                int scheduledDuration = (int)(shift.ScheduledEndAt - shift.ScheduledStartAt).TotalMinutes;
                totalScheduledMinutes += Math.Max(0, scheduledDuration);

                var attendance = item.Assignment.Attendance;
                if (attendance == null)
                {
                    attendance = new Attendance
                    {
                        AssignmentId = item.Assignment.AssignmentId,
                        AttendanceRuleId = activeRule.AttendanceRuleId,
                        RuleSnapshotJson = ruleSnapshotJson,
                        EmployeeFullNameSnapshot = item.Assignment.User?.FullName ?? "Staff",
                        ShiftStartAtSnapshot = shift.ScheduledStartAt,
                        ShiftEndAtSnapshot = shift.ScheduledEndAt,
                        BranchNameSnapshot = week.Branch?.BranchName ?? $"Branch {week.BranchId}",
                        BranchAddressSnapshot = week.Branch?.Address,
                        BranchLatitudeSnapshot = week.Branch?.Latitude,
                        BranchLongitudeSnapshot = week.Branch?.Longitude,
                        Status = "ABSENT",
                        ActualWorkingMinutes = 0,
                        TotalLateMinutes = 0,
                        ExcusedLateMinutes = 0,
                        ChargeableLateMinutes = 0,
                        TotalEarlyLeaveMinutes = 0,
                        ExcusedEarlyLeaveMinutes = 0,
                        ChargeableEarlyLeaveMinutes = 0,
                        CompletedAt = null,
                        CreatedAt = now,
                        UpdatedAt = now
                    };
                    generatedAttendances.Add(attendance);
                    item.Assignment.Attendance = attendance;
                    absentCount++;
                    continue;
                }

                if (!attendance.CheckInTime.HasValue || !attendance.CheckOutTime.HasValue)
                {
                    ApplyAbsentState(attendance, now);
                    absentCount++;
                    continue;
                }

                var status = attendance.Status?.ToUpperInvariant();
                if (status is "COMPLETED" or "PRESENT" or "LATE" or "EARLY_LEAVE" or "LATE_AND_EARLY_LEAVE")
                {
                    completedCount++;
                }
                else
                {
                    ApplyAbsentState(attendance, now);
                    absentCount++;
                    continue;
                }

                totalWorkMinutes += attendance.ActualWorkingMinutes;
                totalLateMinutes += attendance.TotalLateMinutes;
                excusedLateMinutes += attendance.ExcusedLateMinutes;
                chargeableLateMinutes += attendance.ChargeableLateMinutes;
                totalEarlyLeaveMinutes += attendance.TotalEarlyLeaveMinutes;
                excusedEarlyLeaveMinutes += attendance.ExcusedEarlyLeaveMinutes;
                chargeableEarlyLeaveMinutes += attendance.ChargeableEarlyLeaveMinutes;
            }

            var timesheet = new Timesheet
            {
                UserId = userId,
                PayrollPeriodId = week.PayrollPeriod.PayrollPeriodId,
                TotalAssignedShifts = totalAssigned,
                CompletedShiftCount = completedCount,
                AbsentShiftCount = absentCount,
                IncompleteShiftCount = 0,
                TotalScheduledMinutes = totalScheduledMinutes,
                TotalWorkMinutes = totalWorkMinutes,
                TotalLateMinutes = totalLateMinutes,
                ExcusedLateMinutes = excusedLateMinutes,
                ChargeableLateMinutes = chargeableLateMinutes,
                TotalEarlyLeaveMinutes = totalEarlyLeaveMinutes,
                ExcusedEarlyLeaveMinutes = excusedEarlyLeaveMinutes,
                ChargeableEarlyLeaveMinutes = chargeableEarlyLeaveMinutes,
                Status = "GENERATED",
                StaffReviewStatus = "PENDING",
                GeneratedAt = now,
                ReviewDeadline = reviewDeadlineUtc,
                CreatedAt = now,
                UpdatedAt = now
            };

            generatedTimesheets.Add(timesheet);
        }

        week.PayrollPeriod.ApprovalDeadlineAt = reviewDeadlineUtc;
        week.PayrollPeriod.UpdatedAt = now;

        var staffUserIds = staffGroups.Select(g => g.Key).ToList();
        int notificationId = 0;
        var deadlineVn = reviewDeadlineUtc + vnOffset;
        string notificationContent = $"Your timesheet for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy} is ready. Please review and confirm before {deadlineVn:dd/MM/yyyy HH:mm} (UTC+7).";

        if (staffUserIds.Count > 0)
        {
            var notification = new WorkShiftManagement.DAL.Entities.Notification
            {
                Title = "Weekly Timesheet Generated",
                Content = notificationContent,
                NotificationType = "TIMESHEET",
                CreatedBy = managerId,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false,
                TargetType = "Custom",
                TargetBranchId = null,
                TargetRegionId = null,
                Channels = new List<string> { "InApp" },
                TargetRoles = new List<string> { "STAFF" }
            };

            foreach (var staffId in staffUserIds)
            {
                notification.UserNotifications.Add(new UserNotification
                {
                    UserId = staffId,
                    IsRead = false,
                    CreatedAt = now
                });
            }

            await _timesheetRepo.GenerateWeeklyTimesheetAsync(
                generatedAttendances, generatedTimesheets, notification, cancellationToken);
            notificationId = notification.NotificationId;
        }
        else
        {
            await _timesheetRepo.GenerateWeeklyTimesheetAsync(
                generatedAttendances, generatedTimesheets, null, cancellationToken);
        }

        if (_auditLogHelper != null)
        {
            var periodId = week.PayrollPeriod?.PayrollPeriodId;
            await _auditLogHelper.LogAsync(
                action: "GENERATE_BRANCH_TIMESHEET",
                tableName: periodId.HasValue ? "payroll_periods" : "timesheets",
                recordId: (periodId ?? scheduleWeekId).ToString(),
                oldValue: null,
                newValue: new
                {
                    week.ScheduleWeekId,
                    PayrollPeriodId = periodId,
                    week.BranchId,
                    TimesheetCount = generatedTimesheets.Count,
                    StaffCount = staffUserIds.Count,
                    ApprovalDeadlineAt = week.PayrollPeriod?.ApprovalDeadlineAt
                },
                actorUserId: managerId,
                cancellationToken: cancellationToken);
        }

        if (notificationId > 0 && staffUserIds.Any())
        {
            foreach (var staffId in staffUserIds)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(staffId, new RealtimeNotificationResponse
                    {
                        NotificationId = notificationId,
                        Title = "Weekly Timesheet Generated",
                        Message = notificationContent,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to publish realtime notification to staff member {StaffId}", staffId);
                }
            }
        }

        var detail = await GetWeeklyTimesheetDetailAsync(managerId, scheduleWeekId, cancellationToken);
        return detail ?? throw new InvalidOperationException("Timesheet details could not be retrieved after generation.");
    }

    public async Task<ManagerWeeklyTimesheetDetailResponse> LockWeeklyTimesheetAsync(
        Guid managerId,
        int scheduleWeekId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        if (scheduleWeekId <= 0)
        {
            throw new ArgumentException("Schedule week ID must be greater than zero.");
        }

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var (week, lockedTimesheets, staffUserIds, accountantUserIds, notificationId, accountantNotificationId, notificationContent, accountantNotificationContent) =
            await _timesheetRepo.LockWeeklyTimesheetAsync(scheduleWeekId, branchId, managerId, cancellationToken);

        if (_auditLogHelper != null)
        {
            var periodId = week.PayrollPeriod?.PayrollPeriodId;
            await _auditLogHelper.LogAsync(
                action: "REVIEW_BRANCH_TIMESHEET",
                tableName: periodId.HasValue ? "payroll_periods" : "timesheets",
                recordId: (periodId ?? scheduleWeekId).ToString(),
                oldValue: new { Status = "GENERATED" },
                newValue: new
                {
                    week.ScheduleWeekId,
                    PayrollPeriodId = periodId,
                    week.BranchId,
                    Status = "REVIEWED",
                    ReviewedCount = lockedTimesheets.Count
                },
                actorUserId: managerId,
                cancellationToken: cancellationToken);
        }

        if (notificationId > 0 && staffUserIds.Any())
        {
            foreach (var staffId in staffUserIds)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(staffId, new RealtimeNotificationResponse
                    {
                        NotificationId = notificationId,
                        Title = "Weekly Timesheet Reviewed",
                        Message = notificationContent,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to publish realtime notification to staff member {StaffId}", staffId);
                }
            }
        }

        if (accountantNotificationId > 0 && accountantUserIds.Any())
        {
            foreach (var accId in accountantUserIds)
            {
                try
                {
                    await _realtimePublisher.PublishAsync(accId, new RealtimeNotificationResponse
                    {
                        NotificationId = accountantNotificationId,
                        Title = "Weekly Timesheet Reviewed",
                        Message = accountantNotificationContent,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to publish realtime notification to accountant {AccountantId}", accId);
                }
            }
        }

        var detail = await GetWeeklyTimesheetDetailAsync(managerId, scheduleWeekId, cancellationToken);
        return detail ?? throw new InvalidOperationException("Timesheet details could not be retrieved after reviewing.");
    }

    public async Task<ManagerWeeklyTimesheetDetailResponse> ReopenStaffTimesheetAsync(
        Guid managerId,
        int scheduleWeekId,
        int timesheetId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        if (scheduleWeekId <= 0)
        {
            throw new ArgumentException("Schedule week ID must be greater than zero.");
        }

        if (timesheetId <= 0)
        {
            throw new ArgumentException("Timesheet ID must be greater than zero.");
        }

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var timesheet = await _timesheetRepo.GetTimesheetForReopenAsync(timesheetId, cancellationToken)
            ?? throw new KeyNotFoundException($"Timesheet with ID {timesheetId} was not found.");

        var week = timesheet.PayrollPeriod?.ScheduleWeek;
        if (week == null || week.BranchId != branchId)
        {
            throw new UnauthorizedAccessException("You are not authorized to modify timesheets outside your branch.");
        }

        if (timesheet.User == null
            || timesheet.User.DeletedAt != null
            || !string.Equals(timesheet.User.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot reopen review: Staff account is inactive or deleted.");
        }

        if (string.Equals(timesheet.Status, "REVIEWED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(timesheet.Status, "LOCKED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(week.PayrollPeriod?.Status, "SUBMITTED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(week.PayrollPeriod?.Status, "APPROVED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(week.PayrollPeriod?.Status, "PAID", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(week.PayrollPeriod?.Status, "CLOSED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot reopen review: The weekly timesheet or payroll period has already been reviewed/locked.");
        }

        if (string.Equals(timesheet.StaffReviewStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot reopen review: This staff member has already confirmed their timesheet.");
        }

        if (string.Equals(timesheet.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Timesheet review is already open (PENDING) for this staff member.");
        }

        if (!string.Equals(timesheet.StaffReviewStatus, "NO_RESPONSE", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Cannot reopen review: Only timesheets with 'NO_RESPONSE' status can be reopened (current: '{timesheet.StaffReviewStatus}').");
        }

        var now = DateTime.UtcNow;
        var vnOffset = TimeSpan.FromHours(7);
        var newDeadlineUtc = now.AddHours(24);

        timesheet.StaffReviewStatus = "PENDING";
        timesheet.ReviewDeadline = newDeadlineUtc;
        timesheet.StaffReviewedAt = null;
        timesheet.StaffReviewNote = null;
        timesheet.UpdatedAt = now;

        if (week.PayrollPeriod != null && (!week.PayrollPeriod.ApprovalDeadlineAt.HasValue || week.PayrollPeriod.ApprovalDeadlineAt.Value < newDeadlineUtc))
        {
            week.PayrollPeriod.ApprovalDeadlineAt = newDeadlineUtc;
            week.PayrollPeriod.UpdatedAt = now;
        }

        var deadlineVn = newDeadlineUtc + vnOffset;
        string notificationContent = $"The review window for your timesheet (week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy}) has been reopened by your manager. New deadline is {deadlineVn:dd/MM/yyyy HH:mm} (UTC+7). Please review and confirm.";

        var notification = new WorkShiftManagement.DAL.Entities.Notification
        {
            Title = "Weekly Timesheet Review Window Reopened",
            Content = notificationContent,
            NotificationType = "TIMESHEET",
            CreatedBy = managerId,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false,
            TargetType = "Custom",
            Channels = new List<string> { "InApp" },
            TargetRoles = new List<string> { "STAFF" }
        };

        notification.UserNotifications.Add(new UserNotification
        {
            UserId = timesheet.UserId,
            IsRead = false,
            CreatedAt = now
        });

        await _timesheetRepo.ReopenStaffTimesheetAsync(notification, cancellationToken);

        int resolvedScheduleWeekId = week.ScheduleWeekId;
        Guid staffUserId = timesheet.UserId;
        int notificationId = notification.NotificationId;

        if (notificationId > 0 && staffUserId != Guid.Empty)
        {
            try
            {
                await _realtimePublisher.PublishAsync(staffUserId, new RealtimeNotificationResponse
                {
                    NotificationId = notificationId,
                    Title = "Weekly Timesheet Review Window Reopened",
                    Message = notificationContent,
                    CreatedAt = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to publish realtime notification to staff member {StaffUserId}", staffUserId);
            }
        }

        var detail = await GetWeeklyTimesheetDetailAsync(managerId, resolvedScheduleWeekId, cancellationToken);
        return detail ?? throw new InvalidOperationException("Timesheet details could not be retrieved after reopening.");
    }

    public async Task<ManagerTimesheetAdjustmentPagedResponse> GetTimesheetAdjustmentsAsync(
        Guid managerId,
        ManagerTimesheetAdjustmentListQuery query,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("Authenticated manager identity is required.");

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        int pageIndex = Math.Max(1, query.PageIndex);
        int pageSize = Math.Clamp(query.PageSize, 1, 100);

        var (items, totalCount, pendingCount, approvedCount, rejectedCount) =
            await _timesheetRepo.GetTimesheetAdjustmentsAsync(
                branchId,
                query.Search,
                query.Status,
                query.ScheduleWeekId,
                query.StaffId,
                pageIndex,
                pageSize,
                cancellationToken);

        return new ManagerTimesheetAdjustmentPagedResponse
        {
            Items = items.Select(MapToAdjustmentDto).ToList(),
            TotalCount = totalCount,
            PendingCount = pendingCount,
            ApprovedCount = approvedCount,
            RejectedCount = rejectedCount,
            PageIndex = pageIndex,
            PageSize = pageSize
        };
    }

    public async Task<ManagerTimesheetAdjustmentDto?> GetAdjustmentDetailAsync(
        Guid managerId,
        int adjustmentRequestId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("Authenticated manager identity is required.");

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var request = await _timesheetRepo.GetAdjustmentDetailAsync(adjustmentRequestId, branchId, cancellationToken);
        return request != null ? MapToAdjustmentDto(request) : null;
    }

    public async Task<ManagerTimesheetAdjustmentDto> ApproveAdjustmentRequestAsync(
        Guid managerId,
        int adjustmentRequestId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("Authenticated manager identity is required.");

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var approved = await _timesheetRepo.GetAdjustmentRequestForResolutionAsync(
            adjustmentRequestId, branchId, cancellationToken)
            ?? throw new KeyNotFoundException($"Timesheet adjustment request #{adjustmentRequestId} not found for your branch.");

        if (!string.Equals(approved.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Adjustment request #{adjustmentRequestId} has already been resolved with status '{approved.Status}'.");
        }

        var now = DateTime.UtcNow;
        approved.Status = "APPROVED";
        approved.ReviewedBy = managerId;
        approved.ReviewedAt = now;
        approved.UpdatedAt = now;

        var attendance = approved.Attendance;
        AttendanceAdjustmentHistory? historyRecord = null;
        if (attendance != null)
        {
            var oldCheckIn = attendance.CheckInTime;
            var oldCheckOut = attendance.CheckOutTime;
            var oldWorkMinutes = attendance.ActualWorkingMinutes;
            var oldTotalLateMinutes = attendance.TotalLateMinutes;
            var oldChargeableLateMinutes = attendance.ChargeableLateMinutes;
            var oldTotalEarlyLeaveMinutes = attendance.TotalEarlyLeaveMinutes;
            var oldChargeableEarlyLeaveMinutes = attendance.ChargeableEarlyLeaveMinutes;

            if (approved.AdjustCheckIn && approved.RequestedCheckInTime.HasValue)
            {
                attendance.CheckInTime = approved.RequestedCheckInTime.Value;
            }

            if (approved.AdjustCheckOut && approved.RequestedCheckOutTime.HasValue)
            {
                attendance.CheckOutTime = approved.RequestedCheckOutTime.Value;
            }

            if (attendance.CheckInTime.HasValue && attendance.CheckOutTime.HasValue)
            {
                var effectiveStart = attendance.CheckInTime.Value > attendance.ShiftStartAtSnapshot
                    ? attendance.CheckInTime.Value
                    : attendance.ShiftStartAtSnapshot;
                var effectiveEnd = attendance.CheckOutTime.Value < attendance.ShiftEndAtSnapshot
                    ? attendance.CheckOutTime.Value
                    : attendance.ShiftEndAtSnapshot;
                attendance.ActualWorkingMinutes = effectiveEnd > effectiveStart
                    ? (int)Math.Floor((effectiveEnd - effectiveStart).TotalMinutes)
                    : 0;

                // 1. Read rules from RuleSnapshotJson if available
                AttendanceRuleSnapshotRoot? snapshot = null;
                if (!string.IsNullOrWhiteSpace(attendance.RuleSnapshotJson))
                {
                    try
                    {
                        snapshot = JsonSerializer.Deserialize<AttendanceRuleSnapshotRoot>(attendance.RuleSnapshotJson, new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                    }
                    catch
                    {
                        // Fallback to active rules below
                    }
                }

                var rule = attendance.AttendanceRule;
                int graceIn = snapshot?.AttendanceRule?.CheckInGraceMinutes ?? rule?.CheckInGraceMinutes ?? 5;
                int graceOut = snapshot?.AttendanceRule?.CheckOutGraceMinutes ?? rule?.CheckOutGraceMinutes ?? 5;

                // 2. Recalculate late minutes (restoring approved LateArrivalRequest exemption if applicable)
                var approvedLateReq = attendance.LateArrivalRequest;
                if (approvedLateReq == null && attendance.AssignmentId > 0)
                {
                    approvedLateReq = await _timesheetRepo.GetApprovedTimeAdjustmentDetailAsync(
                        attendance.AssignmentId, "LATE_ARRIVAL", cancellationToken);
                }

                if (attendance.CheckInTime.Value > attendance.ShiftStartAtSnapshot.AddMinutes(graceIn))
                {
                    attendance.TotalLateMinutes = (int)Math.Max(0, Math.Floor((attendance.CheckInTime.Value - attendance.ShiftStartAtSnapshot).TotalMinutes));
                    if (approvedLateReq != null && string.Equals(approvedLateReq.Request?.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
                    {
                        attendance.LateArrivalRequestId ??= approvedLateReq.RequestId;
                        attendance.ExcusedLateMinutes = attendance.CheckInTime.Value <= approvedLateReq.RequestedTime.AddMinutes(graceIn)
                            ? attendance.TotalLateMinutes
                            : 0;
                    }
                    else
                    {
                        attendance.ExcusedLateMinutes = Math.Min(attendance.ExcusedLateMinutes, attendance.TotalLateMinutes);
                    }
                    attendance.ChargeableLateMinutes = Math.Max(0, attendance.TotalLateMinutes - attendance.ExcusedLateMinutes);
                }
                else
                {
                    attendance.TotalLateMinutes = 0;
                    attendance.ExcusedLateMinutes = 0;
                    attendance.ChargeableLateMinutes = 0;
                }

                // 3. Recalculate early leave minutes (restoring approved EarlyLeaveRequest exemption if applicable)
                var approvedEarlyReq = attendance.EarlyLeaveRequest;
                if (approvedEarlyReq == null && attendance.AssignmentId > 0)
                {
                    approvedEarlyReq = await _timesheetRepo.GetApprovedTimeAdjustmentDetailAsync(
                        attendance.AssignmentId, "EARLY_LEAVE", cancellationToken);
                }

                if (attendance.CheckOutTime.Value < attendance.ShiftEndAtSnapshot.AddMinutes(-graceOut))
                {
                    attendance.TotalEarlyLeaveMinutes = (int)Math.Max(0, Math.Floor((attendance.ShiftEndAtSnapshot - attendance.CheckOutTime.Value).TotalMinutes));
                    if (approvedEarlyReq != null && string.Equals(approvedEarlyReq.Request?.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
                    {
                        attendance.EarlyLeaveRequestId ??= approvedEarlyReq.RequestId;
                        attendance.ExcusedEarlyLeaveMinutes = attendance.CheckOutTime.Value >= approvedEarlyReq.RequestedTime.AddMinutes(-graceOut)
                            ? attendance.TotalEarlyLeaveMinutes
                            : 0;
                    }
                    else
                    {
                        attendance.ExcusedEarlyLeaveMinutes = Math.Min(attendance.ExcusedEarlyLeaveMinutes, attendance.TotalEarlyLeaveMinutes);
                    }
                    attendance.ChargeableEarlyLeaveMinutes = Math.Max(0, attendance.TotalEarlyLeaveMinutes - attendance.ExcusedEarlyLeaveMinutes);
                }
                else
                {
                    attendance.TotalEarlyLeaveMinutes = 0;
                    attendance.ExcusedEarlyLeaveMinutes = 0;
                    attendance.ChargeableEarlyLeaveMinutes = 0;
                }

                // 4. Update Status (violation statuses reflect chargeable minutes, matching check-out logic)
                bool hasLate = attendance.ChargeableLateMinutes > 0;
                bool hasEarly = attendance.ChargeableEarlyLeaveMinutes > 0;

                if (hasLate && hasEarly)
                    attendance.Status = "LATE_AND_EARLY_LEAVE";
                else if (hasLate)
                    attendance.Status = "LATE";
                else if (hasEarly)
                    attendance.Status = "EARLY_LEAVE";
                else
                    attendance.Status = "PRESENT";

                if (attendance.Assignment != null)
                {
                    attendance.Assignment.Status = "COMPLETED";
                    attendance.Assignment.UpdatedAt = now;
                }

                attendance.CompletedAt ??= now;
                attendance.UpdatedAt = now;
            }
            else
            {
                // One side of check-in/check-out is still missing -> remain ABSENT with zero payable/penalty minutes
                ApplyAbsentState(attendance, now);
            }

            historyRecord = new AttendanceAdjustmentHistory
            {
                AttendanceId = attendance.AttendanceId,
                AdjustedBy = managerId,
                AdjustmentSource = "STAFF_REQUEST",
                Reason = !string.IsNullOrWhiteSpace(approved.ManagerNote)
                    ? approved.ManagerNote
                    : (!string.IsNullOrWhiteSpace(approved.Reason) ? approved.Reason : "Timesheet adjustment request approved"),
                OldCheckInTime = oldCheckIn,
                NewCheckInTime = attendance.CheckInTime,
                OldCheckOutTime = oldCheckOut,
                NewCheckOutTime = attendance.CheckOutTime,
                OldActualWorkingMinutes = oldWorkMinutes,
                NewActualWorkingMinutes = attendance.ActualWorkingMinutes,
                OldTotalLateMinutes = oldTotalLateMinutes,
                NewTotalLateMinutes = attendance.TotalLateMinutes,
                OldChargeableLateMinutes = oldChargeableLateMinutes,
                NewChargeableLateMinutes = attendance.ChargeableLateMinutes,
                OldTotalEarlyLeaveMinutes = oldTotalEarlyLeaveMinutes,
                NewTotalEarlyLeaveMinutes = attendance.TotalEarlyLeaveMinutes,
                OldChargeableEarlyLeaveMinutes = oldChargeableEarlyLeaveMinutes,
                NewChargeableEarlyLeaveMinutes = attendance.ChargeableEarlyLeaveMinutes,
                AdjustedAt = now
            };
        }

        // Recalculate Timesheet aggregates
        var timesheet = approved.Timesheet;
        if (timesheet != null)
        {
            await RecalculateTimesheetAggregatesAsync(timesheet, attendance, managerId, now, cancellationToken);

            var otherPendingAdjustments = await _timesheetRepo.HasOtherPendingAdjustmentsAsync(
                timesheet.TimesheetId, adjustmentRequestId, cancellationToken);

            if (!otherPendingAdjustments)
            {
                timesheet.StaffReviewStatus = "PENDING";
                timesheet.StaffReviewedAt = null;
                timesheet.StaffReviewNote = null;
                timesheet.UpdatedAt = now;
            }
        }

        // Create In-App Notification in DB for Staff
        var shiftNameForNotif = attendance?.Assignment?.Shift?.ShiftNameSnapshot ?? "Shift";
        var shiftDateForNotif = attendance?.ShiftStartAtSnapshot.ToString("dd/MM/yyyy") ?? "";
        var notif = new WorkShiftManagement.DAL.Entities.Notification
        {
            Title = "Timesheet Adjustment Approved",
            Content = $"Your adjustment request for shift '{shiftNameForNotif}' on {shiftDateForNotif} has been approved by the manager. Actual attendance hours have been updated. Please review your timesheet and confirm.",
            NotificationType = "TIMESHEET",
            CreatedBy = managerId,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false,
            TargetType = "Custom",
            Channels = new List<string> { "InApp" },
            TargetRoles = new List<string> { "STAFF" }
        };

        notif.UserNotifications.Add(new UserNotification
        {
            UserId = approved.UserId,
            IsRead = false,
            CreatedAt = now
        });

        await _timesheetRepo.ApproveAdjustmentRequestAsync(historyRecord, notif, cancellationToken);

        if (_auditLogHelper != null)
        {
            await _auditLogHelper.LogAsync(
                action: "APPROVE_TIMESHEET_ADJUSTMENT",
                tableName: "timesheet_adjustment_requests",
                recordId: approved.AdjustmentRequestId.ToString(),
                oldValue: new
                {
                    Status = "PENDING",
                    OldCheckInTime = approved.CurrentCheckInSnapshot,
                    OldCheckOutTime = approved.CurrentCheckOutSnapshot
                },
                newValue: new
                {
                    approved.AdjustmentRequestId,
                    approved.TimesheetId,
                    approved.AttendanceId,
                    StaffId = approved.UserId,
                    approved.Status,
                    approved.AdjustCheckIn,
                    approved.RequestedCheckInTime,
                    approved.AdjustCheckOut,
                    approved.RequestedCheckOutTime,
                    approved.ReviewedBy,
                    approved.ReviewedAt
                },
                actorUserId: managerId,
                cancellationToken: cancellationToken);
        }

        try
        {
            var shiftName = approved.Attendance?.Assignment?.Shift?.ShiftNameSnapshot ?? "Shift";
            await _realtimePublisher.PublishAsync(approved.UserId, new RealtimeNotificationResponse
            {
                Title = "Timesheet Adjustment Approved",
                Message = $"Your adjustment request for shift '{shiftName}' has been approved.",
                CreatedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish realtime notification to staff member {StaffId}", approved.UserId);
        }

        return MapToAdjustmentDto(approved);
    }

    public async Task<ManagerTimesheetAdjustmentDto> RejectAdjustmentRequestAsync(
        Guid managerId,
        int adjustmentRequestId,
        RejectAdjustmentRequestDto dto,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
            throw new ArgumentException("Authenticated manager identity is required.");

        if (string.IsNullOrWhiteSpace(dto?.ManagerNote))
            throw new ArgumentException("Rejection note is required.");

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        int branchId = manager.BranchId
            ?? throw new InvalidOperationException("Manager is not currently assigned to any branch.");

        var rejected = await _timesheetRepo.GetAdjustmentRequestForResolutionAsync(
            adjustmentRequestId, branchId, cancellationToken)
            ?? throw new KeyNotFoundException($"Timesheet adjustment request #{adjustmentRequestId} not found for your branch.");

        if (!string.Equals(rejected.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Adjustment request #{adjustmentRequestId} has already been resolved with status '{rejected.Status}'.");
        }

        var now = DateTime.UtcNow;
        var trimmedNote = dto.ManagerNote.Trim();
        rejected.Status = "REJECTED";
        rejected.ReviewedBy = managerId;
        rejected.ReviewedAt = now;
        rejected.ManagerNote = trimmedNote;
        rejected.UpdatedAt = now;

        bool attNormalized = false;
        if (rejected.Attendance != null &&
            (!rejected.Attendance.CheckInTime.HasValue ||
             !rejected.Attendance.CheckOutTime.HasValue ||
             string.Equals(rejected.Attendance.Status, "INCOMPLETE", StringComparison.OrdinalIgnoreCase)))
        {
            // Rejection preserves ABSENT (and normalizes any legacy INCOMPLETE row to ABSENT).
            attNormalized = ApplyAbsentState(rejected.Attendance, now);
        }

        var timesheet = rejected.Timesheet;
        if (timesheet != null)
        {
            if (attNormalized || timesheet.IncompleteShiftCount != 0)
            {
                await RecalculateTimesheetAggregatesAsync(timesheet, rejected.Attendance, managerId, now, cancellationToken);
            }

            var otherPendingAdjustments = await _timesheetRepo.HasOtherPendingAdjustmentsAsync(
                timesheet.TimesheetId, adjustmentRequestId, cancellationToken);

            if (!otherPendingAdjustments)
            {
                timesheet.StaffReviewStatus = "PENDING";
                timesheet.StaffReviewedAt = null;
                timesheet.StaffReviewNote = null;
                timesheet.UpdatedAt = now;
            }
        }

        // Create In-App Notification in DB for Staff
        var shiftNameForNotif = rejected.Attendance?.Assignment?.Shift?.ShiftNameSnapshot ?? "Shift";
        var shiftDateForNotif = rejected.Attendance?.ShiftStartAtSnapshot.ToString("dd/MM/yyyy") ?? "";
        var rejectNotif = new WorkShiftManagement.DAL.Entities.Notification
        {
            Title = "Timesheet Adjustment Rejected",
            Content = $"Your adjustment request for shift '{shiftNameForNotif}' on {shiftDateForNotif} was rejected by the manager (Reason: {trimmedNote}). Please review your timesheet and confirm.",
            NotificationType = "TIMESHEET",
            CreatedBy = managerId,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false,
            TargetType = "Custom",
            Channels = new List<string> { "InApp" },
            TargetRoles = new List<string> { "STAFF" }
        };

        rejectNotif.UserNotifications.Add(new UserNotification
        {
            UserId = rejected.UserId,
            IsRead = false,
            CreatedAt = now
        });

        await _timesheetRepo.RejectAdjustmentRequestAsync(rejectNotif, cancellationToken);

        if (_auditLogHelper != null)
        {
            await _auditLogHelper.LogAsync(
                action: "REJECT_TIMESHEET_ADJUSTMENT",
                tableName: "timesheet_adjustment_requests",
                recordId: rejected.AdjustmentRequestId.ToString(),
                oldValue: new { Status = "PENDING" },
                newValue: new
                {
                    rejected.AdjustmentRequestId,
                    rejected.TimesheetId,
                    rejected.AttendanceId,
                    StaffId = rejected.UserId,
                    rejected.Status,
                    rejected.ManagerNote,
                    rejected.ReviewedBy,
                    rejected.ReviewedAt
                },
                actorUserId: managerId,
                cancellationToken: cancellationToken);
        }

        try
        {
            var shiftName = rejected.Attendance?.Assignment?.Shift?.ShiftNameSnapshot ?? "Shift";
            await _realtimePublisher.PublishAsync(rejected.UserId, new RealtimeNotificationResponse
            {
                Title = "Timesheet Adjustment Rejected",
                Message = $"Your adjustment request for shift '{shiftName}' has been rejected: {dto.ManagerNote.Trim()}",
                CreatedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish realtime notification to staff member {StaffId}", rejected.UserId);
        }

        return MapToAdjustmentDto(rejected);
    }

    private static ManagerTimesheetAdjustmentDto MapToAdjustmentDto(TimesheetAdjustmentRequest r)
    {
        var shift = r.Attendance?.Assignment?.Shift;
        var week = r.Timesheet?.PayrollPeriod?.ScheduleWeek;
        var period = week != null ? $"{week.WeekStartDate:dd/MM} - {week.WeekEndDate:dd/MM}" : "";

        return new ManagerTimesheetAdjustmentDto
        {
            AdjustmentRequestId = r.AdjustmentRequestId,
            TimesheetId = r.TimesheetId,
            ScheduleWeekId = week?.ScheduleWeekId ?? r.Timesheet?.PayrollPeriod?.ScheduleWeekId ?? 0,
            Period = period,
            StaffId = r.UserId,
            StaffName = r.User?.FullName ?? "Unknown",
            StaffEmail = r.User?.Email,
            StaffPhone = r.User?.Phone,
            RoleName = r.User?.Role?.RoleName ?? "Staff",
            ShiftId = shift?.ShiftId ?? 0,
            ShiftName = shift?.ShiftNameSnapshot ?? "Shift",
            ScheduledStartAt = shift?.ScheduledStartAt ?? r.CreatedAt,
            ScheduledEndAt = shift?.ScheduledEndAt ?? r.CreatedAt,
            OriginalCheckInTime = r.CurrentCheckInSnapshot ?? r.Attendance?.CheckInTime,
            OriginalCheckOutTime = r.CurrentCheckOutSnapshot ?? r.Attendance?.CheckOutTime,
            AdjustCheckIn = r.AdjustCheckIn,
            RequestedCheckInTime = r.RequestedCheckInTime,
            AdjustCheckOut = r.AdjustCheckOut,
            RequestedCheckOutTime = r.RequestedCheckOutTime,
            Reason = r.Reason,
            Status = r.Status,
            ManagerNote = r.ManagerNote,
            ReviewedBy = r.ReviewedBy,
            ReviewedByName = r.ReviewedByNavigation?.FullName,
            ReviewedAt = r.ReviewedAt,
            CreatedAt = r.CreatedAt,
            AuditHistories = r.Attendance?.AttendanceAdjustmentHistories?
                .OrderByDescending(h => h.AdjustedAt)
                .Select(h => new AttendanceAdjustmentAuditHistoryDto
                {
                    AdjustmentHistoryId = h.AdjustmentHistoryId,
                    AttendanceId = h.AttendanceId,
                    AdjustedBy = h.AdjustedBy,
                    AdjustedByName = h.AdjustedByNavigation?.FullName,
                    AdjustmentSource = h.AdjustmentSource,
                    Reason = h.Reason,
                    OldCheckInTime = h.OldCheckInTime,
                    NewCheckInTime = h.NewCheckInTime,
                    OldCheckOutTime = h.OldCheckOutTime,
                    NewCheckOutTime = h.NewCheckOutTime,
                    OldActualWorkingMinutes = h.OldActualWorkingMinutes,
                    NewActualWorkingMinutes = h.NewActualWorkingMinutes,
                    OldTotalLateMinutes = h.OldTotalLateMinutes,
                    NewTotalLateMinutes = h.NewTotalLateMinutes,
                    OldChargeableLateMinutes = h.OldChargeableLateMinutes,
                    NewChargeableLateMinutes = h.NewChargeableLateMinutes,
                    OldTotalEarlyLeaveMinutes = h.OldTotalEarlyLeaveMinutes,
                    NewTotalEarlyLeaveMinutes = h.NewTotalEarlyLeaveMinutes,
                    OldChargeableEarlyLeaveMinutes = h.OldChargeableEarlyLeaveMinutes,
                    NewChargeableEarlyLeaveMinutes = h.NewChargeableEarlyLeaveMinutes,
                    AdjustedAt = h.AdjustedAt
                }).ToList() ?? new()
        };
    }

    public async Task AutoLockExpiredTimesheetsAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting Hangfire job: AutoLockExpiredTimesheetsAsync");

        try
        {
            var lockedResults = await _timesheetRepo.AutoLockExpiredTimesheetsAsync(cancellationToken);
            if (lockedResults.Any(item => item.LockedTimesheets.Count > 0) && _adminRealtimePublisher != null)
                await _adminRealtimePublisher.PublishDataChangedAsync(AdminRealtimeEvents.DataChanged,
                    new { resource = "Timesheets", action = "AUTO_LOCKED" });

            foreach (var item in lockedResults)
            {
                _logger.LogInformation(
                    "Auto-locked timesheets for week {ScheduleWeekId} ({Count} timesheets locked)",
                    item.Week.ScheduleWeekId,
                    item.LockedTimesheets.Count);

                if (item.NotificationId > 0 && item.StaffUserIds.Any())
                {
                    foreach (var staffId in item.StaffUserIds)
                    {
                        try
                        {
                            await _realtimePublisher.PublishAsync(staffId, new RealtimeNotificationResponse
                            {
                                NotificationId = item.NotificationId,
                                Title = "Timesheet Finalized and Locked",
                                Message = item.NotificationContent,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to publish realtime lock notification to staff {StaffId}", staffId);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred during Hangfire job AutoLockExpiredTimesheetsAsync");
            throw;
        }
    }

    public async Task<(byte[] FileBytes, string FileName)> ExportWeeklyTimesheetExcelAsync(
        Guid managerId,
        int scheduleWeekId,
        CancellationToken cancellationToken = default)
    {
        if (managerId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated manager identity is required.");
        }

        var manager = await _timesheetRepo.GetActiveManagerAsync(managerId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Manager account is inactive or was not found.");

        var detail = await GetWeeklyTimesheetDetailAsync(managerId, scheduleWeekId, cancellationToken)
            ?? throw new KeyNotFoundException($"Weekly timesheet details not found for week ID {scheduleWeekId}.");

        if (string.Equals(detail.Status, "NOT GENERATED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot export timesheet: Timesheet has not been generated for this week yet. Please generate the timesheet first.");
        }

        string exportedByName = string.IsNullOrWhiteSpace(manager.FullName) ? "Branch Manager" : manager.FullName;
        return TimesheetExcelExporter.GenerateWeeklyTimesheetExcel(detail, exportedByName);
    }

    private static int GetCheckOutAfterMinutes(Attendance? att, int fallbackMinutes)
    {
        if (att != null && !string.IsNullOrWhiteSpace(att.RuleSnapshotJson))
        {
            try
            {
                var snapshot = JsonSerializer.Deserialize<AttendanceRuleSnapshotRoot>(
                    att.RuleSnapshotJson,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (snapshot?.AttendanceRule != null && snapshot.AttendanceRule.CheckOutAfterMinutes > 0)
                {
                    return snapshot.AttendanceRule.CheckOutAfterMinutes;
                }
            }
            catch
            {
                // Ignore malformed snapshot and fallback to active rule
            }
        }
        return fallbackMinutes;
    }

    private static bool ApplyAbsentState(Attendance attendance, DateTime nowUtc)
    {
        bool changed = false;

        if (!string.Equals(attendance.Status, "ABSENT", StringComparison.Ordinal))
        {
            attendance.Status = "ABSENT";
            changed = true;
        }
        if (attendance.ActualWorkingMinutes != 0) { attendance.ActualWorkingMinutes = 0; changed = true; }
        if (attendance.TotalLateMinutes != 0) { attendance.TotalLateMinutes = 0; changed = true; }
        if (attendance.ExcusedLateMinutes != 0) { attendance.ExcusedLateMinutes = 0; changed = true; }
        if (attendance.ChargeableLateMinutes != 0) { attendance.ChargeableLateMinutes = 0; changed = true; }
        if (attendance.TotalEarlyLeaveMinutes != 0) { attendance.TotalEarlyLeaveMinutes = 0; changed = true; }
        if (attendance.ExcusedEarlyLeaveMinutes != 0) { attendance.ExcusedEarlyLeaveMinutes = 0; changed = true; }
        if (attendance.ChargeableEarlyLeaveMinutes != 0) { attendance.ChargeableEarlyLeaveMinutes = 0; changed = true; }
        if (attendance.CompletedAt.HasValue) { attendance.CompletedAt = null; changed = true; }

        if (changed)
        {
            attendance.UpdatedAt = nowUtc;
        }

        return changed;
    }

    private async Task RecalculateTimesheetAggregatesAsync(
        Timesheet timesheet,
        Attendance? updatedAttendance,
        Guid managerId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var scheduleWeekId = timesheet.PayrollPeriod?.ScheduleWeekId
            ?? updatedAttendance?.Assignment?.Shift?.ScheduleWeekId;

        if (!scheduleWeekId.HasValue)
        {
            return;
        }

        var assignments = await _timesheetRepo.GetActiveAssignmentsForWeekUserAsync(
            scheduleWeekId.Value, timesheet.UserId, cancellationToken);

        int completedCount = 0;
        int absentCount = 0;
        int totalWorkMinutes = 0;
        int totalLateMinutes = 0;
        int excusedLateMinutes = 0;
        int chargeableLateMinutes = 0;
        int totalEarlyLeaveMinutes = 0;
        int excusedEarlyLeaveMinutes = 0;
        int chargeableEarlyLeaveMinutes = 0;

        foreach (var assign in assignments)
        {
            var att = (updatedAttendance != null && assign.AssignmentId == updatedAttendance.AssignmentId)
                ? updatedAttendance
                : assign.Attendance;

            if (att == null || !att.CheckInTime.HasValue || !att.CheckOutTime.HasValue)
            {
                absentCount++;
                continue;
            }

            var status = att.Status?.ToUpperInvariant();
            if (status is "COMPLETED" or "PRESENT" or "LATE" or "EARLY_LEAVE" or "LATE_AND_EARLY_LEAVE")
            {
                completedCount++;
            }
            else
            {
                absentCount++;
                continue;
            }

            totalWorkMinutes += att.ActualWorkingMinutes;
            totalLateMinutes += att.TotalLateMinutes;
            excusedLateMinutes += att.ExcusedLateMinutes;
            chargeableLateMinutes += att.ChargeableLateMinutes;
            totalEarlyLeaveMinutes += att.TotalEarlyLeaveMinutes;
            excusedEarlyLeaveMinutes += att.ExcusedEarlyLeaveMinutes;
            chargeableEarlyLeaveMinutes += att.ChargeableEarlyLeaveMinutes;
        }

        timesheet.TotalAssignedShifts = assignments.Count;
        timesheet.CompletedShiftCount = completedCount;
        timesheet.AbsentShiftCount = absentCount;
        timesheet.IncompleteShiftCount = 0;
        timesheet.TotalWorkMinutes = totalWorkMinutes;
        timesheet.TotalLateMinutes = totalLateMinutes;
        timesheet.ExcusedLateMinutes = excusedLateMinutes;
        timesheet.ChargeableLateMinutes = chargeableLateMinutes;
        timesheet.TotalEarlyLeaveMinutes = totalEarlyLeaveMinutes;
        timesheet.ExcusedEarlyLeaveMinutes = excusedEarlyLeaveMinutes;
        timesheet.ChargeableEarlyLeaveMinutes = chargeableEarlyLeaveMinutes;
        if (timesheet.Status == "REVIEWED")
        {
            timesheet.ReviewedAt = now;
            timesheet.ReviewedBy = managerId;
        }
        timesheet.UpdatedAt = now;
    }
}

