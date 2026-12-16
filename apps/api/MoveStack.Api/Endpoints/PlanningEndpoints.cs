using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MoveStack.Api.Configuration;
using MoveStack.Api.Infrastructure;
using MoveStack.Application.Ownership;
using MoveStack.Application.Planning;
using MoveStack.Application.Projects;
using MoveStack.Application.Transfer;

namespace MoveStack.Api.Endpoints;

public sealed record ImportRequest(ExportDocument Document, string? Name);

public static class PlanningEndpoints
{
    public static void MapPlanning(this RouteGroupBuilder api)
    {
        var projects = api.MapGroup("/projects");

        projects.MapPost("/{id:guid}/optimizations", async (
            Guid id,
            StartOptimizationRequest? request,
            ICurrentOwner owner,
            OptimizationUseCases useCases,
            CancellationToken ct) =>
        {
            var result = await useCases.StartAsync(owner.Current, id, request ?? new StartOptimizationRequest(null, false), ct);
            if (!result.IsSuccess)
            {
                return ApiResultMapper.FromError(result.Error!);
            }

            var outcome = result.Value!;
            return outcome.Created
                ? Results.Accepted($"/api/optimizations/{outcome.Job.Id}", outcome.Job)
                : Results.Ok(outcome.Job);
        }).RequireRateLimiting("optimize");

        projects.MapGet("/{id:guid}/optimizations", async (Guid id, ICurrentOwner owner, OptimizationUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ListAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(new { items = result.Value }) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPut("/{id:guid}/selected-plan", async (Guid id, SelectPlanRequest request, ICurrentOwner owner, PlanUseCases useCases, GetProject getProject, CancellationToken ct) =>
        {
            var result = await useCases.SelectAsync(owner.Current, id, request, ct);
            if (!result.IsSuccess)
            {
                return ApiResultMapper.FromError(result.Error!);
            }

            var detail = await getProject.ExecuteAsync(owner.Current, id, ct);
            return detail.IsSuccess ? Results.Ok(detail.Value) : ApiResultMapper.FromError(detail.Error!);
        });

        projects.MapPost("/{id:guid}/shares", async (Guid id, CreateShareRequest request, ICurrentOwner owner, ShareUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.CreateAsync(owner.Current, id, request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/projects/{id}/shares/{result.Value!.Id}", result.Value)
                : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapGet("/{id:guid}/shares", async (Guid id, ICurrentOwner owner, ShareUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ListAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(new { items = result.Value }) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapDelete("/{id:guid}/shares/{shareId:guid}", async (Guid id, Guid shareId, ICurrentOwner owner, ShareUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.RevokeAsync(owner.Current, id, shareId, ct);
            return result.IsSuccess ? Results.NoContent() : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapGet("/{id:guid}/export", async (Guid id, HttpContext context, ICurrentOwner owner, TransferUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ExportAsync(owner.Current, id, ct);
            if (!result.IsSuccess)
            {
                return ApiResultMapper.FromError(result.Error!);
            }

            var safeName = string.Concat(result.Value!.Project.Name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')).Trim();
            context.Response.Headers.ContentDisposition = $"attachment; filename=\"movestack-{(safeName.Length == 0 ? "project" : safeName)}.json\"";
            return Results.Json(result.Value, PlanJson.Options);
        });

        projects.MapPost("/import", async (
            HttpContext context,
            ICurrentOwner owner,
            TransferUseCases useCases,
            CancellationToken ct) =>
        {
            if (context.Request.ContentLength is > TransferUseCases.MaxImportBytes)
            {
                return ImportTooLarge();
            }

            ImportRequest? request;
            try
            {
                using var buffer = new MemoryStream();
                await context.Request.Body.CopyToAsync(buffer, ct);
                if (buffer.Length > TransferUseCases.MaxImportBytes)
                {
                    return ImportTooLarge();
                }

                buffer.Position = 0;
                request = await JsonSerializer.DeserializeAsync<ImportRequest>(buffer, PlanJson.Options, ct);
            }
            catch (JsonException)
            {
                request = null;
            }

            if (request?.Document is null)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]> { ["document"] = ["The file is not a valid MoveStack export."] },
                    statusCode: StatusCodes.Status400BadRequest,
                    type: ProblemTypes.Validation,
                    title: "Import failed.");
            }

            var ownerKey = owner.Current.IsAnonymous ? await owner.EnsureGuestAsync(ct) : owner.Current;
            var result = await useCases.ImportAsync(ownerKey, request.Document, request.Name, ct);
            return result.IsSuccess
                ? Results.Created($"/api/projects/{result.Value!.Id}", result.Value)
                : ApiResultMapper.FromError(result.Error!);
        }).RequireRateLimiting("import");

        projects.MapPost("/demo", async (
            ICurrentOwner owner,
            TransferUseCases transfer,
            OptimizationUseCases optimizations,
            IOptions<MoveStackOptions> options,
            CancellationToken ct) =>
        {
            if (!options.Value.SeedDemo)
            {
                return Results.Problem(statusCode: StatusCodes.Status404NotFound, type: ProblemTypes.NotFound, title: "The demo project is disabled.");
            }

            var document = DemoProject.Load();
            var ownerKey = owner.Current.IsAnonymous ? await owner.EnsureGuestAsync(ct) : owner.Current;
            var imported = await transfer.ImportAsync(ownerKey, document, null, ct);
            if (!imported.IsSuccess)
            {
                return ApiResultMapper.FromError(imported.Error!);
            }

            var started = await optimizations.StartAsync(ownerKey, imported.Value!.Id, new StartOptimizationRequest(null, false), ct);
            return started.IsSuccess
                ? Results.Created($"/api/projects/{imported.Value.Id}", new { project = imported.Value, job = started.Value!.Job })
                : ApiResultMapper.FromError(started.Error!);
        }).RequireRateLimiting("import");

        var optimizations = api.MapGroup("/optimizations");
        optimizations.MapGet("/{id:guid}", async (Guid id, ICurrentOwner owner, OptimizationUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.GetAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        optimizations.MapPost("/{id:guid}/cancel", async (Guid id, ICurrentOwner owner, OptimizationUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.CancelAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        var plans = api.MapGroup("/plans");
        plans.MapGet("/{id:guid}", async (Guid id, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.GetAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        plans.MapPost("/{id:guid}/validate", async (Guid id, ValidatePlacementsRequest request, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ValidateAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        plans.MapPut("/{id:guid}/placements", async (Guid id, SavePlacementsRequest request, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.SavePlacementsAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        plans.MapPost("/{id:guid}/reset", async (Guid id, ResetPlanRequest request, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ResetAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        plans.MapGet("/{id:guid}/progress", async (Guid id, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.GetProgressAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        plans.MapPut("/{id:guid}/progress", async (Guid id, SaveLoadingProgressRequest request, ICurrentOwner owner, PlanUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.SaveProgressAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        api.MapGet("/share/{token}", async (string token, HttpContext context, ShareUseCases useCases, CancellationToken ct) =>
        {
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            context.Response.Headers.CacheControl = "no-store";
            var result = await useCases.ResolveAsync(token, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        }).RequireRateLimiting("share-resolve").AllowAnonymous();
    }

    private static IResult ImportTooLarge() => Results.Problem(
        statusCode: StatusCodes.Status413PayloadTooLarge,
        type: ProblemTypes.Validation,
        title: "The import file is too large.",
        detail: $"Imports are limited to {TransferUseCases.MaxImportBytes / 1024} KiB.");
}

public static class DemoProject
{
    private static readonly Lazy<ExportDocument> Document = new(() =>
    {
        using var stream = typeof(DemoProject).Assembly.GetManifestResourceStream("MoveStack.Api.examples.studio-move.json")
            ?? throw new InvalidOperationException("The embedded demo project is missing.");
        return JsonSerializer.Deserialize<ExportDocument>(stream, PlanJson.Options)
            ?? throw new InvalidOperationException("The embedded demo project is empty.");
    });

    public static ExportDocument Load() => Document.Value;
}
