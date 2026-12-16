namespace MoveStack.Application.Units;

public static class UnitConversion
{
    private const decimal MillimetresPerInch = 25.4m;
    private const decimal GramsPerPound = 453.59237m;

    public static int ToMillimetres(decimal value, LengthUnit unit)
    {
        var millimetres = unit switch
        {
            LengthUnit.mm => value,
            LengthUnit.cm => value * 10m,
            LengthUnit.m => value * 1000m,
            LengthUnit.@in or LengthUnit.FtIn => value * MillimetresPerInch,
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };

        return checked((int)decimal.Round(millimetres, 0, MidpointRounding.AwayFromZero));
    }

    public static int ToGrams(decimal value, MassUnit unit)
    {
        var grams = unit switch
        {
            MassUnit.g => value,
            MassUnit.kg => value * 1000m,
            MassUnit.lb => value * GramsPerPound,
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };

        return checked((int)decimal.Round(grams, 0, MidpointRounding.AwayFromZero));
    }

    public static decimal FromMillimetres(int millimetres, LengthUnit unit) => unit switch
    {
        LengthUnit.mm => millimetres,
        LengthUnit.cm => millimetres / 10m,
        LengthUnit.m => millimetres / 1000m,
        LengthUnit.@in or LengthUnit.FtIn => millimetres / MillimetresPerInch,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static bool TryParseLength(MeasurementDto measurement, out int millimetres)
    {
        millimetres = 0;
        var unitName = measurement.Unit == "ft_in" ? nameof(LengthUnit.FtIn) : measurement.Unit;
        if (!Enum.TryParse<LengthUnit>(unitName, false, out var unit))
        {
            return false;
        }

        try
        {
            millimetres = ToMillimetres(measurement.Value, unit);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    public static bool TryParseMass(MeasurementDto measurement, out int grams)
    {
        grams = 0;
        if (!Enum.TryParse<MassUnit>(measurement.Unit, false, out var unit))
        {
            return false;
        }

        try
        {
            grams = ToGrams(measurement.Value, unit);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
