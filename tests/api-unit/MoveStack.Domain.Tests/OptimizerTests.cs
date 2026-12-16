using System.Diagnostics;
using System.Text.Json;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;
using Xunit;
using Xunit.Abstractions;

namespace MoveStack.Domain.Tests;

public sealed class OptimizerTests(ITestOutputHelper output)
{
    [Fact]
    public void RepeatedRunsAreDeterministicApartFromElapsedTime()
    {
        var request = MixedRequest();
        var serialized = new List<string>();
        for (var run = 0; run < 3; run++)
        {
            var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
            OptimizerAssertions.AssertResult(request, result);
            serialized.Add(JsonSerializer.Serialize(result with { Elapsed = TimeSpan.Zero }));
        }

        Assert.All(serialized.Skip(1), value => Assert.Equal(serialized[0], value));
    }

    [Fact]
    public void FingerprintTracksSeedLabelsAndCanonicalItemOrder()
    {
        var request = MixedRequest();
        var original = Fingerprint.Compute(request, Optimizer.AlgorithmVersion);
        Assert.NotEqual(
            original,
            Fingerprint.Compute(request with { Seed = request.Seed + 1 }, Optimizer.AlgorithmVersion));
        Assert.Equal(
            original,
            Fingerprint.Compute(request with { ItemTypes = request.ItemTypes.Reverse().ToArray() }, Optimizer.AlgorithmVersion));
        var renamed = request.ItemTypes.ToArray();
        renamed[0] = renamed[0] with { Label = renamed[0].Label.ToUpperInvariant() };
        Assert.NotEqual(
            original,
            Fingerprint.Compute(request with { ItemTypes = renamed }, Optimizer.AlgorithmVersion));
        var recolored = request.ItemTypes.ToArray();
        recolored[0] = recolored[0] with { Color = "#ff6b6b" };
        Assert.NotEqual(
            original,
            Fingerprint.Compute(request with { ItemTypes = recolored }, Optimizer.AlgorithmVersion));
    }

