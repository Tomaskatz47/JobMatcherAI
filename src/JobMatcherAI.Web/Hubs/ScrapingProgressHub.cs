using Microsoft.AspNetCore.SignalR;

namespace JobMatcherAI.Web.Hubs;

public sealed class ScrapingProgressHub : Hub
{
    public Task JoinProfileGroup(string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        return Groups.AddToGroupAsync(Context.ConnectionId, profileId);
    }
}
