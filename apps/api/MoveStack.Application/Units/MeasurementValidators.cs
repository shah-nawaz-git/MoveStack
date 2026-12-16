using FluentValidation;

namespace MoveStack.Application.Units;

public sealed class LengthMeasurementValidator : AbstractValidator<MeasurementDto>
{
    public LengthMeasurementValidator(int minimumMillimetres, int maximumMillimetres)
    {
        RuleFor(measurement => measurement)
            .Must(measurement => UnitConversion.TryParseLength(measurement, out var value)
                                 && value >= minimumMillimetres
                                 && value <= maximumMillimetres)
            .WithMessage($"Length must be between {minimumMillimetres} and {maximumMillimetres} millimetres.");
    }
}

public sealed class MassMeasurementValidator : AbstractValidator<MeasurementDto>
{
    public MassMeasurementValidator(int minimumGrams, int maximumGrams)
    {
        RuleFor(measurement => measurement)
            .Must(measurement => UnitConversion.TryParseMass(measurement, out var value)
                                 && value >= minimumGrams
                                 && value <= maximumGrams)
            .WithMessage($"Mass must be between {minimumGrams} and {maximumGrams} grams.");
    }
}
