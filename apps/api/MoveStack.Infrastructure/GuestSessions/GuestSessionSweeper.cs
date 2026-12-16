using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MoveStack.Application.GuestSessions;

namespace MoveStack.Infrastructure.GuestSessions;

public sealed partial class GuestSessionSweeper(
    IServiceScopeFactory scopeFactory,
    IOptions<GuestSessionOptions> options,
    TimeProvider timeProvider,
    ILogger<GuestSessionSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.SweepInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IGuestSessionService>();
            var purged = await service.PurgeExpiredAsync(stoppingToken);
            LogPurgedGuestSessions(logger, purged);
        }
    }

    [LoggerMessage(1, LogLevel.Information, "Purged {GuestSessionCount} expired guest sessions")]
    private static partial void LogPurgedGuestSessions(ILogger logger, int guestSessionCount);
}
