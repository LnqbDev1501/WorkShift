using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkShiftManagement.DAL.Data;
using WorkShiftManagement.DAL.Entities;
using WorkShiftManagement.DAL.Interfaces.Manager;
using WorkShiftManagement.DAL.Models;

namespace WorkShiftManagement.DAL.Repositories.Manager;

public sealed class ManagerTimesheetRepo : IManagerTimesheetRepo
{
    private readonly AppDbContext _context;

    public ManagerTimesheetRepo(AppDbContext context)
    {
        _context = context;
    }

    public Task<User?> GetActiveManagerAsync(Guid managerId, CancellationToken cancellationToken = default)
    {
        return _context.Users
            .AsNoTracking()
            .Include(u => u.Branch)
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u =>
                u.UserId == managerId &&
                u.Status == "ACTIVE" &&
                (u.Role.RoleName == "MANAGER" || u.Role.RoleName == "ADMIN"),
                cancellationToken);
    }

    public async Task<(List<WorkScheduleWeek> Items, int TotalCount)> GetWeeklyTimesheetsAsync(
        int branchId,
        string? search,
        int? scheduleWeekId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? status,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.WorkScheduleWeeks
            .AsNoTracking()
            .Where(w => w.BranchId == branchId &&
                        w.Status != "CANCELLED" &&
                        (w.PayrollPeriod != null || w.Status == "REGISTRATION_CLOSED" || w.Status == "COMPLETED"));

        if (scheduleWeekId.HasValue && scheduleWeekId.Value > 0)
        {
            query = query.Where(w => w.ScheduleWeekId == scheduleWeekId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchPattern = $"%{search.Trim()}%";
            query = query.Where(w =>
                EF.Functions.ILike(w.Branch.BranchName, searchPattern) ||
                (w.PayrollPeriod != null && EF.Functions.ILike(w.PayrollPeriod.PeriodName, searchPattern)) ||
                (w.PayrollPeriod != null && EF.Functions.ILike(w.PayrollPeriod.PeriodCode, searchPattern)));
        }

        if (fromDate.HasValue)
        {
            query = query.Where(w => w.WeekEndDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(w => w.WeekStartDate <= toDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var upperStatus = status.Trim().ToUpperInvariant();
            if (upperStatus == "NOT GENERATED")
            {
                query = query.Where(w => w.PayrollPeriod == null || !w.PayrollPeriod.Timesheets.Any());
            }
            else
            {
                query = query.Where(w =>
                    (w.PayrollPeriod != null && (w.PayrollPeriod.Status == upperStatus || w.PayrollPeriod.Timesheets.Any(t => t.Status == upperStatus))) ||
                    w.Status == upperStatus);
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .AsSplitQuery()
            .Include(w => w.Branch)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
            .OrderByDescending(w => w.WeekStartDate)
            .ThenByDescending(w => w.ScheduleWeekId)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<List<WorkScheduleWeek>> GetAvailableWeeksForBranchAsync(int branchId, CancellationToken cancellationToken = default)
    {
        return _context.WorkScheduleWeeks
            .AsNoTracking()
            .Where(w => w.BranchId == branchId &&
                        w.Status != "CANCELLED" &&
                        (w.PayrollPeriod != null || w.Status == "REGISTRATION_CLOSED" || w.Status == "COMPLETED"))
            .OrderByDescending(w => w.WeekStartDate)
            .ThenByDescending(w => w.ScheduleWeekId)
            .ToListAsync(cancellationToken);
    }

    public async Task<WorkScheduleWeek?> GetWeeklyTimesheetDetailAsync(int scheduleWeekId, int branchId, CancellationToken cancellationToken = default)
    {
        var week = await _context.WorkScheduleWeeks
            .AsNoTracking()
            .AsSplitQuery()
            .Include(w => w.Branch)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.ApprovedByNavigation)
                    .ThenInclude(u => u!.Role)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.User)
                        .ThenInclude(u => u.Role)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.TimesheetAdjustmentRequests)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.LockedByNavigation)
                        .ThenInclude(u => u!.Role)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.ReviewedByNavigation)
                        .ThenInclude(u => u!.Role)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
                    .ThenInclude(a => a.User)
                        .ThenInclude(u => u.Role)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
                    .ThenInclude(a => a.Attendance)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
                    .ThenInclude(a => a.LeaveRequestAssignments)
                        .ThenInclude(l => l.Request)
            .FirstOrDefaultAsync(w => w.ScheduleWeekId == scheduleWeekId && w.BranchId == branchId, cancellationToken);

        if (week?.PayrollPeriod?.Timesheets != null && week.PayrollPeriod.Timesheets.Count > 0)
        {
            var vnOffset = TimeSpan.FromHours(7);
            var now = DateTime.UtcNow;

            var pendingTimesheets = week.PayrollPeriod.Timesheets
                .Where(t => string.Equals(t.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var expiredTimesheetIds = new List<int>();
            foreach (var t in pendingTimesheets)
            {
                var tGenAt = t.GeneratedAt ?? week.PayrollPeriod.CreatedAt;
                var tGenAtVn = tGenAt + vnOffset;
                var tDeadlineUtc = tGenAtVn.Date.AddDays(1).AddTicks(-1) - vnOffset;
                if (now >= tDeadlineUtc)
                {
                    expiredTimesheetIds.Add(t.TimesheetId);
                }
            }

            if (expiredTimesheetIds.Count > 0)
            {
                await _context.Timesheets
                    .Where(t => expiredTimesheetIds.Contains(t.TimesheetId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.StaffReviewStatus, "NO_RESPONSE")
                        .SetProperty(x => x.UpdatedAt, now), cancellationToken);

                foreach (var t in week.PayrollPeriod.Timesheets.Where(t => expiredTimesheetIds.Contains(t.TimesheetId)))
                {
                    t.StaffReviewStatus = "NO_RESPONSE";
                    t.UpdatedAt = now;
                }
            }
        }

        return week;
    }

    public async Task<WorkScheduleWeek?> GetScheduleWeekForGenerationAsync(
        int scheduleWeekId,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        return await _context.WorkScheduleWeeks
            .Include(w => w.Branch)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
                    .ThenInclude(a => a.User)
            .Include(w => w.WorkShifts)
                .ThenInclude(s => s.ShiftAssignments)
                    .ThenInclude(a => a.Attendance)
            .FirstOrDefaultAsync(w => w.ScheduleWeekId == scheduleWeekId && w.BranchId == branchId, cancellationToken);
    }

    public async Task GenerateWeeklyTimesheetAsync(
        IEnumerable<Attendance> newAttendances,
        IEnumerable<Timesheet> newTimesheets,
        WorkShiftManagement.DAL.Entities.Notification? notification,
        CancellationToken cancellationToken = default)
    {
        var attList = newAttendances.ToList();
        if (attList.Count > 0)
        {
            _context.Attendances.AddRange(attList);
        }

        var tsList = newTimesheets.ToList();
        if (tsList.Count > 0)
        {
            _context.Timesheets.AddRange(tsList);
        }

        if (notification != null)
        {
            _context.Notifications.Add(notification);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<(WorkScheduleWeek Week, List<Timesheet> LockedTimesheets, List<Guid> StaffUserIds, List<Guid> AccountantUserIds, int NotificationId, int AccountantNotificationId, string NotificationContent, string AccountantNotificationContent)> LockWeeklyTimesheetAsync(
        int scheduleWeekId,
        int branchId,
        Guid managerId,
        CancellationToken cancellationToken = default)
    {
        var week = await _context.WorkScheduleWeeks
            .Include(w => w.Branch)
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.TimesheetAdjustmentRequests)
            .FirstOrDefaultAsync(w => w.ScheduleWeekId == scheduleWeekId && w.BranchId == branchId, cancellationToken);

        if (week == null)
        {
            throw new KeyNotFoundException($"Schedule week with ID {scheduleWeekId} was not found for your branch.");
        }

        if (week.PayrollPeriod == null || !week.PayrollPeriod.Timesheets.Any())
        {
            throw new InvalidOperationException("Cannot review timesheet: Timesheet for this week has not been generated yet.");
        }

        var timesheets = week.PayrollPeriod.Timesheets.ToList();
        if (week.PayrollPeriod.Status is "SUBMITTED" or "APPROVED" or "PAID" or "CLOSED")
            throw new InvalidOperationException("Payroll period is frozen; timesheet review cannot change it.");

        if (timesheets.All(t => string.Equals(t.Status, "REVIEWED", StringComparison.OrdinalIgnoreCase) || string.Equals(t.Status, "LOCKED", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Timesheet for this week has already been reviewed.");
        }

        int pendingAdjustmentsCount = timesheets
            .SelectMany(t => t.TimesheetAdjustmentRequests ?? Enumerable.Empty<TimesheetAdjustmentRequest>())
            .Count(r => string.Equals(r.Status, "PENDING", StringComparison.OrdinalIgnoreCase));

        if (pendingAdjustmentsCount > 0)
        {
            throw new InvalidOperationException($"Cannot review timesheet: There are {pendingAdjustmentsCount} pending adjustment request(s) awaiting review. Please approve or reject all requests before reviewing.");
        }

        // Vietnam Time (UTC+7)
        var vnOffset = TimeSpan.FromHours(7);

        var now = DateTime.UtcNow;

        // Auto-expire any pending timesheets whose individual deadline has passed
        foreach (var timesheet in timesheets.Where(t => string.Equals(t.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase)))
        {
            var tDeadlineUtc = timesheet.ReviewDeadline ?? (timesheet.GeneratedAt ?? week.PayrollPeriod.CreatedAt).AddHours(24);
            if (now >= tDeadlineUtc)
            {
                timesheet.StaffReviewStatus = "NO_RESPONSE";
                timesheet.UpdatedAt = now;
            }
        }

        int totalStaff = timesheets.Count;
        int confirmedStaff = timesheets.Count(t => string.Equals(t.StaffReviewStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase));
        int noResponseStaff = timesheets.Count(t => string.Equals(t.StaffReviewStatus, "NO_RESPONSE", StringComparison.OrdinalIgnoreCase));
        bool isAllConfirmed = (totalStaff > 0 && confirmedStaff == totalStaff);
        bool isAllResolved = (totalStaff > 0 && (confirmedStaff + noResponseStaff == totalStaff));

        if (!isAllConfirmed && !isAllResolved)
        {
            var latestPendingDeadline = timesheets
                .Where(t => string.Equals(t.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase))
                .Select(t => t.ReviewDeadline ?? (t.GeneratedAt ?? week.PayrollPeriod.CreatedAt).AddHours(24))
                .DefaultIfEmpty()
                .Max();

            var deadlineVnDisplay = latestPendingDeadline != default
                ? (latestPendingDeadline + vnOffset).ToString("HH:mm, dd/MM/yyyy")
                : "the review deadline";

            throw new InvalidOperationException($"Cannot review timesheet: All staff must confirm their timesheet or you must wait until the review window expires ({deadlineVnDisplay}).");
        }

        // Ensure all active assignments in the week have finalized Attendance records (no nulls or INCOMPLETE)
        // before setting ReviewedAt so downstream payroll calculation snapshots match cleanly.
        var activeWeekAssignments = await _context.ShiftAssignments
            .Include(a => a.Shift)
            .Include(a => a.User)
            .Include(a => a.Attendance)
            .Where(a => a.Shift.ScheduleWeekId == scheduleWeekId
                     && a.Shift.Status != "CANCELLED"
                     && a.Status != "CANCELLED")
            .ToListAsync(cancellationToken);

        var dirtyUsers = new HashSet<Guid>();
        var missingAttendanceAssignments = activeWeekAssignments.Where(a => a.Attendance == null).ToList();
        if (missingAttendanceAssignments.Count > 0)
        {
            var activeRule = await GetActiveAttendanceRuleAsync(cancellationToken)
                ?? throw new InvalidOperationException("Cannot review timesheet: No attendance rule is configured in the system.");

            string snapshotJson = JsonSerializer.Serialize(new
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

            foreach (var missingAssign in missingAttendanceAssignments)
            {
                var absentAtt = new Attendance
                {
                    AssignmentId = missingAssign.AssignmentId,
                    AttendanceRuleId = activeRule.AttendanceRuleId,
                    RuleSnapshotJson = snapshotJson,
                    EmployeeFullNameSnapshot = missingAssign.User?.FullName ?? "Staff",
                    ShiftStartAtSnapshot = missingAssign.Shift.ScheduledStartAt,
                    ShiftEndAtSnapshot = missingAssign.Shift.ScheduledEndAt,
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
                _context.Attendances.Add(absentAtt);
                missingAssign.Attendance = absentAtt;
                dirtyUsers.Add(missingAssign.UserId);
            }
        }

        foreach (var assign in activeWeekAssignments.Where(a => a.Attendance != null))
        {
            var att = assign.Attendance!;
            var upperStatus = att.Status?.ToUpperInvariant();
            bool isValidCompleted = att.CheckInTime.HasValue && att.CheckOutTime.HasValue &&
                (upperStatus is "COMPLETED" or "PRESENT" or "LATE" or "EARLY_LEAVE" or "LATE_AND_EARLY_LEAVE");

            if (!isValidCompleted)
            {
                if (ApplyAbsentState(att, now))
                {
                    dirtyUsers.Add(assign.UserId);
                }
            }
        }

        var assignmentsByStaff = activeWeekAssignments
            .GroupBy(a => a.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var timesheet in timesheets)
        {
            var staffAssigns = assignmentsByStaff.GetValueOrDefault(timesheet.UserId) ?? new List<ShiftAssignment>();
            int completedCount = 0;
            int absentCount = 0;
            int totalWorkMinutes = 0;
            int totalLateMinutes = 0;
            int excusedLateMinutes = 0;
            int chargeableLateMinutes = 0;
            int totalEarlyLeaveMinutes = 0;
            int excusedEarlyLeaveMinutes = 0;
            int chargeableEarlyLeaveMinutes = 0;

            foreach (var assign in staffAssigns)
            {
                var att = assign.Attendance;
                var upperStatus = att?.Status?.ToUpperInvariant();
                if (att != null && att.CheckInTime.HasValue && att.CheckOutTime.HasValue &&
                    upperStatus is "COMPLETED" or "PRESENT" or "LATE" or "EARLY_LEAVE" or "LATE_AND_EARLY_LEAVE")
                {
                    completedCount++;
                    totalWorkMinutes += att.ActualWorkingMinutes;
                    totalLateMinutes += att.TotalLateMinutes;
                    excusedLateMinutes += att.ExcusedLateMinutes;
                    chargeableLateMinutes += att.ChargeableLateMinutes;
                    totalEarlyLeaveMinutes += att.TotalEarlyLeaveMinutes;
                    excusedEarlyLeaveMinutes += att.ExcusedEarlyLeaveMinutes;
                    chargeableEarlyLeaveMinutes += att.ChargeableEarlyLeaveMinutes;
                }
                else
                {
                    absentCount++;
                }
            }

            if (dirtyUsers.Contains(timesheet.UserId)
                || timesheet.TotalAssignedShifts != staffAssigns.Count
                || timesheet.CompletedShiftCount != completedCount
                || timesheet.AbsentShiftCount != absentCount
                || timesheet.IncompleteShiftCount != 0
                || timesheet.TotalWorkMinutes != totalWorkMinutes
                || timesheet.TotalLateMinutes != totalLateMinutes
                || timesheet.ExcusedLateMinutes != excusedLateMinutes
                || timesheet.ChargeableLateMinutes != chargeableLateMinutes
                || timesheet.TotalEarlyLeaveMinutes != totalEarlyLeaveMinutes
                || timesheet.ExcusedEarlyLeaveMinutes != excusedEarlyLeaveMinutes
                || timesheet.ChargeableEarlyLeaveMinutes != chargeableEarlyLeaveMinutes)
            {
                timesheet.TotalAssignedShifts = staffAssigns.Count;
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
            }

            if (string.Equals(timesheet.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase))
            {
                timesheet.StaffReviewStatus = "NO_RESPONSE";
            }
            timesheet.Status = "REVIEWED";
            timesheet.ReviewedAt = now;
            timesheet.ReviewedBy = managerId;
            timesheet.LockedAt = null;
            timesheet.LockedBy = null;
            timesheet.UpdatedAt = now;
        }

        var staffUserIds = timesheets.Select(t => t.UserId).Distinct().ToList();
        int notificationId = 0;

        string notificationContent = $"Timesheet for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy} has been reviewed by the branch manager.";

        if (staffUserIds.Count > 0)
        {
            var notification = new WorkShiftManagement.DAL.Entities.Notification
            {
                Title = "Weekly Timesheet Reviewed",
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

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync(cancellationToken);
            notificationId = notification.NotificationId;
        }

        // Query active branch accountants for English notification
        var accountantUserIds = await _context.Users
            .Where(u => u.BranchId == branchId && u.Role.RoleName == "ACCOUNTANT" && u.Status == "ACTIVE" && u.DeletedAt == null)
            .Select(u => u.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        int accountantNotificationId = 0;
        string accountantNotificationContent = $"Timesheet for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy} has been reviewed by the branch manager and is ready for payroll processing.";

        if (accountantUserIds.Count > 0)
        {
            var accountantNotification = new WorkShiftManagement.DAL.Entities.Notification
            {
                Title = "Weekly Timesheet Reviewed",
                Content = accountantNotificationContent,
                NotificationType = "TIMESHEET",
                CreatedBy = managerId,
                CreatedAt = now,
                UpdatedAt = now,
                IsDeleted = false,
                TargetType = "Custom",
                TargetBranchId = null,
                TargetRegionId = null,
                Channels = new List<string> { "InApp" },
                TargetRoles = new List<string> { "ACCOUNTANT" }
            };

            foreach (var accId in accountantUserIds)
            {
                accountantNotification.UserNotifications.Add(new UserNotification
                {
                    UserId = accId,
                    IsRead = false,
                    CreatedAt = now
                });
            }

            _context.Notifications.Add(accountantNotification);
            await _context.SaveChangesAsync(cancellationToken);
            accountantNotificationId = accountantNotification.NotificationId;
        }
        else
        {
            await _context.SaveChangesAsync(cancellationToken);
        }

        return (week, timesheets, staffUserIds, accountantUserIds, notificationId, accountantNotificationId, notificationContent, accountantNotificationContent);
    }

    public async Task<(List<TimesheetAdjustmentRequest> Items, int TotalCount, int PendingCount, int ApprovedCount, int RejectedCount)> GetTimesheetAdjustmentsAsync(
        int branchId,
        string? search,
        string? status,
        int? scheduleWeekId,
        Guid? staffId,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = _context.TimesheetAdjustmentRequests
            .AsNoTracking()
            .Where(r => r.Timesheet.PayrollPeriod.BranchId == branchId);

        if (scheduleWeekId.HasValue && scheduleWeekId.Value > 0)
        {
            baseQuery = baseQuery.Where(r => r.Timesheet.PayrollPeriod.ScheduleWeekId == scheduleWeekId.Value);
        }

        if (staffId.HasValue && staffId.Value != Guid.Empty)
        {
            baseQuery = baseQuery.Where(r => r.UserId == staffId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchLower = search.Trim().ToLower();
            baseQuery = baseQuery.Where(r =>
                r.User.FullName.ToLower().Contains(searchLower) ||
                (r.User.Email != null && r.User.Email.ToLower().Contains(searchLower)) ||
                (r.User.Phone != null && r.User.Phone.Contains(searchLower)) ||
                r.Attendance.Assignment.Shift.ShiftNameSnapshot.ToLower().Contains(searchLower));
        }

        // Calculate counts before status filtering
        int totalCount = await baseQuery.CountAsync(cancellationToken);
        int pendingCount = await baseQuery.CountAsync(r => r.Status == "PENDING", cancellationToken);
        int approvedCount = await baseQuery.CountAsync(r => r.Status == "APPROVED", cancellationToken);
        int rejectedCount = await baseQuery.CountAsync(r => r.Status == "REJECTED", cancellationToken);

        int filteredCount = totalCount;
        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedStatus = status.Trim().ToUpperInvariant();
            baseQuery = baseQuery.Where(r => r.Status == normalizedStatus);
            filteredCount = normalizedStatus switch
            {
                "PENDING" => pendingCount,
                "APPROVED" => approvedCount,
                "REJECTED" => rejectedCount,
                _ => await baseQuery.CountAsync(cancellationToken)
            };
        }

        var items = await baseQuery
            .Include(r => r.User)
                .ThenInclude(u => u.Role)
            .Include(r => r.ReviewedByNavigation)
            .Include(r => r.Timesheet)
                .ThenInclude(t => t.PayrollPeriod)
                    .ThenInclude(p => p.ScheduleWeek)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.Assignment)
                    .ThenInclude(ass => ass.Shift)
            .OrderByDescending(r => r.Status == "PENDING")
            .ThenByDescending(r => r.CreatedAt)
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, filteredCount, pendingCount, approvedCount, rejectedCount);
    }

    public async Task<TimesheetAdjustmentRequest?> GetAdjustmentDetailAsync(
        int adjustmentRequestId,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        return await _context.TimesheetAdjustmentRequests
            .AsNoTracking()
            .Include(r => r.User)
                .ThenInclude(u => u.Role)
            .Include(r => r.ReviewedByNavigation)
            .Include(r => r.Timesheet)
                .ThenInclude(t => t.PayrollPeriod)
                    .ThenInclude(p => p.ScheduleWeek)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.Assignment)
                    .ThenInclude(ass => ass.Shift)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.AttendanceRule)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.AttendanceAdjustmentHistories)
                    .ThenInclude(h => h.AdjustedByNavigation)
            .FirstOrDefaultAsync(r => r.AdjustmentRequestId == adjustmentRequestId && r.Timesheet.PayrollPeriod.BranchId == branchId, cancellationToken);
    }

    public async Task<TimesheetAdjustmentRequest?> GetAdjustmentRequestForResolutionAsync(
        int adjustmentRequestId,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        return await _context.TimesheetAdjustmentRequests
            .Include(r => r.User)
            .Include(r => r.Timesheet)
                .ThenInclude(t => t.PayrollPeriod)
                    .ThenInclude(p => p.ScheduleWeek)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.Assignment)
                    .ThenInclude(ass => ass.Shift)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.AttendanceRule)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.LateArrivalRequest)
                    .ThenInclude(lr => lr!.Request)
            .Include(r => r.Attendance)
                .ThenInclude(a => a.EarlyLeaveRequest)
                    .ThenInclude(er => er!.Request)
            .FirstOrDefaultAsync(r => r.AdjustmentRequestId == adjustmentRequestId && r.Timesheet.PayrollPeriod.BranchId == branchId, cancellationToken);
    }

    public async Task<TimeAdjustmentRequestDetail?> GetApprovedTimeAdjustmentDetailAsync(
        int assignmentId,
        string requestType,
        CancellationToken cancellationToken = default)
    {
        return await _context.TimeAdjustmentRequestDetails
            .AsNoTracking()
            .Include(t => t.Request)
            .FirstOrDefaultAsync(t =>
                t.AssignmentId == assignmentId &&
                t.Request.RequestType == requestType &&
                t.Request.Status == "APPROVED",
                cancellationToken);
    }

    public async Task<List<ShiftAssignment>> GetActiveAssignmentsForWeekUserAsync(
        int scheduleWeekId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ShiftAssignments
            .Include(sa => sa.Attendance)
            .Where(sa => sa.Shift.ScheduleWeekId == scheduleWeekId
                      && sa.UserId == userId
                      && sa.Shift.Status != "CANCELLED"
                      && sa.Status != "CANCELLED")
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasOtherPendingAdjustmentsAsync(
        int timesheetId,
        int excludeAdjustmentRequestId,
        CancellationToken cancellationToken = default)
    {
        return await _context.TimesheetAdjustmentRequests
            .AnyAsync(r => r.TimesheetId == timesheetId
                        && r.AdjustmentRequestId != excludeAdjustmentRequestId
                        && r.Status == "PENDING",
                cancellationToken);
    }

    public async Task ApproveAdjustmentRequestAsync(
        AttendanceAdjustmentHistory? historyRecord,
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default)
    {
        if (historyRecord != null)
        {
            _context.AttendanceAdjustmentHistories.Add(historyRecord);
        }

        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task RejectAdjustmentRequestAsync(
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default)
    {
        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Timesheet?> GetTimesheetForReopenAsync(
        int timesheetId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Timesheets
            .Include(t => t.User)
            .Include(t => t.PayrollPeriod)
                .ThenInclude(p => p!.ScheduleWeek)
                    .ThenInclude(w => w!.Branch)
            .FirstOrDefaultAsync(t => t.TimesheetId == timesheetId, cancellationToken);
    }

    public async Task ReopenStaffTimesheetAsync(
        WorkShiftManagement.DAL.Entities.Notification notification,
        CancellationToken cancellationToken = default)
    {
        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<(WorkScheduleWeek Week, List<Timesheet> LockedTimesheets, List<Guid> StaffUserIds, int NotificationId, string NotificationContent)>> AutoLockExpiredTimesheetsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // Find candidate schedule weeks with GENERATED timesheets
        var candidateWeeks = await _context.WorkScheduleWeeks
            .Include(w => w.PayrollPeriod)
                .ThenInclude(p => p!.Timesheets)
                    .ThenInclude(t => t.TimesheetAdjustmentRequests)
            .Where(w => w.Status != "CANCELLED"
                     && w.PayrollPeriod != null
                     && w.PayrollPeriod.Timesheets.Any(t => t.Status == "GENERATED"))
            .ToListAsync(cancellationToken);

        var results = new List<(WorkScheduleWeek Week, List<Timesheet> LockedTimesheets, List<Guid> StaffUserIds, int NotificationId, string NotificationContent)>();

        foreach (var week in candidateWeeks)
        {
            var timesheets = week.PayrollPeriod?.Timesheets.ToList() ?? new List<Timesheet>();
            if (!timesheets.Any()) continue;

            // Find timesheets whose review deadline has passed and staff is still PENDING
            var expiredStaffTimesheets = timesheets
                .Where(t => t.Status == "GENERATED" &&
                            string.Equals(t.StaffReviewStatus, "PENDING", StringComparison.OrdinalIgnoreCase) &&
                            (t.ReviewDeadline.HasValue ? now >= t.ReviewDeadline.Value : now >= (t.GeneratedAt ?? week.PayrollPeriod!.CreatedAt).AddHours(24)))
                .ToList();

            if (!expiredStaffTimesheets.Any())
                continue;

            // Mark expired staff as NO_RESPONSE (Keep Status as GENERATED for manager review)
            foreach (var t in expiredStaffTimesheets)
            {
                t.StaffReviewStatus = "NO_RESPONSE";
                t.UpdatedAt = now;
            }

            var staffUserIds = expiredStaffTimesheets.Select(t => t.UserId).Distinct().ToList();
            int notificationId = 0;
            string notificationContent = $"The review deadline for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy} has expired. Your timesheet has been marked as No Response.";

            if (staffUserIds.Count > 0)
            {
                var creatorId = week.PayrollPeriod!.CreatedBy;
                var notification = new WorkShiftManagement.DAL.Entities.Notification
                {
                    Title = "Timesheet Review Window Expired",
                    Content = notificationContent,
                    NotificationType = "TIMESHEET",
                    CreatedBy = creatorId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    IsDeleted = false,
                    TargetType = "Custom",
                    Channels = new List<string> { "InApp" },
                    TargetRoles = new List<string> { "STAFF" }
                };

                foreach (var sId in staffUserIds)
                {
                    notification.UserNotifications.Add(new UserNotification
                    {
                        UserId = sId,
                        IsRead = false,
                        CreatedAt = now
                    });
                }

                // Also notify Branch Managers that the deadline has passed
                var branchId = week.BranchId;
                var managerIds = await _context.Users
                    .Where(u => u.BranchId == branchId && u.Role.RoleName == "MANAGER" && u.Status == "ACTIVE")
                    .Select(u => u.UserId)
                    .ToListAsync(cancellationToken);

                if (managerIds.Any())
                {
                    var managerNotif = new WorkShiftManagement.DAL.Entities.Notification
                    {
                        Title = "Timesheet Review Window Expired",
                        Content = $"Review deadline for week {week.WeekStartDate:dd/MM/yyyy} – {week.WeekEndDate:dd/MM/yyyy} has ended. Timesheets are ready for manager review.",
                        NotificationType = "TIMESHEET",
                        CreatedBy = creatorId,
                        CreatedAt = now,
                        UpdatedAt = now,
                        IsDeleted = false,
                        TargetType = "Custom",
                        Channels = new List<string> { "InApp" },
                        TargetRoles = new List<string> { "MANAGER" }
                    };

                    foreach (var mId in managerIds)
                    {
                        managerNotif.UserNotifications.Add(new UserNotification
                        {
                            UserId = mId,
                            IsRead = false,
                            CreatedAt = now
                        });
                    }
                    _context.Notifications.Add(managerNotif);
                }

                _context.Notifications.Add(notification);
                await _context.SaveChangesAsync(cancellationToken);
                notificationId = notification.NotificationId;
            }
            else
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            results.Add((week, expiredStaffTimesheets, staffUserIds, notificationId, notificationContent));
        }

        return results;
    }



    public async Task<AttendanceRule?> GetActiveAttendanceRuleAsync(CancellationToken cancellationToken = default)
    {
        return await _context.AttendanceRules
            .AsNoTracking()
            .Where(r => r.Status == "ACTIVE" || r.Status == "PUBLISHED")
            .OrderByDescending(r => r.Status == "ACTIVE")
            .ThenByDescending(r => r.PublishedAt ?? DateTime.MinValue)
            .ThenByDescending(r => r.AttendanceRuleId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? await _context.AttendanceRules.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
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

        var assignments = await _context.ShiftAssignments
            .Include(sa => sa.Attendance)
            .Where(sa => sa.Shift.ScheduleWeekId == scheduleWeekId.Value
                      && sa.UserId == timesheet.UserId
                      && sa.Shift.Status != "CANCELLED"
                      && sa.Status != "CANCELLED")
            .ToListAsync(cancellationToken);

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

    public async Task<string?> GetUserNameByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<string?> GetDefaultDirectorNameAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.Role.RoleName == "ADMIN" && u.DeletedAt == null && u.Status == "ACTIVE")
            .OrderBy(u => u.CreatedAt)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);
    }
}

