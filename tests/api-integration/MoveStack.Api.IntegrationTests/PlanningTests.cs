using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveStack.Domain.Entities;
using MoveStack.Infrastructure;
using MoveStack.Infrastructure.Planning;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class PlanningTests(PostgresFixture postgres)
{
    private static readonly TimeSpan JobTimeout = TimeSpan.FromSeconds(40);
    private static readonly string[] BogusInstanceIds = ["not-an-instance"];

    [Fact]
    public async Task OptimizationLifecycleProducesSelectablePlansAndIsIdempotent()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var project = await PlanningFixtures.CreateDemoLikeProjectAsync(client);
        var projectId = project.GetProperty("id").GetGuid();

        var started = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var job = await started.Content.ReadFromJsonAsync<JsonElement>();
        var jobId = job.GetProperty("id").GetGuid();
        Assert.Equal("queued", job.GetProperty("status").GetString(), ignoreCase: true);

        var duplicate = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal(jobId, (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        var finished = await PlanningFixtures.WaitForJobAsync(http, jobId, JobTimeout);
        Assert.Equal("succeeded", finished.GetProperty("status").GetString(), ignoreCase: true);
        Assert.Equal(100, finished.GetProperty("progressPercent").GetInt32());
        var candidates = finished.GetProperty("candidates");
        Assert.InRange(candidates.GetArrayLength(), 2, 5);
        Assert.All(candidates.EnumerateArray(), candidate => Assert.Equal(19, candidate.GetProperty("placedCount").GetInt32()));

        var detail = await http.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}");
        var selectedPlanId = detail.GetProperty("selectedPlanId").GetGuid();
        Assert.Equal(candidates[0].GetProperty("id").GetGuid(), selectedPlanId);
        Assert.Equal(jobId, detail.GetProperty("latestJob").GetProperty("id").GetGuid());

        var plan = await http.GetFromJsonAsync<JsonElement>($"/api/plans/{selectedPlanId}");
        Assert.Equal(19, plan.GetProperty("placements").GetArrayLength());
        Assert.Equal(19, plan.GetProperty("loadingOrder").GetArrayLength());
        Assert.Equal(19, plan.GetProperty("totalInstances").GetInt32());

        var afterSuccess = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        Assert.Equal(HttpStatusCode.OK, afterSuccess.StatusCode);
        Assert.Equal(jobId, (await afterSuccess.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        var forced = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = true });
        Assert.Equal(HttpStatusCode.Accepted, forced.StatusCode);

        var otherPlan = candidates[1].GetProperty("id").GetGuid();
        var version = detail.GetProperty("version").GetInt32();
        var selected = await client.PutAsync($"/api/projects/{projectId}/selected-plan", new { expectedVersion = version, planId = otherPlan });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        Assert.Equal(otherPlan, (await selected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("selectedPlanId").GetGuid());
    }

    [Fact]
    public async Task SignalRDeliversProgressAndRestRecoversState()
    {
        var connection = await postgres.CreateDatabaseAsync();
        // Worker loop disabled: the test drives one job through the worker after the hub group is joined,
        // so the progress events are deterministic instead of racing a 100 ms optimization.
        await using var factory = new MoveStackWebApplicationFactory(connection, workerEnabled: false);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var guest = await client.PostAsync("/api/session/guest");
        var cookies = string.Join("; ", guest.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]));
        Assert.Contains("ms_guest=", cookies, StringComparison.Ordinal);
        var project = await PlanningFixtures.CreateDemoLikeProjectAsync(client);
        var projectId = project.GetProperty("id").GetGuid();

        var events = new List<string>();
        var completed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(http.BaseAddress!, "/hubs/optimization"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Headers["Cookie"] = cookies;
            })
            .Build();
        hub.On<JsonElement>("progress", payload => { lock (events) { events.Add(payload.GetProperty("stage").GetString()!); } });
        hub.On<JsonElement>("completed", payload => completed.TrySetResult(payload.GetProperty("status").GetString()!));
        await hub.StartAsync();

        var started = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 3, force = false });
        var jobId = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.True(await hub.InvokeAsync<bool>("JoinJob", jobId));
        Assert.False(await hub.InvokeAsync<bool>("JoinJob", Guid.NewGuid()));
        Assert.Equal("queued", (await http.GetFromJsonAsync<JsonElement>($"/api/optimizations/{jobId}")).GetProperty("status").GetString(), ignoreCase: true);

        var worker = factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<OptimizationWorker>().Single();
        Assert.True(await worker.ProcessNextAsync(CancellationToken.None));

        var status = await completed.Task.WaitAsync(JobTimeout);
        Assert.Equal("succeeded", status);
        var rest = await http.GetFromJsonAsync<JsonElement>($"/api/optimizations/{jobId}");
        Assert.Equal("succeeded", rest.GetProperty("status").GetString(), ignoreCase: true);
        Assert.Equal("completed", rest.GetProperty("stage").GetString());
        lock (events)
        {
            Assert.InRange(events.Count, 1, 20);
            Assert.Contains("trying_layouts", events);
            Assert.Equal("saving", events[^1]);
        }
    }

    [Fact]
    public async Task QueuedJobsCanBeCancelledAndRetried()
    {
        var connection = await postgres.CreateDatabaseAsync();
        // The worker is disabled in this host so the queued job stays queued deterministically.
        await using var factory = new MoveStackWebApplicationFactory(connection, workerEnabled: false);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var project = await PlanningFixtures.CreateDemoLikeProjectAsync(client);
        var projectId = project.GetProperty("id").GetGuid();

        var started = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var jobId = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var cancel = await client.PostAsync($"/api/optimizations/{jobId}/cancel");
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await cancel.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("cancelled", cancelled.GetProperty("status").GetString(), ignoreCase: true);
        Assert.Equal("cancelled", cancelled.GetProperty("errorCode").GetString());

        var retry = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        var retryId = (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.NotEqual(jobId, retryId);
        Assert.Equal("queued", (await http.GetFromJsonAsync<JsonElement>($"/api/optimizations/{retryId}")).GetProperty("status").GetString(), ignoreCase: true);

        // A second host with the worker enabled picks the queued job up from the shared database.
        await using var live = new MoveStackWebApplicationFactory(connection);
        _ = live.Server;
        var retried = await PlanningFixtures.WaitForJobAsync(http, retryId, JobTimeout);
        Assert.Equal("succeeded", retried.GetProperty("status").GetString(), ignoreCase: true);
    }

    [Fact]
    public async Task RestartPolicyRequeuesOnceThenMarksInterrupted()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection, workerEnabled: false);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var project = await PlanningFixtures.CreateDemoLikeProjectAsync(client);
        var projectId = project.GetProperty("id").GetGuid();

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var fresh = PlanningFixtures.RunningJob(projectId, attempt: 1, factory.TimeProvider.GetUtcNow().UtcDateTime);
        var exhausted = PlanningFixtures.RunningJob(projectId, attempt: 2, factory.TimeProvider.GetUtcNow().UtcDateTime);
        database.OptimizationJobs.AddRange(fresh, exhausted);
        await database.SaveChangesAsync();

        var worker = factory.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<OptimizationWorker>().Single();
        await worker.RecoverAsync(CancellationToken.None);

        var freshAfter = await database.OptimizationJobs.AsNoTracking().SingleAsync(job => job.Id == fresh.Id);
        var exhaustedAfter = await database.OptimizationJobs.AsNoTracking().SingleAsync(job => job.Id == exhausted.Id);
        Assert.Equal(JobStatus.Failed, exhaustedAfter.Status);
        Assert.Equal("interrupted", exhaustedAfter.ErrorCode);
        Assert.NotNull(exhaustedAfter.CompletedAt);
        Assert.Equal(JobStatus.Queued, freshAfter.Status);
        Assert.Equal("queued", freshAfter.Stage);
        Assert.Null(freshAfter.StartedAt);
    }

    [Fact]
    public async Task ManualRevisionsAreRevalidatedVersionedAndResettable()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var (projectId, planId) = await PlanningFixtures.CreateProjectWithPlanAsync(client, http, JobTimeout);
        var plan = await http.GetFromJsonAsync<JsonElement>($"/api/plans/{planId}");
        var placements = plan.GetProperty("placements").EnumerateArray()
            .Select(p => new PlacementBody(p.GetProperty("instanceId").GetString()!, p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("z").GetInt32(), p.GetProperty("rotation").GetInt32()))
            .ToList();
        var version = plan.GetProperty("version").GetInt32();

        var outside = placements.Select((p, index) => index == 0 ? p with { X = -50 } : p).ToList();
        var invalid = await client.PutAsync($"/api/plans/{planId}/placements", new { expectedVersion = version, placements = outside });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.EndsWith("/invalid-layout", problem.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Contains("left wall", problem.GetProperty("errors").EnumerateObject().First().Value[0].GetString(), StringComparison.Ordinal);

        var validation = await client.PostAsync($"/api/plans/{planId}/validate", new { placements = outside });
        Assert.Equal(HttpStatusCode.OK, validation.StatusCode);
        Assert.False((await validation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isValid").GetBoolean());

        var missing = await client.PutAsync($"/api/plans/{planId}/placements", new { expectedVersion = version, placements = placements.Skip(1) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);

        var saved = await client.PutAsync($"/api/plans/{planId}/placements", new { expectedVersion = version, placements });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var savedPlan = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(savedPlan.GetProperty("isManuallyEdited").GetBoolean());
        Assert.Equal(version + 1, savedPlan.GetProperty("version").GetInt32());

        var stale = await client.PutAsync($"/api/plans/{planId}/placements", new { expectedVersion = version, placements });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(version + 1, (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("currentVersion").GetInt32());

        var reset = await client.PostAsync($"/api/plans/{planId}/reset", new { expectedVersion = version + 1 });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isManuallyEdited").GetBoolean());

        var progress = await client.PutAsync($"/api/plans/{planId}/progress", new { loadedInstanceIds = new[] { placements[0].InstanceId, placements[1].InstanceId } });
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);
        var stored = await http.GetFromJsonAsync<JsonElement>($"/api/plans/{planId}/progress");
        Assert.Equal(2, stored.GetProperty("loadedInstanceIds").GetArrayLength());
        var bogus = await client.PutAsync($"/api/plans/{planId}/progress", new { loadedInstanceIds = BogusInstanceIds });
        Assert.Equal(HttpStatusCode.BadRequest, bogus.StatusCode);
    }

    [Fact]
    public async Task ShareLinksResolveExpireRevokeAndHideOwnerData()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var (projectId, planId) = await PlanningFixtures.CreateProjectWithPlanAsync(client, http, JobTimeout);

        var badExpiry = await client.PostAsync($"/api/projects/{projectId}/shares", new { expiresInDays = 3 });
        Assert.Equal(HttpStatusCode.BadRequest, badExpiry.StatusCode);

        var created = await client.PostAsync($"/api/projects/{projectId}/shares", new { expiresInDays = 7 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var share = await created.Content.ReadFromJsonAsync<JsonElement>();
        var token = share.GetProperty("token").GetString()!;
        Assert.True(token.Length >= 40);

        using var anonymous = factory.CreateApiHttpClient();
        var resolved = await anonymous.GetAsync($"/api/share/{token}");
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal("noindex, nofollow", resolved.Headers.GetValues("X-Robots-Tag").Single());
        var body = await resolved.Content.ReadAsStringAsync();
        var shared = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal(planId, shared.GetProperty("plan").GetProperty("id").GetGuid());
        Assert.DoesNotContain("@example.com", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Private note", body, StringComparison.Ordinal);
        Assert.DoesNotContain(projectId.ToString(), body, StringComparison.OrdinalIgnoreCase);

        var mutate = await anonymous.PostAsJsonAsync($"/api/plans/{planId}/reset", new { expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, mutate.StatusCode);
        var anonymousClient = new ApiClient(anonymous);
        var mutateWithCsrf = await anonymousClient.PostAsync($"/api/plans/{planId}/reset", new { expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.Unauthorized, mutateWithCsrf.StatusCode);

        var list = await http.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/shares");
        Assert.Equal(1, list.GetProperty("items").GetArrayLength());
        Assert.False(list.GetProperty("items")[0].TryGetProperty("token", out _));

        var unknown = await anonymous.GetAsync($"/api/share/{new string('x', 43)}");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromDays(8));
        var expired = await anonymous.GetAsync($"/api/share/{token}");
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.Equal(StripTrace(await unknown.Content.ReadAsStringAsync()), StripTrace(await expired.Content.ReadAsStringAsync()));

        var second = await (await client.PostAsync($"/api/projects/{projectId}/shares", new { expiresInDays = 30 })).Content.ReadFromJsonAsync<JsonElement>();
        var secondToken = second.GetProperty("token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/share/{secondToken}")).StatusCode);
        var revoke = await client.DeleteAsync($"/api/projects/{projectId}/shares/{second.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/share/{secondToken}")).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var rawTokens = new[] { token, secondToken };
        Assert.All(await database.ShareLinks.ToListAsync(), link => Assert.DoesNotContain(link.TokenHash, rawTokens));

        for (var attempt = 0; attempt < 30; attempt++)
        {
            await anonymous.GetAsync($"/api/share/{secondToken}");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await anonymous.GetAsync($"/api/share/{secondToken}")).StatusCode);
    }

    [Fact]
    public async Task ExportRoundTripsAndInvalidImportCreatesNothing()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var (projectId, _) = await PlanningFixtures.CreateProjectWithPlanAsync(client, http, JobTimeout);

        var export = await http.GetAsync($"/api/projects/{projectId}/export");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.StartsWith("attachment", export.Content.Headers.ContentDisposition?.ToString(), StringComparison.Ordinal);
        var document = await export.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("movestack.export/1", document.GetProperty("schema").GetString());
        Assert.Equal(19, document.GetProperty("selectedPlan").GetProperty("placements").GetArrayLength());

        var imported = await client.PostAsync("/api/projects/import", new { document, name = "Imported copy" });
        Assert.Equal(HttpStatusCode.Created, imported.StatusCode);
        var importedProject = await imported.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Imported copy", importedProject.GetProperty("name").GetString());
        var importedPlanId = importedProject.GetProperty("selectedPlanId").GetGuid();
        var importedPlan = await http.GetFromJsonAsync<JsonElement>($"/api/plans/{importedPlanId}");
        Assert.Equal(19, importedPlan.GetProperty("placements").GetArrayLength());

        var broken = JsonSerializer.Deserialize<JsonElement>(document.GetRawText().Replace("\"widthMm\":450", "\"widthMm\":-1", StringComparison.Ordinal));
        var rejected = await client.PostAsync("/api/projects/import", new { document = broken });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        var wrongSchema = JsonSerializer.Deserialize<JsonElement>(document.GetRawText().Replace("movestack.export/1", "movestack.export/9", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/projects/import", new { document = wrongSchema })).StatusCode);

        var overlapping = JsonSerializer.Deserialize<JsonElement>(System.Text.RegularExpressions.Regex.Replace(document.GetRawText(), "\"x\":\\d+", "\"x\":0"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/projects/import", new { document = overlapping })).StatusCode);

        // Sixth import inside one minute from the same client: the `import` rate limit applies.
        var limited = await client.PostAsync("/api/projects/import", new { document, name = "Sixth" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        var list = await http.GetFromJsonAsync<JsonElement>("/api/projects");
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        Assert.Equal(2, await database.Projects.CountAsync());
        Assert.Equal(2, await database.CargoSpaces.CountAsync());
        Assert.Equal(1, await database.Plans.CountAsync(plan => plan.Id == importedPlanId));
    }

    [Fact]
    public async Task PlanningEndpointsCannotBeCrossedByOtherOwners()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var ownerHttp = factory.CreateApiHttpClient();
        using var otherHttp = factory.CreateApiHttpClient();
        var owner = new ApiClient(ownerHttp);
        var other = new ApiClient(otherHttp);
        var (projectId, planId) = await PlanningFixtures.CreateProjectWithPlanAsync(owner, ownerHttp, JobTimeout);
        var jobId = (await ownerHttp.GetFromJsonAsync<JsonElement>($"/api/plans/{planId}")).GetProperty("jobId").GetGuid();
        var share = await (await owner.PostAsync($"/api/projects/{projectId}/shares", new { expiresInDays = 1 })).Content.ReadFromJsonAsync<JsonElement>();
        await other.PostAsync("/api/session/guest");

        var attempts = new (string Method, string Path, object? Body)[]
        {
            ("GET", $"/api/plans/{planId}", null),
            ("GET", $"/api/optimizations/{jobId}", null),
            ("POST", $"/api/optimizations/{jobId}/cancel", null),
            ("POST", $"/api/projects/{projectId}/optimizations", new { seed = 1, force = true }),
            ("GET", $"/api/projects/{projectId}/optimizations", null),
            ("PUT", $"/api/plans/{planId}/placements", new { expectedVersion = 1, placements = Array.Empty<object>() }),
            ("POST", $"/api/plans/{planId}/validate", new { placements = Array.Empty<object>() }),
            ("POST", $"/api/plans/{planId}/reset", new { expectedVersion = 1 }),
            ("GET", $"/api/plans/{planId}/progress", null),
            ("PUT", $"/api/plans/{planId}/progress", new { loadedInstanceIds = Array.Empty<string>() }),
            ("PUT", $"/api/projects/{projectId}/selected-plan", new { expectedVersion = 1, planId }),
            ("GET", $"/api/projects/{projectId}/export", null),
            ("GET", $"/api/projects/{projectId}/shares", null),
            ("POST", $"/api/projects/{projectId}/shares", new { expiresInDays = 7 }),
            ("DELETE", $"/api/projects/{projectId}/shares/{share.GetProperty("id").GetGuid()}", null)
        };
        foreach (var (method, path, body) in attempts)
        {
            var response = await other.SendAsync(new HttpMethod(method), path, body);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path} returned {(int)response.StatusCode}");
        }

        var stillThere = await ownerHttp.GetAsync($"/api/plans/{planId}");
        Assert.Equal(HttpStatusCode.OK, stillThere.StatusCode);
    }

    [Fact]
    public async Task ImpossibleItemsCompleteWithReasonsAndDemoEndpointSeedsAProject()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connection);
        using var http = factory.CreateApiHttpClient();
        var client = new ApiClient(http);
        var document = PlanningFixtures.LoadExample("impossible-item.json");
        var imported = await (await client.PostAsync("/api/projects/import", new { document })).Content.ReadFromJsonAsync<JsonElement>();
        var projectId = imported.GetProperty("id").GetGuid();
        var started = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        var job = await PlanningFixtures.WaitForJobAsync(http, (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(), JobTimeout);
        Assert.Equal("succeeded", job.GetProperty("status").GetString(), ignoreCase: true);
        var top = job.GetProperty("candidates")[0];
        var reasons = top.GetProperty("unplaced").EnumerateArray().Select(item => item.GetProperty("reason").GetString()).ToArray();
        Assert.Contains("exceedsInterior", reasons);
        Assert.Contains("payloadExceeded", reasons);
        Assert.All(top.GetProperty("unplaced").EnumerateArray(), item => Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("message").GetString())));

        var demo = await client.PostAsync("/api/projects/demo");
        Assert.Equal(HttpStatusCode.Created, demo.StatusCode);
        var demoBody = await demo.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Studio apartment into a medium van", demoBody.GetProperty("project").GetProperty("name").GetString());
        var demoJob = await PlanningFixtures.WaitForJobAsync(http, demoBody.GetProperty("job").GetProperty("id").GetGuid(), JobTimeout);
        Assert.Equal("succeeded", demoJob.GetProperty("status").GetString(), ignoreCase: true);
    }

    private static string StripTrace(string problemJson) =>
        System.Text.RegularExpressions.Regex.Replace(problemJson, "\"traceId\":\"[^\"]*\"", string.Empty);

    private sealed record PlacementBody(string InstanceId, int X, int Y, int Z, int Rotation);
}

internal static class PlanningFixtures
{
    public static JsonElement LoadExample(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", file);
        return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path));
    }

    public static async Task<JsonElement> CreateDemoLikeProjectAsync(ApiClient client)
    {
        var document = LoadExample("studio-move.json");
        var withPrivateNote = JsonSerializer.Deserialize<JsonElement>(System.Text.RegularExpressions.Regex.Replace(document.GetRawText(), "\"notes\":\\s*null", "\"notes\": \"Private note\""));
        var response = await client.PostAsync("/api/projects/import", new { document = withPrivateNote });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<(Guid ProjectId, Guid PlanId)> CreateProjectWithPlanAsync(ApiClient client, HttpClient http, TimeSpan timeout)
    {
        var project = await CreateDemoLikeProjectAsync(client);
        var projectId = project.GetProperty("id").GetGuid();
        var started = await client.PostAsync($"/api/projects/{projectId}/optimizations", new { seed = 1, force = false });
        var jobId = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var job = await WaitForJobAsync(http, jobId, timeout);
        Assert.Equal("succeeded", job.GetProperty("status").GetString(), ignoreCase: true);
        return (projectId, job.GetProperty("candidates")[0].GetProperty("id").GetGuid());
    }

    public static async Task<JsonElement> WaitForJobAsync(HttpClient http, Guid jobId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var job = await http.GetFromJsonAsync<JsonElement>($"/api/optimizations/{jobId}");
            var status = job.GetProperty("status").GetString()!;
            if (!string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase) && !string.Equals(status, "running", StringComparison.OrdinalIgnoreCase))
            {
                return job;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Job {jobId} still {status} after {timeout}.");
            }

            await Task.Delay(200);
        }
    }

    public static OptimizationJob RunningJob(Guid projectId, int attempt, DateTime now) => new()
    {
        ProjectId = projectId,
        Status = JobStatus.Running,
        Stage = "trying_layouts",
        Fingerprint = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
        Seed = attempt,
        AlgorithmVersion = "ep-v1",
        Attempt = attempt,
        CreatedAt = now,
        StartedAt = now,
        InputSnapshotJson = "{}"
    };
}
