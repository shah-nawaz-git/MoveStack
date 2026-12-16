using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using MoveStack.Application.GuestSessions;
using MoveStack.Application.Ownership;
using MoveStack.Application.Planning;
using MoveStack.Domain.Entities;

namespace MoveStack.Api.Hubs;

/// <summary>
/// Progress channel for optimization jobs. Clients join a per-job group after the hub verifies
/// that the connection's user or guest session owns the job's project. REST remains the source
/// of truth; the hub only reduces polling.
/// </summary>
public sealed class OptimizationHub(IPlanningStore store, IGuestSessionService guestSessions) : Hub
{
    public static string GroupName(Guid jobId) => $"job:{jobId:N}";

    public async Task<bool> JoinJob(Guid jobId)
    {
        var owner = await ResolveOwnerAsync();
        if (owner.IsAnonymous)
        {
            return false;
        }

        var job = await store.FindJobAsync(owner, jobId, Context.ConnectionAborted);
        if (job is null)
        {
            return false;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(jobId), Context.ConnectionAborted);
        return true;
    }

    public Task LeaveJob(Guid jobId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(jobId), Context.ConnectionAborted);

    private async Task<OwnerKey> ResolveOwnerAsync()
    {
        Guid? userId = Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : null;
        Guid? guestId = null;
        var http = Context.GetHttpContext();
        if (http is not null && http.Request.Cookies.TryGetValue("ms_guest", out var token))
        {
            guestId = (await guestSessions.ResolveAsync(token, Context.ConnectionAborted))?.Id;
        }

        return new OwnerKey(userId, userId is null ? guestId : null);
    }
}

public sealed class SignalROptimizationNotifier(IHubContext<OptimizationHub> hub) : IOptimizationNotifier
{
    public Task ProgressAsync(Guid jobId, Guid projectId, JobStatus status, string stage, int percent, CancellationToken cancellationToken) =>
        hub.Clients.Group(OptimizationHub.GroupName(jobId)).SendAsync(
            "progress",
            new { jobId, projectId, status = Camel(status), stage, progressPercent = percent },
            cancellationToken);

    public Task CompletedAsync(Guid jobId, Guid projectId, JobStatus status, string? errorCode, CancellationToken cancellationToken) =>
        hub.Clients.Group(OptimizationHub.GroupName(jobId)).SendAsync(
            "completed",
            new { jobId, projectId, status = Camel(status), errorCode },
            cancellationToken);

    private static string Camel(JobStatus status) => char.ToLowerInvariant(status.ToString()[0]) + status.ToString()[1..];
}
