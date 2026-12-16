namespace MoveStack.Domain.Entities;

public sealed class Project
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? OwnerUserId { get; set; }
    public Guid? GuestSessionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public UnitSystem PreferredUnits { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime LastOpenedAt { get; set; }
    public int Version { get; set; }
    public Guid? SelectedPlanId { get; set; }
    public CargoSpace CargoSpace { get; set; } = null!;
    public List<ItemType> ItemTypes { get; set; } = [];
}
