using MoveStack.Application.Common;
using MoveStack.Application.Ownership;

namespace MoveStack.Application.Projects;

public sealed class UpdateProject(IProjectStore store, TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> ExecuteAsync(
        OwnerKey owner,
        Guid id,
        UpdateProjectRequest request,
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

        if (project.Version != request.ExpectedVersion)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Conflict, CurrentVersion: project.Version));
        }

        if (request.Name is not null)
        {
            project.Name = request.Name;
        }

        if (request.Note is not null)
        {
            project.Note = request.Note;
        }

        if (request.PreferredUnits is not null)
        {
            project.PreferredUnits = request.PreferredUnits.Value;
        }

        project.Version++;
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await store.SaveChangesAsync(cancellationToken);
        var expiresAt = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiresAt, latestJob));
    }
}
