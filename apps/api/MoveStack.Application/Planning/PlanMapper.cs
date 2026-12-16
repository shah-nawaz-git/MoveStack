using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Planning;

public static class PlanMapper
{
    public static InputSnapshot SnapshotFrom(Project project, int seed) => new(
        new CargoSpaceSpec(
            project.CargoSpace.WidthMm,
            project.CargoSpace.HeightMm,
            project.CargoSpace.DepthMm,
            project.CargoSpace.DoorWidthMm,
            project.CargoSpace.DoorHeightMm,
            project.CargoSpace.MaxPayloadG),
        project.ItemTypes
            .OrderBy(item => item.Id)
            .Select(item => new ItemTypeSpec(
                item.Id,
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
                item.UnloadPriority))
            .ToArray(),
        seed);

    public static OptimizationRequest ToRequest(InputSnapshot snapshot) =>
        new(snapshot.Space, snapshot.ItemTypes, snapshot.Seed);

    public static IReadOnlyList<ItemInstance> Instances(InputSnapshot snapshot) =>
        InstanceExpansion.Expand(snapshot.ItemTypes.OrderBy(item => item.Id).ToArray());

    public static Plan CreatePlan(Project project, OptimizationJob job, CandidatePlan candidate, int rank, DateTime now) => new()
    {
        ProjectId = project.Id,
        JobId = job.Id,
        CandidateIndex = rank,
        Label = $"Plan {(char)('A' + rank)}",
        StrategyName = candidate.StrategyName,
        Summary = candidate.Summary,
        PlacedCount = candidate.Placements.Count,
        UnplacedCount = candidate.Unplaced.Count,
        UsedVolumeMm3 = candidate.UsedVolumeMm3,
        PlacedWeightG = candidate.PlacedWeightG,
        PlacementsJson = PlanJson.Serialize(candidate.Placements.Select(ToDto).ToArray()),
        GeneratedPlacementsJson = PlanJson.Serialize(candidate.Placements.Select(ToDto).ToArray()),
        UnplacedJson = PlanJson.Serialize(candidate.Unplaced),
        WarningsJson = PlanJson.Serialize(candidate.Warnings),
        ScoreBreakdownJson = PlanJson.Serialize(candidate.Score),
        IsManuallyEdited = false,
        Version = 1,
        CreatedAt = now,
        UpdatedAt = now
    };

    public static PlacementDto ToDto(Placement placement) =>
        new(placement.InstanceId, placement.X, placement.Y, placement.Z, placement.Rotation);

    public static Placement ToPlacement(PlacementDto dto) =>
        new(dto.InstanceId, dto.X, dto.Y, dto.Z, dto.Rotation);

    public static IReadOnlyList<Placement> Placements(Plan plan) =>
        PlanJson.Deserialize<PlacementDto[]>(plan.PlacementsJson).Select(ToPlacement).ToArray();

    public static PlanExtras Extras(Plan plan) => new(
        PlanJson.Deserialize<PlanWarning[]>(plan.WarningsJson),
        PlanJson.Deserialize<UnplacedItem[]>(plan.UnplacedJson),
        PlanJson.Deserialize<ScoreBreakdown>(plan.ScoreBreakdownJson));

    public static PlanSummaryDto ToSummary(Plan plan, InputSnapshot snapshot)
    {
        var extras = Extras(plan);
        return new PlanSummaryDto(
            plan.Id,
            plan.JobId,
            plan.CandidateIndex,
            plan.Label,
            plan.StrategyName,
            plan.Summary,
            plan.PlacedCount,
            plan.UnplacedCount,
            snapshot.ItemTypes.Sum(item => item.Quantity),
            plan.UsedVolumeMm3,
            plan.PlacedWeightG,
            extras.Score,
            extras.Warnings,
            extras.Unplaced,
            plan.IsManuallyEdited,
            plan.Version,
            plan.CreatedAt,
            plan.UpdatedAt);
    }

    /// <summary>
    /// Builds the self-contained plan document. Support information and the loading order are
    /// recomputed from the persisted placements with the same domain code that validated them,
    /// so the document can never drift from what is stored.
    /// </summary>
    public static PlanDto ToDto(Plan plan, InputSnapshot snapshot, Guid projectId)
    {
        var instances = Instances(snapshot);
        var byId = instances.ToDictionary(instance => instance.InstanceId, StringComparer.Ordinal);
        var placements = Placements(plan);
        var validation = LayoutValidator.Validate(snapshot.Space, instances, placements);
        var sequence = LoadingSequence.Compute(instances, placements);
        var order = sequence.Order ?? placements.Select(placement => placement.InstanceId).ToArray();
        var orderIndex = order.Select((id, index) => (id, index)).ToDictionary(pair => pair.id, pair => pair.index, StringComparer.Ordinal);
        var colours = snapshot.ItemTypes.ToDictionary(item => item.Id, item => item.Color);
        var indexWithinType = new Dictionary<Guid, int>();
        var instanceIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var instance in instances)
        {
            indexWithinType.TryGetValue(instance.ItemTypeId, out var index);
            indexWithinType[instance.ItemTypeId] = ++index;
            instanceIndex[instance.InstanceId] = index;
        }

        var extras = Extras(plan);
        var placed = placements.Select(placement =>
        {
            var item = byId[placement.InstanceId];
            var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, placement.Rotation is >= 0 and <= 5 ? placement.Rotation : 0);
            var support = validation.Support.TryGetValue(placement.InstanceId, out var info)
                ? info
                : new SupportInfo(placement.InstanceId, [], 0, 0);
            return new PlacedInstanceDto(
                item.InstanceId,
                item.ItemTypeId,
                item.Label,
                colours.GetValueOrDefault(item.ItemTypeId, "#4f86c6"),
                instanceIndex[item.InstanceId],
                item.WidthMm,
                item.HeightMm,
                item.DepthMm,
                item.WeightG,
                item.MustStayUpright,
                item.Fragile,
                item.CanHaveItemsOnTop,
                item.MaxSupportedLoadG,
                item.UnloadPriority,
                placement.X,
                placement.Y,
                placement.Z,
                placement.Rotation,
                extents.X,
                extents.Y,
                extents.Z,
                orderIndex.GetValueOrDefault(placement.InstanceId, int.MaxValue),
                support.SupportedBy,
                support.SupportRatioPercent,
                support.CarriedLoadG);
        }).OrderBy(instance => instance.SequenceIndex).ToArray();

        return new PlanDto(
            plan.Id,
            projectId,
            plan.JobId,
            plan.CandidateIndex,
            plan.Label,
            plan.StrategyName,
            plan.Summary,
            instances.Count,
            plan.PlacedCount,
            plan.UnplacedCount,
            plan.UsedVolumeMm3,
            plan.PlacedWeightG,
            extras.Score,
            extras.Warnings,
            extras.Unplaced,
            placed,
            order,
            snapshot.Space,
            plan.IsManuallyEdited,
            plan.Version,
            plan.CreatedAt,
            plan.UpdatedAt);
    }
}
