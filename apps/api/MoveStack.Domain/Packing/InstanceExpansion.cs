namespace MoveStack.Domain.Packing;

public static class InstanceExpansion
{
    public static IReadOnlyList<ItemInstance> Expand(IReadOnlyList<ItemTypeSpec> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        long expandedCount = 0;
        foreach (var type in types)
        {
            expandedCount += type.Quantity;
            if (expandedCount > 100)
            {
                throw new ArgumentException("A project cannot contain more than 100 expanded item instances.", nameof(types));
            }
        }

        var count = Math.Max(0, (int)expandedCount);
        var result = new List<ItemInstance>(count);
        foreach (var type in types)
        {
            for (var index = 1; index <= type.Quantity; index++)
            {
                result.Add(new ItemInstance(
                    $"{type.Id:N}-{index:D3}",
                    type.Id,
                    type.Label,
                    type.WidthMm,
                    type.HeightMm,
                    type.DepthMm,
                    type.WeightG,
                    type.MustStayUpright,
                    type.Fragile,
                    type.CanHaveItemsOnTop,
                    type.MaxSupportedLoadG,
                    type.UnloadPriority));
            }
        }

        return result;
    }
}
