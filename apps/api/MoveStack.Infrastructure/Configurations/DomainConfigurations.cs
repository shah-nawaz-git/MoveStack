using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoveStack.Domain.Entities;

namespace MoveStack.Infrastructure.Configurations;

public sealed class GuestSessionConfiguration : IEntityTypeConfiguration<GuestSession>
{
    public void Configure(EntityTypeBuilder<GuestSession> builder)
    {
        builder.Property(entity => entity.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(entity => entity.TokenHash).IsUnique();
        builder.HasIndex(entity => entity.LastSeenAt);
        builder.HasMany(entity => entity.Projects)
            .WithOne()
            .HasForeignKey(entity => entity.GuestSessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.Property(entity => entity.Name).HasMaxLength(120).IsRequired();
        builder.Property(entity => entity.Note).HasMaxLength(500);
        builder.Property(entity => entity.PreferredUnits).HasConversion<string>().HasMaxLength(16);
        builder.Property(entity => entity.Version).IsConcurrencyToken();
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_Projects_ExactlyOneOwner",
            "(\"OwnerUserId\" IS NULL) <> (\"GuestSessionId\" IS NULL)"));
        builder.HasIndex(entity => new { entity.OwnerUserId, entity.UpdatedAt }).IsDescending(false, true);
        builder.HasIndex(entity => entity.GuestSessionId);
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entity => entity.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(entity => entity.CargoSpace)
            .WithOne()
            .HasForeignKey<CargoSpace>(entity => entity.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(entity => entity.ItemTypes)
            .WithOne()
            .HasForeignKey(entity => entity.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Plan>()
            .WithMany()
            .HasForeignKey(entity => entity.SelectedPlanId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class CargoSpaceConfiguration : IEntityTypeConfiguration<CargoSpace>
{
    public void Configure(EntityTypeBuilder<CargoSpace> builder)
    {
        builder.Property(entity => entity.Name).HasMaxLength(120).IsRequired();
        builder.Property(entity => entity.PresetId).HasMaxLength(80);
        builder.HasIndex(entity => entity.ProjectId).IsUnique();
    }
}

public sealed class ItemTypeConfiguration : IEntityTypeConfiguration<ItemType>
{
    public void Configure(EntityTypeBuilder<ItemType> builder)
    {
        builder.Property(entity => entity.Label).HasMaxLength(80).IsRequired();
        builder.Property(entity => entity.Color).HasMaxLength(7).IsRequired();
        builder.Property(entity => entity.Notes).HasMaxLength(500);
        builder.Property(entity => entity.UnloadPriority).HasConversion<string>().HasMaxLength(16);
    }
}

public sealed class OptimizationJobConfiguration : IEntityTypeConfiguration<OptimizationJob>
{
    public void Configure(EntityTypeBuilder<OptimizationJob> builder)
    {
        builder.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(entity => entity.Stage).HasMaxLength(40).IsRequired();
        builder.Property(entity => entity.Fingerprint).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.AlgorithmVersion).HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.ErrorCode).HasMaxLength(40);
        builder.Property(entity => entity.InputSnapshotJson).HasColumnType("jsonb");
        builder.HasIndex(entity => new { entity.Status, entity.CreatedAt });
        builder.HasIndex(entity => new { entity.ProjectId, entity.Fingerprint });
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(entity => entity.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.Property(entity => entity.Label).HasMaxLength(120).IsRequired();
        builder.Property(entity => entity.Summary).HasMaxLength(500).IsRequired();
        builder.Property(entity => entity.PlacementsJson).HasColumnType("jsonb");
        builder.Property(entity => entity.GeneratedPlacementsJson).HasColumnType("jsonb");
        builder.Property(entity => entity.UnplacedJson).HasColumnType("jsonb");
        builder.Property(entity => entity.WarningsJson).HasColumnType("jsonb");
        builder.Property(entity => entity.ScoreBreakdownJson).HasColumnType("jsonb");
        builder.Property(entity => entity.Version).IsConcurrencyToken();
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(entity => entity.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<OptimizationJob>()
            .WithMany()
            .HasForeignKey(entity => entity.JobId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class LoadingProgressConfiguration : IEntityTypeConfiguration<LoadingProgress>
{
    public void Configure(EntityTypeBuilder<LoadingProgress> builder)
    {
        builder.HasKey(entity => entity.PlanId);
        builder.Property(entity => entity.LoadedInstanceIdsJson).HasColumnType("jsonb");
        builder.HasOne<Plan>()
            .WithOne()
            .HasForeignKey<LoadingProgress>(entity => entity.PlanId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ShareLinkConfiguration : IEntityTypeConfiguration<ShareLink>
{
    public void Configure(EntityTypeBuilder<ShareLink> builder)
    {
        builder.Property(entity => entity.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.TokenPrefix).HasMaxLength(6).IsRequired();
        builder.HasIndex(entity => entity.TokenHash).IsUnique();
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(entity => entity.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Plan>()
            .WithMany()
            .HasForeignKey(entity => entity.PlanId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
