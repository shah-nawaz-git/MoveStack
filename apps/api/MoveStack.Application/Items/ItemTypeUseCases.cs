using FluentValidation;
using MoveStack.Application.Common;
using MoveStack.Application.Ownership;
using MoveStack.Application.Projects;
using MoveStack.Application.Units;
using MoveStack.Domain.Entities;
using MoveStack.Domain.Packing;

namespace MoveStack.Application.Items;

public sealed class ItemTypeUseCases(
    IProjectStore store,
    ItemInputValidator validator,
    TimeProvider timeProvider)
{
    public async Task<Result<ProjectDetail>> AddAsync(OwnerKey owner, Guid projectId, AddItemRequest request, CancellationToken cancellationToken)
    {
        var project = await store.FindAsync(owner, projectId, cancellationToken);
        var error = CheckProject(owner, project, request.ExpectedVersion);
        if (error is not null) return Result.Failure<ProjectDetail>(error);
        var validation = await validator.ValidateAsync(request.ToInput(), cancellationToken);
        if (!validation.IsValid) return Validation<ProjectDetail>(validation);
        var limit = CheckLimits(project!, [request.ToInput()], null);
        if (limit is not null) return Result.Failure<ProjectDetail>(limit);
        project!.ItemTypes.Add(Create(project, request.ToInput(), project.ItemTypes.Count == 0 ? 0 : project.ItemTypes.Max(item => item.SortOrder) + 1));
        return await Save(project, cancellationToken);
    }

    public async Task<Result<ProjectDetail>> AddBulkAsync(OwnerKey owner, Guid projectId, AddItemsBulkRequest request, CancellationToken cancellationToken)
    {
        var project = await store.FindAsync(owner, projectId, cancellationToken);
        var error = CheckProject(owner, project, request.ExpectedVersion);
        if (error is not null) return Result.Failure<ProjectDetail>(error);
        var errors = new Dictionary<string, string[]>();
        for (var index = 0; index < request.Items.Count; index++)
        {
            var validation = await validator.ValidateAsync(request.Items[index], cancellationToken);
            foreach (var group in validation.Errors.GroupBy(failure => $"items[{index}].{char.ToLowerInvariant(failure.PropertyName[0])}{failure.PropertyName[1..]}"))
                errors[group.Key] = group.Select(failure => failure.ErrorMessage).ToArray();
        }
        if (errors.Count > 0) return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.Validation, errors));
        var limit = CheckLimits(project!, request.Items, null);
        if (limit is not null) return Result.Failure<ProjectDetail>(limit);
        var sort = project!.ItemTypes.Count == 0 ? 0 : project.ItemTypes.Max(item => item.SortOrder) + 1;
        foreach (var input in request.Items) project.ItemTypes.Add(Create(project, input, sort++));
        return await Save(project, cancellationToken);
    }

    public async Task<Result<ProjectDetail>> UpdateAsync(OwnerKey owner, Guid projectId, Guid itemId, UpdateItemRequest request, CancellationToken cancellationToken)
    {
        var project = await store.FindAsync(owner, projectId, cancellationToken);
        var error = CheckProject(owner, project, request.ExpectedVersion);
        if (error is not null) return Result.Failure<ProjectDetail>(error);
        var item = project!.ItemTypes.SingleOrDefault(candidate => candidate.Id == itemId);
        if (item is null) return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.NotFound));
        var input = request.ToInput();
        var validation = await validator.ValidateAsync(input, cancellationToken);
        if (!validation.IsValid) return Validation<ProjectDetail>(validation);
        var limit = CheckLimits(project, [input], item);
        if (limit is not null) return Result.Failure<ProjectDetail>(limit);
        Apply(item, input);
        return await Save(project, cancellationToken);
    }

    public async Task<Result<ProjectDetail>> DeleteAsync(OwnerKey owner, Guid projectId, Guid itemId, int expectedVersion, CancellationToken cancellationToken)
    {
        var project = await store.FindAsync(owner, projectId, cancellationToken);
        var error = CheckProject(owner, project, expectedVersion);
        if (error is not null) return Result.Failure<ProjectDetail>(error);
        var item = project!.ItemTypes.SingleOrDefault(candidate => candidate.Id == itemId);
        if (item is null) return Result.Failure<ProjectDetail>(new ApplicationError(ErrorKind.NotFound));
        project.ItemTypes.Remove(item);
        return await Save(project, cancellationToken);
    }

    public async Task<Result<ExpansionPreview>> ExpansionAsync(OwnerKey owner, Guid projectId, CancellationToken cancellationToken)
    {
        var project = await store.FindAsync(owner, projectId, cancellationToken);
        if (project is null) return Result.Failure<ExpansionPreview>(new ApplicationError(owner.IsAnonymous ? ErrorKind.Unauthorized : ErrorKind.NotFound));
        var specs = project.ItemTypes.OrderBy(item => item.Id).Select(item => new ItemTypeSpec(item.Id, item.Label, item.Color, item.WidthMm, item.HeightMm, item.DepthMm, item.WeightG, item.Quantity, item.MustStayUpright, item.Fragile, item.CanHaveItemsOnTop, item.MaxSupportedLoadG, item.UnloadPriority)).ToArray();
        var expanded = InstanceExpansion.Expand(specs);
        var indices = new Dictionary<Guid, int>();
        var instances = expanded.Select(instance =>
        {
            indices.TryGetValue(instance.ItemTypeId, out var index);
            indices[instance.ItemTypeId] = ++index;
            return new ExpansionInstance(instance.InstanceId, instance.ItemTypeId, instance.Label, index);
        }).ToArray();
        var space = project.CargoSpace;
        var oversized = specs.Select(spec =>
        {
            var instance = expanded.First(candidate => candidate.ItemTypeId == spec.Id);
            var rotations = Rotations.Valid(instance);
            var interior = rotations.Any(rotation => { var e = Rotations.Apply(spec.WidthMm, spec.HeightMm, spec.DepthMm, rotation); return e.X <= space.WidthMm && e.Y <= space.HeightMm && e.Z <= space.DepthMm; });
            if (!interior) return new OversizedItem(spec.Id, spec.Label, "interior");
            var door = rotations.Any(rotation => { var e = Rotations.Apply(spec.WidthMm, spec.HeightMm, spec.DepthMm, rotation); return e.X <= space.DoorWidthMm && e.Y <= space.DoorHeightMm; });
            return door ? null : new OversizedItem(spec.Id, spec.Label, "door");
        }).Where(value => value is not null).Cast<OversizedItem>().ToArray();
        var totalWeight = expanded.Sum(item => item.WeightG);
        var totalVolume = expanded.Sum(item => (long)item.WidthMm * item.HeightMm * item.DepthMm);
        var spaceVolume = (long)space.WidthMm * space.HeightMm * space.DepthMm;
        return Result.Success(new ExpansionPreview(expanded.Count, totalWeight, totalVolume, spaceVolume, spaceVolume == 0 ? 0 : (double)totalVolume / spaceVolume, space.MaxPayloadG is null ? null : (double)totalWeight / space.MaxPayloadG.Value, oversized, instances));
    }

    private async Task<Result<ProjectDetail>> Save(Project project, CancellationToken cancellationToken)
    {
        project.Version++;
        project.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await store.SaveChangesAsync(cancellationToken);
        var expiry = await store.GetGuestExpiryAsync(project.GuestSessionId, cancellationToken);
        var latestJob = await store.GetLatestJobAsync(project.Id, cancellationToken);
        return Result.Success(ProjectMappings.ToDetail(project, expiry, latestJob));
    }

    private static ApplicationError? CheckProject(OwnerKey owner, Project? project, int expectedVersion) => project is null
        ? new ApplicationError(owner.IsAnonymous ? ErrorKind.Unauthorized : ErrorKind.NotFound)
        : project.Version != expectedVersion ? new ApplicationError(ErrorKind.Conflict, CurrentVersion: project.Version) : null;

    private static ApplicationError? CheckLimits(Project project, IReadOnlyList<ItemInput> additions, ItemType? replaced)
    {
        var typeCount = project.ItemTypes.Count - (replaced is null ? 0 : 1) + additions.Count;
        if (typeCount > 100) return QuantityError(typeCount, "Item type limit is 100.");
        var total = project.ItemTypes.Where(item => item != replaced).Sum(item => item.Quantity) + additions.Sum(item => item.Quantity);
        return total > 100 ? QuantityError(total, $"This would bring the project to {total} items; the limit is 100.") : null;
    }

    private static ApplicationError QuantityError(int _, string message) => new(ErrorKind.Validation, new Dictionary<string, string[]> { ["quantity"] = [message] });
    private static Result<T> Validation<T>(FluentValidation.Results.ValidationResult validation) => Result.Failure<T>(new ApplicationError(ErrorKind.Validation, validation.Errors.GroupBy(error => char.ToLowerInvariant(error.PropertyName[0]) + error.PropertyName[1..]).ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray())));

    private static ItemType Create(Project project, ItemInput input, int sortOrder)
    {
        var item = new ItemType { ProjectId = project.Id, SortOrder = sortOrder, CreatedAt = project.CreatedAt };
        Apply(item, input);
        return item;
    }

    private static void Apply(ItemType item, ItemInput input)
    {
        item.Label = input.Label; item.Color = input.Color;
        item.WidthMm = ParseLength(input.Width);
        item.HeightMm = ParseLength(input.Height);
        item.DepthMm = ParseLength(input.Depth);
        item.WeightG = ParseMass(input.Weight);
        item.Quantity = input.Quantity; item.MustStayUpright = input.MustStayUpright; item.Fragile = input.Fragile; item.CanHaveItemsOnTop = input.CanHaveItemsOnTop;
        item.MaxSupportedLoadG = input.MaxSupportedLoad is null ? null : UnitConversion.TryParseMass(input.MaxSupportedLoad, out var load) ? load : null;
        item.UnloadPriority = input.UnloadPriority; item.Notes = input.Notes;
    }

    private static int ParseLength(MeasurementDto value) => UnitConversion.TryParseLength(value, out var parsed) ? parsed : throw new InvalidOperationException("Validated length could not be converted.");
    private static int ParseMass(MeasurementDto value) => UnitConversion.TryParseMass(value, out var parsed) ? parsed : throw new InvalidOperationException("Validated mass could not be converted.");
}
