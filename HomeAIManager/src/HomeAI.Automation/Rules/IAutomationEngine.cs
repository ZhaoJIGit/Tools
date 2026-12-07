namespace HomeAI.Automation.Rules;

public interface IAutomationEngine
{
    Task ReloadAsync(CancellationToken cancellationToken = default);
}
