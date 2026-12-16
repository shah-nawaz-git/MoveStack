using MoveStack.Application.Common;
using MoveStack.Application.Ownership;

namespace MoveStack.Application.Projects;

public sealed class GetProject(IProjectStore store, TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> ExecuteAsync(
        OwnerKey owner,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindAsync(owner, id, cancellationToken);
        if (project is null)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.NotFound));
        }

        project.LastOpenedAt = timeProvider.GetUtcNow().UtcDateTime;
        await store.SaveChangesAsync(cancellationToken);
        var expiresAt = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiresAt, latestJob));
    }
}
