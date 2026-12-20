using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Models;
using WorkShiftManagement.DAL.ReadModels.Staff;
using WorkShiftManagement.BLL.DTOs.Staff.Timesheet;
using WorkShiftManagement.BLL.Interfaces.Common;
using WorkShiftManagement.BLL.Interfaces.Staff;
using WorkShiftManagement.DAL.Interfaces.Staff;

namespace WorkShiftManagement.BLL.Services.Staff;

public sealed class StaffTimesheetService : IStaffTimesheetService
{
    private readonly IStaffTimesheetRepo _repo;
    private readonly ILogger<StaffTimesheetService> _logger;
    private readonly IAuditLogHelper? _auditLogHelper;

    public StaffTimesheetService(
        IStaffTimesheetRepo repo,
        ILogger<StaffTimesheetService> logger,
        IAuditLogHelper? auditLogHelper = null)
    {
        _repo = repo;
        _logger = logger;
        _auditLogHelper = auditLogHelper;
    }

    public async Task<StaffWeeklyTimesheetResponse?> GetMyWeeklyTimesheetAsync(
        Guid staffId,
        int? scheduleWeekId,
        CancellationToken cancellationToken = default)
    {
        if (staffId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated staff identity is required.");
        }

        var staff = await _repo.GetActiveStaffAsync(staffId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Staff account is inactive or was not found.");

        int branchId = staff.BranchId
            ?? throw new InvalidOperationException("Staff is not currently assigned to any branch.");

        var availableWeeks = await _repo.GetAvailableWeeksForStaffAsync(branchId, staffId, cancellationToken);
        if (availableWeeks.Count == 0)
        {
            return null;
        }

        int targetWeekId;
        if (scheduleWeekId.HasValue && scheduleWeekId.Value > 0 && availableWeeks.Any(w => w.ScheduleWeekId == scheduleWeekId.Value))
        {
            targetWeekId = scheduleWeekId.Value;
        }
        else
        {
            // Pick most recent week with generated timesheet for this staff, or fallback to latest week
            var weekWithTimesheet = availableWeeks.FirstOrDefault(w => w.HasTimesheet);

            targetWeekId = weekWithTimesheet?.ScheduleWeekId ?? availableWeeks[0].ScheduleWeekId;
        }

        var week = await _repo.GetWeeklyScheduleWithStaffShiftsAsync(targetWeekId, branchId, staffId, cancellationToken);
        if (week == null)
        {
            return null;
        }

        var staffTimesheet = week.PayrollPeriod?.Timesheets.FirstOrDefault(t => t.UserId == staffId);

        var staffAssignments = week.Assignments;

        string status;
        string staffReviewStatus;
        int? timesheetId;
        int totalAssigned;
        int completedShifts;
        int absentShifts;
        int incompleteShifts;
        int totalWorkMinutes;
        int totalLateMinutes;
        int totalEarlyLeaveMinutes;
        bool canConfirm;
        bool isLocked;
        DateTime? reviewDeadline = null;
        bool isPastDeadline = false;
        int pendingAdjustmentCount = 0;

        if (staffTimesheet != null)
        {
            status = staffTimesheet.Status ?? "GENERATED";
            staffReviewStatus = staffTimesheet.StaffReviewStatus ?? "PENDING";
            timesheetId = staffTimesheet.TimesheetId;
            totalAssigned = staffTimesheet.TotalAssignedShifts;
            completedShifts = staffTimesheet.CompletedShiftCount;
            absentShifts = staffTimesheet.AbsentShiftCount;
            incompleteShifts = 0;
            totalWorkMinutes = staffTimesheet.TotalWorkMinutes;
            totalLateMinutes = staffTimesheet.TotalLateMinutes;
            totalEarlyLeaveMinutes = staffTimesheet.TotalEarlyLeaveMinutes;
            isLocked = string.Equals(status, "LOCKED", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "REVIEWED", StringComparison.OrdinalIgnoreCase);

            reviewDeadline = staffTimesheet.ReviewDeadline;
            if (!reviewDeadline.HasValue)
            {
                var firstGeneratedAt = staffTimesheet.GeneratedAt ?? week.PayrollPeriod?.CreatedAt ?? DateTime.UtcNow;
                var vnOffset = TimeSpan.FromHours(7);
                var generatedAtVn = firstGeneratedAt + vnOffset;
                var endOfDayVn = generatedAtVn.Date.AddDays(1).AddTicks(-1);
                reviewDeadline = endOfDayVn - vnOffset;
            }
            isPastDeadline = DateTime.UtcNow >= reviewDeadline.Value;

            pendingAdjustmentCount = staffTimesheet.TimesheetAdjustmentRequests?
                .Count(r => string.Equals(r.Status, "PENDING", StringComparison.OrdinalIgnoreCase)) ?? 0;

            canConfirm = string.Equals(status, "GENERATED", StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(staffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase) &&
                         pendingAdjustmentCount == 0 &&
                         !isPastDeadline;
        }
        else
        {
            status = "NOT GENERATED";
            staffReviewStatus = "-";
            timesheetId = null;
            totalAssigned = staffAssignments.Count;
            completedShifts = 0;
            absentShifts = 0;
            incompleteShifts = 0;
            totalWorkMinutes = 0;
            totalLateMinutes = 0;
            totalEarlyLeaveMinutes = 0;
            canConfirm = false;
            isLocked = false;
        }

        var allAdjsByAttendance = staffTimesheet?.TimesheetAdjustmentRequests?
            .GroupBy(r => r.AttendanceId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).ToList())
            ?? new Dictionary<int, List<StaffTimesheetAdjustmentReadModel>>();

        var activeRule = await _repo.GetActiveAttendanceRuleAsync(cancellationToken);
        int defaultCheckOutAfterMinutes = activeRule?.CheckOutAfterMinutes ?? 60;
        var nowUtc = DateTime.UtcNow;

        var shiftDtos = staffAssignments.Select(x =>
        {
            var att = x.Assignment.Attendance;
            bool isExcusedLeave = x.Assignment.HasApprovedLeave || string.Equals(att?.Status, "LEAVE", StringComparison.OrdinalIgnoreCase);
            string? leaveReason = x.Assignment.LeaveReason;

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
                    var checkOutCutoffUtc = x.Shift.ScheduledEndAt.AddMinutes(GetCheckOutAfterMinutes(att.RuleSnapshotJson, defaultCheckOutAfterMinutes));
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

            var reqList = att != null && allAdjsByAttendance.TryGetValue(att.AttendanceId, out var foundList)
                ? foundList
                : new List<StaffTimesheetAdjustmentReadModel>();

            var adj = reqList.FirstOrDefault();

            bool hasAdj = adj != null;
            string? adjStatus = adj?.Status;

            bool hasPending = reqList.Any(r => string.Equals(r.Status, "PENDING", StringComparison.OrdinalIgnoreCase));

            var checkInReq = reqList.FirstOrDefault(r => r.AdjustCheckIn && !string.Equals(r.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase));
            bool isCheckInLocked = checkInReq != null;
            string? checkInLockReason = checkInReq?.Status;

            var checkOutReq = reqList.FirstOrDefault(r => r.AdjustCheckOut && !string.Equals(r.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase));
            bool isCheckOutLocked = checkOutReq != null;
            string? checkOutLockReason = checkOutReq?.Status;

            bool canRequestAdj = !isLocked &&
                                 string.Equals(status, "GENERATED", StringComparison.OrdinalIgnoreCase) &&
                                 !isPastDeadline &&
                                 !string.Equals(staffReviewStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase) &&
                                 !hasPending &&
                                 (!isCheckInLocked || !isCheckOutLocked);

            bool canCancelAdj = hasPending && !isLocked && !isPastDeadline;

            return new StaffShiftAttendanceDto
            {
                AssignmentId = x.Assignment.AssignmentId,
                AttendanceId = att?.AttendanceId,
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

                HasAdjustmentRequest = hasAdj,
                AdjustmentRequestId = adj?.AdjustmentRequestId,
                AdjustmentStatus = adjStatus,
                RequestedCheckInTime = adj?.RequestedCheckInTime,
                RequestedCheckOutTime = adj?.RequestedCheckOutTime,
                AdjustmentReason = adj?.Reason,
                ManagerNote = adj?.ManagerNote,
                CanRequestAdjustment = canRequestAdj,
                CanCancelAdjustment = canCancelAdj,
                IsCheckInLocked = isCheckInLocked,
                CheckInLockReason = checkInLockReason,
                IsCheckOutLocked = isCheckOutLocked,
                CheckOutLockReason = checkOutLockReason,
                Penalties = new()
            };
        }).ToList();

        if (staffTimesheet == null)
        {
            completedShifts = shiftDtos.Count(s => s.AttendanceStatus is "COMPLETED" or "PRESENT" or "LATE" or "EARLY_LEAVE" or "LATE_AND_EARLY_LEAVE");
            absentShifts = shiftDtos.Count(s => s.AttendanceStatus == "ABSENT");
            incompleteShifts = 0;
            totalWorkMinutes = shiftDtos.Where(s => s.AttendanceStatus != "ABSENT").Sum(s => s.ActualWorkingMinutes);
            totalLateMinutes = shiftDtos.Where(s => s.AttendanceStatus != "ABSENT").Sum(s => s.TotalLateMinutes);
            totalEarlyLeaveMinutes = shiftDtos.Where(s => s.AttendanceStatus != "ABSENT").Sum(s => s.TotalEarlyLeaveMinutes);
        }

        decimal totalWorkHours = Math.Round((decimal)totalWorkMinutes / 60m, 2);

        var weekOptions = availableWeeks.Select(w =>
        {
            return new StaffTimesheetWeekOptionDto
            {
                ScheduleWeekId = w.ScheduleWeekId,
                Period = $"{w.WeekStartDate:dd/MM} - {w.WeekEndDate:dd/MM}",
                WeekStartDate = w.WeekStartDate,
                WeekEndDate = w.WeekEndDate,
                HasTimesheet = w.HasTimesheet,
                Status = w.Status
            };
        }).ToList();

        return new StaffWeeklyTimesheetResponse
        {
            ScheduleWeekId = week.ScheduleWeekId,
            PayrollPeriodId = week.PayrollPeriod?.PayrollPeriodId,
            TimesheetId = timesheetId,
            Period = $"{week.WeekStartDate:dd/MM} - {week.WeekEndDate:dd/MM}",
            WeekStartDate = week.WeekStartDate,
            WeekEndDate = week.WeekEndDate,
            BranchId = week.BranchId,
            BranchName = week.BranchName,
            Status = status,
            StaffReviewStatus = staffReviewStatus,
            CanConfirm = canConfirm,
            IsLocked = isLocked,
            ReviewDeadline = reviewDeadline,
            IsPastDeadline = isPastDeadline,
            PendingAdjustmentCount = pendingAdjustmentCount,
            CheckInBeforeMinutes = activeRule?.CheckInBeforeMinutes ?? 30,
            CheckOutAfterMinutes = activeRule?.CheckOutAfterMinutes ?? 60,
            TotalAssignedShifts = totalAssigned,
            CompletedShifts = completedShifts,
            AbsentShifts = absentShifts,
            IncompleteShifts = incompleteShifts,
            TotalWorkHours = totalWorkHours,
            TotalWorkMinutes = totalWorkMinutes,
            TotalLateMinutes = totalLateMinutes,
            TotalEarlyLeaveMinutes = totalEarlyLeaveMinutes,
            Shifts = shiftDtos,
            AvailableWeeks = weekOptions
        };
    }

    public async Task<StaffWeeklyTimesheetResponse> ConfirmTimesheetAsync(
        Guid staffId,
        int scheduleWeekId,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (staffId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated staff identity is required.");
        }

        if (scheduleWeekId <= 0)
        {
            throw new ArgumentException("Valid schedule week ID is required.");
        }

        var staff = await _repo.GetActiveStaffAsync(staffId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Staff account is inactive or was not found.");

        var timesheet = await _repo.GetStaffTimesheetForWeekAsync(scheduleWeekId, staffId, cancellationToken);
        if (timesheet == null)
        {
            throw new KeyNotFoundException("Timesheet record for this week was not found or has not been generated yet.");
        }

        var oldSnapshot = new
        {
            timesheet.TimesheetId,
            timesheet.StaffReviewStatus,
            timesheet.StaffReviewedAt,
            timesheet.StaffReviewNote
        };

        await ConfirmTimesheetCoreAsync(timesheet.TimesheetId, staff, note, cancellationToken);

        if (_auditLogHelper != null)
        {
            await _auditLogHelper.LogAsync(
                action: "CONFIRM_TIMESHEET",
                tableName: "timesheets",
                recordId: timesheet.TimesheetId.ToString(),
                oldValue: oldSnapshot,
                newValue: new
                {
                    timesheet.TimesheetId,
                    ScheduleWeekId = scheduleWeekId,
                    StaffReviewStatus = "CONFIRMED",
                    StaffReviewNote = note
                },
                actorUserId: staffId,
                cancellationToken: cancellationToken);
        }

        var updated = await GetMyWeeklyTimesheetAsync(staffId, scheduleWeekId, cancellationToken);
        return updated ?? throw new InvalidOperationException("Failed to retrieve timesheet after confirmation.");
    }

    private async Task ConfirmTimesheetCoreAsync(
        int timesheetId,
        User staff,
        string? note,
        CancellationToken cancellationToken)
    {
        var timesheet = await _repo.GetTimesheetForConfirmationAsync(timesheetId, staff.UserId, cancellationToken);
        if (timesheet == null)
        {
            return;
        }

        if (string.Equals(timesheet.Status, "LOCKED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(timesheet.Status, "REVIEWED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot confirm: Timesheet is already reviewed or locked.");
        }

        if (string.Equals(timesheet.StaffReviewStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This timesheet has already been confirmed.");
        }

        if (string.Equals(timesheet.StaffReviewStatus, "ADJUSTMENT_PENDING", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot confirm: You have pending adjustment requests under review by your manager.");
        }

        if (string.Equals(timesheet.StaffReviewStatus, "NO_RESPONSE", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Cannot confirm: The review deadline has expired and this timesheet is marked as NO_RESPONSE.");
        }

        var now = DateTime.UtcNow;
        var reviewDeadlineUtc = timesheet.ReviewDeadline ?? (timesheet.GeneratedAt ?? timesheet.CreatedAt).AddHours(24);
        if (now >= reviewDeadlineUtc)
        {
            timesheet.StaffReviewStatus = "NO_RESPONSE";
            timesheet.UpdatedAt = now;
            await _repo.SaveChangesAsync(cancellationToken);
            throw new InvalidOperationException("Cannot confirm: The review deadline has expired and this timesheet is marked as NO_RESPONSE.");
        }

        timesheet.StaffReviewStatus = "CONFIRMED";
        timesheet.StaffReviewedAt = now;
        timesheet.StaffReviewNote = note;
        timesheet.UpdatedAt = now;

        var week = timesheet.PayrollPeriod?.ScheduleWeek;
        if (week != null)
        {
            var managerIds = await _repo.GetActiveManagerIdsByBranchAsync(week.BranchId, cancellationToken);
            if (managerIds.Count > 0)
            {
                var staffName = staff.FullName ?? "Staff member";
                var notif = new WorkShiftManagement.DAL.Entities.Notification
                {
                    Title = "Timesheet Confirmed by Staff",
                    Content = $"{staffName} has confirmed their timesheet for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy}.",
                    NotificationType = "TIMESHEET",
                    CreatedBy = staff.UserId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    IsDeleted = false,
                    TargetType = "Custom",
                    Channels = new List<string> { "InApp" },
                    TargetRoles = new List<string> { "MANAGER" }
                };

                foreach (var mId in managerIds)
                {
                    notif.UserNotifications.Add(new UserNotification
                    {
                        UserId = mId,
                        IsRead = false,
                        CreatedAt = now
                    });
                }

                _repo.AddNotification(notif);
            }
        }

        await _repo.SaveChangesAsync(cancellationToken);
    }

    public async Task<StaffWeeklyTimesheetResponse> SubmitAdjustmentRequestsAsync(
        Guid staffId,
        SubmitTimesheetAdjustmentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (staffId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated staff identity is required.");
        }

        if (request == null || request.ScheduleWeekId <= 0)
        {
            throw new ArgumentException("Valid schedule week ID is required.");
        }

        if (request.Adjustments == null || !request.Adjustments.Any())
        {
            throw new ArgumentException("Adjustments list cannot be empty.");
        }

        var staff = await _repo.GetActiveStaffAsync(staffId, cancellationToken)
            ?? throw new UnauthorizedAccessException("Staff account is inactive or was not found.");

        var submissionItems = request.Adjustments.Select(a => new StaffAdjustmentSubmissionItem
        {
            AssignmentId = a.AssignmentId,
            AttendanceId = a.AttendanceId,
            AdjustCheckIn = a.AdjustCheckIn,
            RequestedCheckInTime = a.RequestedCheckInTime,
            AdjustCheckOut = a.AdjustCheckOut,
            RequestedCheckOutTime = a.RequestedCheckOutTime,
            Reason = a.Reason
        }).ToList();

        await _repo.SubmitAdjustmentRequestsAsync(request.ScheduleWeekId, staffId, submissionItems, cancellationToken);

        var updated = await GetMyWeeklyTimesheetAsync(staffId, request.ScheduleWeekId, cancellationToken);
        return updated ?? throw new InvalidOperationException("Failed to retrieve updated timesheet after submitting adjustments.");
    }

    public async Task<StaffWeeklyTimesheetResponse> CancelAdjustmentRequestAsync(
        Guid staffId,
        int adjustmentRequestId,
        CancellationToken cancellationToken = default)
    {
        if (staffId == Guid.Empty)
        {
            throw new ArgumentException("Authenticated staff identity is required.");
        }

        if (adjustmentRequestId <= 0)
        {
            throw new ArgumentException("Valid adjustment request ID is required.");
        }

        var request = await _repo.GetAdjustmentRequestForCancellationAsync(adjustmentRequestId, staffId, cancellationToken);
        if (request == null)
        {
            throw new KeyNotFoundException($"Timesheet adjustment request #{adjustmentRequestId} was not found or does not belong to you.");
        }

        if (!string.Equals(request.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Only PENDING adjustment requests can be cancelled. Current status is '{request.Status}'.");
        }

        var timesheet = request.Timesheet;
        var week = timesheet?.PayrollPeriod?.ScheduleWeek;
        var now = DateTime.UtcNow;

        if (timesheet != null)
        {
            var reviewDeadlineUtc = timesheet.ReviewDeadline ?? (timesheet.GeneratedAt ?? timesheet.CreatedAt).AddHours(24);
            if (now >= reviewDeadlineUtc)
            {
                throw new InvalidOperationException("The review deadline has expired. You can no longer cancel this adjustment request.");
            }

            if (string.Equals(timesheet.Status, "REVIEWED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(timesheet.Status, "LOCKED", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("This timesheet has already been reviewed or locked.");
            }
        }

        request.Status = "CANCELLED";
        request.UpdatedAt = now;

        bool attNormalized = false;
        if (request.Attendance != null &&
            (!request.Attendance.CheckInTime.HasValue ||
             !request.Attendance.CheckOutTime.HasValue ||
             string.Equals(request.Attendance.Status, "INCOMPLETE", StringComparison.OrdinalIgnoreCase)))
        {
            attNormalized = ApplyAbsentState(request.Attendance, now);
        }

        if (timesheet != null)
        {
            if ((attNormalized || timesheet.IncompleteShiftCount != 0) && week != null)
            {
                var assignments = await _repo.GetActiveAssignmentsForWeekUserAsync(week.ScheduleWeekId, staffId, cancellationToken);
                RecalculateTimesheetAggregates(timesheet, assignments, now);
            }

            bool hasOtherPending = await _repo.HasOtherPendingAdjustmentsAsync(timesheet.TimesheetId, adjustmentRequestId, cancellationToken);
            if (!hasOtherPending)
            {
                timesheet.StaffReviewStatus = "PENDING";
                timesheet.UpdatedAt = now;
            }
        }

        var staffName = request.User?.FullName ?? "Staff member";
        var shiftName = request.Attendance?.Assignment?.Shift?.ShiftNameSnapshot ?? "Shift";
        var shiftDate = request.Attendance?.ShiftStartAtSnapshot ?? DateTime.UtcNow;
        var scheduleWeekId = week?.ScheduleWeekId ?? 0;
        var branchId = week?.BranchId ?? request.User?.BranchId ?? 0;

        var managerIds = await _repo.GetActiveManagerIdsByBranchAsync(branchId, cancellationToken);
        string notificationContent = $"Staff {staffName} has cancelled their adjustment request for shift '{shiftName}' on {shiftDate:dd/MM/yyyy}.";

        if (managerIds.Count > 0)
        {
            var notif = new WorkShiftManagement.DAL.Entities.Notification
            {
                Title = "Adjustment Request Cancelled",
                Content = notificationContent,
                NotificationType = "TIMESHEET",
                CreatedBy = staffId,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false,
                TargetType = "Custom",
                Channels = new List<string> { "InApp" },
                TargetRoles = new List<string> { "MANAGER" }
            };

            foreach (var mId in managerIds)
            {
                notif.UserNotifications.Add(new UserNotification
                {
                    UserId = mId,
                    IsRead = false,
                    CreatedAt = now
                });
            }

            _repo.AddNotification(notif);
        }

        await _repo.SaveChangesAsync(cancellationToken);

        var updated = await GetMyWeeklyTimesheetAsync(staffId, scheduleWeekId, cancellationToken);
        return updated ?? throw new InvalidOperationException("Failed to retrieve updated timesheet after cancelling adjustment.");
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

    private static void RecalculateTimesheetAggregates(
        Timesheet timesheet,
        List<ShiftAssignment> assignments,
        DateTime now)
    {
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
            var att = assign.Attendance;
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
        timesheet.UpdatedAt = now;
    }

    private static int GetCheckOutAfterMinutes(string? ruleSnapshotJson, int fallbackMinutes)
    {
        if (!string.IsNullOrWhiteSpace(ruleSnapshotJson))
        {
            try
            {
                var snapshot = JsonSerializer.Deserialize<AttendanceRuleSnapshotRoot>(
                    ruleSnapshotJson,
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
}
