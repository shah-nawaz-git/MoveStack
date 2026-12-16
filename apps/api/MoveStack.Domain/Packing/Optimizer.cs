using System.Diagnostics;
using System.Globalization;
using MoveStack.Domain.Entities;

namespace MoveStack.Domain.Packing;

public static class Optimizer
{
    public const string AlgorithmVersion = "ep-v1";

    private static readonly string[] OrderingNames =
    [
        "volume-desc",
        "largest-face-desc",
        "longest-edge-desc",
        "weight-desc",
        "constraints-desc",
        "priority-then-volume"
    ];

    private static readonly string[] RuleNames = ["floor-first", "back-first"];

    public static OptimizationResult Run(
        OptimizationRequest request,
        OptimizerOptions options,
        ProgressCallback? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(request.Space);
        ArgumentNullException.ThrowIfNull(request.ItemTypes);

        var stopwatch = Stopwatch.StartNew();
        progress?.Invoke(OptimizationStage.Validating, 0);
        var fingerprint = Fingerprint.Compute(request, AlgorithmVersion);
        var errors = ValidateInput(request);
        if (errors.Count > 0)
        {
            stopwatch.Stop();
            progress?.Invoke(OptimizationStage.Completed, 100);
            return new OptimizationResult(
                [],
                OptimizationFailure.InvalidInput,
                AlgorithmVersion,
                fingerprint,
                stopwatch.Elapsed,
                0,
                false,
                errors,
                0);
        }

        var instances = InstanceExpansion.Expand(request.ItemTypes.OrderBy(item => item.Id).ToArray());
        var random = new Random(request.Seed);
        var candidates = new List<CandidatePlan>();
        var attemptsCompleted = 0;
        var discardedAttempts = 0;
        var truncated = false;
        var attemptLimit = Math.Min(12, Math.Max(0, options.MaxAttempts));
        for (var attemptIndex = 0; attemptIndex < attemptLimit; attemptIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (stopwatch.Elapsed >= options.TimeBudget)
            {
                truncated = attemptsCompleted > 0;
                break;
            }

            var percent = 5 + attemptIndex * 80 / Math.Max(1, options.MaxAttempts);
            progress?.Invoke(OptimizationStage.TryingLayouts, percent);
            var shuffled = instances.ToArray();
            Shuffle(shuffled, random);
            var orderingIndex = attemptIndex / 2;
            var ruleIndex = attemptIndex % 2;
            var ordered = ApplyOrdering(shuffled, orderingIndex);
            var attempt = RunAttempt(
                request.Space,
                ordered,
                attemptIndex,
                ruleIndex,
                options,
                stopwatch,
                cancellationToken);
            if (!attempt.Completed)
            {
                truncated = attemptsCompleted > 0;
                break;
            }

            attemptsCompleted++;
            if (attempt.Candidate is not null)
            {
                candidates.Add(attempt.Candidate);
            }
            else
            {
                discardedAttempts++;
            }
        }

        if (attemptsCompleted == 0 && stopwatch.Elapsed >= options.TimeBudget)
        {
            stopwatch.Stop();
            return new OptimizationResult(
                [],
                OptimizationFailure.TimeBudgetExceeded,
                AlgorithmVersion,
                fingerprint,
                stopwatch.Elapsed,
                0,
                false,
                [],
                discardedAttempts);
        }

        progress?.Invoke(OptimizationStage.Scoring, 90);
        var ranked = candidates
            .GroupBy(PlacementKey, StringComparer.Ordinal)
            .Select(group => group.OrderBy(candidate => candidate.AttemptIndex).First())
            .OrderByDescending(candidate => candidate.Placements.Count)
            .ThenByDescending(candidate => candidate.Score.Total)
            .ThenBy(candidate => candidate.Warnings.Count)
            .ThenBy(candidate => candidate.AttemptIndex)
            .Take(Math.Max(0, options.MaxCandidates))
            .ToArray();
        OptimizationFailure? failure = ranked.Length > 0
                                       && ranked[0].Placements.Count == 0
                                       && instances.Count > 0
            ? OptimizationFailure.NoFeasibleLayout
            : null;
        stopwatch.Stop();
        progress?.Invoke(OptimizationStage.Completed, 100);
        return new OptimizationResult(
            ranked,
            failure,
            AlgorithmVersion,
            fingerprint,
            stopwatch.Elapsed,
            attemptsCompleted,
            truncated,
            [],
            discardedAttempts);
    }

