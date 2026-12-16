namespace MoveStack.Domain.Packing;

public static class LayoutValidator
{
    public const int MinSupportRatioPercent = 70;

    public static LayoutValidation Validate(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> items,
        IReadOnlyList<Placement> placements)
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(placements);

        var itemById = new Dictionary<string, ItemInstance>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            itemById.TryAdd(item.InstanceId, item);
        }

        var issues = new List<PlacementIssue>();
        var evaluated = new List<EvaluatedPlacement>(placements.Count);
        for (var index = 0; index < placements.Count; index++)
        {
            var placement = placements[index];
            if (!itemById.TryGetValue(placement.InstanceId, out var item))
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.UnknownInstance,
                    placement.InstanceId,
                    null,
                    $"Unknown item instance {placement.InstanceId}."));
                continue;
            }

            var rotation = placement.Rotation is >= 0 and <= 5 ? placement.Rotation : 0;
            var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation);
            evaluated.Add(new EvaluatedPlacement(index, placement, item, extents, Box.From(placement, extents)));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < placements.Count; index++)
        {
            var placement = placements[index];
            if (!seen.Add(placement.InstanceId))
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.DuplicateInstance,
                    placement.InstanceId,
                    null,
                    $"Item instance {placement.InstanceId} is placed more than once."));
            }
        }

        foreach (var value in evaluated)
        {
            if (value.Placement.Rotation is < 0 or > 5)
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.InvalidRotation,
                    value.Placement.InstanceId,
                    null,
                    $"{value.Item.Label} has invalid rotation {value.Placement.Rotation}."));
            }
        }

        foreach (var value in evaluated)
        {
            if (value.Item.MustStayUpright && value.Placement.Rotation is not 0 and not 1)
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.UprightViolated,
                    value.Placement.InstanceId,
                    null,
                    $"{value.Item.Label} must stay upright."));
            }
        }

        foreach (var value in evaluated)
        {
            var outside = OutsideIssue(space, value);
            if (outside is not null)
            {
                issues.Add(outside);
            }
        }

        foreach (var value in evaluated)
        {
            if (value.Extents.X > space.DoorWidthMm || value.Extents.Y > space.DoorHeightMm)
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.ExceedsDoor,
                    value.Placement.InstanceId,
                    null,
                    $"{value.Item.Label} does not fit through the door."));
            }
        }

        for (var first = 0; first < evaluated.Count; first++)
        {
            for (var second = first + 1; second < evaluated.Count; second++)
            {
                if (evaluated[first].Box.Intersects(evaluated[second].Box))
                {
                    issues.Add(new PlacementIssue(
                        PlacementIssueCode.Overlap,
                        evaluated[first].Placement.InstanceId,
                        evaluated[second].Placement.InstanceId,
                        $"{evaluated[first].Item.Label} overlaps {evaluated[second].Item.Label}."));
                }
            }
        }

        var canonical = evaluated
            .GroupBy(value => value.Placement.InstanceId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        var support = BuildSupport(canonical, issues);
        ApplyCarriedLoads(canonical, support, issues);

        var totalWeightValue = evaluated.Sum(value => (long)value.Item.WeightG);
        var totalWeight = (int)Math.Clamp(totalWeightValue, int.MinValue, int.MaxValue);
        var usedVolume = evaluated.Sum(value => value.Extents.Volume);
        if (space.MaxPayloadG is { } maxPayload && totalWeight > maxPayload)
        {
            issues.Add(new PlacementIssue(
                PlacementIssueCode.PayloadExceeded,
                null,
                null,
                $"The placed items exceed the payload by {totalWeight - maxPayload} g."));
        }

        return new LayoutValidation(
            issues.Count == 0,
            issues,
            support,
            totalWeight,
            usedVolume);
    }

    public static PlacementIssue? FirstIssueFor(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> items,
        IReadOnlyList<Placement> placements,
        string instanceId)
    {
        ArgumentNullException.ThrowIfNull(instanceId);
        return Validate(space, items, placements).Issues.FirstOrDefault(issue =>
            string.Equals(issue.InstanceId, instanceId, StringComparison.Ordinal)
            || string.Equals(issue.OtherInstanceId, instanceId, StringComparison.Ordinal));
    }

    private static PlacementIssue? OutsideIssue(CargoSpaceSpec space, EvaluatedPlacement value)
    {
        var placement = value.Placement;
        var box = value.Box;
        if (box.X0 < 0)
        {
            return Outside(value, "left wall", -box.X0);
        }

        if (box.Y0 < 0)
        {
            return Outside(value, "floor", -box.Y0);
        }

        if (box.Z0 < 0)
        {
            return Outside(value, "back wall", -box.Z0);
        }

        if (box.X1 > space.WidthMm)
        {
            return Outside(value, "right wall", box.X1 - space.WidthMm);
        }

        if (box.Y1 > space.HeightMm)
        {
            return Outside(value, "ceiling", box.Y1 - space.HeightMm);
        }

        if (box.Z1 > space.DepthMm)
        {
            return Outside(value, "door face", box.Z1 - space.DepthMm);
        }

        return null;
    }

    private static PlacementIssue Outside(EvaluatedPlacement value, string boundary, int amount) => new(
        PlacementIssueCode.OutsideInterior,
        value.Placement.InstanceId,
        null,
        $"{value.Item.Label} sticks out of the {boundary} by {amount} mm.");

    private static Dictionary<string, SupportInfo> BuildSupport(
        IReadOnlyList<EvaluatedPlacement> placements,
        List<PlacementIssue> issues)
    {
        var support = new Dictionary<string, SupportInfo>(StringComparer.Ordinal);
        foreach (var value in placements.OrderBy(value => value.Index))
        {
            if (value.Box.Y0 <= 0)
            {
                support[value.Placement.InstanceId] = new SupportInfo(
                    value.Placement.InstanceId,
                    [],
                    100,
                    0);
                continue;
            }

            var candidates = placements
                .Where(candidate => candidate.Box.Y1 == value.Box.Y0
                                    && candidate.Box.OverlapAreaXZ(value.Box) > 0)
                .OrderBy(candidate => candidate.Index)
                .ToArray();
            var firstNonStackable = candidates.FirstOrDefault(candidate =>
                !candidate.Item.CanHaveItemsOnTop || candidate.Item.Fragile);
            if (firstNonStackable is not null)
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.RestsOnNonStackable,
                    value.Placement.InstanceId,
                    firstNonStackable.Placement.InstanceId,
                    $"{value.Item.Label} rests on non-stackable {firstNonStackable.Item.Label}."));
            }

            var validSupporters = candidates
                .Where(candidate => candidate.Item.CanHaveItemsOnTop && !candidate.Item.Fragile)
                .ToArray();
            var supportedArea = validSupporters.Sum(candidate => candidate.Box.OverlapAreaXZ(value.Box));
            var footprintArea = (long)value.Extents.X * value.Extents.Z;
            var ratio = footprintArea <= 0 ? 0 : (int)(100 * supportedArea / footprintArea);
            if (ratio < MinSupportRatioPercent)
            {
                var message = ratio == 0
                    ? $"{value.Item.Label} is floating."
                    : $"{value.Item.Label} is only {ratio}% supported.";
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.Unsupported,
                    value.Placement.InstanceId,
                    null,
                    message));
            }

            support[value.Placement.InstanceId] = new SupportInfo(
                value.Placement.InstanceId,
                validSupporters
                    .Select(candidate => candidate.Placement.InstanceId)
                    .Order(StringComparer.Ordinal)
                    .ToArray(),
                ratio,
                0);
        }

        return support;
    }

    private static void ApplyCarriedLoads(
        IReadOnlyList<EvaluatedPlacement> placements,
        Dictionary<string, SupportInfo> support,
        List<PlacementIssue> issues)
    {
        var carried = placements.ToDictionary(
            value => value.Placement.InstanceId,
            _ => 0L,
            StringComparer.Ordinal);
        var itemById = placements.ToDictionary(
            value => value.Placement.InstanceId,
            value => value.Item,
            StringComparer.Ordinal);

        foreach (var value in placements.OrderByDescending(value => value.Box.Y0))
        {
            var instanceId = value.Placement.InstanceId;
            foreach (var supporter in support[instanceId].SupportedBy)
            {
                carried[supporter] += value.Item.WeightG + carried[instanceId];
            }
        }

        foreach (var value in placements.OrderBy(value => value.Index))
        {
            var instanceId = value.Placement.InstanceId;
            var carriedLoad = (int)Math.Min(int.MaxValue, carried[instanceId]);
            support[instanceId] = support[instanceId] with { CarriedLoadG = carriedLoad };
            if (itemById[instanceId].MaxSupportedLoadG is { } maximum && carriedLoad > maximum)
            {
                issues.Add(new PlacementIssue(
                    PlacementIssueCode.SupportedLoadExceeded,
                    instanceId,
                    null,
                    $"{value.Item.Label} carries {carriedLoad - maximum} g more than its supported-load limit."));
            }
        }
    }

    private sealed record EvaluatedPlacement(
        int Index,
        Placement Placement,
        ItemInstance Item,
        Extents Extents,
        Box Box);
}
