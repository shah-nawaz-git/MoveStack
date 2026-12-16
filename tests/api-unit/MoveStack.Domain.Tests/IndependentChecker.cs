using MoveStack.Domain.Packing;
using Xunit;

namespace MoveStack.Domain.Tests;

internal static class IndependentChecker
{
    private static readonly int[] UprightRotations = [0, 1];

    public static void AssertCandidate(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> items,
        CandidatePlan candidate)
    {
        var itemById = items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        Assert.Equal(candidate.Placements.Count, candidate.Placements.Select(value => value.InstanceId).Distinct().Count());
        Assert.Equal(candidate.Unplaced.Count, candidate.Unplaced.Select(value => value.InstanceId).Distinct().Count());
        var placedIds = candidate.Placements.Select(value => value.InstanceId).ToHashSet(StringComparer.Ordinal);
        var unplacedIds = candidate.Unplaced.Select(value => value.InstanceId).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(placedIds.Intersect(unplacedIds));
        Assert.Equal(
            itemById.Keys.Order(StringComparer.Ordinal),
            placedIds.Concat(unplacedIds).Order(StringComparer.Ordinal));

        var boxes = candidate.Placements.Select(placement =>
        {
            var item = itemById[placement.InstanceId];
            var extents = ExtentsFor(item, placement.Rotation);
            Assert.InRange(placement.Rotation, 0, 5);
            if (item.MustStayUpright)
            {
                Assert.Contains(placement.Rotation, UprightRotations);
            }

            var box = new CheckedBox(
                placement.InstanceId,
                placement.X,
                placement.Y,
                placement.Z,
                placement.X + extents.X,
                placement.Y + extents.Y,
                placement.Z + extents.Z);
            Assert.True(box.X0 >= 0 && box.Y0 >= 0 && box.Z0 >= 0);
            Assert.True(box.X1 <= space.WidthMm && box.Y1 <= space.HeightMm && box.Z1 <= space.DepthMm);
            Assert.True(extents.X <= space.DoorWidthMm && extents.Y <= space.DoorHeightMm);
            return (Item: item, Placement: placement, Extents: extents, Box: box);
        }).ToArray();

        for (var first = 0; first < boxes.Length; first++)
        {
            for (var second = first + 1; second < boxes.Length; second++)
            {
                Assert.False(Intersects(boxes[first].Box, boxes[second].Box));
            }
        }

        var supportedBy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var value in boxes)
        {
            if (value.Box.Y0 == 0)
            {
                supportedBy[value.Item.InstanceId] = [];
                Assert.Equal(100, candidate.Support[value.Item.InstanceId].SupportRatioPercent);
                continue;
            }

            var candidates = boxes.Where(other =>
                other.Box.Y1 == value.Box.Y0 && OverlapArea(other.Box, value.Box) > 0).ToArray();
            Assert.DoesNotContain(candidates, other => !other.Item.CanHaveItemsOnTop || other.Item.Fragile);
            var supporters = candidates.Select(other => other.Item.InstanceId).Order(StringComparer.Ordinal).ToArray();
            var area = candidates.Sum(other => OverlapArea(other.Box, value.Box));
            var footprint = (long)value.Extents.X * value.Extents.Z;
            var ratio = (int)(100 * area / footprint);
            Assert.True(ratio >= 70);
            Assert.Equal(ratio, candidate.Support[value.Item.InstanceId].SupportRatioPercent);
            Assert.Equal(supporters, candidate.Support[value.Item.InstanceId].SupportedBy);
            supportedBy[value.Item.InstanceId] = supporters;
        }

        var carried = boxes.ToDictionary(value => value.Item.InstanceId, _ => 0L, StringComparer.Ordinal);
        foreach (var value in boxes.OrderByDescending(value => value.Box.Y0))
        {
            foreach (var supporter in supportedBy[value.Item.InstanceId])
            {
                carried[supporter] += value.Item.WeightG + carried[value.Item.InstanceId];
            }
        }

