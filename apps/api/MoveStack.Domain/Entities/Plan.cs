namespace MoveStack.Domain.Entities;

public sealed class Plan
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public Guid JobId { get; set; }
    public int CandidateIndex { get; set; }
    public string Label { get; set; } = string.Empty;
    public string StrategyName { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public int PlacedCount { get; set; }
    public int UnplacedCount { get; set; }
    public long UsedVolumeMm3 { get; set; }
    public int PlacedWeightG { get; set; }
    public string PlacementsJson { get; set; } = string.Empty;
    public string GeneratedPlacementsJson { get; set; } = string.Empty;
    public string UnplacedJson { get; set; } = string.Empty;
    public string WarningsJson { get; set; } = string.Empty;
    public string ScoreBreakdownJson { get; set; } = string.Empty;
    public bool IsManuallyEdited { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
