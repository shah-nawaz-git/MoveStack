using System.Globalization;
using FluentValidation.TestHelper;
using FsCheck;
using FsCheck.Xunit;
using MoveStack.Application.Projects;
using MoveStack.Application.Units;
using MoveStack.Domain.Entities;
using Xunit;

namespace MoveStack.Application.Tests;

public sealed class UnitConversionTests
{
    [Theory]
    [InlineData("1", LengthUnit.@in, 25)]
    [InlineData("2.5", LengthUnit.mm, 3)]
    [InlineData("12", LengthUnit.@in, 305)]
    [InlineData("74", LengthUnit.FtIn, 1880)]
    public void LengthConversionUsesAwayFromZeroRounding(string value, LengthUnit unit, int expected)
    {
        Assert.Equal(expected, UnitConversion.ToMillimetres(decimal.Parse(value, CultureInfo.InvariantCulture), unit));
    }

    [Theory]
    [InlineData("1", MassUnit.lb, 454)]
    [InlineData("1", MassUnit.kg, 1000)]
    public void MassConversionUsesExactConstants(string value, MassUnit unit, int expected)
    {
        Assert.Equal(expected, UnitConversion.ToGrams(decimal.Parse(value, CultureInfo.InvariantCulture), unit));
    }

    [Property(MaxTest = 100)]
    public bool MillimetreDisplayRoundTripIsExact(PositiveInt input, LengthUnit unit)
    {
        var millimetres = 10 + input.Get % 9_991;
        return UnitConversion.ToMillimetres(UnitConversion.FromMillimetres(millimetres, unit), unit) == millimetres;
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(9, false)]
    [InlineData(10_000, true)]
    [InlineData(10_001, false)]
    public void ItemDimensionLimitsAreInclusive(int value, bool expectedValid)
    {
        var validator = new LengthMeasurementValidator(10, 10_000);
        Assert.Equal(expectedValid, validator.Validate(new MeasurementDto(value, "mm")).IsValid);
    }

    [Fact]
    public void MeasurementValidatorRejectsUnknownNegativeZeroAndHugeValues()
    {
        var validator = new LengthMeasurementValidator(10, 10_000);
        Assert.False(validator.Validate(new MeasurementDto(10, "yards")).IsValid);
        Assert.False(validator.Validate(new MeasurementDto(-1, "mm")).IsValid);
        Assert.False(validator.Validate(new MeasurementDto(0, "mm")).IsValid);
        Assert.False(validator.Validate(new MeasurementDto(decimal.MaxValue, "m")).IsValid);
    }

    [Fact]
    public void CargoValidatorEnforcesLimitsAndDoorSize()
    {
        var validator = new CargoSpaceInputValidator();
        var valid = Cargo(100, 30_000, 1_000, 100, 100);
        Assert.True(validator.Validate(valid).IsValid);
        Assert.False(validator.Validate(Cargo(99, 1_000, 1_000, 100, 100)).IsValid);
        Assert.False(validator.Validate(Cargo(30_001, 1_000, 1_000, 100, 100)).IsValid);
        Assert.False(validator.Validate(Cargo(1_000, 1_000, 1_000, 1_001, 100)).IsValid);
    }

    [Fact]
    public void ItemValidatorEnforcesLabelAndColor()
    {
        var validator = new ItemTypeInputValidator();
        var input = new ItemTypeInput(
            new string('a', 81),
            "#ABCDEF",
            new MeasurementDto(10, "mm"),
            new MeasurementDto(10, "mm"),
            new MeasurementDto(10, "mm"),
            new MeasurementDto(1, "g"),
            1);
        var result = validator.TestValidate(input);
        result.ShouldHaveValidationErrorFor(item => item.Label);
        result.ShouldHaveValidationErrorFor(item => item.Color);
    }

    private static CargoSpaceInput Cargo(int width, int height, int depth, int doorWidth, int doorHeight) => new(
        "Van",
        null,
        new MeasurementDto(width, "mm"),
        new MeasurementDto(height, "mm"),
        new MeasurementDto(depth, "mm"),
        new MeasurementDto(1_000, "g"),
        new MeasurementDto(doorWidth, "mm"),
        new MeasurementDto(doorHeight, "mm"));
}
