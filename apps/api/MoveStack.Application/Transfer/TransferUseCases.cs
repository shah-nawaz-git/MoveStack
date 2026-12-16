using FluentValidation;
using MoveStack.Application.Common;
using MoveStack.Application.Items;
using MoveStack.Application.Ownership;
using MoveStack.Application.Planning;
using MoveStack.Application.Projects;
using MoveStack.Application.Units;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Transfer;

public sealed class TransferUseCases(
    IProjectStore projects,
    IPlanningStore planning,
    ItemInputValidator itemValidator,
    CargoSpaceInputValidator cargoValidator,
    TimeProvider timeProvider)
{
    public const int MaxImportBytes = 512 * 1024;

    public async Task<Result<ExportDocument>> ExportAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ExportDocument>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await planning.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<ExportDocument>(new ApplicationError(ErrorKind.NotFound));
        }

        var items = project.ItemTypes.OrderBy(item => item.SortOrder).ThenBy(item => item.Id).ToArray();
        ExportPlan? exportPlan = null;
        if (project.SelectedPlanId is { } planId)
        {
            var owned = await planning.FindPlanAsync(owner, planId, cancellationToken);
            if (owned is not null)
            {
                var snapshot = PlanJson.Deserialize<InputSnapshot>(owned.Job.InputSnapshotJson);
                var instances = PlanMapper.Instances(snapshot);
                var typeIndex = items.Select((item, index) => (item.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
                var instanceNumber = new Dictionary<string, (int ItemIndex, int Instance)>(StringComparer.Ordinal);
                var counters = new Dictionary<Guid, int>();
                foreach (var instance in instances)
                {
                    counters.TryGetValue(instance.ItemTypeId, out var count);
                    counters[instance.ItemTypeId] = ++count;
                    if (typeIndex.TryGetValue(instance.ItemTypeId, out var index))
                    {
                        instanceNumber[instance.InstanceId] = (index, count);
                    }
                }

                var placements = PlanMapper.Placements(owned.Plan)
                    .Where(placement => instanceNumber.ContainsKey(placement.InstanceId))
                    .Select(placement =>
                    {
                        var (itemIndex, instance) = instanceNumber[placement.InstanceId];
                        return new ExportPlacement(itemIndex, instance, placement.X, placement.Y, placement.Z, placement.Rotation);
                    })
                    .ToArray();
                exportPlan = new ExportPlan(owned.Plan.Label, owned.Plan.StrategyName, owned.Plan.Summary, snapshot.Seed, owned.Job.AlgorithmVersion, placements);
            }
        }

        return Result.Success(new ExportDocument(
            ExportDocument.CurrentSchema,
            timeProvider.GetUtcNow().UtcDateTime,
            new ExportProject(project.Name, project.Note, project.PreferredUnits),
            new ExportCargoSpace(
                project.CargoSpace.Name,
                project.CargoSpace.PresetId,
                project.CargoSpace.WidthMm,
                project.CargoSpace.HeightMm,
                project.CargoSpace.DepthMm,
                project.CargoSpace.MaxPayloadG,
                project.CargoSpace.DoorWidthMm,
                project.CargoSpace.DoorHeightMm),
            items.Select(item => new ExportItemType(
                item.Label,
                item.Color,
                item.WidthMm,
                item.HeightMm,
                item.DepthMm,
                item.WeightG,
                item.Quantity,
                item.MustStayUpright,
                item.Fragile,
                item.CanHaveItemsOnTop,
                item.MaxSupportedLoadG,
                item.UnloadPriority,
                item.Notes)).ToArray(),
            exportPlan));
    }

    /// <summary>
    /// Validates the whole document first and then writes project, cargo space, item types and the
    /// optional plan with one SaveChanges call, so a rejected document never leaves a partial project.
    /// </summary>
    public async Task<Result<ProjectDetail>> ImportAsync(OwnerKey owner, ExportDocument document, string? nameOverride, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var errors = new Dictionary<string, string[]>();
        if (document.Schema != ExportDocument.CurrentSchema)
        {
            errors["schema"] = [$"Unsupported schema '{document.Schema}'. Expected '{ExportDocument.CurrentSchema}'."];
        }

        var name = (nameOverride ?? document.Project?.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 120)
        {
            errors["project.name"] = ["A project name of 1–120 characters is required."];
        }

        if (document.Project?.Note is { Length: > 500 })
        {
            errors["project.note"] = ["Notes are limited to 500 characters."];
        }

        if (document.CargoSpace is null)
        {
            errors["cargoSpace"] = ["A cargo space is required."];
        }
        else
        {
            var cargoValidation = cargoValidator.Validate(new CargoSpaceInput(
                document.CargoSpace.Name,
                document.CargoSpace.PresetId,
                new MeasurementDto(document.CargoSpace.WidthMm, "mm"),
                new MeasurementDto(document.CargoSpace.HeightMm, "mm"),
                new MeasurementDto(document.CargoSpace.DepthMm, "mm"),
                document.CargoSpace.MaxPayloadG is null ? null : new MeasurementDto(document.CargoSpace.MaxPayloadG.Value, "g"),
                new MeasurementDto(document.CargoSpace.DoorWidthMm, "mm"),
                new MeasurementDto(document.CargoSpace.DoorHeightMm, "mm")));
            foreach (var failure in cargoValidation.Errors)
            {
                errors[$"cargoSpace.{Camel(failure.PropertyName)}"] = [failure.ErrorMessage];
            }
        }

        var itemTypes = document.ItemTypes ?? [];
        if (itemTypes.Count > 100)
        {
            errors["itemTypes"] = ["A project can contain at most 100 item types."];
        }

        if (itemTypes.Sum(item => (long)item.Quantity) > 100)
        {
            errors["itemTypes"] = ["A project can contain at most 100 expanded items."];
        }

        for (var index = 0; index < itemTypes.Count; index++)
        {
            var item = itemTypes[index];
            var validation = itemValidator.Validate(ToInput(item));
            foreach (var failure in validation.Errors)
            {
                errors[$"itemTypes[{index}].{Camel(failure.PropertyName)}"] = [failure.ErrorMessage];
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Validation, errors));
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            OwnerUserId = owner.UserId,
            GuestSessionId = owner.UserId is null ? owner.GuestSessionId : null,
            Name = name,
            Note = document.Project!.Note,
            PreferredUnits = document.Project.PreferredUnits,
            CreatedAt = now,
            UpdatedAt = now,
            LastOpenedAt = now,
            Version = 1
        };
        project.CargoSpace = new CargoSpace
        {
            ProjectId = project.Id,
            Name = document.CargoSpace!.Name,
            PresetId = document.CargoSpace.PresetId,
            WidthMm = document.CargoSpace.WidthMm,
            HeightMm = document.CargoSpace.HeightMm,
            DepthMm = document.CargoSpace.DepthMm,
            MaxPayloadG = document.CargoSpace.MaxPayloadG,
            DoorWidthMm = document.CargoSpace.DoorWidthMm,
            DoorHeightMm = document.CargoSpace.DoorHeightMm
        };
        project.ItemTypes = itemTypes.Select((item, index) => new ItemType
        {
            ProjectId = project.Id,
            Label = item.Label,
            Color = item.Color,
            WidthMm = item.WidthMm,
            HeightMm = item.HeightMm,
            DepthMm = item.DepthMm,
            WeightG = item.WeightG,
            Quantity = item.Quantity,
            MustStayUpright = item.MustStayUpright,
            Fragile = item.Fragile,
            CanHaveItemsOnTop = item.CanHaveItemsOnTop,
            MaxSupportedLoadG = item.MaxSupportedLoadG,
            UnloadPriority = item.UnloadPriority,
            Notes = item.Notes,
            SortOrder = index,
            CreatedAt = now
        }).ToList();

        Plan? importedPlan = null;
        if (document.SelectedPlan is { } exportPlan)
        {
            var planResult = BuildImportedPlan(project, exportPlan, now);
            if (!planResult.IsSuccess)
            {
                return Result.Failure<ProjectDetail>(planResult.Error!);
            }

            var (job, plan) = planResult.Value;
            planning.AddJob(job);
            planning.AddPlan(plan);
            importedPlan = plan;
        }

        // Project ⇄ selected plan is a reference cycle, so the rows are written in two steps inside
        // one transaction: everything with SelectedPlanId = null, then the selection. A failure at
        // any point rolls the whole import back.
        await using var transaction = await planning.BeginTransactionAsync(cancellationToken);
        await projects.AddAsync(project, cancellationToken);
        await projects.SaveChangesAsync(cancellationToken);
        if (importedPlan is not null)
        {
            project.SelectedPlanId = importedPlan.Id;
            await projects.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        var expiresAt = await projects.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latest = await projects.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiresAt, latest));
    }

    private static Result<(OptimizationJob Job, Plan Plan)> BuildImportedPlan(Project project, ExportPlan exportPlan, DateTime now)
    {
        var seed = exportPlan.Seed;
        var snapshot = PlanMapper.SnapshotFrom(project, seed);
        var instances = PlanMapper.Instances(snapshot);
        var ordered = project.ItemTypes.OrderBy(item => item.SortOrder).ToArray();
        var byKey = new Dictionary<(int ItemIndex, int Instance), string>();
        var counters = new Dictionary<Guid, int>();
        var indexOf = ordered.Select((item, index) => (item.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
        foreach (var instance in instances)
        {
            counters.TryGetValue(instance.ItemTypeId, out var count);
            counters[instance.ItemTypeId] = ++count;
            byKey[(indexOf[instance.ItemTypeId], count)] = instance.InstanceId;
        }

        var placements = new List<Placement>();
        foreach (var placement in exportPlan.Placements ?? [])
        {
            if (!byKey.TryGetValue((placement.ItemIndex, placement.Instance), out var instanceId))
            {
                return Failure("selectedPlan.placements", $"Placement refers to item {placement.ItemIndex} instance {placement.Instance}, which does not exist.");
            }

            placements.Add(new Placement(instanceId, placement.X, placement.Y, placement.Z, placement.Rotation));
        }

        var validation = LayoutValidator.Validate(snapshot.Space, instances, placements);
        if (!validation.IsValid)
        {
            return Failure("selectedPlan.placements", validation.Issues[0].Message);
        }

        var sequence = LoadingSequence.Compute(instances, placements);
        if (sequence.Cycle is not null)
        {
            return Failure("selectedPlan.placements", sequence.Cycle.Message);
        }

        var placedIds = placements.Select(placement => placement.InstanceId).ToHashSet(StringComparer.Ordinal);
        var unplaced = instances
            .Where(instance => !placedIds.Contains(instance.InstanceId))
            .Select(instance => new UnplacedItem(instance.InstanceId, instance.Label, UnplacedReason.NoFreeRegion, $"{instance.Label} was not placed in the imported plan."))
            .ToArray();
        var evaluation = PlanEvaluation.Evaluate(snapshot.Space, instances, placements, unplaced, validation.Support);
        var job = new OptimizationJob
        {
            ProjectId = project.Id,
            Status = JobStatus.Succeeded,
            Stage = JobStages.Completed,
            ProgressPercent = 100,
            Fingerprint = Fingerprint.Compute(PlanMapper.ToRequest(snapshot), exportPlan.AlgorithmVersion ?? Optimizer.AlgorithmVersion),
            Seed = seed,
            AlgorithmVersion = exportPlan.AlgorithmVersion ?? Optimizer.AlgorithmVersion,
            Attempt = 1,
            CreatedAt = now,
            StartedAt = now,
            CompletedAt = now,
            InputSnapshotJson = PlanJson.Serialize(snapshot)
        };
        var candidate = new CandidatePlan(
            0,
            string.IsNullOrWhiteSpace(exportPlan.StrategyName) ? "imported" : exportPlan.StrategyName,
            placements,
            sequence.Order ?? [],
            unplaced,
            evaluation.Warnings,
            evaluation.Score,
            evaluation.Summary,
            validation.TotalWeightG,
            validation.UsedVolumeMm3,
            validation.Support);
        var plan = PlanMapper.CreatePlan(project, job, candidate, 0, now);
        plan.Label = string.IsNullOrWhiteSpace(exportPlan.Label) ? plan.Label : exportPlan.Label;
        return Result.Success((job, plan));
    }

    private static Result<(OptimizationJob Job, Plan Plan)> Failure(string field, string message) =>
        Result.Failure<(OptimizationJob, Plan)>(new ApplicationError(ErrorKind.Validation, new Dictionary<string, string[]> { [field] = [message] }));

    private static ItemInput ToInput(ExportItemType item) => new(
        item.Label ?? string.Empty,
        item.Color ?? string.Empty,
        new MeasurementDto(item.WidthMm, "mm"),
        new MeasurementDto(item.HeightMm, "mm"),
        new MeasurementDto(item.DepthMm, "mm"),
        new MeasurementDto(item.WeightG, "g"),
        item.Quantity,
        item.MustStayUpright,
        item.Fragile,
        item.CanHaveItemsOnTop,
        item.MaxSupportedLoadG is null ? null : new MeasurementDto(item.MaxSupportedLoadG.Value, "g"),
        item.UnloadPriority,
        item.Notes);

    private static string Camel(string property) => string.IsNullOrEmpty(property) ? property : char.ToLowerInvariant(property[0]) + property[1..];
}
