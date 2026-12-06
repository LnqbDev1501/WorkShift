using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WorkShiftServer.API.Services.Realtime;

namespace WorkShiftServer.API.Hubs;

[AllowAnonymous]
public class NotificationHub(SignalRUserSessionRevoker sessionRevoker) : Hub
{
    public Task RegisterUser(Guid userId)
    {
        sessionRevoker.TrackNotificationConnection(userId, Context.ConnectionId);
        return Groups.AddToGroupAsync(Context.ConnectionId, userId.ToString());
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        sessionRevoker.UntrackNotificationConnection(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
