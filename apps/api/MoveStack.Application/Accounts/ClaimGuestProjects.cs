using MoveStack.Application.Projects;

namespace MoveStack.Application.Accounts;

public sealed class ClaimGuestProjects(IProjectStore store, TimeProvider timeProvider)
{
    public Task<int> ExecuteAsync(
        Guid userId,
        Guid? guestSessionId,
        CancellationToken cancellationToken)
    {
        if (guestSessionId is null)
        {
            return Task.FromResult(0);
        }

        return store.ClaimGuestProjectsAsync(
            userId,
            guestSessionId.Value,
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
    }
}
