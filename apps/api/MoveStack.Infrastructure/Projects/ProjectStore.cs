using Microsoft.EntityFrameworkCore;
using MoveStack.Application.Ownership;
using MoveStack.Application.Projects;
using MoveStack.Domain.Entities;

namespace MoveStack.Infrastructure.Projects;

public sealed class ProjectStore(MoveStackDbContext database) : IProjectStore
{
    public Task<int> CountAsync(OwnerKey owner, CancellationToken cancellationToken) =>
        database.Projects.OwnedBy(owner).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<Project>> ListAsync(
        OwnerKey owner,
        int skip,
        int take,
        CancellationToken cancellationToken) =>
        await database.Projects
            .OwnedBy(owner)
            .Include(project => project.CargoSpace)
            .Include(project => project.ItemTypes)
            .OrderByDescending(project => project.UpdatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<Project?> FindAsync(OwnerKey owner, Guid id, CancellationToken cancellationToken) =>
        database.Projects
            .OwnedBy(owner)
            .Include(project => project.CargoSpace)
            .Include(project => project.ItemTypes)
            .SingleOrDefaultAsync(project => project.Id == id, cancellationToken);

    public Task<DateTime?> GetGuestExpiryAsync(Guid? guestSessionId, CancellationToken cancellationToken)
    {
        if (guestSessionId is null)
        {
            return Task.FromResult<DateTime?>(null);
        }

        return database.GuestSessions
            .Where(session => session.Id == guestSessionId.Value)
            .Select(session => (DateTime?)session.ExpiresAt)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<LatestJobSummary?> GetLatestJobAsync(Guid projectId, CancellationToken cancellationToken) =>
        await database.OptimizationJobs
            .Where(job => job.ProjectId == projectId)
            .OrderByDescending(job => job.CreatedAt)
            .Select(job => new LatestJobSummary(job.Id, job.Status, job.Stage, job.ProgressPercent, job.ErrorCode, job.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public Task AddAsync(Project project, CancellationToken cancellationToken) =>
        database.Projects.AddAsync(project, cancellationToken).AsTask();

    public void Remove(Project project) => database.Projects.Remove(project);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>
        database.SaveChangesAsync(cancellationToken);

    public Task<int> ClaimGuestProjectsAsync(
        Guid userId,
        Guid guestSessionId,
        DateTime now,
        CancellationToken cancellationToken) =>
        database.Projects
            .OwnedBy(new OwnerKey(null, guestSessionId))
            .ExecuteUpdateAsync(update => update
                .SetProperty(project => project.GuestSessionId, (Guid?)null)
                .SetProperty(project => project.OwnerUserId, userId)
                .SetProperty(project => project.Version, project => project.Version + 1)
                .SetProperty(project => project.UpdatedAt, now), cancellationToken);

    public async Task DeleteAllAsync(OwnerKey owner, CancellationToken cancellationToken)
    {
        await database.Projects.OwnedBy(owner).ExecuteDeleteAsync(cancellationToken);
    }
}
