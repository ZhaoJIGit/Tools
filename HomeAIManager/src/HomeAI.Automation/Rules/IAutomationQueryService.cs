namespace HomeAI.Automation.Rules;

public sealed record AutomationSummary(
    Guid Id,
    string Name,
    bool Enabled,
    int Priority);

public interface IAutomationQueryService
{
    Task<IReadOnlyList<AutomationSummary>> ListAsync(
        Guid homeId,
        bool enabledOnly,
        CancellationToken cancellationToken = default);
}
