using MoveStack.Domain.Packing;
using Xunit;
using Xunit.Abstractions;

namespace MoveStack.Domain.Tests;

public sealed class OptimizerExampleTests(ITestOutputHelper output)
{
    [Fact]
    public void StudioMovePlacesAllNineteenWithDistinctCandidates()
    {
        var request = OptimizerTestData.LoadExample("studio-move.json");
        var instances = InstanceExpansion.Expand(request.ItemTypes.OrderBy(item => item.Id).ToArray());
        Assert.Equal(19, instances.Count);

        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        WriteResult("Demo A", result);
        Assert.Null(result.Failure);
        Assert.InRange(result.Candidates.Count, 2, 5);
        Assert.All(result.Candidates, candidate => Assert.Equal(19, candidate.Placements.Count));
        Assert.All(result.Candidates, candidate => Assert.StartsWith("Fits every item", candidate.Summary, StringComparison.Ordinal));
    }

    [Fact]
    public void ImpossibleExampleReportsInteriorAndPayloadReasons()
    {
        var request = OptimizerTestData.LoadExample("impossible-item.json");
        var result = Optimizer.Run(request, OptimizerOptions.Default, null, CancellationToken.None);
        OptimizerAssertions.AssertResult(request, result);
        WriteResult("Demo B", result);
        Assert.Null(result.Failure);
        Assert.NotEmpty(result.Candidates);
        var top = result.Candidates[0];
        Assert.Contains(top.Unplaced, item =>
            item.Label == "Wardrobe" && item.Reason == UnplacedReason.ExceedsInterior);
        Assert.Contains(top.Unplaced, item => item.Reason == UnplacedReason.PayloadExceeded);
        Assert.True(top.PlacedWeightG <= request.Space.MaxPayloadG);
        Assert.All(result.Candidates, candidate => Assert.StartsWith("Leaves", candidate.Summary, StringComparison.Ordinal));
        Assert.All(result.Candidates, candidate => Assert.True(candidate.PlacedWeightG <= request.Space.MaxPayloadG));
        Assert.Equal(result.Candidates.OrderByDescending(candidate => candidate.Placements.Count).Select(candidate => candidate.AttemptIndex), result.Candidates.Select(candidate => candidate.AttemptIndex));
    }

    private void WriteResult(string name, OptimizationResult result)
    {
        output.WriteLine($"{name}: {result.Candidates.Count} candidates, {result.Elapsed.TotalMilliseconds:0.###} ms");
        foreach (var candidate in result.Candidates)
        {
            output.WriteLine(
                $"  #{candidate.AttemptIndex} {candidate.StrategyName}: {candidate.Placements.Count} placed, score {candidate.Score.Total:0.0000}; {candidate.Summary}");
            output.WriteLine(
                $"    unplaced: {string.Join(", ", candidate.Unplaced.Select(item => $"{item.Label}={item.Reason}"))}");
            output.WriteLine(
                $"    warnings: {string.Join(", ", candidate.Warnings.Select(warning => warning.Code))}");
        }
    }
}
