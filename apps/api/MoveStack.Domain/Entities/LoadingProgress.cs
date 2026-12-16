namespace MoveStack.Domain.Entities;

public sealed class LoadingProgress
{
    public Guid PlanId { get; set; }
    public string LoadedInstanceIdsJson { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
