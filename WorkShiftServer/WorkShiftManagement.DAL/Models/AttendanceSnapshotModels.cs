namespace WorkShiftManagement.DAL.Models;

public sealed class AttendanceRuleSnapshotRoot
{
    public AttendanceRuleSnapshotItem? AttendanceRule { get; set; }
}

public sealed class AttendanceRuleSnapshotItem
{
    public int AttendanceRuleId { get; set; }
    public string? RuleName { get; set; }
    public int CheckInBeforeMinutes { get; set; }
    public int CheckInGraceMinutes { get; set; }
    public int CheckOutGraceMinutes { get; set; }
    public int CheckOutAfterMinutes { get; set; }
    public int MaxAttendanceDistanceMeters { get; set; }
}