    private static AttemptResult RunAttempt(
        CargoSpaceSpec space,
        IReadOnlyList<ItemInstance> ordered,
        int attemptIndex,
        int ruleIndex,
        OptimizerOptions options,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        var placed = new List<PlacedItem>();
        var extremePoints = new List<Point> { new(0, 0, 0) };
        var unplaced = new List<UnplacedItem>();
        var carriedLoads = new Dictionary<string, long>(StringComparer.Ordinal);
        var supportBy = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var placedWeight = 0;
        foreach (var item in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (stopwatch.Elapsed >= options.TimeBudget)
            {
                return new AttemptResult(false, null);
            }

            var rotations = Rotations.Valid(item);
            if (!rotations.Any(rotation => FitsInterior(space, item, rotation)))
            {
                unplaced.Add(InteriorFailure(space, item, rotations));
                continue;
            }

            if (!rotations.Any(rotation => FitsDoor(space, item, rotation)))
            {
                unplaced.Add(DoorFailure(space, item, rotations));
                continue;
            }

            if (space.MaxPayloadG is { } payload && placedWeight + item.WeightG > payload)
            {
                unplaced.Add(PayloadFailure(item, placedWeight, payload));
                continue;
            }

            var failedSupport = false;
            var failedLoad = false;
            PlacedItem? selected = null;
            Dictionary<string, long>? selectedIncrements = null;
            foreach (var point in SortPoints(extremePoints, ruleIndex))
            {
                if (point.X >= space.WidthMm || point.Y >= space.HeightMm || point.Z >= space.DepthMm)
                {
                    continue;
                }

                foreach (var rotation in rotations)
                {
                    var extents = Rotations.Apply(
                        item.WidthMm,
                        item.HeightMm,
                        item.DepthMm,
                        rotation);
                    var placement = new Placement(item.InstanceId, point.X, point.Y, point.Z, rotation);
                    var box = Box.From(placement, extents);
                    if (!Inside(space, box)
                        || extents.X > space.DoorWidthMm
                        || extents.Y > space.DoorHeightMm
                        || placed.Any(value => value.Box.Intersects(box)))
                    {
                        continue;
                    }

                    if (!TrySupport(item, box, extents, placed, out var supporters))
                    {
                        failedSupport = true;
                        continue;
                    }

                    var increments = LoadIncrements(item.WeightG, supporters, supportBy);
                    if (!LoadsFit(increments, carriedLoads, placed))
                    {
                        failedLoad = true;
                        continue;
                    }

                    selected = new PlacedItem(item, placement, extents, box, supporters);
                    selectedIncrements = increments;
                    break;
                }

                if (selected is not null)
                {
                    break;
                }
            }

            if (selected is null)
            {
                var reason = failedLoad
                    ? UnplacedReason.SupportedLoadExceeded
                    : failedSupport
                        ? UnplacedReason.NoValidSupport
                        : UnplacedReason.NoFreeRegion;
                unplaced.Add(new UnplacedItem(
                    item.InstanceId,
                    item.Label,
                    reason,
                    reason switch
                    {
                        UnplacedReason.NoValidSupport => $"{item.Label} has no location with at least 70% valid support.",
                        UnplacedReason.SupportedLoadExceeded => $"{item.Label} would exceed the supported-load limit below it.",
                        _ => $"{item.Label} has no free region in the cargo space."
                    }));
                continue;
            }

            placed.Add(selected);
            placedWeight += item.WeightG;
            carriedLoads[item.InstanceId] = 0;
            supportBy[item.InstanceId] = selected.Supporters;
            foreach (var increment in selectedIncrements!)
            {
                carriedLoads[increment.Key] += increment.Value;
            }

            extremePoints = UpdateExtremePoints(
                extremePoints,
                selected,
                placed,
                space,
                ruleIndex,
                options.MaxExtremePoints);
        }

        var placements = placed.Select(value => value.Placement).ToArray();
        var allItems = ordered.OrderBy(item => item.InstanceId, StringComparer.Ordinal).ToArray();
        var validation = LayoutValidator.Validate(space, allItems, placements);
        if (!validation.IsValid)
        {
            return new AttemptResult(true, null);
        }

        var sequence = LoadingSequence.Compute(allItems, placements);
        if (sequence.Order is null || sequence.Cycle is not null)
        {
            return new AttemptResult(true, null);
        }

        var evaluation = PlanEvaluation.Evaluate(space, allItems, placements, unplaced, validation.Support);
        var candidate = new CandidatePlan(
            attemptIndex,
            $"{OrderingNames[attemptIndex / 2]}/{RuleNames[ruleIndex]}",
            placements,
            sequence.Order,
            unplaced,
            evaluation.Warnings,
            evaluation.Score,
            evaluation.Summary,
            validation.TotalWeightG,
            validation.UsedVolumeMm3,
            validation.Support);
        return new AttemptResult(true, candidate);
    }

