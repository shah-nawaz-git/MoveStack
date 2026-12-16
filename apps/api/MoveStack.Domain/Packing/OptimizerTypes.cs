namespace MoveStack.Domain.Packing;

public sealed record OptimizationRequest(
    CargoSpaceSpec Space,
    IReadOnlyList<ItemTypeSpec> ItemTypes,
    int Seed);

public sealed record OptimizerOptions(
    TimeSpan TimeBudget,
    int MaxCandidates = 5,
    int MaxExtremePoints = 4000,
    int MaxAttempts = 12)
{
    public static OptimizerOptions Default => new(TimeSpan.FromSeconds(10));
}

public enum OptimizationStage
{
    Validating,
    TryingLayouts,
    Scoring,
    Completed
}

public delegate void ProgressCallback(OptimizationStage stage, int percent);

public enum UnplacedReason
{
    ExceedsInterior,
    ExceedsDoor,
    PayloadExceeded,
    NoFreeRegion,
    NoValidSupport,
    SupportedLoadExceeded
}

public sealed record UnplacedItem(
    string InstanceId,
    string Label,
    UnplacedReason Reason,
    string Message);

public sealed record ScoreBreakdown(
    double PlacedRatio,
    double VolumeUtilization,
    double PayloadUtilization,
    double Balance,
    double Stability,
    double Accessibility,
    double Compactness,
    double Total);

public sealed record PlanWarning(string Code, string Message, string? InstanceId);

public sealed record CandidatePlan(
    int AttemptIndex,
    string StrategyName,
    IReadOnlyList<Placement> Placements,
    IReadOnlyList<string> LoadingOrder,
    IReadOnlyList<UnplacedItem> Unplaced,
    IReadOnlyList<PlanWarning> Warnings,
    ScoreBreakdown Score,
    string Summary,
    int PlacedWeightG,
    long UsedVolumeMm3,
    IReadOnlyDictionary<string, SupportInfo> Support);

public enum OptimizationFailure
{
    InvalidInput,
    NoFeasibleLayout,
    TimeBudgetExceeded
}

public sealed record OptimizationResult(
    IReadOnlyList<CandidatePlan> Candidates,
    OptimizationFailure? Failure,
    string AlgorithmVersion,
    string Fingerprint,
    TimeSpan Elapsed,
    int AttemptsCompleted,
    bool Truncated,
    IReadOnlyList<string> InputErrors,
    int DiscardedAttempts);
