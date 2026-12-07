using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class SceneConfiguration : IEntityTypeConfiguration<Scene>
{
    public void Configure(EntityTypeBuilder<Scene> builder)
    {
        builder.ToTable("Scenes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(256);
        builder.Property(x => x.Icon).HasMaxLength(64);
        builder.Property(x => x.Version).IsConcurrencyToken();

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasIndex(x => new { x.HomeId, x.Name })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0");
        builder.HasIndex(x => new { x.HomeId, x.SortOrder });

        builder.HasMany(x => x.Actions).WithOne(x => x.Scene).HasForeignKey(x => x.SceneId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SceneActionConfiguration : IEntityTypeConfiguration<SceneAction>
{
    public void Configure(EntityTypeBuilder<SceneAction> builder)
    {
        builder.ToTable("SceneActions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CommandJson).IsRequired();
        builder.Property(x => x.ConditionJson);
        builder.HasIndex(x => new { x.SceneId, x.StepOrder });

        builder.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
