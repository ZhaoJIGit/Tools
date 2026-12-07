using HomeAI.Devices.Models;

namespace HomeAI.Automation.Scenes;

public sealed record SceneSummary(
    Guid Id,
    string Name,
    string? Description,
    bool Enabled,
    bool IsBuiltIn);

public sealed record SceneStepResult(
    int Index,
    Guid? DeviceId,
    string Status,
    string? ErrorCode,
    string? Message);

public sealed record SceneExecutionResult(
    Guid SceneId,
    string Status,
    IReadOnlyList<SceneStepResult> Steps,
    string? ErrorCode = null,
    string? Message = null);

public sealed record SceneActionInput(
    Guid? DeviceId,
    string Capability,
    string Action,
    Dictionary<string, object?> Parameters,
    int StepOrder = 0,
    int DelayMs = 0,
    bool ContinueOnError = true);

public sealed record SceneActionDetail(
    int Index,
    Guid? DeviceId,
    string Capability,
    string Action,
    IReadOnlyDictionary<string, object?> Parameters,
    int StepOrder,
    int DelayMs,
    bool ContinueOnError);

public sealed record SceneDetail(
    Guid Id,
    string Name,
    string? Description,
    string? Icon,
    bool Enabled,
    bool IsBuiltIn,
    IReadOnlyList<SceneActionDetail> Actions);

public sealed record SceneInput(
    string Name,
    string? Description,
    string? Icon,
    bool Enabled,
    IReadOnlyList<SceneActionInput> Actions);

public interface ISceneService
{
    Task<SceneSummary> CreateAsync(
        Guid homeId,
        SceneInput input,
        CancellationToken cancellationToken = default);

    Task<SceneSummary?> UpdateAsync(
        Guid homeId,
        Guid sceneId,
        SceneInput input,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SceneSummary>> ListAsync(
        Guid homeId,
        CancellationToken cancellationToken = default);

    Task<SceneSummary?> FindAsync(
        Guid homeId,
        string sceneReference,
        CancellationToken cancellationToken = default);

    Task<SceneDetail?> GetAsync(
        Guid homeId,
        Guid sceneId,
        CancellationToken cancellationToken = default);

    Task<SceneExecutionResult> ExecuteAsync(
        Guid homeId,
        string sceneReference,
        CommandContext context,
        CancellationToken cancellationToken = default);
}
