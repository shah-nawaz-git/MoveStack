using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Application.Units;
using MoveStack.Domain.Entities;

namespace MoveStack.Application.Projects;

public sealed class CreateProject(IProjectStore store, TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> ExecuteAsync(
        OwnerKey owner,
        CreateProjectRequest request,
        CancellationToken cancellationToken)
    {
        if (owner.IsAnonymous)
        {
            return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Unauthorized));
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var project = new Project
        {
            OwnerUserId = owner.UserId,
            GuestSessionId = owner.UserId is null ? owner.GuestSessionId : null,
            Name = request.Name,
            Note = request.Note,
            PreferredUnits = request.PreferredUnits,
            CreatedAt = now,
            UpdatedAt = now,
            LastOpenedAt = now,
            Version = 1
        };
        project.CargoSpace = BuildCargoSpace(project.Id, request.CargoSpace);

        await store.AddAsync(project, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        var expiresAt = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiresAt, latestJob));
    }

    internal static CargoSpace BuildCargoSpace(Guid projectId, CargoSpaceInput input)
    {
        var width = ParseLength(input.Width);
        var height = ParseLength(input.Height);
        var depth = ParseLength(input.Depth);
        var doorWidth = input.DoorWidth is null ? width : ParseLength(input.DoorWidth);
        var doorHeight = input.DoorHeight is null ? height : ParseLength(input.DoorHeight);
        int? maxPayload = input.MaxPayload is null ? null : ParseMass(input.MaxPayload);

        return new CargoSpace
        {
            ProjectId = projectId,
            Name = input.Name,
            PresetId = input.PresetId,
            WidthMm = width,
            HeightMm = height,
            DepthMm = depth,
            MaxPayloadG = maxPayload,
            DoorWidthMm = doorWidth,
            DoorHeightMm = doorHeight
        };
    }

    private static int ParseLength(MeasurementDto measurement) =>
        UnitConversion.TryParseLength(measurement, out var value)
            ? value
            : throw new ArgumentException("The measurement was not validated.", nameof(measurement));

    private static int ParseMass(MeasurementDto measurement) =>
        UnitConversion.TryParseMass(measurement, out var value)
            ? value
            : throw new ArgumentException("The measurement was not validated.", nameof(measurement));
}
