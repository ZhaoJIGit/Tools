using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("Devices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.DeviceType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Brand).HasMaxLength(64);
        builder.Property(x => x.AdapterKey).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ExternalId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.CapabilitiesJson).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();

        builder.HasQueryFilter(x => !x.IsDeleted);

        builder.HasIndex(x => new { x.HomeId, x.AdapterKey, x.ExternalId })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0")
            .HasDatabaseName("UX_Devices_HomeId_AdapterKey_ExternalId");
        builder.HasIndex(x => new { x.HomeId, x.RoomId });
        builder.HasIndex(x => new { x.DeviceType, x.Online });

        builder.HasOne(x => x.State).WithOne(x => x.Device).HasForeignKey<DeviceState>(x => x.DeviceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.CommandAudits).WithOne(x => x.Device).HasForeignKey(x => x.DeviceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DeviceStateConfiguration : IEntityTypeConfiguration<DeviceState>
{
    public void Configure(EntityTypeBuilder<DeviceState> builder)
    {
        builder.ToTable("DeviceStates");
        builder.HasKey(x => x.DeviceId);
        builder.Property(x => x.StateJson).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasIndex(x => x.UpdatedAt);
    }
}

internal sealed class DeviceCommandAuditConfiguration : IEntityTypeConfiguration<DeviceCommandAudit>
{
    public void Configure(EntityTypeBuilder<DeviceCommandAudit> builder)
    {
        builder.ToTable("DeviceCommandAudits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Capability).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ParametersJson).IsRequired();
        builder.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ActorId).HasMaxLength(64);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);

        builder.HasIndex(x => new { x.DeviceId, x.StartedAt });
        builder.HasIndex(x => new { x.Status, x.StartedAt });
    }
}
