using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class ProjectTests(PostgresFixture postgres)
{
    [Fact]
    public async Task GuestStoresCanonicalImperialMeasurements()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);

        var create = await client.PostAsync("/api/projects", TestRequests.ImperialProject());
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        var cargo = created.GetProperty("cargoSpace");
        Assert.Equal(1778, cargo.GetProperty("widthMm").GetInt32());
        Assert.Equal(680389, cargo.GetProperty("maxPayloadG").GetInt32());
        Assert.True(created.TryGetProperty("guestExpiresAt", out var expiry));
        Assert.NotEqual(JsonValueKind.Null, expiry.ValueKind);

        var get = await http.GetAsync($"/api/projects/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    [Fact]
    public async Task GuestCannotAccessAnotherGuestsProjectOnAnyProjectRoute()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var firstHttp = factory.CreateApiHttpClient();
        using var secondHttp = factory.CreateApiHttpClient();
        var first = new ApiClient(firstHttp);
        var second = new ApiClient(secondHttp);
        var createdResponse = await first.PostAsync("/api/projects", TestRequests.MetricProject("Private move"));
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        await second.PostAsync("/api/session/guest");

        Assert.Equal(HttpStatusCode.NotFound, (await secondHttp.GetAsync($"/api/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PatchAsync($"/api/projects/{id}", new
        {
            expectedVersion = 1,
            name = "Stolen"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PutAsync($"/api/projects/{id}/cargo-space", new
        {
            expectedVersion = 1,
            name = "Other",
            width = new { value = 1000, unit = "mm" },
            height = new { value = 1000, unit = "mm" },
            depth = new { value = 1000, unit = "mm" }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsync($"/api/projects/{id}/duplicate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.DeleteAsync($"/api/projects/{id}")).StatusCode);

        var unchanged = await firstHttp.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.Equal("Private move", unchanged.GetProperty("name").GetString());
        Assert.Equal(1, unchanged.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task StaleProjectVersionReturnsConflictWithCurrentVersion()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var createdResponse = await client.PostAsync("/api/projects", TestRequests.MetricProject());
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();

        var first = await client.PatchAsync($"/api/projects/{id}", new { expectedVersion = 1, name = "First" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var stale = await client.PatchAsync($"/api/projects/{id}", new { expectedVersion = 1, name = "Second" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var problem = await stale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, problem.GetProperty("currentVersion").GetInt32());
    }

    [Fact]
    public async Task InvalidMeasurementsRawNumbersAndPaginationReturnValidationProblems()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);

        foreach (var width in new[] { 0, -1, 99, 30_001 })
        {
            var response = await client.PostAsync("/api/projects", ProjectWithWidth(width));
            await AssertValidationAsync(response);
        }

        var door = await client.PostAsync("/api/projects", new
        {
            name = "Door",
            preferredUnits = "metric",
            cargoSpace = new
            {
                name = "Van",
                width = new { value = 1000, unit = "mm" },
                height = new { value = 1000, unit = "mm" },
                depth = new { value = 1000, unit = "mm" },
                doorWidth = new { value = 1001, unit = "mm" }
            }
        });
        await AssertValidationAsync(door);

        var pagination = await http.GetAsync("/api/projects?page=1&pageSize=51");
        await AssertValidationAsync(pagination);

        var token = await client.GetCsrfTokenAsync();
        using var nanRequest = new HttpRequestMessage(HttpMethod.Post, "/api/projects");
        nanRequest.Headers.Add("X-CSRF-TOKEN", token);
        nanRequest.Content = new StringContent(
            "{\"name\":\"NaN\",\"preferredUnits\":\"metric\",\"cargoSpace\":{\"name\":\"Van\",\"width\":{\"value\":NaN,\"unit\":\"mm\"},\"height\":{\"value\":1000,\"unit\":\"mm\"},\"depth\":{\"value\":1000,\"unit\":\"mm\"}}}",
            Encoding.UTF8,
            "application/json");
        var nan = await http.SendAsync(nanRequest);
        await AssertValidationAsync(nan);
    }

    private static object ProjectWithWidth(int width) => new
    {
        name = "Invalid",
        preferredUnits = "metric",
        cargoSpace = new
        {
            name = "Van",
            width = new { value = width, unit = "mm" },
            height = new { value = 1000, unit = "mm" },
            depth = new { value = 1000, unit = "mm" }
        }
    };

    private static async Task AssertValidationAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.EndsWith("/validation", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }
}
