namespace MoveStack.Domain.Entities;

public sealed class OptimizationJob
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public JobStatus Status { get; set; }
    public string Stage { get; set; } = string.Empty;
    public int ProgressPercent { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public int Seed { get; set; }
    public string AlgorithmVersion { get; set; } = string.Empty;
    public int Attempt { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorDetail { get; set; }
    public bool CancellationRequested { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string InputSnapshotJson { get; set; } = string.Empty;
}
