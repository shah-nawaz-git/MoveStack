namespace MoveStack.Domain.Entities;

public sealed class ItemType
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public string Label { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public int WidthMm { get; set; }
    public int HeightMm { get; set; }
    public int DepthMm { get; set; }
    public int WeightG { get; set; }
    public int Quantity { get; set; }
    public bool MustStayUpright { get; set; }
    public bool Fragile { get; set; }
    public bool CanHaveItemsOnTop { get; set; }
    public int? MaxSupportedLoadG { get; set; }
    public UnloadPriority UnloadPriority { get; set; }
    public string? Notes { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
}
