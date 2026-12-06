namespace WorkShiftManagement.BLL.Interfaces.Common;

/// <summary>
/// Revokes active realtime connections and group memberships when an account is locked, deleted, or reassigned.
/// </summary>
public interface IUserSessionRevoker
{
    Task RevokeAsync(Guid userId, string reason, CancellationToken cancellationToken = default);
}
