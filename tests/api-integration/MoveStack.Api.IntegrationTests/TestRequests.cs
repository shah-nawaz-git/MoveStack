namespace MoveStack.Api.IntegrationTests;

internal static class TestRequests
{
    public static object MetricProject(string name = "Test move") => new
    {
        name,
        note = "Integration test",
        preferredUnits = "metric",
        cargoSpace = new
        {
            name = "Van",
            width = new { value = 2000, unit = "mm" },
            height = new { value = 2000, unit = "mm" },
            depth = new { value = 4000, unit = "mm" }
        }
    };

    public static object ImperialProject(string name = "Imperial move") => new
    {
        name,
        preferredUnits = "imperial",
        cargoSpace = new
        {
            name = "Truck",
            width = new { value = 70, unit = "ft_in" },
            height = new { value = 80, unit = "in" },
            depth = new { value = 12, unit = "ft_in" },
            maxPayload = new { value = 1500, unit = "lb" }
        }
    };
}
