using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MoveStack.Api.Infrastructure;

public static class ProblemTypes
{
    public const string NotFound = "https://movestack.local/problems/not-found";
    public const string Validation = "https://movestack.local/problems/validation";
    public const string Conflict = "https://movestack.local/problems/conflict";
    public const string Antiforgery = "https://movestack.local/problems/antiforgery";
    public const string Unauthorized = "https://movestack.local/problems/unauthorized";
    public const string RateLimited = "https://movestack.local/problems/rate-limited";
    public const string InvalidLayout = "https://movestack.local/problems/invalid-layout";
}

public sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IWebHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var isBadRequest = exception is BadHttpRequestException or JsonException;
        var status = isBadRequest ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
        httpContext.Response.StatusCode = status;
        var details = new ProblemDetails
        {
            Status = status,
            Type = isBadRequest ? ProblemTypes.Validation : "https://movestack.local/problems/internal-error",
            Title = isBadRequest ? "The request was invalid." : "An unexpected error occurred.",
            Detail = !isBadRequest && environment.IsDevelopment() ? exception.Message : null
        };
        details.Extensions["traceId"] = httpContext.TraceIdentifier;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = details,
            Exception = exception
        });
    }
}

public sealed class AntiforgeryValidationMiddleware(RequestDelegate next)
{
    private static readonly HashSet<string> UnsafeMethods =
        [HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete];

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        // Every unsafe /api request carries the double-submit token. The SignalR negotiate POST under
        // /hubs is exempt: it is same-origin, read-only (it only opens a progress channel), and the hub
        // re-checks ownership before joining a job group.
        if (context.Request.Path.StartsWithSegments("/api") && UnsafeMethods.Contains(context.Request.Method))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    type: ProblemTypes.Antiforgery,
                    title: "Antiforgery validation failed.")
                    .ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }
}
