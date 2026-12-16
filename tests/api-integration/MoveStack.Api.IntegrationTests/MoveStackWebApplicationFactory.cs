using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using MoveStack.Infrastructure;
using MoveStack.Infrastructure.GuestSessions;
using Serilog.Core;
using Serilog.Events;

namespace MoveStack.Api.IntegrationTests;

public sealed class MoveStackWebApplicationFactory(
    string connectionString,
    FakeTimeProvider? fakeTimeProvider = null,
    bool workerEnabled = true,
    IDictionary<string, string?>? extraConfiguration = null,
    string environment = "Testing") : WebApplicationFactory<Program>
{
    public FakeTimeProvider TimeProvider { get; } = fakeTimeProvider
        ?? new FakeTimeProvider(DateTimeOffset.UtcNow);
    public IList<string> LogMessages { get; } = new List<string>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["MoveStack:GuestSweepInterval"] = "01:00:00",
                ["MoveStack:OptimizationWorkerEnabled"] = workerEnabled ? "true" : "false",
                ["MoveStack:SeedDemo"] = "true"
            });
            if (extraConfiguration is not null)
            {
                configuration.AddInMemoryCollection(extraConfiguration);
            }
        });
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(TimeProvider);
            services.AddSingleton<ILogEventSink>(new TestLogSink(LogMessages));
            var sweeper = services.FirstOrDefault(descriptor => descriptor.ImplementationType == typeof(GuestSessionSweeper));
            if (sweeper is not null)
            {
                services.Remove(sweeper);
            }
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Migrate before the host (and its background worker) starts, mirroring the Compose
        // `migrate` service that runs ahead of the API container.
        var options = new DbContextOptionsBuilder<MoveStackDbContext>().UseNpgsql(connectionString).Options;
        using (var database = new MoveStackDbContext(options))
        {
            database.Database.Migrate();
        }

        return base.CreateHost(builder);
    }

    public HttpClient CreateApiHttpClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });

    private sealed class TestLogSink(IList<string> messages) : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            lock (messages)
            {
                messages.Add(logEvent.RenderMessage(CultureInfo.InvariantCulture));
            }
        }
    }
}
