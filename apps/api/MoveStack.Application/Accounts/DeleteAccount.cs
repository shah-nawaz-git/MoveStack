using MoveStack.Application.Ownership;
using MoveStack.Application.Projects;

namespace MoveStack.Application.Accounts;

public sealed class DeleteAccount(IProjectStore store)
{
    public async Task ExecuteAsync(Guid userId, CancellationToken cancellationToken)
    {
        await store.DeleteAllAsync(new OwnerKey(userId, null), cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
    }
}
