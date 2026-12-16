namespace MoveStack.Application.GuestSessions;

public sealed class GuestSessionOptions
{
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(1);
}
