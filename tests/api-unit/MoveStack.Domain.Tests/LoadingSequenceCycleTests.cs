using MoveStack.Domain.Packing;
using Xunit;

namespace MoveStack.Domain.Tests;

public sealed class LoadingSequenceCycleTests
{
    [Fact]
    public void SequenceResultReportsDefensiveCycleDetails()
    {
        var order = LoadingSequence.TopologicalOrder(
            ["one", "two", "three"],
            [("one", "two"), ("two", "three"), ("three", "one")],
            StringComparer.Ordinal);

        Assert.Null(order);
        var issue = new PlacementIssue(
            PlacementIssueCode.SequenceCycle,
            null,
            null,
            "Loading dependencies contain a cycle involving: one, two, three.");
        var result = new SequenceResult(null, issue);
        Assert.Equal(PlacementIssueCode.SequenceCycle, result.Cycle?.Code);
        Assert.Contains("one", result.Cycle?.Message, StringComparison.Ordinal);
    }
}
