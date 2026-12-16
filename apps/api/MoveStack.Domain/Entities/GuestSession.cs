namespace MoveStack.Domain.Entities;

public sealed class GuestSession
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public ICollection<Project> Projects { get; set; } = new List<Project>();
}
