using MoveStack.Domain.Entities;

namespace MoveStack.Application.Transfer;

/// <summary>Versioned backup document. Canonical integers only; no identifiers, owners or tokens.</summary>
public sealed record ExportDocument(
    string Schema,
    DateTime? ExportedAt,
    ExportProject Project,
    ExportCargoSpace CargoSpace,
    IReadOnlyList<ExportItemType> ItemTypes,
    ExportPlan? SelectedPlan)
{
    public const string CurrentSchema = "movestack.export/1";
}

public sealed record ExportProject(string Name, string? Note, UnitSystem PreferredUnits);

public sealed record ExportCargoSpace(
    string Name,
    string? PresetId,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int? MaxPayloadG,
    int DoorWidthMm,
    int DoorHeightMm);

public sealed record ExportItemType(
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
    UnloadPriority UnloadPriority,
    string? Notes);

/// <summary>Placements reference items by their index in <see cref="ExportDocument.ItemTypes"/> plus a 1-based instance number, because imported items receive new identifiers.</summary>
public sealed record ExportPlacement(int ItemIndex, int Instance, int X, int Y, int Z, int Rotation);

public sealed record ExportPlan(
    string Label,
    string StrategyName,
    string Summary,
    int Seed,
    string AlgorithmVersion,
    IReadOnlyList<ExportPlacement> Placements);
