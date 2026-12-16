using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MoveStack.Application.Planning;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Infrastructure.Planning;

public sealed class OptimizationWorkerOptions
{
    public bool Enabled { get; set; } = true;
    public TimeSpan TimeBudget { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan CancellationPollInterval { get; set; } = TimeSpan.FromMilliseconds(400);
    public int MaxAttempts { get; set; } = 2;
}

/// <summary>
/// Single in-process worker. It claims the oldest queued job with a conditional update, runs the
/// deterministic optimizer off the request thread, persists the candidates and terminal status in
/// one transaction, and pushes low-frequency progress through <see cref="IOptimizationNotifier"/>.
/// Restart policy: jobs left in <c>Running</c> are re-queued while <c>Attempt &lt; MaxAttempts</c>,
/// otherwise failed with <c>interrupted</c>. One worker per process; horizontal scaling is out of scope.
/// </summary>
public sealed partial class OptimizationWorker(
    IServiceScopeFactory scopeFactory,
    JobQueueSignal signal,
    IOptions<OptimizationWorkerOptions> options,
    TimeProvider timeProvider,
    ILogger<OptimizationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        // Startup recovery tolerates a database that is still starting or being migrated: a bounded
        // number of retries, never a tight loop, and the host is not torn down by a transient failure.
        for (var attempt = 1; !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await RecoverAsync(stoppingToken);
                break;
            }
            catch (Exception exception) when (exception is not OperationCanceledException && attempt < 10)
            {
                LogRecoveryRetry(logger, attempt, exception);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(attempt, 5)), stoppingToken);
            }
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessNextAsync(stoppingToken))
                {
                    await signal.WaitAsync(options.Value.PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                LogWorkerLoopError(logger, exception);
                await Task.Delay(options.Value.PollInterval, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    /// <summary>Claims and runs one queued job. Returns false when the queue is empty.</summary>
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var job = await ClaimNextAsync(cancellationToken);
        if (job is null)
        {
            return false;
        }

        await RunAsync(job, cancellationToken);
        return true;
    }

    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var requeued = await database.OptimizationJobs
            .Where(job => job.Status == JobStatus.Running && job.Attempt < options.Value.MaxAttempts)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, JobStatus.Queued)
                .SetProperty(job => job.Stage, JobStages.Queued)
                .SetProperty(job => job.ProgressPercent, 0)
                .SetProperty(job => job.StartedAt, (DateTime?)null), cancellationToken);
        var interrupted = await database.OptimizationJobs
            .Where(job => job.Status == JobStatus.Running && job.Attempt >= options.Value.MaxAttempts)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, JobStatus.Failed)
                .SetProperty(job => job.Stage, JobStages.Completed)
                .SetProperty(job => job.ErrorCode, JobErrorCodes.Interrupted)
                .SetProperty(job => job.CompletedAt, now), cancellationToken);
        if (requeued + interrupted > 0)
        {
            LogRecovered(logger, requeued, interrupted);
        }
    }

    private async Task<OptimizationJob?> ClaimNextAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var candidate = await database.OptimizationJobs
            .Where(job => job.Status == JobStatus.Queued)
            .OrderBy(job => job.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (candidate is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var claimed = await database.OptimizationJobs
            .Where(job => job.Id == candidate.Id && job.Status == JobStatus.Queued)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, JobStatus.Running)
                .SetProperty(job => job.Stage, JobStages.Validating)
                .SetProperty(job => job.StartedAt, now)
                .SetProperty(job => job.Attempt, job => job.Attempt + 1), cancellationToken);
        if (claimed != 1)
        {
            return null;
        }

        return await database.OptimizationJobs.AsNoTracking().SingleAsync(job => job.Id == candidate.Id, cancellationToken);
    }

    private async Task RunAsync(OptimizationJob job, CancellationToken stoppingToken)
    {
        using var jobCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var snapshot = PlanJson.Deserialize<InputSnapshot>(job.InputSnapshotJson);
        var request = PlanMapper.ToRequest(snapshot);
        var optimizerOptions = OptimizerOptions.Default with { TimeBudget = options.Value.TimeBudget };
        var lastStage = JobStages.Validating;
        var lastPercent = 0;

        void Progress(OptimizationStage stage, int percent)
        {
            var name = stage switch
            {
                OptimizationStage.Validating => JobStages.Validating,
                OptimizationStage.TryingLayouts => JobStages.TryingLayouts,
                OptimizationStage.Scoring => JobStages.Scoring,
                _ => JobStages.Saving
            };
            if (name == lastStage && percent == lastPercent)
            {
                return;
            }

            lastStage = name;
            lastPercent = Math.Min(percent, 95);
            _ = PublishProgressAsync(job, lastStage, lastPercent, stoppingToken);
        }

        using var poller = new CancellationTokenSource();
        var pollTask = PollCancellationAsync(job.Id, jobCancellation, poller.Token);
        try
        {
            var result = await Task.Run(() => Optimizer.Run(request, optimizerOptions, Progress, jobCancellation.Token), jobCancellation.Token);
            await poller.CancelAsync();
            await CompleteAsync(job, snapshot, result, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown: leave the job Running so the restart policy re-queues it.
            throw;
        }
        catch (OperationCanceledException)
        {
            await poller.CancelAsync();
            await FailAsync(job, JobStatus.Cancelled, JobErrorCodes.Cancelled, "The optimization was cancelled.", stoppingToken);
        }
        catch (Exception exception)
        {
            await poller.CancelAsync();
            LogJobFailed(logger, job.Id, exception);
            await FailAsync(job, JobStatus.Failed, JobErrorCodes.InternalError, "The optimizer hit an unexpected error.", stoppingToken);
        }
        finally
        {
            await pollTask.ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    private async Task PollCancellationAsync(Guid jobId, CancellationTokenSource jobCancellation, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(options.Value.CancellationPollInterval, stop);
                await using var scope = scopeFactory.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
                var requested = await database.OptimizationJobs
                    .Where(job => job.Id == jobId)
                    .Select(job => job.CancellationRequested)
                    .SingleOrDefaultAsync(stop);
                if (requested)
                {
                    await jobCancellation.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Polling stopped because the job finished.
        }
    }

    private async Task PublishProgressAsync(OptimizationJob job, string stage, int percent, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
            await database.OptimizationJobs
                .Where(candidate => candidate.Id == job.Id && candidate.Status == JobStatus.Running)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(candidate => candidate.Stage, stage)
                    .SetProperty(candidate => candidate.ProgressPercent, percent), cancellationToken);
            var notifier = scope.ServiceProvider.GetRequiredService<IOptimizationNotifier>();
            await notifier.ProgressAsync(job.Id, job.ProjectId, JobStatus.Running, stage, percent, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogProgressError(logger, job.Id, exception);
        }
    }

    private async Task CompleteAsync(OptimizationJob claimed, InputSnapshot snapshot, OptimizationResult result, CancellationToken cancellationToken)
    {
        await PublishProgressAsync(claimed, JobStages.Saving, 95, cancellationToken);
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<IOptimizationNotifier>();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var job = await database.OptimizationJobs.SingleAsync(candidate => candidate.Id == claimed.Id, cancellationToken);
        var project = await database.Projects.SingleAsync(candidate => candidate.Id == job.ProjectId, cancellationToken);

        if (job.CancellationRequested)
        {
            job.Status = JobStatus.Cancelled;
            job.ErrorCode = JobErrorCodes.Cancelled;
            job.ErrorDetail = "The optimization was cancelled.";
        }
        else if (result.Failure == OptimizationFailure.InvalidInput)
        {
            job.Status = JobStatus.Failed;
            job.ErrorCode = JobErrorCodes.InvalidInput;
            job.ErrorDetail = string.Join(" ", result.InputErrors);
        }
        else if (result.Failure == OptimizationFailure.TimeBudgetExceeded)
        {
            job.Status = JobStatus.Failed;
            job.ErrorCode = JobErrorCodes.TimeBudgetExceeded;
            job.ErrorDetail = $"No layout finished within {options.Value.TimeBudget.TotalSeconds:0} seconds.";
        }
        else
        {
            var plans = result.Candidates
                .Select((candidate, rank) => PlanMapper.CreatePlan(project, job, candidate, rank, now))
                .ToArray();
            database.Plans.AddRange(plans);
            if (result.Failure == OptimizationFailure.NoFeasibleLayout)
            {
                job.Status = JobStatus.Failed;
                job.ErrorCode = JobErrorCodes.NoFeasibleLayout;
                job.ErrorDetail = "None of the items could be placed. The unplaced reasons explain why.";
            }
            else
            {
                job.Status = JobStatus.Succeeded;
                job.ErrorCode = null;
                job.ErrorDetail = result.Truncated
                    ? $"The time budget ended after {result.AttemptsCompleted} of 12 layout attempts; the finished candidates are shown."
                    : null;
                if (plans.Length > 0)
                {
                    project.SelectedPlanId = plans[0].Id;
                    project.Version++;
                    project.UpdatedAt = now;
                }
            }
        }

        job.Stage = JobStages.Completed;
        job.ProgressPercent = 100;
        job.CompletedAt = now;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogJobCompleted(logger, job.Id, job.Status, result.Candidates.Count, result.AttemptsCompleted, result.DiscardedAttempts, (long)result.Elapsed.TotalMilliseconds);
        await notifier.CompletedAsync(job.Id, job.ProjectId, job.Status, job.ErrorCode, cancellationToken);
    }

    private async Task FailAsync(OptimizationJob claimed, JobStatus status, string code, string detail, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<IOptimizationNotifier>();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await database.OptimizationJobs
            .Where(job => job.Id == claimed.Id)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, status)
                .SetProperty(job => job.Stage, JobStages.Completed)
                .SetProperty(job => job.ProgressPercent, 100)
                .SetProperty(job => job.ErrorCode, code)
                .SetProperty(job => job.ErrorDetail, detail)
                .SetProperty(job => job.CompletedAt, now), cancellationToken);
        await notifier.CompletedAsync(claimed.Id, claimed.ProjectId, status, code, cancellationToken);
    }

    [LoggerMessage(1, LogLevel.Error, "Optimization worker loop failed; retrying after the poll interval")]
    private static partial void LogWorkerLoopError(ILogger logger, Exception exception);

    [LoggerMessage(2, LogLevel.Information, "Recovered interrupted optimization jobs: {Requeued} re-queued, {Interrupted} failed")]
    private static partial void LogRecovered(ILogger logger, int requeued, int interrupted);

    [LoggerMessage(3, LogLevel.Error, "Optimization job {JobId} failed")]
    private static partial void LogJobFailed(ILogger logger, Guid jobId, Exception exception);

    [LoggerMessage(4, LogLevel.Warning, "Progress update for job {JobId} could not be published")]
    private static partial void LogProgressError(ILogger logger, Guid jobId, Exception exception);

    [LoggerMessage(5, LogLevel.Information, "Optimization job {JobId} finished with {Status}: {Candidates} candidates from {Attempts} attempts ({Discarded} discarded) in {ElapsedMs} ms")]
    private static partial void LogJobCompleted(ILogger logger, Guid jobId, JobStatus status, int candidates, int attempts, int discarded, long elapsedMs);

    [LoggerMessage(6, LogLevel.Warning, "Optimization worker could not recover jobs on attempt {Attempt}; retrying")]
    private static partial void LogRecoveryRetry(ILogger logger, int attempt, Exception exception);
}
