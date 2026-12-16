using MoveStack.Domain.Entities;

namespace MoveStack.Domain.Packing;

public sealed record CargoSpaceSpec(
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int DoorWidthMm,
    int DoorHeightMm,
    int? MaxPayloadG);

public sealed record ItemTypeSpec(
    Guid Id,
    string Label,
    string Color,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int WeightG,
    int Quantity,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    int? MaxSupportedLoadG,
    UnloadPriority UnloadPriority);

public sealed record ItemInstance(
    string InstanceId,
    Guid ItemTypeId,
    string Label,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int WeightG,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    int? MaxSupportedLoadG,
    UnloadPriority UnloadPriority);

public readonly record struct Extents(int X, int Y, int Z)
{
    public long Volume => (long)X * Y * Z;
}

public sealed record Placement(string InstanceId, int X, int Y, int Z, int Rotation);

public enum PlacementIssueCode
{
    UnknownInstance,
    DuplicateInstance,
    InvalidRotation,
    UprightViolated,
    OutsideInterior,
    ExceedsDoor,
    Overlap,
    Unsupported,
    RestsOnNonStackable,
    SupportedLoadExceeded,
    PayloadExceeded,
    SequenceCycle
}

public sealed record PlacementIssue(
    PlacementIssueCode Code,
    string? InstanceId,
    string? OtherInstanceId,
    string Message);

public sealed record SupportInfo(
    string InstanceId,
    IReadOnlyList<string> SupportedBy,
    int SupportRatioPercent,
    int CarriedLoadG);

public sealed record LayoutValidation(
    bool IsValid,
    IReadOnlyList<PlacementIssue> Issues,
    IReadOnlyDictionary<string, SupportInfo> Support,
    int TotalWeightG,
    long UsedVolumeMm3);

public sealed record SequenceResult(IReadOnlyList<string>? Order, PlacementIssue? Cycle);
