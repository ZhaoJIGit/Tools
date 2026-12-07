using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class HomeConfiguration : IEntityTypeConfiguration<Home>
{
    public void Configure(EntityTypeBuilder<Home> builder)
    {
        builder.ToTable("Homes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.TimeZone).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasIndex(x => x.Name).IsUnique();

        builder.HasMany(x => x.Rooms).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Members).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Devices).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Scenes).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Automations).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Conversations).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Preferences).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.MemoryFacts).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.AuditEvents).WithOne(x => x.Home).HasForeignKey(x => x.HomeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.HomeId, x.Name }).IsUnique();
        builder.HasIndex(x => new { x.HomeId, x.SortOrder });

        builder.HasMany(x => x.Devices).WithOne(x => x.Room).HasForeignKey(x => x.RoomId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.ToTable("Members");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.DisplayName).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.HasIndex(x => x.HomeId);
    }
}
