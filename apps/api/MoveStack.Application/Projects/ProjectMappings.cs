using MoveStack.Domain.Entities;

namespace MoveStack.Application.Projects;

internal static class ProjectMappings
{
    public static ProjectDetail ToDetail(Project project, DateTime? guestExpiresAt, LatestJobSummary? latestJob) => new(
        project.Id,
        project.Name,
        project.Note,
        project.PreferredUnits,
        project.Version,
        project.SelectedPlanId,
        project.CreatedAt,
        project.UpdatedAt,
        project.LastOpenedAt,
        guestExpiresAt,
        new CargoSpaceDetail(
            project.CargoSpace.Id,
            project.CargoSpace.Name,
            project.CargoSpace.PresetId,
            project.CargoSpace.WidthMm,
            project.CargoSpace.HeightMm,
            project.CargoSpace.DepthMm,
            project.CargoSpace.MaxPayloadG,
            project.CargoSpace.DoorWidthMm,
            project.CargoSpace.DoorHeightMm),
        project.ItemTypes
            .OrderBy(item => item.SortOrder)
            .Select(item => new ItemTypeDetail(
                item.Id,
                item.Label,
                item.Color,
                item.WidthMm,
                item.HeightMm,
                item.DepthMm,
                item.WeightG,
                item.Quantity,
                item.MustStayUpright,
                item.Fragile,
                item.CanHaveItemsOnTop,
                item.MaxSupportedLoadG,
                item.UnloadPriority,
                item.Notes,
                item.SortOrder,
                item.CreatedAt))
            .ToArray(),
        latestJob);

    public static ProjectSummary ToSummary(Project project, DateTime? guestExpiresAt) => new(
        project.Id,
        project.Name,
        project.PreferredUnits,
        project.ItemTypes.Count,
        project.ItemTypes.Sum(item => item.Quantity),
        project.CargoSpace.Name,
        project.SelectedPlanId is not null,
        project.UpdatedAt,
        project.LastOpenedAt,
        guestExpiresAt);
}
