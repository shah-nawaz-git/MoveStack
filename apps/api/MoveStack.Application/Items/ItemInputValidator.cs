using FluentValidation;
using MoveStack.Application.Units;

namespace MoveStack.Application.Items;

public sealed class ItemInputValidator : AbstractValidator<ItemInput>
{
    public ItemInputValidator()
    {
        RuleFor(item => item.Label).NotEmpty().MaximumLength(80);
        RuleFor(item => item.Color).Matches("^#[0-9a-f]{6}$");
        RuleFor(item => item.Width).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Height).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Depth).SetValidator(new LengthMeasurementValidator(10, 10_000));
        RuleFor(item => item.Weight).SetValidator(new MassMeasurementValidator(1, 2_000_000));
        RuleFor(item => item.Quantity).InclusiveBetween(1, 100);
        RuleFor(item => item.Notes).MaximumLength(500);
        RuleFor(item => item.MaxSupportedLoad!)
            .SetValidator(new MassMeasurementValidator(1, 2_000_000))
            .When(item => item.MaxSupportedLoad is not null);
    }
}
