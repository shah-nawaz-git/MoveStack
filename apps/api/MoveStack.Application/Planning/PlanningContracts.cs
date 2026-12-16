using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Planning;

/// <summary>Immutable snapshot of the project input captured when a job is queued.</summary>
public sealed record InputSnapshot(CargoSpaceSpec Space, IReadOnlyList<ItemTypeSpec> ItemTypes, int Seed);

public sealed record StartOptimizationRequest(int? Seed, bool Force);

public sealed record PlanSummaryDto(
    Guid Id,
    Guid JobId,
    int CandidateIndex,
    string Label,
    string StrategyName,
    string Summary,
    int PlacedCount,
    int UnplacedCount,
    int TotalInstances,
    long UsedVolumeMm3,
    int PlacedWeightG,
    ScoreBreakdown Score,
    IReadOnlyList<PlanWarning> Warnings,
    IReadOnlyList<UnplacedItem> Unplaced,
    bool IsManuallyEdited,
    int Version,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record OptimizationJobDto(
    Guid Id,
    Guid ProjectId,
    JobStatus Status,
    string Stage,
    int ProgressPercent,
    int Seed,
    string AlgorithmVersion,
    string Fingerprint,
    string? ErrorCode,
    string? ErrorDetail,
    bool CancellationRequested,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    IReadOnlyList<PlanSummaryDto> Candidates);

public sealed record PlacementDto(string InstanceId, int X, int Y, int Z, int Rotation);

public sealed record PlacedInstanceDto(
    string InstanceId,
    Guid ItemTypeId,
    string Label,
    string Color,
    int Index,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int WeightG,
    bool MustStayUpright,
    bool Fragile,
    bool CanHaveItemsOnTop,
    int? MaxSupportedLoadG,
    UnloadPriority UnloadPriority,
    int X,
    int Y,
    int Z,
    int Rotation,
    int ExtentX,
    int ExtentY,
    int ExtentZ,
    int SequenceIndex,
    IReadOnlyList<string> SupportedBy,
    int SupportRatioPercent,
    int CarriedLoadG);

/// <summary>Self-contained plan document. <c>ProjectId</c>/<c>JobId</c> are null on public share views.</summary>
public sealed record PlanDto(
    Guid Id,
    Guid? ProjectId,
    Guid? JobId,
    int CandidateIndex,
    string Label,
    string StrategyName,
    string Summary,
    int TotalInstances,
    int PlacedCount,
    int UnplacedCount,
    long UsedVolumeMm3,
    int PlacedWeightG,
    ScoreBreakdown Score,
    IReadOnlyList<PlanWarning> Warnings,
    IReadOnlyList<UnplacedItem> Unplaced,
    IReadOnlyList<PlacedInstanceDto> Placements,
    IReadOnlyList<string> LoadingOrder,
    CargoSpaceSpec Space,
    bool IsManuallyEdited,
    int Version,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record SavePlacementsRequest(int ExpectedVersion, IReadOnlyList<PlacementDto> Placements);
public sealed record ValidatePlacementsRequest(IReadOnlyList<PlacementDto> Placements);
public sealed record PlanValidationDto(bool IsValid, IReadOnlyList<PlacementIssue> Issues);
public sealed record ResetPlanRequest(int ExpectedVersion);
public sealed record SelectPlanRequest(int ExpectedVersion, Guid PlanId);
public sealed record LoadingProgressDto(Guid PlanId, IReadOnlyList<string> LoadedInstanceIds, DateTime? UpdatedAt);
public sealed record SaveLoadingProgressRequest(IReadOnlyList<string> LoadedInstanceIds);

public sealed record CreateShareRequest(Guid? PlanId, int ExpiresInDays);
public sealed record ShareLinkDto(Guid Id, Guid PlanId, string TokenPrefix, DateTime CreatedAt, DateTime ExpiresAt, DateTime? RevokedAt);
public sealed record CreatedShareLinkDto(Guid Id, Guid PlanId, string Token, string TokenPrefix, DateTime CreatedAt, DateTime ExpiresAt);
public sealed record SharedPlanDto(string ProjectName, UnitSystem PreferredUnits, string CargoSpaceName, PlanDto Plan, DateTime ExpiresAt);

public sealed record PlanExtras(IReadOnlyList<PlanWarning> Warnings, IReadOnlyList<UnplacedItem> Unplaced, ScoreBreakdown Score);
