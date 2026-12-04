namespace WorkShiftManagement.BLL.Interfaces.Auth;

public sealed record StaffSetupEmailInfo(
    string Email,
    string FullName,
    string IdentityNo,
    DateOnly? DateOfBirth,
    string Phone,
    string Gender,
    string Address,
    string SetupLink);

public interface IStaffSetupEmailSender
{
    Task SendAsync(StaffSetupEmailInfo info);
}