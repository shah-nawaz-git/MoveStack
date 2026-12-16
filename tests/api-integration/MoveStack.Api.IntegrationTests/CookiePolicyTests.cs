using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

/// <summary>
/// The Compose stack runs in Production behind nginx over plain HTTP on localhost. These tests pin the
/// cookie policy behaviour that the clean-room run depends on, in both supported configurations.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class CookiePolicyTests(PostgresFixture postgres)
{
    private static readonly Dictionary<string, string?> ProductionBase = new()
    {
        ["MoveStack:TrustForwardedHeaders"] = "true",
        ["MoveStack:SeedDemo"] = "false"
    };

    [Fact]
    public async Task ProductionWithSameAsRequestWorksOverPlainHttpAndIssuesNonSecureCookies()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        var configuration = new Dictionary<string, string?>(ProductionBase) { ["MoveStack:SecureCookies"] = "SameAsRequest" };
        await using var factory = new MoveStackWebApplicationFactory(connectionString, workerEnabled: false, extraConfiguration: configuration, environment: "Production");
        using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = true, AllowAutoRedirect = false });

        var session = await http.GetAsync("/api/session");
        Assert.True(session.StatusCode == HttpStatusCode.OK, await session.Content.ReadAsStringAsync());
        var csrfCookie = Assert.Single(session.Headers.GetValues("Set-Cookie"), value => value.StartsWith("ms_csrf=", StringComparison.Ordinal));
        Assert.DoesNotContain("secure", csrfCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", csrfCookie, StringComparison.OrdinalIgnoreCase);

        var client = new ApiClient(http);
        var guest = await client.PostAsync("/api/session/guest");
        Assert.True(guest.StatusCode == HttpStatusCode.OK, await guest.Content.ReadAsStringAsync());
        var guestCookie = Assert.Single(guest.Headers.GetValues("Set-Cookie"), value => value.StartsWith("ms_guest=", StringComparison.Ordinal));
        Assert.DoesNotContain("secure", guestCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", guestCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProductionDefaultIssuesSecureCookiesWhenTheTrustedProxyForwardsHttps()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString, workerEnabled: false, extraConfiguration: ProductionBase, environment: "Production");
        using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var session = await http.GetAsync("/api/session");
        Assert.True(session.StatusCode == HttpStatusCode.OK, await session.Content.ReadAsStringAsync());
        var csrfCookie = Assert.Single(session.Headers.GetValues("Set-Cookie"), value => value.StartsWith("ms_csrf=", StringComparison.Ordinal));
        Assert.Contains("secure", csrfCookie, StringComparison.OrdinalIgnoreCase);

        // HttpClient's cookie container correctly refuses to send the Secure cookie back over http://,
        // which is exactly the browser behaviour this policy protects — so the assertion stops here.
    }
}
