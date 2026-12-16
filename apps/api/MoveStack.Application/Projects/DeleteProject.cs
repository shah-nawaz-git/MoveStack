using MoveStack.Application.Common;
using MoveStack.Application.Ownership;

namespace MoveStack.Application.Projects;

public sealed class DeleteProject(IProjectStore store)
{
    public async Task<Result<bool>> ExecuteAsync(OwnerKey owner, Guid id, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<bool>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindAsync(owner, id, cancellationToken);
        if (project is null)
        {
            return Result.Failure<bool>(new ApplicationError(ErrorKind.NotFound));
        }

        store.Remove(project);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(true);
    }
}
