using MoveStack.Application.Units;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Items;

public sealed record ItemInput(
    string Label,
    string Color,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto Weight,
    int Quantity,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    MeasurementDto? MaxSupportedLoad,
    UnloadPriority UnloadPriority,
    string? Notes);

public sealed record AddItemRequest(
    int ExpectedVersion,
    string Label,
    string Color,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto Weight,
    int Quantity,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    MeasurementDto? MaxSupportedLoad,
    UnloadPriority UnloadPriority,
    string? Notes)
{
    public ItemInput ToInput() => new(Label, Color, Width, Height, Depth, Weight, Quantity, MustStayUpright, Fragile, CanHaveItemsOnTop, MaxSupportedLoad, UnloadPriority, Notes);
}

public sealed record AddItemsBulkRequest(int ExpectedVersion, IReadOnlyList<ItemInput> Items);
public sealed record UpdateItemRequest(
    int ExpectedVersion,
    string Label,
    string Color,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto Weight,
    int Quantity,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    MeasurementDto? MaxSupportedLoad,
    UnloadPriority UnloadPriority,
    string? Notes)
{
    public ItemInput ToInput() => new(Label, Color, Width, Height, Depth, Weight, Quantity, MustStayUpright, Fragile, CanHaveItemsOnTop, MaxSupportedLoad, UnloadPriority, Notes);
}

public sealed record ExpansionInstance(string InstanceId, Guid ItemTypeId, string Label, int Index);
public sealed record OversizedItem(Guid ItemTypeId, string Label, string Reason);
public sealed record ExpansionPreview(
    int TotalInstances,
    int TotalWeightG,
    long TotalVolumeMm3,
    long SpaceVolumeMm3,
    double VolumeRatio,
    double? PayloadRatio,
    IReadOnlyList<OversizedItem> Oversized,
    IReadOnlyList<ExpansionInstance> Instances);