    private static List<string> ValidateInput(OptimizationRequest request)
    {
        var errors = new List<string>();
        var space = request.Space;
        if (request.ItemTypes.Count == 0)
        {
            errors.Add("At least one item type is required.");
        }

        if (space.WidthMm <= 0 || space.HeightMm <= 0 || space.DepthMm <= 0
            || space.DoorWidthMm <= 0 || space.DoorHeightMm <= 0)
        {
            errors.Add("Cargo-space and door dimensions must be positive.");
        }

        if (space.DoorWidthMm > space.WidthMm || space.DoorHeightMm > space.HeightMm)
        {
            errors.Add("Door dimensions must not exceed the cargo-space interior.");
        }

        if (space.MaxPayloadG is <= 0)
        {
            errors.Add("Maximum payload must be positive when supplied.");
        }

        long totalInstances = 0;
        foreach (var item in request.ItemTypes)
        {
            if (item.WidthMm <= 0 || item.HeightMm <= 0 || item.DepthMm <= 0
                || item.WeightG <= 0 || item.Quantity <= 0)
            {
                errors.Add($"{item.Label}: dimensions, weight, and quantity must be positive.");
            }

            if (item.WidthMm > 30_000 || item.HeightMm > 30_000 || item.DepthMm > 30_000)
            {
                errors.Add($"{item.Label}: dimensions must not exceed 30000 mm.");
            }

            if (item.MaxSupportedLoadG is <= 0)
            {
                errors.Add($"{item.Label}: supported-load limit must be positive when supplied.");
            }

            totalInstances += item.Quantity;
        }

        if (totalInstances > 100)
        {
            errors.Add("Expanded item instances must not exceed 100.");
        }

        return errors;
    }

