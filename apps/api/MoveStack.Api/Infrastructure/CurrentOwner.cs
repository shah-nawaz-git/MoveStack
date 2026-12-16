using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using MoveStack.Api.Configuration;
using MoveStack.Application.GuestSessions;
using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;

namespace MoveStack.Api.Infrastructure;

public sealed class CurrentOwner(
    IHttpContextAccessor httpContextAccessor,
    IGuestSessionService guestSessions,
    IWebHostEnvironment environment,
    IOptions<MoveStackOptions> options) : ICurrentOwner
{
    private GuestSession? _guestSession;

    public OwnerKey Current { get; private set; }
    public DateTime? GuestExpiresAt => _guestSession?.ExpiresAt;

    public void Initialize(Guid? userId, GuestSession? guestSession)
    {
        _guestSession = guestSession;
        Current = new OwnerKey(userId, guestSession?.Id);
    }

    public async Task<OwnerKey> EnsureGuestAsync(CancellationToken cancellationToken)
    {
        if (_guestSession is not null)
        {
            return Current;
        }

        var created = await guestSessions.CreateAsync(cancellationToken);
        _guestSession = created.Session;
        Current = new OwnerKey(Current.UserId, created.Session.Id);
        AppendGuestCookie(created.Token);
        return Current;
    }

    public void AppendGuestCookie(string token)
    {
        var response = httpContextAccessor.HttpContext?.Response
            ?? throw new InvalidOperationException("Guest cookies require an active request.");
        response.Cookies.Append("ms_guest", token, CreateGuestCookieOptions());
    }

    public void DeleteGuestCookie()
    {
        httpContextAccessor.HttpContext?.Response.Cookies.Delete("ms_guest", CreateGuestCookieOptions());
    }

    private CookieOptions CreateGuestCookieOptions() => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        // Mirrors the auth/CSRF cookie policy: Secure unless Development, or SameAsRequest when configured.
        Secure = options.Value.ResolveCookieSecurePolicy(environment) == CookieSecurePolicy.Always
            || (httpContextAccessor.HttpContext?.Request.IsHttps ?? false),
        IsEssential = true,
        MaxAge = TimeSpan.FromDays(30),
        Path = "/"
    };
}

public sealed class GuestSessionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        CurrentOwner currentOwner,
        IGuestSessionService guestSessions,
        TimeProvider timeProvider)
    {
        Guid? userId = null;
        var userIdValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdValue, out var parsedUserId))
        {
            userId = parsedUserId;
        }

        GuestSession? guestSession = null;
        if (context.Request.Cookies.TryGetValue("ms_guest", out var token))
        {
            guestSession = await guestSessions.ResolveAsync(token, context.RequestAborted);
            if (guestSession is null)
            {
                currentOwner.DeleteGuestCookie();
            }
            else
            {
                var shouldSlide = guestSession.LastSeenAt < timeProvider.GetUtcNow().UtcDateTime.AddHours(-1);
                await guestSessions.TouchAsync(guestSession, context.RequestAborted);
                if (shouldSlide)
                {
                    currentOwner.AppendGuestCookie(token);
                }
            }
        }

        currentOwner.Initialize(userId, guestSession);
        await next(context);
    }
}
