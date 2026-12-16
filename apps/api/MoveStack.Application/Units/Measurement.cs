namespace MoveStack.Application.Units;

public enum LengthUnit
{
    mm,
    cm,
    m,
    @in,
    FtIn
}

public enum MassUnit
{
    g,
    kg,
    lb
}

public sealed record MeasurementDto(decimal Value, string Unit);
