using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Projects;

public interface IProjectStore
{
    Task<int> CountAsync(OwnerKey owner, CancellationToken cancellationToken);
    Task<IReadOnlyList<Project>> ListAsync(OwnerKey owner, int skip, int take, CancellationToken cancellationToken);
    Task<Project?> FindAsync(OwnerKey owner, Guid id, CancellationToken cancellationToken);
    Task<DateTime?> GetGuestExpiryAsync(Guid? guestSessionId, CancellationToken cancellationToken);
    Task<LatestJobSummary?> GetLatestJobAsync(Guid projectId, CancellationToken cancellationToken);
    Task AddAsync(Project project, CancellationToken cancellationToken);
    void Remove(Project project);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
    Task<int> ClaimGuestProjectsAsync(Guid userId, Guid guestSessionId, DateTime now, CancellationToken cancellationToken);
    Task DeleteAllAsync(OwnerKey owner, CancellationToken cancellationToken);
}
