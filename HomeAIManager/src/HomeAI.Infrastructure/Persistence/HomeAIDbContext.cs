using HomeAI.Domain.Entities;
using HomeAI.Shared.Ids;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;
using AutomationEntity = HomeAI.Domain.Entities.Automation;

namespace HomeAI.Infrastructure.Persistence;

public sealed class HomeAIDbContext : DbContext
{
    private readonly IClock _clock;
    private readonly IIdGenerator _idGenerator;

    public HomeAIDbContext(
        DbContextOptions<HomeAIDbContext> options,
        IClock clock,
        IIdGenerator idGenerator)
        : base(options)
    {
        _clock = clock;
        _idGenerator = idGenerator;
    }

    public DbSet<Home> Homes => Set<Home>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<DeviceState> DeviceStates => Set<DeviceState>();

    public DbSet<DeviceCommandAudit> DeviceCommandAudits => Set<DeviceCommandAudit>();

    public DbSet<Scene> Scenes => Set<Scene>();

    public DbSet<SceneAction> SceneActions => Set<SceneAction>();

    public DbSet<AutomationEntity> Automations => Set<AutomationEntity>();

    public DbSet<AutomationRun> AutomationRuns => Set<AutomationRun>();

    public DbSet<ScheduledJob> ScheduledJobs => Set<ScheduledJob>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    public DbSet<ToolInvocation> ToolInvocations => Set<ToolInvocation>();

    public DbSet<AiModelConfig> AiModelConfigs => Set<AiModelConfig>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    public DbSet<MemoryFact> MemoryFacts => Set<MemoryFact>();

    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HomeAIDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditValues();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditValues();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyAuditValues()
    {
        var now = _clock.UtcNow;

        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity is EntityBase entity && entity.Id == Guid.Empty)
                    {
                        entity.Id = _idGenerator.NewId();
                    }

                    if (entry.Entity is AuditableEntity auditable)
                    {
                        auditable.CreatedAt = now;
                        auditable.UpdatedAt = now;
                    }

                    if (entry.Entity is DeviceState addedState)
                    {
                        addedState.UpdatedAt = now;
                    }

                    break;

                case EntityState.Modified:
                    if (entry.Entity is AuditableEntity modified)
                    {
                        modified.UpdatedAt = now;
                    }

                    if (entry.Entity is VersionedEntity versioned)
                    {
                        versioned.Version++;
                    }

                    if (entry.Entity is DeviceState modifiedState)
                    {
                        modifiedState.UpdatedAt = now;
                        modifiedState.Version++;
                    }

                    break;
            }
        }
    }
}
