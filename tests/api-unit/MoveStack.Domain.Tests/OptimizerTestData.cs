using System.Text.Json;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Domain.Tests;

internal static class OptimizerTestData
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static OptimizationRequest LoadExample(string fileName, int seed = 1)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", fileName);
        var export = JsonSerializer.Deserialize<ExampleExport>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidOperationException($"Could not load {fileName}.");
        var types = export.ItemTypes.Select((item, index) => new ItemTypeSpec(
            DeterministicGuid(index + 1),
            item.Label,
            item.Color,
            item.WidthMm,
            item.HeightMm,
            item.DepthMm,
            item.WeightG,
            item.Quantity,
            item.MustStayUpright,
            item.Fragile,
            item.CanHaveItemsOnTop,
            item.MaxSupportedLoadG,
            Enum.Parse<UnloadPriority>(item.UnloadPriority, true))).ToArray();
        return new OptimizationRequest(
            new CargoSpaceSpec(
                export.CargoSpace.WidthMm,
                export.CargoSpace.HeightMm,
                export.CargoSpace.DepthMm,
                export.CargoSpace.DoorWidthMm,
                export.CargoSpace.DoorHeightMm,
                export.CargoSpace.MaxPayloadG),
            types,
            seed);
    }

    public static OptimizationRequest Request(
        CargoSpaceSpec space,
        params ItemTypeSpec[] items) => new(space, items, 1);

    public static ItemTypeSpec Type(
        int id,
        string label,
        int width,
        int height,
        int depth,
        int weight = 1000,
        int quantity = 1,
        bool upright = false,
        bool fragile = false,
        bool stackable = true,
        int? maxLoad = null,
        UnloadPriority priority = UnloadPriority.Normal) => new(
            DeterministicGuid(id),
            label,
            "#38d9f5",
            width,
            height,
            depth,
            weight,
            quantity,
            upright,
            fragile,
            stackable,
            maxLoad,
            priority);

    private static Guid DeterministicGuid(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        return new Guid(bytes);
    }

    private sealed record ExampleExport(ExampleCargoSpace CargoSpace, ExampleItem[] ItemTypes);

    private sealed record ExampleCargoSpace(
        int WidthMm,
        int HeightMm,
        int DepthMm,
        int? MaxPayloadG,
        int DoorWidthMm,
        int DoorHeightMm);

    private sealed record ExampleItem(
        string Label,
        string Color,
        int WidthMm,
        int HeightMm,
        int DepthMm,
        int WeightG,
        int Quantity,
        bool MustStayUpright,
        bool Fragile,
        bool CanHaveItemsOnTop,
        int? MaxSupportedLoadG,
        string UnloadPriority);
}
