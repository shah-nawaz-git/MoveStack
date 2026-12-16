namespace MoveStack.Domain.Packing;

public readonly record struct Box(int X0, int Y0, int Z0, int X1, int Y1, int Z1)
{
    public static Box From(Placement placement, Extents extents) => new(
        placement.X,
        placement.Y,
        placement.Z,
        placement.X + extents.X,
        placement.Y + extents.Y,
        placement.Z + extents.Z);

    public bool Intersects(in Box other) =>
        X0 < other.X1 && X1 > other.X0
        && Y0 < other.Y1 && Y1 > other.Y0
        && Z0 < other.Z1 && Z1 > other.Z0;

    public long OverlapAreaXZ(in Box other)
    {
        var overlapX = Math.Max(0, Math.Min(X1, other.X1) - Math.Max(X0, other.X0));
        var overlapZ = Math.Max(0, Math.Min(Z1, other.Z1) - Math.Max(Z0, other.Z0));
        return (long)overlapX * overlapZ;
    }

    public bool ProjectionsOverlapXY(in Box other) =>
        X0 < other.X1 && X1 > other.X0
        && Y0 < other.Y1 && Y1 > other.Y0;
}