    public static TheoryData<OptimizationRequest> InvalidRequests => new()
    {
        new OptimizationRequest(new CargoSpaceSpec(100, 100, 100, 100, 100, null), [], 1),
        OptimizerTestData.Request(new CargoSpaceSpec(0, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Zero space", 10, 10, 10)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 101, 100, null), OptimizerTestData.Type(1, "Door", 10, 10, 10)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 100, 100, 0), OptimizerTestData.Type(1, "Payload", 10, 10, 10)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Dimension", 0, 10, 10)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Weight", 10, 10, 10, 0)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Quantity", 10, 10, 10, quantity: 0)),
        OptimizerTestData.Request(new CargoSpaceSpec(30_001, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Huge", 30_001, 10, 10)),
        OptimizerTestData.Request(new CargoSpaceSpec(1000, 1000, 1000, 1000, 1000, null), OptimizerTestData.Type(1, "Too many", 10, 10, 10, quantity: 101)),
        OptimizerTestData.Request(new CargoSpaceSpec(100, 100, 100, 100, 100, null), OptimizerTestData.Type(1, "Load", 10, 10, 10, maxLoad: 0))
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void InvalidInputsReturnErrorsWithoutCandidates(OptimizationRequest request)
    {
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        Assert.Equal(OptimizationFailure.InvalidInput, result.Failure);
        Assert.Empty(result.Candidates);
        Assert.NotEmpty(result.InputErrors);
    }

    [Fact]
    public void ImpossibleInteriorAndDoorItemsHaveSpecificReasonsAndMessages()
    {
        var interior = OptimizerTestData.Request(
            new CargoSpaceSpec(100, 100, 100, 100, 100, null),
            OptimizerTestData.Type(1, "Wardrobe", 50, 220, 50, upright: true));
        var interiorResult = Optimizer.Run(interior, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(interior, interiorResult);
        Assert.Equal(OptimizationFailure.NoFeasibleLayout, interiorResult.Failure);
        var wardrobe = Assert.Single(Assert.Single(interiorResult.Candidates).Unplaced);
        Assert.Equal(UnplacedReason.ExceedsInterior, wardrobe.Reason);
        Assert.Contains("220", wardrobe.Message, StringComparison.Ordinal);
        Assert.Contains("100", wardrobe.Message, StringComparison.Ordinal);

        var door = OptimizerTestData.Request(
            new CargoSpaceSpec(500, 500, 500, 99, 500, null),
            OptimizerTestData.Type(1, "Cabinet", 100, 100, 100));
        var doorResult = Optimizer.Run(door, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(door, doorResult);
        var cabinet = Assert.Single(Assert.Single(doorResult.Candidates).Unplaced);
        Assert.Equal(UnplacedReason.ExceedsDoor, cabinet.Reason);
        Assert.Contains("100", cabinet.Message, StringComparison.Ordinal);
        Assert.Contains("99", cabinet.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CubeExactlyFillingInteriorHasPerfectVolumeUtilization()
    {
        var request = OptimizerTestData.Request(
            new CargoSpaceSpec(100, 100, 100, 100, 100, null),
            OptimizerTestData.Type(1, "Cube", 100, 100, 100));
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        var candidate = Assert.Single(result.Candidates);
        Assert.Single(candidate.Placements);
        Assert.Equal(1, candidate.Score.VolumeUtilization);
        Assert.Equal(1, candidate.Score.PlacedRatio);
    }

    [Fact]
    public void PayloadPressureReturnsReasonAndNearLimitWarningWhenAppropriate()
    {
        var pressure = OptimizerTestData.Request(
            new CargoSpaceSpec(300, 100, 100, 100, 100, 1500),
            OptimizerTestData.Type(1, "Heavy", 100, 100, 100, 1000, quantity: 2));
        var result = Optimizer.Run(pressure, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(pressure, result);
        Assert.NotEmpty(result.Candidates);
        Assert.All(result.Candidates, candidate =>
        {
            Assert.Single(candidate.Placements);
            Assert.Single(candidate.Unplaced, value => value.Reason == UnplacedReason.PayloadExceeded);
            Assert.DoesNotContain(candidate.Warnings, warning => warning.Code == "payload_near_limit");
        });

        var nearLimit = OptimizerTestData.Request(
            new CargoSpaceSpec(100, 100, 100, 100, 100, 1000),
            OptimizerTestData.Type(1, "Dense", 100, 100, 100, 900));
        var nearResult = Optimizer.Run(nearLimit, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(nearLimit, nearResult);
        Assert.Contains(Assert.Single(nearResult.Candidates).Warnings, warning => warning.Code == "payload_near_limit");
    }

    [Fact]
    public void NonStackableItemsStayOnFloorAndUprightItemsStayUpright()
    {
        var request = OptimizerTestData.Request(
            new CargoSpaceSpec(400, 200, 100, 100, 200, null),
            OptimizerTestData.Type(1, "Floor only", 100, 100, 100, quantity: 4, stackable: false),
            OptimizerTestData.Type(2, "TV", 50, 100, 20, upright: true, fragile: true, stackable: false));
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        var items = OptimizerAssertions.AssertResult(request, result);
        var floorOnly = items.Where(item => item.Label == "Floor only").Select(item => item.InstanceId).ToHashSet();
        foreach (var candidate in result.Candidates)
        {
            Assert.All(candidate.Placements.Where(value => floorOnly.Contains(value.InstanceId)), value => Assert.Equal(0, value.Y));
            Assert.All(candidate.Placements.Where(value => items.Single(item => item.InstanceId == value.InstanceId).Label == "TV"), value => Assert.InRange(value.Rotation, 0, 1));
        }
    }

    [Fact]
    public void OneHundredBoxesTileSingleFloorLayer()
    {
        var request = OptimizerTestData.Request(
            new CargoSpaceSpec(1000, 100, 1000, 100, 100, null),
            OptimizerTestData.Type(1, "Tile", 100, 100, 100, quantity: 100));
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        Assert.NotEmpty(result.Candidates);
        Assert.All(result.Candidates, candidate => Assert.Equal(100, candidate.Placements.Count));
    }

    [Fact]
    public void TinyBudgetAndCancellationAreBounded()
    {
        var request = HundredVariedItems();
        var tiny = Optimizer.Run(
            request,
            new OptimizerOptions(TimeSpan.FromMilliseconds(1)),
            null,
            CancellationToken.None);
        Assert.True(tiny.Failure == OptimizationFailure.TimeBudgetExceeded || tiny.Truncated);
        OptimizerAssertions.AssertResult(request, tiny);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            Optimizer.Run(request, OptimizerOptions.Default, null, cancellation.Token));
    }

    [Fact]
    public void ProgressIsBoundedOrderedAndCompletes()
    {
        var callbacks = new List<(OptimizationStage Stage, int Percent)>();
        var request = MixedRequest();
        var result = Optimizer.Run(
            request,
            OptimizerOptions.Default,
            (stage, percent) => callbacks.Add((stage, percent)),
            CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        Assert.InRange(callbacks.Count, 1, 20);
        Assert.Equal((OptimizationStage.Validating, 0), callbacks[0]);
        Assert.Equal((OptimizationStage.Completed, 100), callbacks[^1]);
        Assert.True(callbacks.Zip(callbacks.Skip(1)).All(pair => pair.First.Percent <= pair.Second.Percent));
    }

    [Fact]
    public void ScoresStayBoundedAndMatchWeightedTotal()
    {
        var request = MixedRequest();
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        foreach (var candidate in result.Candidates)
        {
            var score = candidate.Score;
            Assert.All(
                new[] { score.PlacedRatio, score.VolumeUtilization, score.PayloadUtilization, score.Balance, score.Stability, score.Accessibility, score.Compactness, score.Total },
                value => Assert.InRange(value, 0, 1));
            var expected = Math.Round(
                0.40 * score.PlacedRatio
                + 0.15 * score.VolumeUtilization
                + 0.05 * score.PayloadUtilization
                + 0.10 * score.Balance
                + 0.10 * score.Stability
                + 0.15 * score.Accessibility
                + 0.05 * score.Compactness,
                4);
            Assert.Equal(expected, score.Total);
        }

        Assert.True(result.Candidates.Zip(result.Candidates.Skip(1)).All(pair =>
            pair.First.Placements.Count > pair.Second.Placements.Count
            || pair.First.Placements.Count == pair.Second.Placements.Count
            && pair.First.Score.Total >= pair.Second.Score.Total));
    }

    [Fact]
    public void HundredVariedItemsCompleteWithinDefaultBudget()
    {
        var request = HundredVariedItems();
        var stopwatch = Stopwatch.StartNew();
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        stopwatch.Stop();
        OptimizerAssertions.AssertResult(request, result);
        output.WriteLine($"100-item optimizer elapsed: {stopwatch.ElapsedMilliseconds} ms; result elapsed: {result.Elapsed.TotalMilliseconds:0.###} ms");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.False(result.Truncated);
    }

    private static OptimizationRequest MixedRequest() => OptimizerTestData.Request(
        new CargoSpaceSpec(600, 400, 800, 600, 400, 100_000),
        OptimizerTestData.Type(1, "Large", 300, 200, 300, 10_000, quantity: 2, maxLoad: 30_000),
        OptimizerTestData.Type(2, "Small", 150, 100, 150, 4_000, quantity: 4, priority: UnloadPriority.NeedFirst),
        OptimizerTestData.Type(3, "Deep", 200, 200, 200, 6_000, quantity: 2, priority: UnloadPriority.NeedLast));

    private static OptimizationRequest HundredVariedItems()
    {
        var random = new Random(421);
        var types = Enumerable.Range(1, 100).Select(index => OptimizerTestData.Type(
            index,
            $"Item {index}",
            random.Next(40, 101),
            100,
            100,
            random.Next(500, 5001))).ToArray();
        return new OptimizationRequest(
            new CargoSpaceSpec(10_000, 100, 100, 100, 100, 1_000_000),
            types,
            17);
    }
}
