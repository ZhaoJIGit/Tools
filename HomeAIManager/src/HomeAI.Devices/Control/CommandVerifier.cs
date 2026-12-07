using System.Globalization;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Control;

/// <summary>
/// 等待设备状态达到目标值，用于区分「已下发」与「已生效」。
/// </summary>
public sealed class CommandVerifier : ICommandVerifier
{
    private readonly IDeviceStateStore _stateStore;

    public CommandVerifier(IDeviceStateStore stateStore)
    {
        _stateStore = stateStore;
    }

    public async Task<VerificationResult> WaitAsync(
        Guid deviceId,
        Capability capability,
        object? expectedValue,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var current = _stateStore.Get(deviceId);
        if (TryMatch(current, capability, expectedValue, out var observed))
        {
            return new VerificationResult(true, observed, current);
        }

        var completion = new TaskCompletionSource<VerificationResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, DeviceStateChanged change)
        {
            if (change.DeviceId != deviceId)
            {
                return;
            }

            if (TryMatch(change.State, capability, expectedValue, out var value))
            {
                completion.TrySetResult(new VerificationResult(true, value, change.State));
            }
        }

        _stateStore.Changed += OnChanged;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            var timeoutTask = Task.Delay(timeout, timeoutCts.Token);
            var winner = await Task.WhenAny(completion.Task, timeoutTask);

            if (winner == completion.Task)
            {
                timeoutCts.Cancel();
                return await completion.Task;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var state = _stateStore.Get(deviceId);
            var observedValue = TryGetValue(state, capability, out var value) ? value : null;
            return new VerificationResult(false, observedValue, state);
        }
        finally
        {
            _stateStore.Changed -= OnChanged;
        }
    }

    private static bool TryMatch(
        DeviceState? state,
        Capability capability,
        object? expected,
        out object? observed)
    {
        observed = null;

        if (expected is null)
        {
            return true;
        }

        if (state is null || !state.Online || !TryGetValue(state, capability, out observed))
        {
            return false;
        }

        if (TryConvertToDouble(expected, out var expectedNumber)
            && TryConvertToDouble(observed, out var actualNumber))
        {
            var tolerance = ToleranceFor(capability);
            return tolerance is null
                ? Math.Abs(expectedNumber - actualNumber) < 0.0001
                : Math.Abs(expectedNumber - actualNumber) <= tolerance;
        }

        return string.Equals(
            Convert.ToString(expected, CultureInfo.InvariantCulture),
            Convert.ToString(observed, CultureInfo.InvariantCulture),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetValue(DeviceState? state, Capability capability, out object? value)
    {
        value = null;

        if (state is null || !state.Online)
        {
            return false;
        }

        return state.Values.TryGetValue(capability, out value);
    }

    private static double? ToleranceFor(Capability capability) => capability switch
    {
        Capability.Brightness => 2,
        Capability.Position => 5,
        Capability.Volume => 5,
        Capability.TargetTemperature => 0.5,
        Capability.ColorTemperature => 100,
        _ => null
    };

    private static bool TryConvertToDouble(object? value, out double result)
    {
        result = 0;

        switch (value)
        {
            case null:
                return false;
            case JsonElement element when element.ValueKind == JsonValueKind.Number:
                return element.TryGetDouble(out result);
            case JsonElement element when element.ValueKind == JsonValueKind.String:
                return double.TryParse(
                    element.GetString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out result);
            case string text:
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
            default:
                try
                {
                    result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    return true;
                }
                catch (FormatException)
                {
                    return false;
                }
                catch (InvalidCastException)
                {
                    return false;
                }
        }
    }
}