        foreach (var value in boxes)
        {
            Assert.Equal((int)carried[value.Item.InstanceId], candidate.Support[value.Item.InstanceId].CarriedLoadG);
            if (value.Item.MaxSupportedLoadG is { } maximum)
            {
                Assert.True(carried[value.Item.InstanceId] <= maximum);
            }
        }

        var totalWeight = boxes.Sum(value => value.Item.WeightG);
        Assert.Equal(totalWeight, candidate.PlacedWeightG);
        Assert.Equal(boxes.Sum(value => (long)value.Extents.X * value.Extents.Y * value.Extents.Z), candidate.UsedVolumeMm3);
        if (space.MaxPayloadG is { } payload)
        {
            Assert.True(totalWeight <= payload);
        }

        Assert.Equal(boxes.Length, candidate.LoadingOrder.Count);
        var order = candidate.LoadingOrder.Select((id, index) => (id, index))
            .ToDictionary(value => value.id, value => value.index, StringComparer.Ordinal);
        Assert.Equal(boxes.Select(value => value.Item.InstanceId).Order(StringComparer.Ordinal), order.Keys.Order(StringComparer.Ordinal));
        foreach (var relation in supportedBy)
        {
            foreach (var supporter in relation.Value)
            {
                Assert.True(order[supporter] < order[relation.Key]);
            }
        }

        foreach (var behind in boxes)
        {
            foreach (var ahead in boxes)
            {
                if (behind.Item.InstanceId != ahead.Item.InstanceId
                    && behind.Box.Z1 <= ahead.Box.Z0
                    && ProjectionOverlapXY(behind.Box, ahead.Box))
                {
                    Assert.True(order[behind.Item.InstanceId] < order[ahead.Item.InstanceId]);
                }
            }
        }
    }

    private static CheckedExtents ExtentsFor(ItemInstance item, int rotation) => rotation switch
    {
        0 => new CheckedExtents(item.WidthMm, item.HeightMm, item.DepthMm),
        1 => new CheckedExtents(item.DepthMm, item.HeightMm, item.WidthMm),
        2 => new CheckedExtents(item.WidthMm, item.DepthMm, item.HeightMm),
        3 => new CheckedExtents(item.HeightMm, item.DepthMm, item.WidthMm),
        4 => new CheckedExtents(item.DepthMm, item.WidthMm, item.HeightMm),
        5 => new CheckedExtents(item.HeightMm, item.WidthMm, item.DepthMm),
        _ => throw new Xunit.Sdk.XunitException("Optimizer emitted an invalid rotation.")
    };

    private static bool Intersects(CheckedBox first, CheckedBox second) =>
        Math.Max(first.X0, second.X0) < Math.Min(first.X1, second.X1)
        && Math.Max(first.Y0, second.Y0) < Math.Min(first.Y1, second.Y1)
        && Math.Max(first.Z0, second.Z0) < Math.Min(first.Z1, second.Z1);

    private static long OverlapArea(CheckedBox first, CheckedBox second)
    {
        var x = Math.Max(0, Math.Min(first.X1, second.X1) - Math.Max(first.X0, second.X0));
        var z = Math.Max(0, Math.Min(first.Z1, second.Z1) - Math.Max(first.Z0, second.Z0));
        return (long)x * z;
    }

    private static bool ProjectionOverlapXY(CheckedBox first, CheckedBox second) =>
        Math.Max(first.X0, second.X0) < Math.Min(first.X1, second.X1)
        && Math.Max(first.Y0, second.Y0) < Math.Min(first.Y1, second.Y1);

    private readonly record struct CheckedExtents(int X, int Y, int Z);
    private sealed record CheckedBox(string Id, int X0, int Y0, int Z0, int X1, int Y1, int Z1);
}

internal static class OptimizerAssertions
{
    public static IReadOnlyList<ItemInstance> AssertResult(OptimizationRequest request, OptimizationResult result)
    {
        var items = InstanceExpansion.Expand(request.ItemTypes.OrderBy(item => item.Id).ToArray());
        foreach (var candidate in result.Candidates)
        {
            IndependentChecker.AssertCandidate(request.Space, items, candidate);
        }

        return items;
    }
}
