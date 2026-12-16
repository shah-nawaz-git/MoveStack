using MoveStack.Domain.Entities;

namespace MoveStack.Application.Ownership;

public readonly record struct OwnerKey(Guid? UserId, Guid? GuestSessionId)
{
    public bool IsAnonymous => UserId is null && GuestSessionId is null;
}

public interface ICurrentOwner
{
    OwnerKey Current { get; }
    Task<OwnerKey> EnsureGuestAsync(CancellationToken cancellationToken);
}

public static class ProjectOwnershipExtensions
{
    public static IQueryable<Project> OwnedBy(this IQueryable<Project> projects, OwnerKey owner)
    {
        if (owner.UserId is { } userId)
        {
            return projects.Where(project => project.OwnerUserId == userId);
        }

        if (owner.GuestSessionId is { } guestSessionId)
        {
            return projects.Where(project => project.GuestSessionId == guestSessionId);
        }

        return projects.Where(_ => false);
    }
}
