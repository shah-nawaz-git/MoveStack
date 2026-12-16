namespace MoveStack.Domain.Packing;

public static class Rotations
{
    public static Extents Apply(int width, int height, int depth, int rotation) => rotation switch
    {
        0 => new Extents(width, height, depth),
        1 => new Extents(depth, height, width),
        2 => new Extents(width, depth, height),
        3 => new Extents(height, depth, width),
        4 => new Extents(depth, width, height),
        5 => new Extents(height, width, depth),
        _ => throw new ArgumentOutOfRangeException(nameof(rotation), rotation, "Rotation must be between 0 and 5.")
    };

    public static IReadOnlyList<int> Valid(ItemInstance item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var rotations = item.MustStayUpright ? 2 : 6;
        var uniqueExtents = new HashSet<Extents>();
        var result = new List<int>(rotations);
        for (var rotation = 0; rotation < rotations; rotation++)
        {
            if (uniqueExtents.Add(Apply(item.WidthMm, item.HeightMm, item.DepthMm, rotation)))
            {
                result.Add(rotation);
            }
        }

        return result;
    }
}
