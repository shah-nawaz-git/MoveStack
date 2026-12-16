using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveStack.Infrastructure;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class AccountTests(PostgresFixture postgres)
{
    [Fact]
    public async Task UsersCannotAccessEachOthersProjects()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var firstHttp = factory.CreateApiHttpClient();
        using var secondHttp = factory.CreateApiHttpClient();
        var first = new ApiClient(firstHttp);
        var second = new ApiClient(secondHttp);
        await RegisterAsync(first, "first@example.com");
        await RegisterAsync(second, "second@example.com");
        var createdResponse = await first.PostAsync("/api/projects", TestRequests.MetricProject("User one"));
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await secondHttp.GetAsync($"/api/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PatchAsync($"/api/projects/{id}", new { expectedVersion = 1, name = "No" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PutAsync($"/api/projects/{id}/cargo-space", new
        {
            expectedVersion = 1,
            name = "No",
            width = new { value = 1000, unit = "mm" },
            height = new { value = 1000, unit = "mm" },
            depth = new { value = 1000, unit = "mm" }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsync($"/api/projects/{id}/duplicate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.DeleteAsync($"/api/projects/{id}")).StatusCode);

        var firstList = await firstHttp.GetFromJsonAsync<JsonElement>("/api/projects");
        var secondList = await secondHttp.GetFromJsonAsync<JsonElement>("/api/projects");
        Assert.Equal(1, firstList.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, secondList.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task InvalidAndLockedOutLoginsHaveTheSameGenericResponse()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        await RegisterAsync(client, "login@example.com");
        await client.PostAsync("/api/account/logout");
        await client.GetCsrfTokenAsync();

        JsonElement? firstProblem = null;
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var response = await client.PostAsync("/api/account/login", new
            {
                email = "login@example.com",
                password = "wrong-password"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Invalid email or password.", problem.GetProperty("detail").GetString());
            firstProblem ??= problem;
        }

        var baseline = firstProblem ?? throw new InvalidOperationException("No login response was captured.");
        var unknown = await client.PostAsync("/api/account/login", new
        {
            email = "unknown@example.com",
            password = "wrong-password"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        var unknownProblem = await unknown.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(baseline.GetProperty("type").GetString(), unknownProblem.GetProperty("type").GetString());
        Assert.Equal(baseline.GetProperty("title").GetString(), unknownProblem.GetProperty("title").GetString());
        Assert.Equal(baseline.GetProperty("detail").GetString(), unknownProblem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task GuestProjectsCanBeClaimedExactlyOnce()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        await client.PostAsync("/api/projects", TestRequests.MetricProject("One"));
        await client.PostAsync("/api/projects", TestRequests.MetricProject("Two"));
        await RegisterAsync(client, "claim@example.com");

        var firstClaim = await client.PostAsync("/api/account/claim-guest-projects");
        var firstBody = await firstClaim.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, firstBody.GetProperty("claimed").GetInt32());
        var list = await http.GetFromJsonAsync<JsonElement>("/api/projects");
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());

        var secondClaim = await client.PostAsync("/api/account/claim-guest-projects");
        var secondBody = await secondClaim.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, secondBody.GetProperty("claimed").GetInt32());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
            Assert.Equal(0, await database.Projects.CountAsync(project => project.GuestSessionId != null));
        }

        await client.PostAsync("/api/account/logout");
        await client.GetCsrfTokenAsync();
        await RegisterAsync(client, "other@example.com");
        var otherList = await http.GetFromJsonAsync<JsonElement>("/api/projects");
        Assert.Equal(0, otherList.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task DeleteAccountRemovesProjectsAndClearsAuthentication()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        await RegisterAsync(client, "delete@example.com");
        await client.PostAsync("/api/projects", TestRequests.MetricProject());

        var delete = await client.DeleteAsync("/api/account");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        var session = await http.GetFromJsonAsync<JsonElement>("/api/session");
        Assert.Equal("anonymous", session.GetProperty("kind").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        Assert.Equal(0, await database.Users.CountAsync());
        Assert.Equal(0, await database.Projects.CountAsync());
    }

    [Fact]
    public async Task EleventhLoginAttemptIsRateLimited()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var response = await client.PostAsync("/api/account/login", new
            {
                email = "nobody@example.com",
                password = "wrong-password"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var limited = await client.PostAsync("/api/account/login", new
        {
            email = "nobody@example.com",
            password = "wrong-password"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        var problem = await limited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.EndsWith("/rate-limited", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuthenticationLogsNeverContainPasswordsOrCookieValues()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        const string password = "unique-password-123";
        var register = await client.PostAsync("/api/account/register", new
        {
            email = "logs@example.com",
            password
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var cookieValues = register.Headers.TryGetValues("Set-Cookie", out var setCookies)
            ? setCookies.Select(cookie => cookie.Split(';')[0].Split('=', 2)[1]).ToArray()
            : [];
        await client.PostAsync("/api/account/logout");
        await client.GetCsrfTokenAsync();
        await client.PostAsync("/api/account/login", new { email = "logs@example.com", password });

        var logs = string.Join('\n', factory.LogMessages);
        Assert.DoesNotContain(password, logs, StringComparison.Ordinal);
        foreach (var cookieValue in cookieValues)
        {
            Assert.DoesNotContain(cookieValue, logs, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ErrorsUseProblemDetailsAndProductionErrorsAreSanitized()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();

        var missing = await http.GetAsync($"/api/projects/{Guid.CreateVersion7()}");
        await AssertProblemShapeAsync(missing, HttpStatusCode.Unauthorized);

        var failure = await http.GetAsync("/api/test/throw");
        await AssertProblemShapeAsync(failure, HttpStatusCode.InternalServerError);
        var body = await failure.Content.ReadAsStringAsync();
        Assert.DoesNotContain("sensitive-test-exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task RegisterAsync(ApiClient client, string email)
    {
        var response = await client.PostAsync("/api/account/register", new
        {
            email,
            password = "password-123"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await client.GetCsrfTokenAsync();
    }

    private static async Task AssertProblemShapeAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.TryGetProperty("type", out _));
        Assert.True(problem.TryGetProperty("title", out _));
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }
}
