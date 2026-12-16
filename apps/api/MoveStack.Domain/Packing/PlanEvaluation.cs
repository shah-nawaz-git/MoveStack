using MoveStack.Domain.Entities;

namespace MoveStack.Domain.Packing;

public static class PlanEvaluation
{
    public static PlanEvaluationResult Evaluate(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> allItems,
        IReadOnlyList<Placement> placements,
        IReadOnlyList<UnplacedItem> unplaced,
        IReadOnlyDictionary<string, SupportInfo> support)
    {
        var itemById = allItems.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        var placed = placements.Select(placement =>
        {
            var item = itemById[placement.InstanceId];
            var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, placement.Rotation);
            return new Evaluated(item, placement, extents, Box.From(placement, extents));
        }).ToArray();
        var warnings = BuildWarnings(space, placed, support);
        var score = Score(space, allItems.Count, placed, support);
        return new PlanEvaluationResult(score, warnings, BuildSummary(space, placed, unplaced, warnings, score));
    }

    private static ScoreBreakdown Score(
        CargoSpaceSpec space,
        int totalCount,
        IReadOnlyList<Evaluated> placed,
        IReadOnlyDictionary<string, SupportInfo> support)
    {
        var placedRatio = totalCount == 0 ? 0 : (double)placed.Count / totalCount;
        var usedVolume = placed.Sum(value => value.Extents.Volume);
        var spaceVolume = (long)space.WidthMm * space.HeightMm * space.DepthMm;
        var volumeUtilization = spaceVolume <= 0 ? 0 : (double)usedVolume / spaceVolume;
        var placedWeight = placed.Sum(value => value.Item.WeightG);
        var payloadUtilization = space.MaxPayloadG is > 0
            ? (double)placedWeight / space.MaxPayloadG.Value
            : 0;
        var balance = Balance(space, placed, placedWeight);
        var stability = placed.Count == 0
            ? 1
            : placed.Average(value => support[value.Item.InstanceId].SupportRatioPercent / 100d);
        var accessibility = Accessibility(placed);
        var compactness = Compactness(placed, usedVolume);

        placedRatio = Round(placedRatio);
        volumeUtilization = Round(volumeUtilization);
        payloadUtilization = Round(payloadUtilization);
        balance = Round(balance);
        stability = Round(stability);
        accessibility = Round(accessibility);
        compactness = Round(compactness);
        var volumeWeight = space.MaxPayloadG is null ? 0.20 : 0.15;
        var payloadWeight = space.MaxPayloadG is null ? 0 : 0.05;
        var total = Round(
            0.40 * placedRatio
            + volumeWeight * volumeUtilization
            + payloadWeight * payloadUtilization
            + 0.10 * balance
            + 0.10 * stability
            + 0.15 * accessibility
            + 0.05 * compactness);
        return new ScoreBreakdown(
            placedRatio,
            volumeUtilization,
            payloadUtilization,
            balance,
            stability,
            accessibility,
            compactness,
            total);
    }

    private static double Balance(CargoSpaceSpec space, IReadOnlyList<Evaluated> placed, int placedWeight)
    {
        if (placed.Count == 0 || placedWeight <= 0)
        {
            return 1;
        }

        var centreX = placed.Sum(value =>
            (value.Box.X0 + value.Box.X1) / 2d * value.Item.WeightG) / placedWeight;
        var centreZ = placed.Sum(value =>
            (value.Box.Z0 + value.Box.Z1) / 2d * value.Item.WeightG) / placedWeight;
        var dx = Math.Abs(centreX - space.WidthMm / 2d) / (space.WidthMm / 2d);
        var dz = Math.Abs(centreZ - space.DepthMm / 2d) / (space.DepthMm / 2d);
        return 1 - Math.Min(1, Math.Sqrt((dx * dx + dz * dz) / 2));
    }

    private static double Accessibility(IReadOnlyList<Evaluated> placed)
    {
        var prioritized = placed.Count(value =>
            value.Item.UnloadPriority is UnloadPriority.NeedFirst or UnloadPriority.NeedLast);
        if (prioritized == 0)
        {
            return 1;
        }

        var blocked = placed.Count(value =>
            value.Item.UnloadPriority == UnloadPriority.NeedFirst
            && placed.Any(other =>
                !ReferenceEquals(value, other)
                && other.Box.Z0 >= value.Box.Z1
                && other.Box.ProjectionsOverlapXY(value.Box)));
        var blocking = placed.Count(value =>
            value.Item.UnloadPriority == UnloadPriority.NeedLast
            && placed.Any(other =>
                other.Item.UnloadPriority is UnloadPriority.Normal or UnloadPriority.NeedFirst
                && value.Box.Z0 >= other.Box.Z1
                && value.Box.ProjectionsOverlapXY(other.Box)));
        return 1 - (double)(blocked + blocking) / prioritized;
    }

    private static double Compactness(IReadOnlyList<Evaluated> placed, long usedVolume)
    {
        if (placed.Count == 0)
        {
            return 1;
        }

        var minX = placed.Min(value => value.Box.X0);
        var minY = placed.Min(value => value.Box.Y0);
        var minZ = placed.Min(value => value.Box.Z0);
        var maxX = placed.Max(value => value.Box.X1);
        var maxY = placed.Max(value => value.Box.Y1);
        var maxZ = placed.Max(value => value.Box.Z1);
        var boundingVolume = (long)(maxX - minX) * (maxY - minY) * (maxZ - minZ);
        return boundingVolume == 0 ? 1 : (double)usedVolume / boundingVolume;
    }

    private static List<PlanWarning> BuildWarnings(
        CargoSpaceSpec space,
        IReadOnlyList<Evaluated> placed,
        IReadOnlyDictionary<string, SupportInfo> support)
    {
        var warnings = new List<PlanWarning>();
        foreach (var value in placed.OrderBy(value => value.Item.InstanceId, StringComparer.Ordinal))
        {
            if (value.Item.UnloadPriority == UnloadPriority.NeedFirst
                && placed.Any(other =>
                    !ReferenceEquals(value, other)
                    && other.Box.Z0 >= value.Box.Z1
                    && other.Box.ProjectionsOverlapXY(value.Box)))
            {
                warnings.Add(new PlanWarning(
                    "need_first_blocked",
                    $"{value.Item.Label} is marked 'Need first' but is behind another item.",
                    value.Item.InstanceId));
            }
        }

        foreach (var value in placed.OrderBy(value => value.Item.InstanceId, StringComparer.Ordinal))
        {
            if (value.Item.UnloadPriority == UnloadPriority.NeedLast
                && placed.Any(other =>
                    other.Item.UnloadPriority is UnloadPriority.Normal or UnloadPriority.NeedFirst
                    && value.Box.Z0 >= other.Box.Z1
                    && value.Box.ProjectionsOverlapXY(other.Box)))
            {
                warnings.Add(new PlanWarning(
                    "need_last_blocking",
                    $"{value.Item.Label} is marked 'Need last' but blocks an earlier-unload item.",
                    value.Item.InstanceId));
            }
        }

        var itemById = placed.ToDictionary(value => value.Item.InstanceId, StringComparer.Ordinal);
        foreach (var value in placed.OrderBy(value => value.Item.InstanceId, StringComparer.Ordinal))
        {
            if (support[value.Item.InstanceId].SupportedBy.Any(supporter =>
                    value.Item.WeightG > itemById[supporter].Item.WeightG))
            {
                warnings.Add(new PlanWarning(
                    "heavy_above",
                    $"{value.Item.Label} is heavier than an item directly beneath it.",
                    value.Item.InstanceId));
            }
        }

        foreach (var value in placed.OrderBy(value => value.Item.InstanceId, StringComparer.Ordinal))
        {
            var ratio = support[value.Item.InstanceId].SupportRatioPercent;
            if (ratio is >= 70 and <= 84)
            {
                warnings.Add(new PlanWarning(
                    "low_support",
                    $"{value.Item.Label} is only {ratio}% supported.",
                    value.Item.InstanceId));
            }
        }

        var placedWeight = placed.Sum(value => value.Item.WeightG);
        if (space.MaxPayloadG is { } payload && placedWeight >= payload * 0.9)
        {
            warnings.Add(new PlanWarning(
                "payload_near_limit",
                $"The load uses at least 90% of the {payload} g payload.",
                null));
        }

        foreach (var value in placed
                     .Where(value => value.Box.Y1 > space.HeightMm * 0.85)
                     .OrderBy(value => value.Item.InstanceId, StringComparer.Ordinal))
        {
            warnings.Add(new PlanWarning(
                "tall_stack",
                $"{value.Item.Label} reaches above 85% of the cargo-space height.",
                value.Item.InstanceId));
        }

        return warnings;
    }

    private static string BuildSummary(
        CargoSpaceSpec space,
        IReadOnlyList<Evaluated> placed,
        IReadOnlyList<UnplacedItem> unplaced,
        IReadOnlyList<PlanWarning> warnings,
        ScoreBreakdown score)
    {
        var firstClause = unplaced.Count == 0
            ? "Fits every item"
            : $"Leaves {unplaced.Count} item{(unplaced.Count == 1 ? string.Empty : "s")} out ({Labels(unplaced)})";
        var volumePercent = Math.Round(score.VolumeUtilization * 100, MidpointRounding.AwayFromZero);
        var summary = $"{firstClause} using {volumePercent:0}% of the space";
        var warningPhrase = MostImportantWarning(warnings);
        if (warningPhrase is not null)
        {
            summary += " but " + warningPhrase;
        }

        summary += ".";
        if (score.Balance < 0.6 && placed.Count > 0)
        {
            var placedWeight = placed.Sum(value => value.Item.WeightG);
            var centreX = placed.Sum(value =>
                (value.Box.X0 + value.Box.X1) / 2d * value.Item.WeightG) / placedWeight;
            var centreZ = placed.Sum(value =>
                (value.Box.Z0 + value.Box.Z1) / 2d * value.Item.WeightG) / placedWeight;
            var dx = Math.Abs(centreX - space.WidthMm / 2d) / (space.WidthMm / 2d);
            var dz = Math.Abs(centreZ - space.DepthMm / 2d) / (space.DepthMm / 2d);
            var side = dx >= dz
                ? centreX < space.WidthMm / 2d ? "left" : "right"
                : centreZ < space.DepthMm / 2d ? "back" : "door";
            summary += $" The load sits towards the {side} side.";
        }

        return summary;
    }

    private static string Labels(IReadOnlyList<UnplacedItem> unplaced)
    {
        var labels = string.Join(", ", unplaced.Take(3).Select(item => item.Label));
        return unplaced.Count > 3 ? labels + ", …" : labels;
    }

    private static string? MostImportantWarning(IReadOnlyList<PlanWarning> warnings)
    {
        var needFirst = warnings.Count(warning => warning.Code == "need_first_blocked");
        if (needFirst > 0)
        {
            return $"places {needFirst} 'Need first' item{(needFirst == 1 ? string.Empty : "s")} behind others";
        }

        var needLast = warnings.Count(warning => warning.Code == "need_last_blocking");
        if (needLast > 0)
        {
            return $"places {needLast} 'Need last' item{(needLast == 1 ? string.Empty : "s")} in front of others";
        }

        if (warnings.Any(warning => warning.Code == "payload_near_limit"))
        {
            return "is close to the payload limit";
        }

        if (warnings.Any(warning => warning.Code == "heavy_above"))
        {
            return "stacks heavier items on lighter ones";
        }

        if (warnings.Any(warning => warning.Code == "low_support"))
        {
            return "has lightly supported items";
        }

        return warnings.Any(warning => warning.Code == "tall_stack") ? "stacks high" : null;
    }

    private static double Round(double value) => Math.Round(Math.Clamp(value, 0, 1), 4);

    private sealed record Evaluated(ItemInstance Item, Placement Placement, Extents Extents, Box Box);
}


public sealed record PlanEvaluationResult(ScoreBreakdown Score, IReadOnlyList<PlanWarning> Warnings, string Summary);

