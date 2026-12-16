using MoveStack.Application.Common;
using MoveStack.Application.Ownership;

namespace MoveStack.Application.Projects;

public sealed class UpdateCargoSpace(IProjectStore store, TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> ExecuteAsync(
        OwnerKey owner,
        Guid id,
        UpdateCargoSpaceRequest request,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var project = await store.FindAsync(owner, id, cancellationToken);
        if (project is null)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.NotFound));
        }

        if (project.Version != request.ExpectedVersion)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Conflict, CurrentVersion: project.Version));
        }

        var replacement = CreateProject.BuildCargoSpace(project.Id, new CargoSpaceInput(
            request.Name,
            request.PresetId,
            request.Width,
            request.Height,
            request.Depth,
            request.MaxPayload,
            request.DoorWidth,
            request.DoorHeight));
        replacement.Id = project.CargoSpace.Id;
        project.CargoSpace.Name = replacement.Name;
        project.CargoSpace.PresetId = replacement.PresetId;
        project.CargoSpace.WidthMm = replacement.WidthMm;
        project.CargoSpace.HeightMm = replacement.HeightMm;
        project.CargoSpace.DepthMm = replacement.DepthMm;
        project.CargoSpace.MaxPayloadG = replacement.MaxPayloadG;
        project.CargoSpace.DoorWidthMm = replacement.DoorWidthMm;
        project.CargoSpace.DoorHeightMm = replacement.DoorHeightMm;
        project.Version++;
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        await store.SaveChangesAsync(cancellationToken);
        var expiresAt = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiresAt, latestJob));
    }
}
