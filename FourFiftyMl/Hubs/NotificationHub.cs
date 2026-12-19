using Microsoft.AspNetCore.SignalR;

namespace FourFiftyMl.Hubs;

/// <summary>
/// Real-time channel. Donors receive "alert" messages (Clients.User(id)), admins join the admin group
/// for "activity" and "request" updates, and anyone tracking a request joins its group.
/// </summary>
public class NotificationHub : Hub
{
    public const string AdminGroup = "admins";
    public static string RequestGroup(string code) => "req-" + code.ToUpperInvariant();

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Admin") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, AdminGroup);
        await base.OnConnectedAsync();
    }

    public Task TrackRequest(string code) =>
        string.IsNullOrWhiteSpace(code) || code.Length > 12
            ? Task.CompletedTask
            : Groups.AddToGroupAsync(Context.ConnectionId, RequestGroup(code));
}
