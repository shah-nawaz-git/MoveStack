using System.Text.Json;
using MoveStack.Application.Presets;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Bench;

/// <summary>A named optimizer input. Everything is deterministic: fixed ids, fixed seed.</summary>
public sealed record Scenario(string Name, string SpaceName, string Description, OptimizationRequest Request);

/// <summary>
/// Benchmark scenarios built from the shipped example files and the preset catalogue, so the
/// numbers describe inputs a user can actually recreate in the app.
/// </summary>
public static class Scenarios
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<Scenario> All() =>
    [
        Example("studio-move.json", "Studio move (example)", "Medium panel van", "The 19-item demo move; every item fits."),
        Example("impossible-item.json", "Impossible items (example)", "Medium panel van", "Studio move plus an over-height wardrobe and four safes over the payload."),
        Preset(
            "Boxes only",
            "van-small",
            "Uniform cartons: stacking and floor packing without special rules.",
            ("small-box", 10), ("medium-box", 12), ("large-box", 6)),
        Preset(
            "Family move",
            "van-large",
            "Sofa, mattress, appliances, bookcases, chairs, TVs and cartons; many handling rules.",
            ("two-seat-sofa", 1), ("double-mattress", 1), ("fridge-freezer", 1), ("washing-machine", 1),
            ("bookcase", 2), ("desk", 1), ("dining-chair", 4), ("wardrobe-box", 4), ("large-box", 8),
            ("medium-box", 12), ("television-55", 1), ("suitcase", 3), ("bicycle", 1), ("plant", 2)),
        Preset(
            "Storage unit",
            "storage-medium",
            "No payload limit, tall unit, narrow 900 mm door: exercises door and upright constraints.",
            ("bookcase", 2), ("office-chair", 1), ("small-table", 1), ("microwave", 2), ("wardrobe-box", 3),
            ("large-box", 6), ("medium-box", 10), ("small-box", 8), ("plant", 1)),
        Preset(
            "Appliances in a small van",
            "van-small",
            "Fridge-freezers taller than the roof, washing machines that cannot carry each other, desks: impossible-item and support reasons.",
            ("washing-machine", 6), ("fridge-freezer", 4), ("desk", 3), ("large-box", 4)),
        Preset(
            "100 cartons",
            "box-van",
            "The 100-instance cap with three carton sizes in a box van; the 1 000 kg payload is the binding limit.",
            ("small-box", 40), ("medium-box", 40), ("large-box", 20)),
    ];

    /// <summary>The same example input under different seeds; shows how much the tie-break shuffle moves the result.</summary>
    public static IReadOnlyList<Scenario> SeedSweep(int seeds) =>
        Enumerable.Range(1, seeds)
            .Select(seed => Example("studio-move.json", $"Studio move, seed {seed}", "Medium panel van", "", seed))
            .ToArray();

    private static Scenario Preset(string name, string spaceId, string description, params (string ItemId, int Quantity)[] items)
    {
        var space = PresetCatalog.CargoSpaces.Single(preset => preset.Id == spaceId);
        var types = items.Select((entry, index) =>
        {
            var preset = PresetCatalog.Items.Single(item => item.Id == entry.ItemId);
            return new ItemTypeSpec(
                DeterministicGuid(index + 1),
                preset.Label,
                preset.Color,
                preset.WidthMm,
                preset.HeightMm,
                preset.DepthMm,
                preset.WeightG,
                entry.Quantity,
                preset.MustStayUpright,
                preset.Fragile,
                preset.CanHaveItemsOnTop,
                preset.MaxSupportedLoadG,
                preset.UnloadPriority);
        }).ToArray();
        var request = new OptimizationRequest(
            new CargoSpaceSpec(space.WidthMm, space.HeightMm, space.DepthMm, space.DoorWidthMm, space.DoorHeightMm, space.MaxPayloadG),
            types,
            1);
        return new Scenario(name, space.Name, description, request);
    }

    private static Scenario Example(string fileName, string name, string spaceName, string description, int seed = 1)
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
        var request = new OptimizationRequest(
            new CargoSpaceSpec(
                export.CargoSpace.WidthMm,
                export.CargoSpace.HeightMm,
                export.CargoSpace.DepthMm,
                export.CargoSpace.DoorWidthMm,
                export.CargoSpace.DoorHeightMm,
                export.CargoSpace.MaxPayloadG),
            types,
            seed);
        return new Scenario(name, spaceName, description, request);
    }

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
