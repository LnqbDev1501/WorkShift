using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;
using WorkShiftManagement.DAL.Interfaces.Accountant;
using WorkShiftServer.API.Services.Realtime;

namespace WorkShiftServer.API.Hubs;

// Payroll closure events must never be sent through the anonymous admin realtime hub.
[Authorize(Roles = "ADMIN,ACCOUNTANT,MANAGER,STAFF")]
public sealed class PayrollNotificationHub(IPayrollCalculationRepo repo, SignalRUserSessionRevoker sessionRevoker) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (!Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub"), out var id)) { Context.Abort(); return; }
        var u = await repo.GetActorAsync(id, Context.ConnectionAborted);
        if (u == null || u.Status != "ACTIVE" || u.DeletedAt != null || u.Role.Status != "ACTIVE"
            || u.Role.RoleName is not ("ADMIN" or "ACCOUNTANT" or "MANAGER" or "STAFF")) { Context.Abort(); return; }

        var groups = new List<string> { $"Payroll:user:{id}" };
        await Groups.AddToGroupAsync(Context.ConnectionId, groups[0]);
        if (u.Role.RoleName == "ADMIN")
        {
            groups.Add("Payroll:ADMIN");
            await Groups.AddToGroupAsync(Context.ConnectionId, "Payroll:ADMIN");
        }
        else if (u.BranchId.HasValue)
        {
            var branchGroup = $"Payroll:{u.Role.RoleName}:{u.BranchId}";
            groups.Add(branchGroup);
            await Groups.AddToGroupAsync(Context.ConnectionId, branchGroup);
        }

        sessionRevoker.TrackPayrollConnection(id, Context.ConnectionId, groups);
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub"), out var id))
        {
            sessionRevoker.UntrackPayrollConnection(id, Context.ConnectionId);
        }

        return base.OnDisconnectedAsync(exception);
    }
}
