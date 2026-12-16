using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Planning;

public sealed class PlanUseCases(IPlanningStore store, TimeProvider timeProvider)
{
    public async Task<Result<PlanDto>> GetAsync(OwnerKey owner, Guid planId, CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        return owned.IsSuccess
            ? Result.Success(ToDto(owned.Value!))
            : Result.Failure<PlanDto>(owned.Error!);
    }

    public async Task<Result<PlanValidationDto>> ValidateAsync(
        OwnerKey owner,
        Guid planId,
        ValidatePlacementsRequest request,
        CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return Result.Failure<PlanValidationDto>(owned.Error!);
        }

        var (snapshot, instances) = Context(owned.Value!);
        var issues = Validate(owned.Value!.Plan, snapshot, instances, request.Placements);
        return Result.Success(new PlanValidationDto(issues.Count == 0, issues));
    }

    /// <summary>
    /// Authoritative save: the browser's coordinates are never trusted. The placement set must
    /// contain exactly the instances that the generated plan placed (V1 supports moving and
    /// rotating placed items, not adding unplaced ones), and the full validator runs again.
    /// </summary>
    public async Task<Result<PlanDto>> SavePlacementsAsync(
        OwnerKey owner,
        Guid planId,
        SavePlacementsRequest request,
        CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return Result.Failure<PlanDto>(owned.Error!);
        }

        var plan = owned.Value!.Plan;
        if (plan.Version != request.ExpectedVersion)
        {
            return Result.Failure<PlanDto>(new ApplicationError(ErrorKind.Conflict, CurrentVersion: plan.Version));
        }

        var (snapshot, instances) = Context(owned.Value);
        var issues = Validate(plan, snapshot, instances, request.Placements);
        if (issues.Count > 0)
        {
            return Result.Failure<PlanDto>(new ApplicationError(
                ErrorKind.UnprocessableLayout,
                issues.GroupBy(issue => issue.InstanceId ?? "layout")
                    .ToDictionary(group => group.Key, group => group.Select(issue => issue.Message).Distinct().ToArray())));
        }

        var placements = request.Placements.Select(PlanMapper.ToPlacement).ToArray();
        Apply(plan, snapshot, instances, placements, manuallyEdited: true);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(ToDto(owned.Value));
    }

    public async Task<Result<PlanDto>> ResetAsync(OwnerKey owner, Guid planId, ResetPlanRequest request, CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return Result.Failure<PlanDto>(owned.Error!);
        }

        var plan = owned.Value!.Plan;
        if (plan.Version != request.ExpectedVersion)
        {
            return Result.Failure<PlanDto>(new ApplicationError(ErrorKind.Conflict, CurrentVersion: plan.Version));
        }

        var (snapshot, instances) = Context(owned.Value);
        var generated = PlanJson.Deserialize<PlacementDto[]>(plan.GeneratedPlacementsJson).Select(PlanMapper.ToPlacement).ToArray();
        Apply(plan, snapshot, instances, generated, manuallyEdited: false);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(ToDto(owned.Value));
    }

    public async Task<Result<Guid>> SelectAsync(OwnerKey owner, Guid projectId, SelectPlanRequest request, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<Guid>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<Guid>(new ApplicationError(ErrorKind.NotFound));
        }

        if (project.Version != request.ExpectedVersion)
        {
            return Result.Failure<Guid>(new ApplicationError(ErrorKind.Conflict, CurrentVersion: project.Version));
        }

        var owned = await store.FindPlanAsync(owner, request.PlanId, cancellationToken);
        if (owned is null || owned.Project.Id != project.Id)
        {
            return Result.Failure<Guid>(new ApplicationError(
                ErrorKind.Validation,
                new Dictionary<string, string[]> { ["planId"] = ["The plan does not belong to this project."] }));
        }

        project.SelectedPlanId = request.PlanId;
        project.Version++;
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(request.PlanId);
    }

    public async Task<Result<LoadingProgressDto>> GetProgressAsync(OwnerKey owner, Guid planId, CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return Result.Failure<LoadingProgressDto>(owned.Error!);
        }

        var progress = await store.FindProgressAsync(planId, cancellationToken);
        return Result.Success(new LoadingProgressDto(
            planId,
            progress is null ? [] : PlanJson.Deserialize<string[]>(progress.LoadedInstanceIdsJson),
            progress?.UpdatedAt));
    }

    public async Task<Result<LoadingProgressDto>> SaveProgressAsync(
        OwnerKey owner,
        Guid planId,
        SaveLoadingProgressRequest request,
        CancellationToken cancellationToken)
    {
        var owned = await FindAsync(owner, planId, cancellationToken);
        if (!owned.IsSuccess)
        {
            return Result.Failure<LoadingProgressDto>(owned.Error!);
        }

        var placed = PlanMapper.Placements(owned.Value!.Plan).Select(placement => placement.InstanceId).ToHashSet(StringComparer.Ordinal);
        var unknown = request.LoadedInstanceIds.Where(id => !placed.Contains(id)).ToArray();
        if (unknown.Length > 0 || request.LoadedInstanceIds.Count > placed.Count)
        {
            return Result.Failure<LoadingProgressDto>(new ApplicationError(
                ErrorKind.Validation,
                new Dictionary<string, string[]> { ["loadedInstanceIds"] = ["Only instances placed in this plan can be marked as loaded."] }));
        }

        var loaded = request.LoadedInstanceIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var progress = await store.FindProgressAsync(planId, cancellationToken);
        if (progress is null)
        {
            progress = new LoadingProgress { PlanId = planId, LoadedInstanceIdsJson = PlanJson.Serialize(loaded), UpdatedAt = now };
            store.AddProgress(progress);
        }
        else
        {
            progress.LoadedInstanceIdsJson = PlanJson.Serialize(loaded);
            progress.UpdatedAt = now;
        }

        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(new LoadingProgressDto(planId, loaded, now));
    }

    internal static PlanDto ToDto(OwnedPlan owned) =>
        PlanMapper.ToDto(owned.Plan, PlanJson.Deserialize<InputSnapshot>(owned.Job.InputSnapshotJson), owned.Project.Id);

    private async Task<Result<OwnedPlan>> FindAsync(OwnerKey owner, Guid planId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<OwnedPlan>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var owned = await store.FindPlanAsync(owner, planId, cancellationToken);
        return owned is null
            ? Result.Failure<OwnedPlan>(new ApplicationError(ErrorKind.NotFound))
            : Result.Success(owned);
    }

    private static (InputSnapshot Snapshot, IReadOnlyList<ItemInstance> Instances) Context(OwnedPlan owned)
    {
        var snapshot = PlanJson.Deserialize<InputSnapshot>(owned.Job.InputSnapshotJson);
        return (snapshot, PlanMapper.Instances(snapshot));
    }

    private static List<PlacementIssue> Validate(
        Plan plan,
        InputSnapshot snapshot,
        IReadOnlyList<ItemInstance> instances,
        IReadOnlyList<PlacementDto> requested)
    {
        var expected = PlanMapper.Placements(plan).Select(placement => placement.InstanceId).ToHashSet(StringComparer.Ordinal);
        var submitted = requested.Select(placement => placement.InstanceId).ToList();
        var issues = new List<PlacementIssue>();
        if (submitted.Count != expected.Count || !expected.SetEquals(submitted))
        {
            issues.Add(new PlacementIssue(
                PlacementIssueCode.UnknownInstance,
                null,
                null,
                "A revision must contain exactly the items placed by the generated plan; adding or removing items is not supported yet."));
        }

        var placements = requested.Select(PlanMapper.ToPlacement).ToArray();
        var validation = LayoutValidator.Validate(snapshot.Space, instances, placements);
        issues.AddRange(validation.Issues);
        if (validation.IsValid)
        {
            var sequence = LoadingSequence.Compute(instances, placements);
            if (sequence.Cycle is not null)
            {
                issues.Add(sequence.Cycle);
            }
        }

        return issues;
    }

    private void Apply(Plan plan, InputSnapshot snapshot, IReadOnlyList<ItemInstance> instances, IReadOnlyList<Placement> placements, bool manuallyEdited)
    {
        var validation = LayoutValidator.Validate(snapshot.Space, instances, placements);
        var unplaced = PlanJson.Deserialize<UnplacedItem[]>(plan.UnplacedJson);
        var evaluation = PlanEvaluation.Evaluate(snapshot.Space, instances, placements, unplaced, validation.Support);
        plan.PlacementsJson = PlanJson.Serialize(placements.Select(PlanMapper.ToDto).ToArray());
        plan.WarningsJson = PlanJson.Serialize(evaluation.Warnings);
        plan.ScoreBreakdownJson = PlanJson.Serialize(evaluation.Score);
        plan.Summary = evaluation.Summary;
        plan.PlacedWeightG = validation.TotalWeightG;
        plan.UsedVolumeMm3 = validation.UsedVolumeMm3;
        plan.IsManuallyEdited = manuallyEdited;
        plan.Version++;
        plan.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
    }
}
