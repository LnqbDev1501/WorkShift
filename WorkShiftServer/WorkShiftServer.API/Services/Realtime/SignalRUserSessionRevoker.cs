using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using WorkShiftManagement.BLL.Interfaces.Common;
using WorkShiftServer.API.Hubs;

namespace WorkShiftServer.API.Services.Realtime;

public sealed class SignalRUserSessionRevoker : IUserSessionRevoker
{
    private readonly IHubContext<PayrollNotificationHub> _payrollHub;
    private readonly IHubContext<NotificationHub> _notificationHub;
    private readonly ILogger<SignalRUserSessionRevoker> _logger;

    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, string[]>> _payrollConnections = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _notificationConnections = new();

    public SignalRUserSessionRevoker(
        IHubContext<PayrollNotificationHub> payrollHub,
        IHubContext<NotificationHub> notificationHub,
        ILogger<SignalRUserSessionRevoker> logger)
    {
        _payrollHub = payrollHub;
        _notificationHub = notificationHub;
        _logger = logger;
    }

    public void TrackPayrollConnection(Guid userId, string connectionId, IEnumerable<string> groups)
    {
        var map = _payrollConnections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, string[]>());
        map[connectionId] = groups.ToArray();
    }

    public void UntrackPayrollConnection(Guid userId, string connectionId)
    {
        if (_payrollConnections.TryGetValue(userId, out var map))
        {
            map.TryRemove(connectionId, out _);
            if (map.IsEmpty)
            {
                _payrollConnections.TryRemove(userId, out _);
            }
        }
    }

    public void TrackNotificationConnection(Guid userId, string connectionId)
    {
        var map = _notificationConnections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
        map[connectionId] = 0;
    }

    public void UntrackNotificationConnection(string connectionId)
    {
        foreach (var pair in _notificationConnections)
        {
            if (pair.Value.TryRemove(connectionId, out _) && pair.Value.IsEmpty)
            {
                _notificationConnections.TryRemove(pair.Key, out _);
            }
        }
    }

    public async Task RevokeAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            userId,
            reason,
            revokedAtUtc = DateTime.UtcNow
        };

        try
        {
            await _payrollHub.Clients.Group($"Payroll:user:{userId}")
                .SendAsync("SessionRevoked", payload, cancellationToken);

            if (_payrollConnections.TryRemove(userId, out var payrollConns))
            {
                foreach (var entry in payrollConns)
                {
                    foreach (var group in entry.Value)
                    {
                        await _payrollHub.Groups.RemoveFromGroupAsync(entry.Key, group, cancellationToken);
                    }
                }
            }

            await _notificationHub.Clients.Group(userId.ToString())
                .SendAsync("SessionRevoked", payload, cancellationToken);

            if (_notificationConnections.TryRemove(userId, out var notifConns))
            {
                var groupName = userId.ToString();
                foreach (var connId in notifConns.Keys)
                {
                    await _notificationHub.Groups.RemoveFromGroupAsync(connId, groupName, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to revoke SignalR groups for user {UserId}", userId);
        }
    }
}
