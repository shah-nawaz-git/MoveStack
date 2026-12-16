namespace MoveStack.Domain.Entities;

public sealed class CargoSpace
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? PresetId { get; set; }
    public int WidthMm { get; set; }
    public int HeightMm { get; set; }
    public int DepthMm { get; set; }
    public int? MaxPayloadG { get; set; }
    public int DoorWidthMm { get; set; }
    public int DoorHeightMm { get; set; }
}
