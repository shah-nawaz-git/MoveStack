using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Planning;

public sealed record OwnedPlan(Plan Plan, OptimizationJob Job, Project Project);

/// <summary>
/// Persistence seam for jobs, plans, loading progress and share links. Every lookup of private
/// data takes the <see cref="OwnerKey"/> and is filtered through <c>OwnedBy</c>; nothing here
/// loads a project, job or plan by id alone.
/// </summary>
public interface IPlanningStore
{
    Task<Project?> FindProjectAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken);
    Task<OptimizationJob?> FindJobAsync(OwnerKey owner, Guid jobId, CancellationToken cancellationToken);
    Task<OptimizationJob?> FindReusableJobAsync(Guid projectId, string fingerprint, CancellationToken cancellationToken);
    Task<IReadOnlyList<OptimizationJob>> ListJobsAsync(OwnerKey owner, Guid projectId, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<Plan>> ListPlansAsync(Guid jobId, CancellationToken cancellationToken);
    Task<OwnedPlan?> FindPlanAsync(OwnerKey owner, Guid planId, CancellationToken cancellationToken);
    void AddJob(OptimizationJob job);
    void AddPlan(Plan plan);
    Task<LoadingProgress?> FindProgressAsync(Guid planId, CancellationToken cancellationToken);
    void AddProgress(LoadingProgress progress);
    Task<IReadOnlyList<ShareLink>> ListSharesAsync(Guid projectId, CancellationToken cancellationToken);
    void AddShare(ShareLink share);
    Task<ShareLink?> FindShareByHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task<OwnedPlan?> LoadSharedPlanAsync(ShareLink share, CancellationToken cancellationToken);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
    Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken);
}

/// <summary>Explicit unit of work for multi-step writes; disposing without <see cref="CommitAsync"/> rolls back.</summary>
public interface ITransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

/// <summary>Pushes job progress to connected clients; SignalR in the API host, no-op in tests.</summary>
public interface IOptimizationNotifier
{
    Task ProgressAsync(Guid jobId, Guid projectId, JobStatus status, string stage, int percent, CancellationToken cancellationToken);
    Task CompletedAsync(Guid jobId, Guid projectId, JobStatus status, string? errorCode, CancellationToken cancellationToken);
}

/// <summary>Wakes the background worker when a job is queued so it does not wait for the poll interval.</summary>
public sealed class JobQueueSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Dispose() => _signal.Dispose();

    public void Notify()
    {
        if (_signal.CurrentCount == 0)
        {
            try
            {
                _signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Another notification already woke the worker.
            }
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _signal.WaitAsync(timeout, cancellationToken);
}
