using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;
using Xunit;

namespace MoveStack.Domain.Tests;

public sealed class PackingDirectTests
{
    [Fact]
    public void RotationTableMatchesCanonicalOrientations()
    {
        var expected = new[]
        {
            new Extents(100, 200, 300),
            new Extents(300, 200, 100),
            new Extents(100, 300, 200),
            new Extents(200, 300, 100),
            new Extents(300, 100, 200),
            new Extents(200, 100, 300)
        };

        for (var rotation = 0; rotation < expected.Length; rotation++)
        {
            Assert.Equal(expected[rotation], Rotations.Apply(100, 200, 300, rotation));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => Rotations.Apply(1, 2, 3, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rotations.Apply(1, 2, 3, 6));
    }

    [Fact]
    public void ValidRotationsDeduplicateExtentsAndRespectUpright()
    {
        var squareFace = GeometryFixtureTests.Item("a", "Square", 100, 100, 200);
        Assert.Equal([0, 1, 2], Rotations.Valid(squareFace));

        var cube = GeometryFixtureTests.Item("cube", "Cube", 100, 100, 100);
        Assert.Equal([0], Rotations.Valid(cube));

        var upright = GeometryFixtureTests.Item("up", "Upright", 100, 200, 300, upright: true);
        Assert.Equal([0, 1], Rotations.Valid(upright));
        Assert.Throws<ArgumentNullException>(() => Rotations.Valid(null!));
    }

    [Fact]
    public void InstanceExpansionProducesStableOrderedIdentifiers()
    {
        var firstId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var secondId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var types = new[]
        {
            Type(firstId, "Box", 2),
            Type(secondId, "Chair", 1)
        };

        var instances = InstanceExpansion.Expand(types);

        Assert.Equal(
            [
                "11111111111111111111111111111111-001",
                "11111111111111111111111111111111-002",
                "22222222222222222222222222222222-001"
            ],
            instances.Select(instance => instance.InstanceId));
        Assert.Equal(["Box", "Box", "Chair"], instances.Select(instance => instance.Label));
        Assert.Throws<ArgumentNullException>(() => InstanceExpansion.Expand(null!));
        Assert.Throws<ArgumentException>(() => InstanceExpansion.Expand([Type(firstId, "Too many", 101)]));
    }

    [Theory]
    [InlineData(10, 0, 0, false)]
    [InlineData(0, 10, 0, false)]
    [InlineData(0, 0, 10, false)]
    [InlineData(9, 0, 0, true)]
    [InlineData(0, 9, 0, true)]
    [InlineData(0, 0, 9, true)]
    public void BoxIntersectionUsesOpenIntervals(int x, int y, int z, bool expected)
    {
        var first = new Box(0, 0, 0, 10, 10, 10);
        var second = new Box(x, y, z, x + 10, y + 10, z + 10);
        Assert.Equal(expected, first.Intersects(second));
    }

    [Fact]
    public void BoxProjectionHelpersUseIndependentAxes()
    {
        var first = new Box(0, 0, 0, 10, 10, 10);
        var second = new Box(5, 5, 6, 15, 15, 16);
        Assert.Equal(20, first.OverlapAreaXZ(second));
        Assert.True(first.ProjectionsOverlapXY(second));
        var faceContact = new Box(10, 0, 0, 20, 10, 10);
        Assert.Equal(0, first.OverlapAreaXZ(faceContact));
        Assert.False(first.ProjectionsOverlapXY(faceContact));

        var placement = new Placement("a", 1, 2, 3, 0);
        Assert.Equal(new Box(1, 2, 3, 11, 22, 33), Box.From(placement, new Extents(10, 20, 30)));
    }

    [Fact]
    public void TopologicalOrderDetectsCycleAndUsesTieBreak()
    {
        var comparer = StringComparer.Ordinal;
        Assert.Null(LoadingSequence.TopologicalOrder(
            ["a", "b", "c"],
            [("a", "b"), ("b", "c"), ("c", "a")],
            comparer));
        Assert.Equal(
            ["a", "b", "c"],
            LoadingSequence.TopologicalOrder(["c", "b", "a"], [], comparer));
        Assert.Equal(
            ["a", "b", "c"],
            LoadingSequence.TopologicalOrder(["a", "b", "c"], [("a", "c"), ("a", "c")], comparer));
    }

    [Fact]
    public void FirstIssueReturnsEarliestIssueAffectingInstance()
    {
        var space = new CargoSpaceSpec(500, 500, 500, 500, 500, null);
        var upright = GeometryFixtureTests.Item("tv", "TV", 100, 100, 100, upright: true);
        var clean = GeometryFixtureTests.Item("box", "Box", 10, 10, 10);
        var placements = new[]
        {
            new Placement("tv", 1, 0, 0, 2),
            new Placement("box", 300, 0, 300, 0)
        };

        var first = LayoutValidator.FirstIssueFor(space, [upright, clean], placements, "tv");
        Assert.Equal(PlacementIssueCode.UprightViolated, first?.Code);
        Assert.Equal("TV must stay upright.", first?.Message);
        Assert.Null(LayoutValidator.FirstIssueFor(space, [upright, clean], placements, "box"));
        Assert.Throws<ArgumentNullException>(() => LayoutValidator.FirstIssueFor(space, [upright], placements, null!));
    }

    [Fact]
    public void IssuesUseLabelsAndBoundaryMeasurements()
    {
        var space = new CargoSpaceSpec(100, 100, 100, 100, 100, null);
        var mattress = GeometryFixtureTests.Item("m", "Mattress", 100, 100, 100);
        var box = GeometryFixtureTests.Item("b", "Box 3", 100, 100, 100);
        var overlap = LayoutValidator.Validate(
            space,
            [mattress, box],
            [new Placement("m", 0, 0, 0, 0), new Placement("b", 99, 0, 0, 0)]);
        Assert.Contains(overlap.Issues, issue => issue.Message == "Mattress overlaps Box 3.");
        Assert.Contains(overlap.Issues, issue => issue.Message == "Box 3 sticks out of the right wall by 99 mm.");
    }

    [Fact]
    public void ValidationRejectsNullArgumentsOnly()
    {
        var space = new CargoSpaceSpec(100, 100, 100, 100, 100, null);
        Assert.Throws<ArgumentNullException>(() => LayoutValidator.Validate(null!, [], []));
        Assert.Throws<ArgumentNullException>(() => LayoutValidator.Validate(space, null!, []));
        Assert.Throws<ArgumentNullException>(() => LayoutValidator.Validate(space, [], null!));
        Assert.Throws<ArgumentNullException>(() => LoadingSequence.Compute(null!, []));
        Assert.Throws<ArgumentNullException>(() => LoadingSequence.Compute([], null!));
        Assert.Throws<ArgumentNullException>(() => LoadingSequence.TopologicalOrder(null!, [], StringComparer.Ordinal));
        Assert.Throws<ArgumentNullException>(() => LoadingSequence.TopologicalOrder([], null!, StringComparer.Ordinal));
        Assert.Throws<ArgumentNullException>(() => LoadingSequence.TopologicalOrder([], [], null!));
    }

    private static ItemTypeSpec Type(Guid id, string label, int quantity) => new(
        id,
        label,
        "#abcdef",
        100,
        100,
        100,
        1000,
        quantity,
        false,
        false,
        true,
        null,
        UnloadPriority.Normal);
}
