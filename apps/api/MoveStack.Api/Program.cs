using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MoveStack.Api.Configuration;
using MoveStack.Api.Endpoints;
using MoveStack.Api.Hubs;
using MoveStack.Api.Infrastructure;
using MoveStack.Application.Accounts;
using MoveStack.Application.GuestSessions;
using MoveStack.Application.Items;
using MoveStack.Application.Ownership;
using MoveStack.Application.Planning;
using MoveStack.Application.Projects;
using MoveStack.Application.Transfer;
using MoveStack.Infrastructure;
using MoveStack.Infrastructure.GuestSessions;
using MoveStack.Infrastructure.Planning;
using MoveStack.Infrastructure.Projects;
using Serilog;
using Serilog.Formatting.Json;

const string CorrelationIdHeader = "X-Correlation-ID";

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((_, services, configuration) =>
{
    configuration
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console(new JsonFormatter());
    foreach (var sink in services.GetServices<Serilog.Core.ILogEventSink>())
    {
        configuration.WriteTo.Sink(sink);
    }
});

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1024 * 1024);
builder.Services.Configure<MoveStackOptions>(
    builder.Configuration.GetSection(MoveStackOptions.SectionName));
builder.Services.Configure<GuestSessionOptions>(options =>
    options.SweepInterval = builder.Configuration.GetValue(
        "MoveStack:GuestSweepInterval",
        TimeSpan.FromHours(1)));
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddOpenApi("v1");
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<MoveStackDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<MoveStackDbContext>()
    .AddDefaultTokenProviders();
builder.Services.AddAuthorization();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "ms_auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.Events = new CookieAuthenticationEvents
    {
        OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        },
        OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
    };
});
// Development uses SameAsRequest so plain http://localhost works; otherwise MoveStack:SecureCookies decides.
// Resolved from DI (not builder.Configuration) so host-level configuration overrides apply.
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<IOptions<MoveStackOptions>, IWebHostEnvironment>((options, moveStack, environment) =>
        options.Cookie.SecurePolicy = moveStack.Value.ResolveCookieSecurePolicy(environment));
builder.Services.AddOptions<AntiforgeryOptions>()
    .Configure<IOptions<MoveStackOptions>, IWebHostEnvironment>((options, moveStack, environment) =>
        options.Cookie.SecurePolicy = moveStack.Value.ResolveCookieSecurePolicy(environment));
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "ms_csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services
    .AddHealthChecks()
    .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), tags: ["live"])
    .AddNpgSql(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("Default")!,
        name: "postgres",
        tags: ["ready"]);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        await Results.Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                type: ProblemTypes.RateLimited,
                title: "Too many requests.")
            .ExecuteAsync(context.HttpContext);
    };
    options.AddPolicy("auth", context => FixedWindow(context, 10));
    options.AddPolicy("share-resolve", context => FixedWindow(context, 30));
    options.AddPolicy("import", context => FixedWindow(context, 5));
    options.AddPolicy("optimize", context => FixedWindow(context, 12));
});

builder.Services.AddScoped<CurrentOwner>();
builder.Services.AddScoped<ICurrentOwner>(services => services.GetRequiredService<CurrentOwner>());
builder.Services.AddScoped<IGuestSessionService, GuestSessionService>();
builder.Services.AddScoped<IProjectStore, ProjectStore>();
builder.Services.AddHostedService<GuestSessionSweeper>();
builder.Services.AddScoped<CreateProject>();
builder.Services.AddScoped<ListProjects>();
builder.Services.AddScoped<GetProject>();
builder.Services.AddScoped<UpdateProject>();
builder.Services.AddScoped<UpdateCargoSpace>();
builder.Services.AddScoped<DeleteProject>();
builder.Services.AddScoped<DuplicateProject>();
builder.Services.AddScoped<ClaimGuestProjects>();
builder.Services.AddScoped<DeleteAccount>();
builder.Services.AddScoped<ItemTypeUseCases>();
builder.Services.AddSingleton<ItemInputValidator>();
builder.Services.AddSingleton<CargoSpaceInputValidator>();
builder.Services.AddScoped<IPlanningStore, PlanningStore>();
builder.Services.AddScoped<OptimizationUseCases>();
builder.Services.AddScoped<PlanUseCases>();
builder.Services.AddScoped<ShareUseCases>();
builder.Services.AddScoped<TransferUseCases>();
builder.Services.AddSingleton<JobQueueSignal>();
builder.Services.AddScoped<IOptimizationNotifier, SignalROptimizationNotifier>();
builder.Services.Configure<OptimizationWorkerOptions>(options =>
{
    options.Enabled = builder.Configuration.GetValue("MoveStack:OptimizationWorkerEnabled", true);
    options.TimeBudget = TimeSpan.FromSeconds(Math.Clamp(
        builder.Configuration.GetValue("MoveStack:OptimizerTimeBudgetSeconds", 10), 1, 60));
});
builder.Services.AddHostedService<OptimizationWorker>();
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 16 * 1024);
builder.Services.AddSingleton<CreateProjectRequestValidator>();
builder.Services.AddSingleton<UpdateProjectRequestValidator>();
builder.Services.AddSingleton<UpdateCargoSpaceRequestValidator>();
builder.Services.AddSingleton<ProjectPageValidator>();

var app = builder.Build();
var moveStackOptions = app.Services.GetRequiredService<IOptions<MoveStackOptions>>().Value;
if (moveStackOptions.TrustForwardedHeaders)
{
    var forwardedHeaders = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };
    forwardedHeaders.KnownIPNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
    app.UseForwardedHeaders(forwardedHeaders);
}

app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers[CorrelationIdHeader].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId))
    {
        correlationId = Guid.CreateVersion7().ToString();
    }

    context.TraceIdentifier = correlationId;
    context.Response.Headers[CorrelationIdHeader] = correlationId;
    await next(context);
});
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; worker-src 'self' blob:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        return Task.CompletedTask;
    });

    await next(context);
});
app.UseSerilogRequestLogging();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<GuestSessionMiddleware>();
app.UseMiddleware<AntiforgeryValidationMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json");
}

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live")
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});
app.MapMoveStackApi();
app.MapHub<OptimizationHub>("/hubs/optimization");

var migrateOnly = args.Contains("--migrate", StringComparer.Ordinal);
if (migrateOnly || moveStackOptions.MigrateOnStartup)
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
    await database.Database.MigrateAsync();

    if (migrateOnly)
    {
        return;
    }
}

await app.RunAsync();

static RateLimitPartition<string> FixedWindow(HttpContext context, int permitLimit)
{
    var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = permitLimit,
        QueueLimit = 0,
        Window = TimeSpan.FromMinutes(1),
        AutoReplenishment = true
    });
}

public partial class Program;
