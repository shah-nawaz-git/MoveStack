using FluentValidation;

namespace MoveStack.Application.Units;

public sealed record ItemTypeInput(
    string Label,
    string Color,
    MeasurementDto Width,
    MeasurementDto Height,
    MeasurementDto Depth,
    MeasurementDto Weight,
    int Quantity);

public sealed class ItemTypeInputValidator : AbstractValidator<ItemTypeInput>
{
    public ItemTypeInputValidator()
    {
        RuleFor(item => item.Label).NotEmpty().MaximumLength(80);
        RuleFor(item => item.Color).Matches("^#[0-9a-f]{6}$");
        RuleFor(item => item.Width).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Height).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Depth).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Weight).SetValidator(new MassMeasurementValidator(1, 2_000_000));
        RuleFor(item => item.Quantity).InclusiveBetween(1, 100);
    }
}
