using HomeAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeAI.Infrastructure.Persistence.Configurations;

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("Conversations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Summary).HasMaxLength(2000);
        builder.HasIndex(x => new { x.HomeId, x.UpdatedAt });

        builder.HasMany(x => x.Messages).WithOne(x => x.Conversation).HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.Content).IsRequired();
        builder.Property(x => x.ToolCallId).HasMaxLength(64);
        builder.Property(x => x.ModelName).HasMaxLength(64);
        builder.HasIndex(x => new { x.ConversationId, x.Seq }).IsUnique();
        builder.HasIndex(x => x.CreatedAt);
    }
}

internal sealed class ToolInvocationConfiguration : IEntityTypeConfiguration<ToolInvocation>
{
    public void Configure(EntityTypeBuilder<ToolInvocation> builder)
    {
        builder.ToTable("ToolInvocations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ToolCallId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ToolName).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ArgumentsJson).IsRequired();
        builder.Property(x => x.ResultJson).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.HasIndex(x => new { x.ConversationId, x.CreatedAt });
        builder.HasIndex(x => new { x.ToolName, x.Status });
    }
}
