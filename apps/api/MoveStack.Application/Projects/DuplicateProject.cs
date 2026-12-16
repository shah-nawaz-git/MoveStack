using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Projects;

public sealed class DuplicateProject(IProjectStore store, TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> ExecuteAsync(
        OwnerKey owner,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var source = await store.FindAsync(owner, id, cancellationToken);
        if (source is null)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.NotFound));
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var copy = new Project
        {
            OwnerUserId = owner.UserId,
            GuestSessionId = owner.UserId is null ? owner.GuestSessionId : null,
            Name = source.Name + " (copy)",
            Note = source.Note,
            PreferredUnits = source.PreferredUnits,
            CreatedAt = now,
            UpdatedAt = now,
            LastOpenedAt = now,
            Version = 1
        };
        copy.CargoSpace = new CargoSpace
        {
            ProjectId = copy.Id,
            Name = source.CargoSpace.Name,
            PresetId = source.CargoSpace.PresetId,
            WidthMm = source.CargoSpace.WidthMm,
            HeightMm = source.CargoSpace.HeightMm,
            DepthMm = source.CargoSpace.DepthMm,
            MaxPayloadG = source.CargoSpace.MaxPayloadG,
            DoorWidthMm = source.CargoSpace.DoorWidthMm,
            DoorHeightMm = source.CargoSpace.DoorHeightMm
        };
        copy.ItemTypes = source.ItemTypes.Select(item => new ItemType
        {
            ProjectId = copy.Id,
            Label = item.Label,
            Color = item.Color,
            WidthMm = item.WidthMm,
            HeightMm = item.HeightMm,
            DepthMm = item.DepthMm,
            WeightG = item.WeightG,
            Quantity = item.Quantity,
            MustStayUpright = item.MustStayUpright,
            Fragile = item.Fragile,
            CanHaveItemsOnTop = item.CanHaveItemsOnTop,
            MaxSupportedLoadG = item.MaxSupportedLoadG,
            UnloadPriority = item.UnloadPriority,
            Notes = item.Notes,
            SortOrder = item.SortOrder,
            CreatedAt = now
        }).ToList();

        await store.AddAsync(copy, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        var expiresAt = await store.GetGuestExpiryAsync(copy.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(copy.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(copy, expiresAt, latestJob));
    }
}
