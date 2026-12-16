using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MoveStack.Domain.Entities;

namespace MoveStack.Infrastructure;

public sealed class MoveStackDbContext(DbContextOptions<MoveStackDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<GuestSession> GuestSessions => Set<GuestSession>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<CargoSpace> CargoSpaces => Set<CargoSpace>();
    public DbSet<ItemType> ItemTypes => Set<ItemType>();
    public DbSet<OptimizationJob> OptimizationJobs => Set<OptimizationJob>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<LoadingProgress> LoadingProgress => Set<LoadingProgress>();
    public DbSet<ShareLink> ShareLinks => Set<ShareLink>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(MoveStackDbContext).Assembly);

        foreach (var property in builder.Model.GetEntityTypes()
                     .SelectMany(entity => entity.GetProperties())
                     .Where(property => property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?)))
        {
            property.SetColumnType("timestamptz");
        }

        // Domain ids are version-7 GUIDs created by the entity constructors. Marking them as
        // never store-generated makes EF track entities discovered through navigations as Added
        // (a pre-set "generated" key would otherwise be tracked as Modified).
        foreach (var key in builder.Model.GetEntityTypes()
                     .Where(entity => entity.ClrType.Namespace == typeof(Project).Namespace)
                     .Select(entity => entity.FindProperty("Id"))
                     .Where(property => property is not null && property.ClrType == typeof(Guid)))
        {
            key!.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
        }
    }
}
