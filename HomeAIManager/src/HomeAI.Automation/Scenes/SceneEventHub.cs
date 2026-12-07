namespace HomeAI.Automation.Scenes;

/// <summary>进程内场景执行事件，供自动化规则串联。</summary>
public sealed class SceneEventHub
{
    public event Action<Guid>? SceneExecuted;

    public void Publish(Guid sceneId) => SceneExecuted?.Invoke(sceneId);
}
