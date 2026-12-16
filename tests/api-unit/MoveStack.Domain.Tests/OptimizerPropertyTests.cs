using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Domain.Tests;

public sealed class OptimizerPropertyTests
{
    [Property(MaxTest = 20)]
    public bool RandomValidInputsProduceIndependentValidCandidates(PositiveInt rawCount, int rawSeed)
    {
        var count = 1 + rawCount.Get % 40;
        var seed = rawSeed == int.MinValue ? 0 : Math.Abs(rawSeed);
        var random = new Random(seed);
        var types = Enumerable.Range(1, count).Select(index => OptimizerTestData.Type(
            index,
            $"Random {index}",
            random.Next(20, 201),
            random.Next(20, 201),
            random.Next(20, 201),
            random.Next(100, 10_001),
            upright: random.Next(4) == 0,
            fragile: random.Next(8) == 0,
            stackable: random.Next(5) != 0,
            maxLoad: random.Next(4) == 0 ? random.Next(10_000, 100_001) : null,
            priority: (UnloadPriority)random.Next(3))).ToArray();
        var request = new OptimizationRequest(
            new CargoSpaceSpec(1000, 1000, 1000, 1000, 1000, null),
            types,
            seed);
        var options = new OptimizerOptions(TimeSpan.FromSeconds(2), 3, 2000, 4);
        var first = Optimizer.Run(request, options, null, CancellationToken.None);
        var second = Optimizer.Run(request, options, null, CancellationToken.None);
        var instances = OptimizerAssertions.AssertResult(request, first);
        OptimizerAssertions.AssertResult(request, second);
        foreach (var candidate in first.Candidates)
        {
            if (candidate.Placements.Count + candidate.Unplaced.Count != instances.Count)
            {
                return false;
            }
        }

        var firstStable = JsonSerializer.Serialize(first with { Elapsed = TimeSpan.Zero });
        var secondStable = JsonSerializer.Serialize(second with { Elapsed = TimeSpan.Zero });
        return first.Fingerprint == second.Fingerprint && firstStable == secondStable;
    }
}
