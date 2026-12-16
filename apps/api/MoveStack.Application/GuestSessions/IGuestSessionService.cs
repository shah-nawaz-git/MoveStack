using MoveStack.Domain.Entities;

namespace MoveStack.Application.GuestSessions;

public sealed record CreatedGuestSession(GuestSession Session, string Token);

public interface IGuestSessionService
{
    Task<CreatedGuestSession> CreateAsync(CancellationToken cancellationToken);
    Task<GuestSession?> ResolveAsync(string token, CancellationToken cancellationToken);
    Task TouchAsync(GuestSession session, CancellationToken cancellationToken);
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken);
}
