using MoveStack.Application.Units;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Projects;

public sealed record CargoSpaceInput(
    string Name,
    string? PresetId,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto? MaxPayload,
    MeasurementDto? DoorWidth,
    MeasurementDto? DoorHeight);

public sealed record CreateProjectRequest(
    string Name,
    string? Note,
    UnitSystem PreferredUnits,
    CargoSpaceInput CargoSpace);

public sealed record UpdateProjectRequest(
    int ExpectedVersion,
    string? Name,
    string? Note,
    UnitSystem? PreferredUnits);

public sealed record UpdateCargoSpaceRequest(
    int ExpectedVersion,
    string Name,
    string? PresetId,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto? MaxPayload,
    MeasurementDto? DoorWidth,
    MeasurementDto? DoorHeight);

public sealed record ProjectSummary(
    Guid Id,
    string Name,
    UnitSystem PreferredUnits,
    int ItemTypeCount,
    int TotalInstances,
    string CargoSpaceName,
    bool HasSelectedPlan,
    DateTime UpdatedAt,
    DateTime LastOpenedAt,
    DateTime? GuestExpiresAt);

public sealed record CargoSpaceDetail(
    Guid Id,
    string Name,
    string? PresetId,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int? MaxPayloadG,
    int DoorWidthMm,
    int DoorHeightMm);

public sealed record ItemTypeDetail(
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
    UnloadPriority UnloadPriority,
    string? Notes,
    int SortOrder,
    DateTime CreatedAt);

public sealed record LatestJobSummary(Guid Id, JobStatus Status, string Stage, int ProgressPercent, string? ErrorCode, DateTime CreatedAt);

public sealed record ProjectDetail(
    Guid Id,
    string Name,
    string? Note,
    UnitSystem PreferredUnits,
    int Version,
    Guid? SelectedPlanId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime LastOpenedAt,
    DateTime? GuestExpiresAt,
    CargoSpaceDetail CargoSpace,
    IReadOnlyList<ItemTypeDetail> ItemTypes,
    LatestJobSummary? LatestJob);

public sealed record PagedProjects(
    IReadOnlyList<ProjectSummary> Items,
    int Page,
    int PageSize,
    int TotalCount);
