using HomeAI.Automation.Rules;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HomeAI.Infrastructure.Persistence.HomeAutomation;

public sealed class AutomationQueryService : IAutomationQueryService
{
    private readonly HomeAIDbContext _db;

    public AutomationQueryService(HomeAIDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AutomationSummary>> ListAsync(
        Guid homeId,
        bool enabledOnly,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Automations
            .AsNoTracking()
            .Where(automation => automation.HomeId == homeId);

        if (enabledOnly)
        {
            query = query.Where(automation => automation.Enabled);
        }

        return await query
            .OrderBy(automation => automation.Name)
            .Select(automation => new AutomationSummary(
                automation.Id,
                automation.Name,
                automation.Enabled,
                automation.Priority))
            .ToListAsync(cancellationToken);
    }
}
