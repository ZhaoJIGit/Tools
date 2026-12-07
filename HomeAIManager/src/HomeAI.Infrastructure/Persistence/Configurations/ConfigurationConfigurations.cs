using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class AiModelConfigConfiguration : IEntityTypeConfiguration<AiModelConfig>
{
    public void Configure(EntityTypeBuilder<AiModelConfig> builder)
    {
        builder.ToTable("AiModelConfigs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ProviderKey).HasMaxLength(32).IsRequired();
        builder.Property(x => x.BaseUrl).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ApiKeyEnvVar).HasMaxLength(64);
        builder.Property(x => x.ApiKeyCiphertext);
        builder.Property(x => x.ThinkingMode).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ReasoningEffort).HasMaxLength(8);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasIndex(x => x.Name).IsUnique();
        builder.HasIndex(x => x.IsDefault);
    }
}

internal sealed class UserPreferenceConfiguration : IEntityTypeConfiguration<UserPreference>
{
    public void Configure(EntityTypeBuilder<UserPreference> builder)
    {
        builder.ToTable("UserPreferences");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ValueJson).IsRequired();
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.HasIndex(x => new { x.HomeId, x.MemberId, x.Key }).IsUnique();
    }
}

internal sealed class MemoryFactConfiguration : IEntityTypeConfiguration<MemoryFact>
{
    public void Configure(EntityTypeBuilder<MemoryFact> builder)
    {
        builder.ToTable("MemoryFacts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Fact).HasMaxLength(500).IsRequired();
        builder.Property(x => x.TagsJson);
        builder.HasIndex(x => new { x.HomeId, x.LastUsedAt });
    }
}

internal sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasMaxLength(64);
        builder.Property(x => x.ValueJson).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
    }
}

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Category).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(32).IsRequired();
        builder.Property(x => x.SubjectType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ActorId).HasMaxLength(64);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.HasIndex(x => new { x.Category, x.CreatedAt });
        builder.HasIndex(x => new { x.SubjectType, x.SubjectId });
    }
}
