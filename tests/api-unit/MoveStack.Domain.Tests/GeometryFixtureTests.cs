using System.Text.Json;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;
using Xunit;

namespace MoveStack.Domain.Tests;

public sealed class GeometryFixtureTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static TheoryData<GeometryCase> Cases
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "geometry-cases.json");
            var cases = JsonSerializer.Deserialize<GeometryCase[]>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidOperationException("Geometry fixtures could not be loaded.");
            var data = new TheoryData<GeometryCase>();
            foreach (var geometryCase in cases)
            {
                data.Add(geometryCase);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void FixtureMatchesValidationAndIndependentGeometry(GeometryCase geometryCase)
    {
        var (items, placements) = Materialize(geometryCase);
        var validation = LayoutValidator.Validate(geometryCase.Space.ToSpec(), items, placements);
        var actualCodes = validation.Issues
            .Select(issue => issue.Code.ToString())
            .Order(StringComparer.Ordinal)
            .ToArray();
        var expectedCodes = geometryCase.ExpectedIssueCodes.Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(expectedCodes, actualCodes);

        var independent = IndependentPhysicalIssues(geometryCase.Space.ToSpec(), items, placements);
        var physicalCodes = validation.Issues
            .Where(issue => issue.Code is PlacementIssueCode.OutsideInterior
                or PlacementIssueCode.Overlap
                or PlacementIssueCode.Unsupported
                or PlacementIssueCode.RestsOnNonStackable)
            .Select(issue => issue.Code)
            .Order()
            .ToArray();
        Assert.Equal(independent.Order().ToArray(), physicalCodes);

        if (geometryCase.ExpectedOrder is not null)
        {
            Assert.True(validation.IsValid);
            var sequence = LoadingSequence.Compute(items, placements);
            Assert.Null(sequence.Cycle);
            Assert.Equal(geometryCase.ExpectedOrder, sequence.Order);
        }

        if (string.Equals(geometryCase.Generator, "grid100", StringComparison.Ordinal))
        {
            Assert.True(validation.IsValid);
            Assert.Equal(100, LoadingSequence.Compute(items, placements).Order?.Count);
        }

        if (geometryCase.Name == "pyramid attributes load to both")
        {
            Assert.Equal(100, validation.Support["a"].CarriedLoadG);
            Assert.Equal(100, validation.Support["b"].CarriedLoadG);
        }
    }

    private static (IReadOnlyList<ItemInstance> Items, IReadOnlyList<Placement> Placements) Materialize(
        GeometryCase geometryCase)
    {
        if (string.Equals(geometryCase.Generator, "grid100", StringComparison.Ordinal))
        {
            var items = new List<ItemInstance>(100);
            var placements = new List<Placement>(100);
            for (var index = 0; index < 100; index++)
            {
                var id = $"g{index:D3}";
                items.Add(Item(id, id, 100, 100, 100));
                placements.Add(new Placement(id, index % 10 * 100, 0, index / 10 * 100, 0));
            }

            return (items, placements);
        }

        return (
            geometryCase.Items.Select(item => item.ToInstance()).ToArray(),
            geometryCase.Placements.Select(placement => placement.ToPlacement()).ToArray());
    }

    private static List<PlacementIssueCode> IndependentPhysicalIssues(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> items,
        IReadOnlyList<Placement> placements)
    {
        var itemById = items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        var boxes = new List<(Placement Placement, ItemInstance Item, Extents Extents, Box Box)>();
        var result = new List<PlacementIssueCode>();
        foreach (var placement in placements)
        {
            if (!itemById.TryGetValue(placement.InstanceId, out var item))
            {
                continue;
            }

            var rotation = placement.Rotation is >= 0 and <= 5 ? placement.Rotation : 0;
            var extents = IndependentRotation(item, rotation);
            var box = new Box(
                placement.X,
                placement.Y,
                placement.Z,
                placement.X + extents.X,
                placement.Y + extents.Y,
                placement.Z + extents.Z);
            boxes.Add((placement, item, extents, box));
            if (box.X0 < 0 || box.Y0 < 0 || box.Z0 < 0
                || box.X1 > space.WidthMm || box.Y1 > space.HeightMm || box.Z1 > space.DepthMm)
            {
                result.Add(PlacementIssueCode.OutsideInterior);
            }
        }

        for (var first = 0; first < boxes.Count; first++)
        {
            for (var second = first + 1; second < boxes.Count; second++)
            {
                var a = boxes[first].Box;
                var b = boxes[second].Box;
                if (Math.Max(a.X0, b.X0) < Math.Min(a.X1, b.X1)
                    && Math.Max(a.Y0, b.Y0) < Math.Min(a.Y1, b.Y1)
                    && Math.Max(a.Z0, b.Z0) < Math.Min(a.Z1, b.Z1))
                {
                    result.Add(PlacementIssueCode.Overlap);
                }
            }
        }

        foreach (var value in boxes.Where(value => value.Box.Y0 > 0))
        {
            var candidates = boxes.Where(candidate =>
                candidate.Box.Y1 == value.Box.Y0
                && Math.Max(candidate.Box.X0, value.Box.X0) < Math.Min(candidate.Box.X1, value.Box.X1)
                && Math.Max(candidate.Box.Z0, value.Box.Z0) < Math.Min(candidate.Box.Z1, value.Box.Z1)).ToArray();
            if (candidates.Any(candidate => !candidate.Item.CanHaveItemsOnTop || candidate.Item.Fragile))
            {
                result.Add(PlacementIssueCode.RestsOnNonStackable);
            }

            long area = 0;
            foreach (var candidate in candidates.Where(candidate => candidate.Item.CanHaveItemsOnTop && !candidate.Item.Fragile))
            {
                var overlapX = Math.Min(candidate.Box.X1, value.Box.X1) - Math.Max(candidate.Box.X0, value.Box.X0);
                var overlapZ = Math.Min(candidate.Box.Z1, value.Box.Z1) - Math.Max(candidate.Box.Z0, value.Box.Z0);
                area += (long)overlapX * overlapZ;
            }

            var ratio = (int)(100 * area / ((long)value.Extents.X * value.Extents.Z));
            if (ratio < 70)
            {
                result.Add(PlacementIssueCode.Unsupported);
            }
        }

        return result;
    }

    private static Extents IndependentRotation(ItemInstance item, int rotation) => rotation switch
    {
        0 => new Extents(item.WidthMm, item.HeightMm, item.DepthMm),
        1 => new Extents(item.DepthMm, item.HeightMm, item.WidthMm),
        2 => new Extents(item.WidthMm, item.DepthMm, item.HeightMm),
        3 => new Extents(item.HeightMm, item.DepthMm, item.WidthMm),
        4 => new Extents(item.DepthMm, item.WidthMm, item.HeightMm),
        _ => new Extents(item.HeightMm, item.WidthMm, item.DepthMm)
    };

    internal static ItemInstance Item(
        string id,
        string label,
        int width,
        int height,
        int depth,
        int weight = 1,
        bool upright = false,
        bool fragile = false,
        bool stackable = true,
        int? maxLoad = null) => new(
            id,
            Guid.Empty,
            label,
            width,
            height,
            depth,
            weight,
            upright,
            fragile,
            stackable,
            maxLoad,
            UnloadPriority.Normal);
}

