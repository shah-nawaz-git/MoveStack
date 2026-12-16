using FsCheck;
using FsCheck.Xunit;
using MoveStack.Domain.Packing;

namespace MoveStack.Domain.Tests;

public sealed class PackingPropertyTests
{
    [Property(MaxTest = 100)]
    public bool FloorGridHasNoOverlapOrOutside(PositiveInt rawCount, PositiveInt rawSize)
    {
        var count = 1 + rawCount.Get % 25;
        var size = 10 + rawSize.Get % 91;
        var columns = 5;
        var rows = (count + columns - 1) / columns;
        var items = new List<ItemInstance>(count);
        var placements = new List<Placement>(count);
        for (var index = 0; index < count; index++)
        {
            var id = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            items.Add(GeometryFixtureTests.Item(id, id, size, size, size));
            placements.Add(new Placement(id, index % columns * size, 0, index / columns * size, 0));
        }

        var space = new CargoSpaceSpec(columns * size, size, rows * size, size, size, null);
        var validation = LayoutValidator.Validate(space, items, placements);
        var independentlyDisjoint = placements.Select((first, index) => (first, index)).All(value =>
            placements.Skip(value.index + 1).All(second =>
                value.first.X + size <= second.X
                || second.X + size <= value.first.X
                || value.first.Z + size <= second.Z
                || second.Z + size <= value.first.Z));

        return independentlyDisjoint
               && !validation.Issues.Any(issue => issue.Code is PlacementIssueCode.Overlap or PlacementIssueCode.OutsideInterior);
    }

    [Property(MaxTest = 200)]
    public bool BoxIntersectionMatchesIndependentFormula(
        int x1,
        int y1,
        int z1,
        PositiveInt width1,
        PositiveInt height1,
        PositiveInt depth1,
        int x2,
        int y2,
        int z2,
        PositiveInt width2,
        PositiveInt height2,
        PositiveInt depth2)
    {
        x1 %= 10_000;
        y1 %= 10_000;
        z1 %= 10_000;
        x2 %= 10_000;
        y2 %= 10_000;
        z2 %= 10_000;
        var w1 = 1 + width1.Get % 1000;
        var h1 = 1 + height1.Get % 1000;
        var d1 = 1 + depth1.Get % 1000;
        var w2 = 1 + width2.Get % 1000;
        var h2 = 1 + height2.Get % 1000;
        var d2 = 1 + depth2.Get % 1000;
        var first = new Box(x1, y1, z1, x1 + w1, y1 + h1, z1 + d1);
        var second = new Box(x2, y2, z2, x2 + w2, y2 + h2, z2 + d2);
        var independent = Math.Max(first.X0, second.X0) < Math.Min(first.X1, second.X1)
                          && Math.Max(first.Y0, second.Y0) < Math.Min(first.Y1, second.Y1)
                          && Math.Max(first.Z0, second.Z0) < Math.Min(first.Z1, second.Z1);
        return first.Intersects(second) == independent && second.Intersects(first) == independent;
    }

    [Property(MaxTest = 100)]
    public bool EveryRotationPreservesDimensionMultisetAndVolume(
        PositiveInt rawWidth,
        PositiveInt rawHeight,
        PositiveInt rawDepth)
    {
        var width = 1 + rawWidth.Get % 10_000;
        var height = 1 + rawHeight.Get % 10_000;
        var depth = 1 + rawDepth.Get % 10_000;
        var original = new[] { width, height, depth }.Order().ToArray();
        var expectedVolume = (long)width * height * depth;
        return Enumerable.Range(0, 6).All(rotation =>
        {
            var extents = Rotations.Apply(width, height, depth, rotation);
            return new[] { extents.X, extents.Y, extents.Z }.Order().SequenceEqual(original)
                   && extents.Volume == expectedVolume;
        });
    }

    [Property(MaxTest = 60)]
    public bool LoadingOrderRespectsIndependentlyComputedSupportAndBehindEdges(PositiveInt rawLevels)
    {
        var levels = 1 + rawLevels.Get % 10;
        var items = new List<ItemInstance>(levels * 2);
        var placements = new List<Placement>(levels * 2);
        for (var level = 0; level < levels; level++)
        {
            var back = $"b{level:D2}";
            var front = $"f{level:D2}";
            items.Add(GeometryFixtureTests.Item(back, back, 100, 100, 100));
            items.Add(GeometryFixtureTests.Item(front, front, 100, 100, 100));
            placements.Add(new Placement(back, 0, level * 100, 0, 0));
            placements.Add(new Placement(front, 0, level * 100, 100, 0));
        }

        var sequence = LoadingSequence.Compute(items, placements);
        if (sequence.Order is null)
        {
            return false;
        }

        var position = sequence.Order.Select((id, index) => (id, index))
            .ToDictionary(value => value.id, value => value.index, StringComparer.Ordinal);
        var independentEdges = new List<(string From, string To)>();
        for (var level = 1; level < levels; level++)
        {
            independentEdges.Add(($"b{level - 1:D2}", $"b{level:D2}"));
            independentEdges.Add(($"f{level - 1:D2}", $"f{level:D2}"));
        }

        for (var level = 0; level < levels; level++)
        {
            independentEdges.Add(($"b{level:D2}", $"f{level:D2}"));
        }

        return independentEdges.All(edge => position[edge.From] < position[edge.To]);
    }

    [Property(MaxTest = 100)]
    public bool FloorItemCarriesEveryWeightAbove(NonEmptyArray<PositiveInt> rawWeights)
    {
        var weights = rawWeights.Get.Take(10).Select(value => 1 + value.Get % 10_000).ToArray();
        var items = new List<ItemInstance>(weights.Length);
        var placements = new List<Placement>(weights.Length);
        for (var index = 0; index < weights.Length; index++)
        {
            var id = $"s{index:D2}";
            items.Add(GeometryFixtureTests.Item(id, id, 10, 10, 10, weights[index]));
            placements.Add(new Placement(id, 0, index * 10, 0, 0));
        }

        var space = new CargoSpaceSpec(10, weights.Length * 10, 10, 10, 10, null);
        var validation = LayoutValidator.Validate(space, items, placements);
        var independentCarriedLoad = weights.Skip(1).Sum();
        return validation.IsValid
               && validation.Support["s00"].CarriedLoadG == independentCarriedLoad;
    }
}
