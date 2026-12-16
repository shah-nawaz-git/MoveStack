namespace MoveStack.Domain.Entities;

public enum UnitSystem
{
    Metric,
    Imperial
}

public enum UnloadPriority
{
    NeedFirst,
    Normal,
    NeedLast
}

public enum JobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Cancelled
}
