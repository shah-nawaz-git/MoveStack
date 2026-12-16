using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveStack.Application.GuestSessions;
using MoveStack.Infrastructure;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class SessionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task AnonymousProjectsRequireGuestAndGuestCookieIsHttpOnly()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);

        var anonymousProjects = await http.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousProjects.StatusCode);

        var guestResponse = await client.PostAsync("/api/session/guest");
        Assert.Equal(HttpStatusCode.OK, guestResponse.StatusCode);
        var setCookie = Assert.Single(guestResponse.Headers.GetValues("Set-Cookie"), value => value.StartsWith("ms_guest=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);

        var session = await http.GetFromJsonAsync<JsonElement>("/api/session");
        Assert.Equal("guest", session.GetProperty("kind").GetString());
        var expiresAt = session.GetProperty("guest").GetProperty("expiresAt").GetDateTime();
        Assert.InRange(expiresAt, factory.TimeProvider.GetUtcNow().UtcDateTime.AddDays(30).AddSeconds(-2), factory.TimeProvider.GetUtcNow().UtcDateTime.AddDays(30).AddSeconds(2));
    }

    [Fact]
    public async Task AntiforgeryRequiresMatchingHeaderAndCookie()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var firstHttp = factory.CreateApiHttpClient();
        using var secondHttp = factory.CreateApiHttpClient();
        var first = new ApiClient(firstHttp);
        var token = await first.GetCsrfTokenAsync();

        var missing = await secondHttp.PostAsJsonAsync("/api/session/guest", new { });
        await AssertProblemAsync(missing, HttpStatusCode.BadRequest, "/antiforgery");

        using var wrongRequest = new HttpRequestMessage(HttpMethod.Post, "/api/session/guest")
        {
            Content = JsonContent.Create(new { })
        };
        wrongRequest.Headers.Add("X-CSRF-TOKEN", token);
        var wrongJar = await secondHttp.SendAsync(wrongRequest);
        await AssertProblemAsync(wrongJar, HttpStatusCode.BadRequest, "/antiforgery");

        var valid = await first.PostAsync("/api/session/guest");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

        var registerWithoutToken = await secondHttp.PostAsJsonAsync("/api/account/register", new
        {
            email = "csrf@example.com",
            password = "password-123"
        });
        await AssertProblemAsync(registerWithoutToken, HttpStatusCode.BadRequest, "/antiforgery");

        var loginWithoutToken = await secondHttp.PostAsJsonAsync("/api/account/login", new
        {
            email = "csrf@example.com",
            password = "password-123"
        });
        await AssertProblemAsync(loginWithoutToken, HttpStatusCode.BadRequest, "/antiforgery");
    }

    [Fact]
    public async Task GuestExpiryPurgesProjectsAndActivitySlidesExpiration()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        await client.PostAsync("/api/session/guest");
        await client.PostAsync("/api/projects", TestRequests.MetricProject());

        factory.TimeProvider.Advance(TimeSpan.FromDays(29));
        var activeSession = await http.GetFromJsonAsync<JsonElement>("/api/session");
        var extendedExpiry = activeSession.GetProperty("guest").GetProperty("expiresAt").GetDateTime();
        Assert.InRange(extendedExpiry, factory.TimeProvider.GetUtcNow().UtcDateTime.AddDays(30).AddSeconds(-2), factory.TimeProvider.GetUtcNow().UtcDateTime.AddDays(30).AddSeconds(2));

        factory.TimeProvider.Advance(TimeSpan.FromDays(31));
        var expiredSession = await http.GetFromJsonAsync<JsonElement>("/api/session");
        Assert.Equal("anonymous", expiredSession.GetProperty("kind").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var guestSessions = scope.ServiceProvider.GetRequiredService<IGuestSessionService>();
        Assert.Equal(1, await guestSessions.PurgeExpiredAsync(CancellationToken.None));
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        Assert.Equal(0, await database.Projects.CountAsync());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string typeSuffix)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.EndsWith(typeSuffix, problem.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }
}
