namespace MoveStack.Domain.Packing;

public static class LoadingSequence
{
    public static SequenceResult Compute(
        IReadOnlyList<ItemInstance> items,
        IReadOnlyList<Placement> placements)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(placements);

        var itemById = items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        var placed = placements.Select(placement =>
        {
            var item = itemById[placement.InstanceId];
            var extents = Rotations.Apply(item.WidthMm, item.HeightMm, item.DepthMm, placement.Rotation);
            return new PlacedBox(placement, Box.From(placement, extents));
        }).ToArray();
        var nodes = placements.Select(placement => placement.InstanceId).ToArray();
        var edges = new HashSet<(string From, string To)>();
        var validation = LayoutValidator.Validate(
            new CargoSpaceSpec(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, null),
            items,
            placements);
        foreach (var entry in validation.Support)
        {
            foreach (var supporter in entry.Value.SupportedBy)
            {
                edges.Add((supporter, entry.Key));
            }
        }

        foreach (var behind in placed)
        {
            foreach (var ahead in placed)
            {
                if (!ReferenceEquals(behind, ahead)
                    && behind.Box.Z1 <= ahead.Box.Z0
                    && behind.Box.ProjectionsOverlapXY(ahead.Box))
                {
                    edges.Add((behind.Placement.InstanceId, ahead.Placement.InstanceId));
                }
            }
        }

        var coordinates = placed.ToDictionary(
            value => value.Placement.InstanceId,
            value => value.Placement,
            StringComparer.Ordinal);
        var comparer = Comparer<string>.Create((left, right) =>
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
            {
                return 0;
            }

            var leftPlacement = coordinates[left];
            var rightPlacement = coordinates[right];
            var comparison = leftPlacement.Z.CompareTo(rightPlacement.Z);
            if (comparison == 0)
            {
                comparison = leftPlacement.Y.CompareTo(rightPlacement.Y);
            }

            if (comparison == 0)
            {
                comparison = leftPlacement.X.CompareTo(rightPlacement.X);
            }

            return comparison == 0
                ? StringComparer.Ordinal.Compare(left, right)
                : comparison;
        });

        var order = TopologicalOrder(nodes, edges.ToArray(), comparer);
        if (order is not null)
        {
            return new SequenceResult(order, null);
        }

        var cycleIds = FindRemainingNodes(nodes, edges, comparer);
        return new SequenceResult(
            null,
            new PlacementIssue(
                PlacementIssueCode.SequenceCycle,
                null,
                null,
                $"Loading dependencies contain a cycle involving: {string.Join(", ", cycleIds)}."));
    }

    public static IReadOnlyList<string>? TopologicalOrder(
        IReadOnlyList<string> nodes,
        IReadOnlyList<(string From, string To)> edges,
        IComparer<string> tieBreak)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(tieBreak);
        var state = Sort(nodes, edges, tieBreak);
        return state.Order.Count == state.NodeCount ? state.Order : null;
    }

    private static string[] FindRemainingNodes(
        IReadOnlyList<string> nodes,
        IReadOnlyCollection<(string From, string To)> edges,
        IComparer<string> tieBreak)
    {
        var state = Sort(nodes, edges, tieBreak);
        return state.Remaining.OrderBy(node => node, tieBreak).ToArray();
    }

    private static SortState Sort(
        IReadOnlyList<string> nodes,
        IEnumerable<(string From, string To)> edges,
        IComparer<string> tieBreak)
    {
        var distinctNodes = nodes.Distinct(StringComparer.Ordinal).ToArray();
        var nodeSet = distinctNodes.ToHashSet(StringComparer.Ordinal);
        var indegree = distinctNodes.ToDictionary(node => node, _ => 0, StringComparer.Ordinal);
        var outgoing = distinctNodes.ToDictionary(
            node => node,
            _ => new List<string>(),
            StringComparer.Ordinal);
        var distinctEdges = new HashSet<(string From, string To)>();
        foreach (var edge in edges)
        {
            if (nodeSet.Contains(edge.From)
                && nodeSet.Contains(edge.To)
                && distinctEdges.Add(edge))
            {
                outgoing[edge.From].Add(edge.To);
                indegree[edge.To]++;
            }
        }

        var ready = new PriorityQueue<string, string>(tieBreak);
        foreach (var node in distinctNodes)
        {
            if (indegree[node] == 0)
            {
                ready.Enqueue(node, node);
            }
        }

        var order = new List<string>(distinctNodes.Length);
        while (ready.TryDequeue(out var node, out _))
        {
            order.Add(node);
            foreach (var target in outgoing[node])
            {
                indegree[target]--;
                if (indegree[target] == 0)
                {
                    ready.Enqueue(target, target);
                }
            }
        }

        // Support edges strictly rise to a contacting top face; behind edges strictly
        // advance in Z while overlapping in Y. Those geometric relations cannot close
        // a loop in a valid non-overlapping layout, but cycle detection remains defensive.
        var processed = order.ToHashSet(StringComparer.Ordinal);
        var remaining = distinctNodes.Where(node => !processed.Contains(node)).ToArray();
        return new SortState(order, remaining, distinctNodes.Length);
    }

    private sealed record PlacedBox(Placement Placement, Box Box);
    private sealed record SortState(List<string> Order, string[] Remaining, int NodeCount);
}
