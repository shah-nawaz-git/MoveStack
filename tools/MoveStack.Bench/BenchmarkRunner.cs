using System.Globalization;
using System.Text.Json;
using MoveStack.Domain.Packing;

namespace MoveStack.Bench;

public sealed record BenchmarkRow(
    Scenario Scenario,
    int Instances,
    int Candidates,
    int BestPlaced,
    double BestVolumeUtilization,
    double? BestPayloadUtilization,
    double BestScore,
    double MedianMs,
    double MinMs,
    double MaxMs,
    bool Deterministic,
    bool Truncated,
    int DiscardedAttempts,
    IReadOnlyDictionary<UnplacedReason, int> UnplacedReasons);

/// <summary>
/// Runs each scenario once to warm the JIT, then <c>runs</c> timed passes. Reports the median of
/// the optimizer's own <see cref="OptimizationResult.Elapsed"/> and checks that every pass produced
/// byte-identical candidates (placements, order, scores) — the determinism promise, measured.
/// </summary>
public static class BenchmarkRunner
{
    private static readonly JsonSerializerOptions StableJson = new() { WriteIndented = false };

    public static BenchmarkRow Measure(Scenario scenario, int runs)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);

        var instances = InstanceExpansion.Expand(scenario.Request.ItemTypes).Count;
        _ = Optimizer.Run(scenario.Request, OptimizerOptions.Default, null, CancellationToken.None);

        var results = new List<OptimizationResult>(runs);
        for (var index = 0; index < runs; index++)
        {
            results.Add(Optimizer.Run(scenario.Request, OptimizerOptions.Default, null, CancellationToken.None));
        }

        var reference = results[0];
        if (reference.Failure is not null)
        {
            throw new InvalidOperationException(
                $"{scenario.Name}: optimizer failed with {reference.Failure} ({string.Join("; ", reference.InputErrors)}).");
        }

        var fingerprints = results.Select(Stable).Distinct(StringComparer.Ordinal).Count();
        var timings = results.Select(result => result.Elapsed.TotalMilliseconds).Order().ToArray();
        var best = reference.Candidates[0];
        var reasons = best.Unplaced
            .GroupBy(item => item.Reason)
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Count());

        return new BenchmarkRow(
            scenario,
            instances,
            reference.Candidates.Count,
            best.Placements.Count,
            best.Score.VolumeUtilization,
            scenario.Request.Space.MaxPayloadG is > 0 ? best.Score.PayloadUtilization : null,
            best.Score.Total,
            Median(timings),
            timings[0],
            timings[^1],
            fingerprints == 1,
            reference.Truncated,
            reference.DiscardedAttempts,
            reasons);
    }

    private static double Median(double[] sorted) =>
        sorted.Length % 2 == 1
            ? sorted[sorted.Length / 2]
            : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;

    private static string Stable(OptimizationResult result) =>
        JsonSerializer.Serialize(result with { Elapsed = TimeSpan.Zero }, StableJson);

    public static string FormatPercent(double ratio) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(ratio * 100, MidpointRounding.AwayFromZero):0} %");

    public static string FormatMs(double ms) =>
        ms < 10
            ? ms.ToString("0.0", CultureInfo.InvariantCulture)
            : Math.Round(ms, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
}
