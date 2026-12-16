using System.Security.Cryptography;
using System.Text;
using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Planning;

public sealed class ShareUseCases(IPlanningStore store, TimeProvider timeProvider)
{
    public static readonly int[] AllowedExpiryDays = [1, 7, 30];
    public const int DefaultExpiryDays = 7;

    public async Task<Result<CreatedShareLinkDto>> CreateAsync(
        OwnerKey owner,
        Guid projectId,
        CreateShareRequest request,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<CreatedShareLinkDto>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<CreatedShareLinkDto>(new ApplicationError(ErrorKind.NotFound));
        }

        var errors = new Dictionary<string, string[]>();
        if (!AllowedExpiryDays.Contains(request.ExpiresInDays))
        {
            errors["expiresInDays"] = ["Choose 1, 7 or 30 days."];
        }

        var planId = request.PlanId ?? project.SelectedPlanId;
        if (planId is null)
        {
            errors["planId"] = ["Select a plan before sharing it."];
        }

        OwnedPlan? owned = null;
        if (planId is not null)
        {
            owned = await store.FindPlanAsync(owner, planId.Value, cancellationToken);
            if (owned is null || owned.Project.Id != project.Id)
            {
                errors["planId"] = ["The plan does not belong to this project."];
            }
        }

        if (errors.Count > 0)
        {
            return Result.Failure<CreatedShareLinkDto>(new ApplicationError(ErrorKind.Validation, errors));
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var share = new ShareLink
        {
            ProjectId = project.Id,
            PlanId = owned!.Plan.Id,
            TokenHash = Hash(token),
            TokenPrefix = token[..6],
            CreatedAt = now,
            ExpiresAt = now.AddDays(request.ExpiresInDays)
        };
        store.AddShare(share);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(new CreatedShareLinkDto(share.Id, share.PlanId, token, share.TokenPrefix, share.CreatedAt, share.ExpiresAt));
    }

    public async Task<Result<IReadOnlyList<ShareLinkDto>>> ListAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<IReadOnlyList<ShareLinkDto>>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<IReadOnlyList<ShareLinkDto>>(new ApplicationError(ErrorKind.NotFound));
        }

        var shares = await store.ListSharesAsync(project.Id, cancellationToken);
        return Result.Success<IReadOnlyList<ShareLinkDto>>(shares
            .OrderByDescending(share => share.CreatedAt)
            .Select(share => new ShareLinkDto(share.Id, share.PlanId, share.TokenPrefix, share.CreatedAt, share.ExpiresAt, share.RevokedAt))
            .ToArray());
    }

    public async Task<Result<bool>> RevokeAsync(OwnerKey owner, Guid projectId, Guid shareId, CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<bool>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindProjectAsync(owner, projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<bool>(new ApplicationError(ErrorKind.NotFound));
        }

        var share = (await store.ListSharesAsync(project.Id, cancellationToken)).SingleOrDefault(candidate => candidate.Id == shareId);
        if (share is null)
        {
            return Result.Failure<bool>(new ApplicationError(ErrorKind.NotFound));
        }

        share.RevokedAt ??= timeProvider.GetUtcNow().UtcDateTime;
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(true);
    }

    /// <summary>Public resolution. Unknown, expired and revoked tokens are indistinguishable (404).</summary>
    public async Task<Result<SharedPlanDto>> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length is < 20 or > 64)
        {
            return Result.Failure<SharedPlanDto>(new ApplicationError(ErrorKind.Gone));
        }

        var share = await store.FindShareByHashAsync(Hash(token), cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (share is null || share.RevokedAt is not null || share.ExpiresAt <= now)
        {
            return Result.Failure<SharedPlanDto>(new ApplicationError(ErrorKind.Gone));
        }

        var owned = await store.LoadSharedPlanAsync(share, cancellationToken);
        if (owned is null)
        {
            return Result.Failure<SharedPlanDto>(new ApplicationError(ErrorKind.Gone));
        }

        return Result.Success(new SharedPlanDto(
            owned.Project.Name,
            owned.Project.PreferredUnits,
            owned.Project.CargoSpace.Name,
            PlanUseCases.ToDto(owned) with { ProjectId = null, JobId = null },
            share.ExpiresAt));
    }

    internal static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