    private static ItemInstance[] ApplyOrdering(ItemInstance[] shuffled, int orderingIndex) =>
        orderingIndex switch
        {
            0 => shuffled.OrderByDescending(Volume).ToArray(),
            1 => shuffled.OrderByDescending(LargestFace).ToArray(),
            2 => shuffled.OrderByDescending(LongestEdge).ToArray(),
            3 => shuffled.OrderByDescending(item => item.WeightG).ToArray(),
            4 => shuffled
                .OrderByDescending(ConstraintCount)
                .ThenByDescending(Volume)
                .ToArray(),
            5 => shuffled
                .OrderBy(PriorityOrder)
                .ThenByDescending(Volume)
                .ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(orderingIndex))
        };

    private static void Shuffle(ItemInstance[] values, Random random)
    {
        for (var index = values.Length - 1; index > 0; index--)
        {
            var other = random.Next(index + 1);
            (values[index], values[other]) = (values[other], values[index]);
        }
    }

    private static long Volume(ItemInstance item) =>
        (long)item.WidthMm * item.HeightMm * item.DepthMm;

    private static long LargestFace(ItemInstance item) => Math.Max(
        (long)item.WidthMm * item.HeightMm,
        Math.Max((long)item.WidthMm * item.DepthMm, (long)item.HeightMm * item.DepthMm));

    private static int LongestEdge(ItemInstance item) =>
        Math.Max(item.WidthMm, Math.Max(item.HeightMm, item.DepthMm));

    private static int ConstraintCount(ItemInstance item) =>
        (item.MustStayUpright ? 1 : 0)
        + (item.Fragile ? 1 : 0)
        + (!item.CanHaveItemsOnTop ? 1 : 0)
        + (item.MaxSupportedLoadG is not null ? 1 : 0);

    private static int PriorityOrder(ItemInstance item) => item.UnloadPriority switch
    {
        UnloadPriority.NeedLast => 0,
        UnloadPriority.Normal => 1,
        UnloadPriority.NeedFirst => 2,
        _ => 1
    };

    private static IEnumerable<Point> SortPoints(IEnumerable<Point> points, int ruleIndex) => ruleIndex == 0
        ? points.OrderBy(point => point.Y).ThenBy(point => point.Z).ThenBy(point => point.X)
        : points.OrderBy(point => point.Z).ThenBy(point => point.Y).ThenBy(point => point.X);

    private static bool TrySupport(
        ItemInstance item,
        Box box,
        Extents extents,
        IReadOnlyList<PlacedItem> placed,
        out IReadOnlyList<string> supporters)
    {
        if (box.Y0 == 0)
        {
            supporters = [];
            return true;
        }

        var candidates = placed
            .Where(value => value.Box.Y1 == box.Y0 && value.Box.OverlapAreaXZ(box) > 0)
            .ToArray();
        if (candidates.Any(value => !value.Item.CanHaveItemsOnTop || value.Item.Fragile))
        {
            supporters = [];
            return false;
        }

        var area = candidates.Sum(value => value.Box.OverlapAreaXZ(box));
        var footprint = (long)extents.X * extents.Z;
        var ratio = footprint == 0 ? 0 : 100 * area / footprint;
        supporters = candidates
            .Select(value => value.Item.InstanceId)
            .Order(StringComparer.Ordinal)
            .ToArray();
        return ratio >= LayoutValidator.MinSupportRatioPercent;
    }

    private static Dictionary<string, long> LoadIncrements(
        int weight,
        IReadOnlyList<string> directSupporters,
        Dictionary<string, IReadOnlyList<string>> supportBy)
    {
        var increments = new Dictionary<string, long>(StringComparer.Ordinal);
        var pending = new Queue<(string InstanceId, long Load)>();
        foreach (var supporter in directSupporters)
        {
            pending.Enqueue((supporter, weight));
        }

        while (pending.TryDequeue(out var current))
        {
            increments.TryGetValue(current.InstanceId, out var existing);
            increments[current.InstanceId] = existing + current.Load;
            if (supportBy.TryGetValue(current.InstanceId, out var ancestors))
            {
                foreach (var ancestor in ancestors)
                {
                    pending.Enqueue((ancestor, current.Load));
                }
            }
        }

        return increments;
    }

    private static bool LoadsFit(
        IReadOnlyDictionary<string, long> increments,
        Dictionary<string, long> carriedLoads,
        IReadOnlyList<PlacedItem> placed)
    {
        var itemById = placed.ToDictionary(value => value.Item.InstanceId, StringComparer.Ordinal);
        foreach (var increment in increments)
        {
            var item = itemById[increment.Key].Item;
            if (item.MaxSupportedLoadG is { } maximum
                && carriedLoads[increment.Key] + increment.Value > maximum)
            {
                return false;
            }
        }

        return true;
    }

    private static List<Point> UpdateExtremePoints(
        IReadOnlyList<Point> existing,
        PlacedItem added,
        IReadOnlyList<PlacedItem> placed,
        CargoSpaceSpec space,
        int ruleIndex,
        int maximum)
    {
        var xPoint = new Point(added.Box.X1, added.Box.Y0, added.Box.Z0);
        var yPoint = new Point(added.Box.X0, added.Box.Y1, added.Box.Z0);
        var zPoint = new Point(added.Box.X0, added.Box.Y0, added.Box.Z1);
        var points = new List<Point>(existing.Count + 9);
        points.AddRange(existing);
        points.Add(xPoint);
        points.Add(yPoint);
        points.Add(zPoint);
        points.Add(ProjectY(xPoint, placed));
        points.Add(ProjectZ(xPoint, placed));
        points.Add(ProjectX(yPoint, placed));
        points.Add(ProjectZ(yPoint, placed));
        points.Add(ProjectX(zPoint, placed));
        points.Add(ProjectY(zPoint, placed));
        return SortPoints(
                points
                    .Distinct()
                    .Where(point => point.X >= 0 && point.Y >= 0 && point.Z >= 0)
                    .Where(point => point.X < space.WidthMm
                                    && point.Y < space.HeightMm
                                    && point.Z < space.DepthMm)
                    .Where(point => !placed.Any(value => StrictlyInside(point, value.Box))),
                ruleIndex)
            .Take(Math.Max(0, maximum))
            .ToList();
    }

    private static Point ProjectY(Point point, IReadOnlyList<PlacedItem> placed)
    {
        var y = placed
            .Where(value => value.Box.Y1 <= point.Y
                            && Contains(point.X, value.Box.X0, value.Box.X1)
                            && Contains(point.Z, value.Box.Z0, value.Box.Z1))
            .Select(value => value.Box.Y1)
            .DefaultIfEmpty(0)
            .Max();
        return point with { Y = y };
    }

    private static Point ProjectX(Point point, IReadOnlyList<PlacedItem> placed)
    {
        var x = placed
            .Where(value => value.Box.X1 <= point.X
                            && Contains(point.Y, value.Box.Y0, value.Box.Y1)
                            && Contains(point.Z, value.Box.Z0, value.Box.Z1))
            .Select(value => value.Box.X1)
            .DefaultIfEmpty(0)
            .Max();
        return point with { X = x };
    }

    private static Point ProjectZ(Point point, IReadOnlyList<PlacedItem> placed)
    {
        var z = placed
            .Where(value => value.Box.Z1 <= point.Z
                            && Contains(point.X, value.Box.X0, value.Box.X1)
                            && Contains(point.Y, value.Box.Y0, value.Box.Y1))
            .Select(value => value.Box.Z1)
            .DefaultIfEmpty(0)
            .Max();
        return point with { Z = z };
    }

    private static bool Contains(int coordinate, int minimum, int maximum) =>
        coordinate >= minimum && coordinate < maximum;

    private static bool StrictlyInside(Point point, Box box) =>
        point.X > box.X0 && point.X < box.X1
        && point.Y > box.Y0 && point.Y < box.Y1
        && point.Z > box.Z0 && point.Z < box.Z1;

    private static bool FitsInterior(CargoSpaceSpec space, ItemInstance item, int rotation)
    {
        var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation);
        return extents.X <= space.WidthMm
               && extents.Y <= space.HeightMm
               && extents.Z <= space.DepthMm;
    }

    private static bool FitsDoor(CargoSpaceSpec space, ItemInstance item, int rotation)
    {
        var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation);
        return extents.X <= space.DoorWidthMm && extents.Y <= space.DoorHeightMm;
    }

    private static bool Inside(CargoSpaceSpec space, Box box) =>
        box.X0 >= 0 && box.Y0 >= 0 && box.Z0 >= 0
        && box.X1 <= space.WidthMm
        && box.Y1 <= space.HeightMm
        && box.Z1 <= space.DepthMm;

    private static UnplacedItem InteriorFailure(
        CargoSpaceSpec space,
        ItemInstance item,
        IReadOnlyList<int> rotations)
    {
        var extents = rotations.Select(rotation =>
                Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation))
            .OrderBy(value => Overflow(value, space))
            .First();
        string message;
        if (extents.Y > space.HeightMm)
        {
            message = $"{item.Label} is {extents.Y} mm tall but the space is {space.HeightMm} mm high.";
        }
        else if (extents.X > space.WidthMm)
        {
            message = $"{item.Label} is {extents.X} mm wide but the space is {space.WidthMm} mm wide.";
        }
        else
        {
            message = $"{item.Label} is {extents.Z} mm deep but the space is {space.DepthMm} mm deep.";
        }

        return new UnplacedItem(item.InstanceId, item.Label, UnplacedReason.ExceedsInterior, message);
    }

    private static long Overflow(Extents extents, CargoSpaceSpec space) =>
        Math.Max(0, extents.X - space.WidthMm)
        + Math.Max(0, extents.Y - space.HeightMm)
        + Math.Max(0, extents.Z - space.DepthMm);

    private static UnplacedItem DoorFailure(
        CargoSpaceSpec space,
        ItemInstance item,
        IReadOnlyList<int> rotations)
    {
        var extents = rotations.Select(rotation =>
                Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation))
            .OrderBy(value => Math.Max(0, value.X - space.DoorWidthMm)
                              + Math.Max(0, value.Y - space.DoorHeightMm))
            .First();
        var message = extents.Y > space.DoorHeightMm
            ? $"{item.Label} is {extents.Y} mm tall but the door is {space.DoorHeightMm} mm high."
            : $"{item.Label} is {extents.X} mm wide but the door is {space.DoorWidthMm} mm wide.";
        return new UnplacedItem(item.InstanceId, item.Label, UnplacedReason.ExceedsDoor, message);
    }

    private static UnplacedItem PayloadFailure(ItemInstance item, int placedWeight, int maximum)
    {
        var resulting = (placedWeight + item.WeightG) / 1000d;
        var allowed = maximum / 1000d;
        var message = string.Create(
            CultureInfo.InvariantCulture,
            $"{item.Label} would take the load to {resulting:0.###} kg of the {allowed:0.###} kg payload.");
        return new UnplacedItem(item.InstanceId, item.Label, UnplacedReason.PayloadExceeded, message);
    }

    private static string PlacementKey(CandidatePlan candidate) => string.Join(
        ';',
        candidate.Placements
            .OrderBy(placement => placement.InstanceId, StringComparer.Ordinal)
            .ThenBy(placement => placement.X)
            .ThenBy(placement => placement.Y)
            .ThenBy(placement => placement.Z)
            .ThenBy(placement => placement.Rotation)
            .Select(placement => string.Create(
                CultureInfo.InvariantCulture,
                $"{placement.InstanceId}:{placement.X},{placement.Y},{placement.Z},{placement.Rotation}")));

    private readonly record struct Point(int X, int Y, int Z);

    private sealed record PlacedItem(
        ItemInstance Item,
        Placement Placement,
        Extents Extents,
        Box Box,
        IReadOnlyList<string> Supporters);

    private sealed record AttemptResult(bool Completed, CandidatePlan? Candidate);
}
