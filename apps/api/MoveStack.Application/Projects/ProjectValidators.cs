using FluentValidation;
using MoveStack.Application.Units;

namespace MoveStack.Application.Projects;

public sealed class CargoSpaceInputValidator : AbstractValidator<CargoSpaceInput>
{
    public CargoSpaceInputValidator()
    {
        RuleFor(cargo => cargo.Name).NotEmpty().MaximumLength(120);
        RuleFor(cargo => cargo.PresetId).MaximumLength(80);
        RuleFor(cargo => cargo.Width).SetValidator(new LengthMeasurementValidator(100, 30_000));
        RuleFor(cargo => cargo.Height).SetValidator(new LengthMeasurementValidator(100, 30_000));
        RuleFor(cargo => cargo.Depth).SetValidator(new LengthMeasurementValidator(100, 30_000));
        RuleFor(cargo => cargo.MaxPayload!)
            .SetValidator(new MassMeasurementValidator(1_000, 100_000_000))
            .When(cargo => cargo.MaxPayload is not null);
        RuleFor(cargo => cargo.DoorWidth!)
            .SetValidator(new LengthMeasurementValidator(100, 30_000))
            .When(cargo => cargo.DoorWidth is not null);
        RuleFor(cargo => cargo.DoorHeight!)
            .SetValidator(new LengthMeasurementValidator(100, 30_000))
            .When(cargo => cargo.DoorHeight is not null);
        RuleFor(cargo => cargo).Custom((cargo, context) =>
        {
            if (!UnitConversion.TryParseLength(cargo.Width, out var width)
                || !UnitConversion.TryParseLength(cargo.Height, out var height))
            {
                return;
            }

            if (cargo.DoorWidth is not null
                && UnitConversion.TryParseLength(cargo.DoorWidth, out var doorWidth)
                && doorWidth > width)
            {
                context.AddFailure(nameof(cargo.DoorWidth), "Door width must not exceed the interior width.");
            }

            if (cargo.DoorHeight is not null
                && UnitConversion.TryParseLength(cargo.DoorHeight, out var doorHeight)
                && doorHeight > height)
            {
                context.AddFailure(nameof(cargo.DoorHeight), "Door height must not exceed the interior height.");
            }
        });
    }
}

public sealed class CreateProjectRequestValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectRequestValidator()
    {
        RuleFor(project => project.Name).NotEmpty().MaximumLength(120);
        RuleFor(project => project.Note).MaximumLength(500);
        RuleFor(project => project.CargoSpace).SetValidator(new CargoSpaceInputValidator());
    }
}

public sealed class UpdateProjectRequestValidator : AbstractValidator<UpdateProjectRequest>
{
    public UpdateProjectRequestValidator()
    {
        RuleFor(project => project.ExpectedVersion).GreaterThanOrEqualTo(1);
        RuleFor(project => project.Name).NotEmpty().MaximumLength(120).When(project => project.Name is not null);
        RuleFor(project => project.Note).MaximumLength(500);
    }
}

public sealed class UpdateCargoSpaceRequestValidator : AbstractValidator<UpdateCargoSpaceRequest>
{
    public UpdateCargoSpaceRequestValidator()
    {
        RuleFor(project => project.ExpectedVersion).GreaterThanOrEqualTo(1);
        RuleFor(project => new CargoSpaceInput(
                project.Name,
                project.PresetId,
                project.Width,
                project.Height,
                project.Depth,
                project.MaxPayload,
                project.DoorWidth,
                project.DoorHeight))
            .SetValidator(new CargoSpaceInputValidator());
    }
}

public sealed class ProjectPageValidator : AbstractValidator<(int Page, int PageSize)>
{
    public ProjectPageValidator()
    {
        RuleFor(request => request.Page).GreaterThanOrEqualTo(1);
        RuleFor(request => request.PageSize).InclusiveBetween(1, 50);
    }
}
