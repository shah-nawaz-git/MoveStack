using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MoveStack.Application.GuestSessions;
using MoveStack.Domain.Entities;

namespace MoveStack.Infrastructure.GuestSessions;

public sealed class GuestSessionService(MoveStackDbContext database, TimeProvider timeProvider)
    : IGuestSessionService
{
    public async Task<CreatedGuestSession> CreateAsync(CancellationToken cancellationToken)
    {
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(tokenBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var session = new GuestSession
        {
            TokenHash = Hash(token),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddDays(30)
        };
        database.GuestSessions.Add(session);
        await database.SaveChangesAsync(cancellationToken);
        return new CreatedGuestSession(session, token);
    }

    public async Task<GuestSession?> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var session = await database.GuestSessions.SingleOrDefaultAsync(
            candidate => candidate.TokenHash == hash,
            cancellationToken);
        if (session is null || session.ExpiresAt <= timeProvider.GetUtcNow().UtcDateTime)
        {
            return null;
        }

        return session;
    }

    public async Task TouchAsync(GuestSession session, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (session.LastSeenAt >= now.AddHours(-1))
        {
            return;
        }

        session.LastSeenAt = now;
        session.ExpiresAt = now.AddDays(30);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return database.GuestSessions
            .Where(session => session.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
