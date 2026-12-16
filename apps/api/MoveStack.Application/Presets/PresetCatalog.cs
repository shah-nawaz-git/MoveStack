using MoveStack.Domain.Entities;

namespace MoveStack.Application.Presets;

public sealed record CargoSpacePreset(
    string Id, string Name, string Category, string Description,
    int WidthMm, int HeightMm, int DepthMm, int DoorWidthMm, int DoorHeightMm, int? MaxPayloadG);

public sealed record ItemPreset(
    string Id, string Label, string Category,
    int WidthMm, int HeightMm, int DepthMm, int WeightG,
    bool MustStayUpright, bool Fragile, bool CanHaveItemsOnTop,
    int? MaxSupportedLoadG, UnloadPriority UnloadPriority, string Color, string? Note);

public static class PresetCatalog
{
    public const string Disclaimer = "Preset dimensions are examples only. Real vehicles, units and furniture vary — measure yours and edit any value.";

    public static IReadOnlyList<CargoSpacePreset> CargoSpaces { get; } =
    [
        new("van-small", "Small panel van", "van", "Compact city van", 1600, 1400, 2500, 1400, 1250, 900_000),
        new("van-medium", "Medium panel van", "van", "General-purpose moving van", 1700, 1700, 3000, 1500, 1500, 1_200_000),
        new("van-large", "Large high-roof van", "van", "Tall long-wheelbase van", 1800, 1900, 4000, 1550, 1800, 1_300_000),
        new("box-van", "Box van with tail door", "van", "Square cargo body", 2000, 2200, 4000, 2000, 2100, 1_000_000),
        new("storage-small", "Small storage unit", "storage", "Compact storage unit", 1500, 2400, 1500, 900, 2000, null),
        new("storage-medium", "Medium storage unit", "storage", "Medium storage unit", 2200, 2400, 2200, 900, 2000, null),
        new("storage-large", "Large storage unit", "storage", "Large storage unit", 3000, 2400, 3000, 1800, 2000, null),
        new("room", "Rectangular room", "room", "Generic rectangular room", 3500, 2400, 4000, 850, 2000, null)
    ];

    public static IReadOnlyList<ItemPreset> Items { get; } =
    [
        P("small-box", "Small box", "boxes", 400, 350, 300, 8_000, color: "#4f86c6"),
        P("medium-box", "Medium box", "boxes", 450, 450, 450, 12_000, color: "#658b6f"),
        P("large-box", "Large box", "boxes", 600, 450, 600, 15_000, color: "#a0714f"),
        P("wardrobe-box", "Wardrobe box", "boxes", 500, 1200, 600, 20_000, upright: true, color: "#7b6ca8"),
        P("suitcase", "Suitcase", "other", 700, 500, 300, 20_000, priority: UnloadPriority.NeedFirst, color: "#3f8f91"),
        P("dining-chair", "Dining chair", "furniture", 600, 900, 600, 8_000, stackable: false, color: "#a65f5f"),
        P("office-chair", "Office chair", "furniture", 650, 1100, 650, 15_000, stackable: false, color: "#537a9e"),
        P("desk", "Desk", "furniture", 1400, 750, 700, 60_000, maxLoad: 40_000, color: "#80694d"),
        P("small-table", "Small table", "furniture", 800, 750, 800, 20_000, maxLoad: 30_000, color: "#657b57"),
        P("bookcase", "Bookcase", "furniture", 800, 1800, 300, 35_000, upright: true, color: "#82658b"),
        P("two-seat-sofa", "Two-seat sofa", "furniture", 1500, 850, 900, 45_000, stackable: false, color: "#4f86c6"),
        P("single-mattress", "Single mattress", "furniture", 900, 200, 1900, 20_000, stackable: false, color: "#658b6f", note: "Bounding box"),
        P("double-mattress", "Double mattress", "furniture", 1500, 200, 2000, 30_000, stackable: false, color: "#a0714f"),
        P("television-43", "Television 43\"", "appliances", 970, 600, 80, 10_000, upright: true, fragile: true, stackable: false, color: "#7b6ca8"),
        P("television-55", "Television 55\"", "appliances", 1250, 750, 100, 15_000, upright: true, fragile: true, stackable: false, color: "#3f8f91"),
        P("washing-machine", "Washing machine", "appliances", 600, 850, 600, 70_000, upright: true, maxLoad: 30_000, color: "#a65f5f"),
        P("fridge-freezer", "Fridge-freezer", "appliances", 600, 1800, 650, 70_000, upright: true, stackable: false, color: "#537a9e"),
        P("bicycle", "Bicycle", "other", 1750, 1050, 600, 14_000, stackable: false, color: "#80694d", note: "Bounding box — real bicycles are irregular"),
        P("microwave", "Microwave", "appliances", 500, 300, 400, 12_000, fragile: true, color: "#657b57"),
        P("plant", "Plant in pot", "other", 400, 600, 400, 8_000, upright: true, fragile: true, stackable: false, color: "#82658b")
    ];

    private static ItemPreset P(
        string id, string label, string category, int width, int height, int depth, int weight,
        bool upright = false, bool fragile = false, bool stackable = true, int? maxLoad = null,
        UnloadPriority priority = UnloadPriority.Normal, string color = "#4f86c6", string? note = null) =>
        new(id, label, category, width, height, depth, weight, upright, fragile, stackable, maxLoad, priority, color, note);
}
