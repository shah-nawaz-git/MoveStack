using MoveStack.Application.Common;
using MoveStack.Application.Ownership;

namespace MoveStack.Application.Projects;

public sealed class ListProjects(IProjectStore store)
{
    public async Task<Result<PagedProjects>> ExecuteAsync(
        OwnerKey owner,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<PagedProjects>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var totalCount = await store.CountAsync(owner, cancellationToken);
        var projects = await store.ListAsync(owner, (page - 1) * pageSize, pageSize, cancellationToken);
        var summaries = new List<ProjectSummary>(projects.Count);
        foreach (var project in projects)
        {
            var expiresAt = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
            summaries.Add(ProjectMappings.ToSummary(project, expiresAt));
        }

        return Result.Success(new PagedProjects(summaries, page, pageSize, totalCount));
    }
}
