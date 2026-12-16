using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Planning;

public static class JobStages
{
    public const string Queued = "queued";
    public const string Validating = "validating";
    public const string TryingLayouts = "trying_layouts";
    public const string Scoring = "scoring";
    public const string Saving = "saving";
    public const string Completed = "completed";
}

public static class JobErrorCodes
{
    public const string InvalidInput = "invalid_input";
    public const string NoFeasibleLayout = "no_feasible_layout";
    public const string Cancelled = "cancelled";
    public const string TimeBudgetExceeded = "time_budget_exceeded";
    public const string Interrupted = "interrupted";
    public const string InternalError = "internal_error";
}

public sealed record StartOptimizationOutcome(OptimizationJobDto Job, bool Created);

public sealed class OptimizationUseCases(IPlanningStore store, JobQueueSignal signal, TimeProvider timeProvider)
{
    public const int DefaultSeed = 1;

    public async Task<Result<StartOptimizationOutcome>> StartAsync(
        OwnerKey owner,
        Guid projectId,
        StartOptimizationRequest request,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<StartOptimizationOutcome>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<StartOptimizationOutcome>(new ApplicationError(ErrorKind.NotFound));
        }

        var seed = request.Seed ?? DefaultSeed;
        var snapshot = PlanMapper.SnapshotFrom(project, seed);
        var errors = new Dictionary<string, string[]>();
        if (snapshot.ItemTypes.Count == 0)
        {
            errors["items"] = ["Add at least one item before generating plans."];
        }

        var totalInstances = snapshot.ItemTypes.Sum(item => item.Quantity);
        if (totalInstances > 100)
        {
            errors["items"] = [$"The project has {totalInstances} items; the limit is 100."];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<StartOptimizationOutcome>(new ApplicationError(ErrorKind.Validation, errors));
        }

        var fingerprint = Fingerprint.Compute(PlanMapper.ToRequest(snapshot), Optimizer.AlgorithmVersion);
        if (!request.Force)
        {
            var existing = await store.FindReusableJobAsync(project.Id, fingerprint, cancellationToken);
            if (existing is not null)
            {
                return Result.Success(new StartOptimizationOutcome(await ToDtoAsync(existing, cancellationToken), false));
            }
        }

        var job = new OptimizationJob
        {
            ProjectId = project.Id,
            Status = JobStatus.Queued,
            Stage = JobStages.Queued,
            ProgressPercent = 0,
            Fingerprint = fingerprint,
            Seed = seed,
            AlgorithmVersion = Optimizer.AlgorithmVersion,
            Attempt = 0,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
            InputSnapshotJson = PlanJson.Serialize(snapshot)
        };
        store.AddJob(job);
        await store.SaveChangesAsync(cancellationToken);
        signal.Notify();
        return Result.Success(new StartOptimizationOutcome(await ToDtoAsync(job, cancellationToken), true));
    }

    public async Task<Result<OptimizationJobDto>> GetAsync(OwnerKey owner, Guid jobId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<OptimizationJobDto>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var job = await store.FindJobAsync(owner, jobId, cancellationToken);
        return job is null
            ? Result.Failure<OptimizationJobDto>(new ApplicationError(ErrorKind.NotFound))
            : Result.Success(await ToDtoAsync(job, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<OptimizationJobDto>>> ListAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<IReadOnlyList<OptimizationJobDto>>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<IReadOnlyList<OptimizationJobDto>>(new ApplicationError(ErrorKind.NotFound));
        }

        var jobs = await store.ListJobsAsync(owner, projectId, 10, cancellationToken);
        var dtos = new List<OptimizationJobDto>(jobs.Count);
        foreach (var job in jobs)
        {
            dtos.Add(await ToDtoAsync(job, cancellationToken));
        }

        return Result.Success<IReadOnlyList<OptimizationJobDto>>(dtos);
    }

    public async Task<Result<OptimizationJobDto>> CancelAsync(OwnerKey owner, Guid jobId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<OptimizationJobDto>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var job = await store.FindJobAsync(owner, jobId, cancellationToken);
        if (job is null)
        {
            return Result.Failure<OptimizationJobDto>(new ApplicationError(ErrorKind.NotFound));
        }

        if (job.Status == JobStatus.Queued)
        {
            job.Status = JobStatus.Cancelled;
            job.ErrorCode = JobErrorCodes.Cancelled;
            job.Stage = JobStages.Completed;
            job.CompletedAt = timeProvider.GetUtcNow().UtcDateTime;
            job.CancellationRequested = true;
            await store.SaveChangesAsync(cancellationToken);
        }
        else if (job.Status == JobStatus.Running && !job.CancellationRequested)
        {
            job.CancellationRequested = true;
            await store.SaveChangesAsync(cancellationToken);
        }

        return Result.Success(await ToDtoAsync(job, cancellationToken));
    }

    public async Task<OptimizationJobDto> ToDtoAsync(OptimizationJob job, CancellationToken cancellationToken)
    {
        var snapshot = PlanJson.Deserialize<InputSnapshot>(job.InputSnapshotJson);
        var plans = await store.ListPlansAsync(job.Id, cancellationToken);
        return new OptimizationJobDto(
            job.Id,
            job.ProjectId,
            job.Status,
            job.Stage,
            job.ProgressPercent,
            job.Seed,
            job.AlgorithmVersion,
            job.Fingerprint,
            job.ErrorCode,
            job.ErrorDetail,
            job.CancellationRequested,
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt,
            plans.OrderBy(plan => plan.CandidateIndex).Select(plan => PlanMapper.ToSummary(plan, snapshot)).ToArray());
    }
}
