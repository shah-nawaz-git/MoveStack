namespace MoveStack.Api.Configuration;

public sealed class MoveStackOptions
{
    public const string SectionName = "MoveStack";

    public bool MigrateOnStartup { get; set; }
    public bool SeedDemo { get; set; }
    public bool TrustForwardedHeaders { get; set; }

    /// <summary>
    /// Cookie Secure policy for the auth, guest and CSRF cookies. <c>Always</c> (default outside
    /// Development) requires TLS on the request as seen by Kestrel — or a trusted proxy that forwards
    /// <c>X-Forwarded-Proto: https</c>. <c>SameAsRequest</c> is for plain-HTTP localhost deployments
    /// such as the bundled Compose stack, where browsers treat http://localhost as a secure context.
    /// </summary>
    public string SecureCookies { get; set; } = "Always";

    public CookieSecurePolicy CookieSecurePolicy => string.Equals(SecureCookies, "SameAsRequest", StringComparison.OrdinalIgnoreCase)
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    public CookieSecurePolicy ResolveCookieSecurePolicy(IHostEnvironment environment) =>
        environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy;
    public TimeSpan GuestSweepInterval { get; set; } = TimeSpan.FromHours(1);
    public int OptimizerTimeBudgetSeconds { get; set; } = 10;
}
