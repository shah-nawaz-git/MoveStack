using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using MoveStack.Api.Infrastructure;
using MoveStack.Application.Accounts;
using MoveStack.Application.Common;
using MoveStack.Application.Items;
using MoveStack.Application.Ownership;
using MoveStack.Application.Presets;
using MoveStack.Application.Projects;
using MoveStack.Infrastructure;

namespace MoveStack.Api.Endpoints;

public sealed record RegisterRequest(string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public static class ApiEndpoints
{
    public static void MapMoveStackApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        MapSession(api);
        MapAccounts(api);
        MapPresets(api);
        MapProjects(api);
        api.MapPlanning();

        if (app.Environment.IsEnvironment("Testing"))
        {
            api.MapGet("/test/throw", ThrowForTest);
        }
    }

    private static void MapSession(RouteGroupBuilder api)
    {
        api.MapGet("/antiforgery/token", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { token = tokens.RequestToken });
        });

        api.MapGet("/session", async (
            HttpContext context,
            IAntiforgery antiforgery,
            CurrentOwner owner,
            UserManager<ApplicationUser> userManager) =>
        {
            var csrfToken = antiforgery.GetAndStoreTokens(context).RequestToken;
            if (owner.Current.UserId is { } userId)
            {
                var user = await userManager.FindByIdAsync(userId.ToString());
                return Results.Ok(new
                {
                    kind = "user",
                    user = user is null ? null : new { user.Id, user.Email, user.CreatedAt },
                    guest = owner.GuestExpiresAt is null ? null : new { expiresAt = owner.GuestExpiresAt },
                    csrfToken
                });
            }

            if (owner.Current.GuestSessionId is not null)
            {
                return Results.Ok(new
                {
                    kind = "guest",
                    user = (object?)null,
                    guest = new { expiresAt = owner.GuestExpiresAt },
                    csrfToken
                });
            }

            return Results.Ok(new
            {
                kind = "anonymous",
                user = (object?)null,
                guest = (object?)null,
                csrfToken
            });
        });

        api.MapPost("/session/guest", async (CurrentOwner owner, CancellationToken cancellationToken) =>
        {
            await owner.EnsureGuestAsync(cancellationToken);
            return Results.Ok(new { expiresAt = owner.GuestExpiresAt });
        });
    }

    private static void MapAccounts(RouteGroupBuilder api)
    {
        api.MapPost("/account/register", async (
            RegisterRequest request,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            TimeProvider timeProvider) =>
        {
            var user = new ApplicationUser
            {
                UserName = request.Email,
                Email = request.Email,
                CreatedAt = timeProvider.GetUtcNow().UtcDateTime
            };
            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(error => error.Code.StartsWith("Duplicate", StringComparison.Ordinal)))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        type: ProblemTypes.Validation,
                        title: "Registration failed.",
                        detail: "Registration could not be completed with these details.");
                }

                var errors = result.Errors
                    .GroupBy(error => error.Code.Contains("Password", StringComparison.OrdinalIgnoreCase) ? "password" : "email")
                    .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
                return Results.ValidationProblem(
                    errors,
                    statusCode: StatusCodes.Status400BadRequest,
                    type: ProblemTypes.Validation,
                    title: "Registration failed.");
            }

            await signInManager.SignInAsync(user, isPersistent: true);
            return Results.Created("/api/session", new { user.Id, user.Email, user.CreatedAt });
        }).RequireRateLimiting("auth");

        api.MapPost("/account/login", async (
            LoginRequest request,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager) =>
        {
            var user = await userManager.FindByEmailAsync(request.Email);
            if (user is null)
            {
                return InvalidCredentials();
            }

            var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
            if (!result.Succeeded)
            {
                return InvalidCredentials();
            }

            await signInManager.SignInAsync(user, isPersistent: true);
            return Results.Ok();
        }).RequireRateLimiting("auth");

        api.MapPost("/account/logout", async (SignInManager<ApplicationUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.NoContent();
        });

        api.MapPost("/account/password", async (
            ChangePasswordRequest request,
            ClaimsPrincipal principal,
            UserManager<ApplicationUser> userManager) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null)
            {
                return Unauthorized();
            }

            var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(error => error.Description).ToArray() },
                    statusCode: StatusCodes.Status400BadRequest,
                    type: ProblemTypes.Validation,
                    title: "Password change failed.");
            }

            return Results.NoContent();
        });

        api.MapPost("/account/claim-guest-projects", async (
            CurrentOwner owner,
            ClaimGuestProjects claim,
            CancellationToken cancellationToken) =>
        {
            if (owner.Current.UserId is not { } userId)
            {
                return Unauthorized();
            }

            var claimed = await claim.ExecuteAsync(userId, owner.Current.GuestSessionId, cancellationToken);
            return Results.Ok(new { claimed });
        });

        api.MapDelete("/account", async (
            CurrentOwner owner,
            DeleteAccount deleteAccount,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            CancellationToken cancellationToken) =>
        {
            if (owner.Current.UserId is not { } userId)
            {
                return Unauthorized();
            }

            var user = await userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return Unauthorized();
            }

            await deleteAccount.ExecuteAsync(userId, cancellationToken);
            var result = await userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("Account deletion failed.");
            }

            await signInManager.SignOutAsync();
            owner.DeleteGuestCookie();
            return Results.NoContent();
        });
    }

    private static void MapPresets(RouteGroupBuilder api)
    {
        api.MapGet("/presets", (HttpContext context) =>
        {
            context.Response.GetTypedHeaders().CacheControl = new Microsoft.Net.Http.Headers.CacheControlHeaderValue
            {
                Public = true,
                MaxAge = TimeSpan.FromHours(1)
            };
            return Results.Ok(new
            {
                disclaimer = PresetCatalog.Disclaimer,
                cargoSpaces = PresetCatalog.CargoSpaces,
                items = PresetCatalog.Items
            });
        });
    }

    private static void MapProjects(RouteGroupBuilder api)
    {
        var projects = api.MapGroup("/projects");

        projects.MapGet(string.Empty, async (
            int? page,
            int? pageSize,
            ICurrentOwner owner,
            ProjectPageValidator validator,
            ListProjects listProjects,
            CancellationToken cancellationToken) =>
        {
            var resolvedPage = page ?? 1;
            var resolvedPageSize = pageSize ?? 20;
            var validation = await validator.ValidateAsync((resolvedPage, resolvedPageSize), cancellationToken);
            if (!validation.IsValid)
            {
                return Validation(validation);
            }

            var result = await listProjects.ExecuteAsync(
                owner.Current,
                resolvedPage,
                resolvedPageSize,
                cancellationToken);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPost(string.Empty, async (
            CreateProjectRequest request,
            ICurrentOwner owner,
            CreateProjectRequestValidator validator,
            CreateProject createProject,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
            {
                return Validation(validation);
            }

            var ownerKey = owner.Current.IsAnonymous
                ? await owner.EnsureGuestAsync(cancellationToken)
                : owner.Current;
            var result = await createProject.ExecuteAsync(ownerKey, request, cancellationToken);
            return result.IsSuccess
                ? Results.Created($"/api/projects/{result.Value!.Id}", result.Value)
                : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapGet("/{id:guid}", async (
            Guid id,
            ICurrentOwner owner,
            GetProject getProject,
            CancellationToken cancellationToken) =>
        {
            var result = await getProject.ExecuteAsync(owner.Current, id, cancellationToken);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPatch("/{id:guid}", async (
            Guid id,
            UpdateProjectRequest request,
            ICurrentOwner owner,
            UpdateProjectRequestValidator validator,
            UpdateProject updateProject,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
            {
                return Validation(validation);
            }

            var result = await updateProject.ExecuteAsync(owner.Current, id, request, cancellationToken);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPut("/{id:guid}/cargo-space", async (
            Guid id,
            UpdateCargoSpaceRequest request,
            ICurrentOwner owner,
            UpdateCargoSpaceRequestValidator validator,
            UpdateCargoSpace updateCargoSpace,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
            {
                return Validation(validation);
            }

            var result = await updateCargoSpace.ExecuteAsync(owner.Current, id, request, cancellationToken);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapDelete("/{id:guid}", async (
            Guid id,
            ICurrentOwner owner,
            DeleteProject deleteProject,
            CancellationToken cancellationToken) =>
        {
            var result = await deleteProject.ExecuteAsync(owner.Current, id, cancellationToken);
            return result.IsSuccess ? Results.NoContent() : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPost("/{id:guid}/duplicate", async (
            Guid id,
            ICurrentOwner owner,
            DuplicateProject duplicateProject,
            CancellationToken cancellationToken) =>
        {
            var result = await duplicateProject.ExecuteAsync(owner.Current, id, cancellationToken);
            return result.IsSuccess
                ? Results.Created($"/api/projects/{result.Value!.Id}", result.Value)
                : ApiResultMapper.FromError(result.Error!);
        });

        projects.MapPost("/{id:guid}/items", async (Guid id, AddItemRequest request, ICurrentOwner owner, ItemTypeUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.AddAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Created($"/api/projects/{id}/items/{result.Value!.ItemTypes[^1].Id}", result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        projects.MapPost("/{id:guid}/items/bulk", async (Guid id, AddItemsBulkRequest request, ICurrentOwner owner, ItemTypeUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.AddBulkAsync(owner.Current, id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        projects.MapPut("/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, UpdateItemRequest request, ICurrentOwner owner, ItemTypeUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.UpdateAsync(owner.Current, id, itemId, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        projects.MapDelete("/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, int expectedVersion, ICurrentOwner owner, ItemTypeUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.DeleteAsync(owner.Current, id, itemId, expectedVersion, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
        projects.MapGet("/{id:guid}/expansion", async (Guid id, ICurrentOwner owner, ItemTypeUseCases useCases, CancellationToken ct) =>
        {
            var result = await useCases.ExpansionAsync(owner.Current, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : ApiResultMapper.FromError(result.Error!);
        });
    }

    private static IResult Validation(FluentValidation.Results.ValidationResult validation) =>
        Results.ValidationProblem(
            ApiResultMapper.ToErrors(validation),
            statusCode: StatusCodes.Status400BadRequest,
            type: ProblemTypes.Validation,
            title: "One or more validation errors occurred.");

    private static IResult Unauthorized() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        type: ProblemTypes.Unauthorized,
        title: "Authentication is required.");

    private static IResult ThrowForTest() =>
        throw new InvalidOperationException("sensitive-test-exception");

    private static IResult InvalidCredentials() => Results.Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        type: ProblemTypes.Unauthorized,
        title: "Login failed.",
        detail: "Invalid email or password.");
}
