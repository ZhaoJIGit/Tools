using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AutomationEntity = HomeAI.Domain.Entities.Automation;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class AutomationConfiguration : IEntityTypeConfiguration<AutomationEntity>
{
    public void Configure(EntityTypeBuilder<AutomationEntity> builder)
    {
        builder.ToTable("Automations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.ConflictPolicy).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.TriggerJson).IsRequired();
        builder.Property(x => x.ActionsJson).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasIndex(x => new { x.HomeId, x.Name })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0");
        builder.HasIndex(x => new { x.HomeId, x.Enabled });

        builder.HasMany(x => x.Runs).WithOne(x => x.Automation).HasForeignKey(x => x.AutomationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AutomationRunConfiguration : IEntityTypeConfiguration<AutomationRun>
{
    public void Configure(EntityTypeBuilder<AutomationRun> builder)
    {
        builder.ToTable("AutomationRuns");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.SkipReason).HasMaxLength(128);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.HasIndex(x => new { x.AutomationId, x.TriggeredAt });
        builder.HasIndex(x => new { x.Status, x.TriggeredAt });
    }
}

internal sealed class ScheduledJobConfiguration : IEntityTypeConfiguration<ScheduledJob>
{
    public void Configure(EntityTypeBuilder<ScheduledJob> builder)
    {
        builder.ToTable("ScheduledJobs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SourceType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.PayloadJson).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.RunAt });
    }
}