public sealed record GeometryCase(
    string Name,
    SpaceFixture Space,
    ItemFixture[] Items,
    PlacementFixture[] Placements,
    string[] ExpectedIssueCodes,
    string[]? ExpectedOrder,
    string? Generator)
{
    public override string ToString() => Name;
}

public sealed record SpaceFixture(
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int DoorWidthMm,
    int DoorHeightMm,
    int? MaxPayloadG)
{
    public CargoSpaceSpec ToSpec() => new(
        WidthMm,
        HeightMm,
        DepthMm,
        DoorWidthMm,
        DoorHeightMm,
        MaxPayloadG);
}

public sealed record ItemFixture(
    string Id,
    string? Label,
    int WidthMm,
    int HeightMm,
    int DepthMm,
    int? WeightG,
    bool? MustStayUpright,
    bool? Fragile,
    bool? CanHaveItemsOnTop,
    int? MaxSupportedLoadG)
{
    public ItemInstance ToInstance() => GeometryFixtureTests.Item(
        Id,
        Label ?? Id,
        WidthMm,
        HeightMm,
        DepthMm,
        WeightG ?? 1,
        MustStayUpright ?? false,
        Fragile ?? false,
        CanHaveItemsOnTop ?? true,
        MaxSupportedLoadG);
}

public sealed record PlacementFixture(string InstanceId, int X, int Y, int Z, int Rotation)
{
    public Placement ToPlacement() => new(InstanceId, X, Y, Z, Rotation);
}
