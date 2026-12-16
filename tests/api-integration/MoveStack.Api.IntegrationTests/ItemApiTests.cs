using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MoveStack.Application.Items;
using MoveStack.Application.Presets;
using MoveStack.Application.Projects;
using MoveStack.Application.Units;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class ItemApiTests(PostgresFixture postgres)
{
    [Fact]
    public async Task ItemCrudBulkStaleVersionAndExpansionWork()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var project = await CreateProject(client);
        var projectId = project.GetProperty("id").GetGuid();

        var addedResponse = await client.PostAsync($"/api/projects/{projectId}/items", ItemRequest(1, "Box", 2));
        Assert.Equal(HttpStatusCode.Created, addedResponse.StatusCode);
        var added = await addedResponse.Content.ReadFromJsonAsync<JsonElement>();
        var itemId = added.GetProperty("itemTypes")[0].GetProperty("id").GetGuid();
        Assert.Equal(2, added.GetProperty("version").GetInt32());

        var stale = await client.PostAsync($"/api/projects/{projectId}/items", ItemRequest(1, "Stale", 1));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var updated = await client.PutAsync($"/api/projects/{projectId}/items/{itemId}", ItemRequest(2, "Updated box", 3));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedBody = await updated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Updated box", updatedBody.GetProperty("itemTypes")[0].GetProperty("label").GetString());

        var bulk = await client.PostAsync($"/api/projects/{projectId}/items/bulk", new
        {
            expectedVersion = 3,
            items = new[] { ItemInput("Chair", 1), ItemInput("Lamp", 1) }
        });
        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);

        var expansion = await http.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/expansion");
        Assert.Equal(5, expansion.GetProperty("totalInstances").GetInt32());
        Assert.Equal(5, expansion.GetProperty("instances").GetArrayLength());
        Assert.True(expansion.GetProperty("totalWeightG").GetInt32() > 0);

        var deleted = await client.DeleteAsync($"/api/projects/{projectId}/items/{itemId}?expectedVersion=4");
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
    }

    [Fact]
    public async Task LimitsAndCrossOwnerMutationAreRejected()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var ownerHttp = factory.CreateApiHttpClient();
        using var otherHttp = factory.CreateApiHttpClient();
        var owner = new ApiClient(ownerHttp);
        var other = new ApiClient(otherHttp);
        var project = await CreateProject(owner);
        var id = project.GetProperty("id").GetGuid();
        await other.PostAsync("/api/session/guest");

        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/projects/{id}/items", ItemRequest(1, "No", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(1, "Over quantity", 101))).StatusCode);
        var sixty = await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(1, "Sixty", 60));
        Assert.Equal(HttpStatusCode.Created, sixty.StatusCode);
        var tooMany = await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(2, "Forty-one", 41));
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        var problem = await tooMany.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("This would bring the project to 101 items; the limit is 100.", problem.GetProperty("errors").GetProperty("quantity")[0].GetString());
        var exactly = await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(2, "Forty", 40));
        Assert.Equal(HttpStatusCode.Created, exactly.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(3, "Huge", 1, width: 10_001))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/projects/{id}/items", ItemRequest(3, "Heavy", 1, weight: 2_000_001))).StatusCode);
        var unchanged = await ownerHttp.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.Equal(3, unchanged.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task ExpansionReportsInteriorAndDoorOversize()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var created = await client.PostAsync("/api/projects", new
        {
            name = "Narrow door",
            preferredUnits = "metric",
            cargoSpace = new
            {
                name = "Van",
                width = new { value = 2000, unit = "mm" },
                height = new { value = 2000, unit = "mm" },
                depth = new { value = 4000, unit = "mm" },
                doorWidth = new { value = 900, unit = "mm" },
                doorHeight = new { value = 900, unit = "mm" }
            }
        });
        var project = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = project.GetProperty("id").GetGuid();
        var bulk = await client.PostAsync($"/api/projects/{id}/items/bulk", new
        {
            expectedVersion = 1,
            items = new[]
            {
                ItemInput("Interior", 1, width: 5000),
                new { label = "Door", color = "#4f86c6", width = new { value = 1800, unit = "mm" }, height = new { value = 1800, unit = "mm" }, depth = new { value = 300, unit = "mm" }, weight = new { value = 8000, unit = "g" }, quantity = 1, mustStayUpright = false, fragile = false, canHaveItemsOnTop = true, unloadPriority = "normal", notes = (string?)null },
                ItemInput("Fits", 2)
            }
        });
        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);
        var expansion = await http.GetFromJsonAsync<JsonElement>($"/api/projects/{id}/expansion");
        var oversized = expansion.GetProperty("oversized").EnumerateArray()
            .ToDictionary(value => value.GetProperty("label").GetString()!, value => value.GetProperty("reason").GetString());
        Assert.Equal("interior", oversized["Interior"]);
        Assert.Equal("door", oversized["Door"]);
        Assert.False(oversized.ContainsKey("Fits"));
        Assert.Equal(4, expansion.GetProperty("totalInstances").GetInt32());
    }

    [Fact]
    public async Task PresetCatalogIsCacheableAndValidInput()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var response = await http.GetAsync("/api/presets");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TimeSpan.FromHours(1), response.Headers.CacheControl?.MaxAge);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(PresetCatalog.Disclaimer, body.GetProperty("disclaimer").GetString());
        Assert.Equal(8, body.GetProperty("cargoSpaces").GetArrayLength());
        Assert.Equal(20, body.GetProperty("items").GetArrayLength());

        var itemValidator = new ItemInputValidator();
        Assert.All(PresetCatalog.Items, preset => Assert.True(itemValidator.Validate(new ItemInput(preset.Label, preset.Color, new(preset.WidthMm, "mm"), new(preset.HeightMm, "mm"), new(preset.DepthMm, "mm"), new(preset.WeightG, "g"), 1, preset.MustStayUpright, preset.Fragile, preset.CanHaveItemsOnTop, preset.MaxSupportedLoadG is null ? null : new(preset.MaxSupportedLoadG.Value, "g"), preset.UnloadPriority, preset.Note)).IsValid));
        var cargoValidator = new CargoSpaceInputValidator();
        Assert.All(PresetCatalog.CargoSpaces, preset => Assert.True(cargoValidator.Validate(new CargoSpaceInput(preset.Name, preset.Id, new(preset.WidthMm, "mm"), new(preset.HeightMm, "mm"), new(preset.DepthMm, "mm"), preset.MaxPayloadG is null ? null : new(preset.MaxPayloadG.Value, "g"), new(preset.DoorWidthMm, "mm"), new(preset.DoorHeightMm, "mm"))).IsValid));
    }

    private static async Task<JsonElement> CreateProject(ApiClient client)
    {
        var response = await client.PostAsync("/api/projects", TestRequests.MetricProject());
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static object ItemRequest(int version, string label, int quantity, int width = 400, int weight = 8000) => new { expectedVersion = version, label, color = "#4f86c6", width = new { value = width, unit = "mm" }, height = new { value = 350, unit = "mm" }, depth = new { value = 300, unit = "mm" }, weight = new { value = weight, unit = "g" }, quantity, mustStayUpright = false, fragile = false, canHaveItemsOnTop = true, unloadPriority = "normal", notes = (string?)null };
    private static object ItemInput(string label, int quantity, int width = 400) => new { label, color = "#4f86c6", width = new { value = width, unit = "mm" }, height = new { value = 350, unit = "mm" }, depth = new { value = 300, unit = "mm" }, weight = new { value = 8000, unit = "g" }, quantity, mustStayUpright = false, fragile = false, canHaveItemsOnTop = true, unloadPriority = "normal", notes = (string?)null };
}
