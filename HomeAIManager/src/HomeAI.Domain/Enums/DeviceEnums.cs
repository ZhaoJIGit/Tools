namespace HomeAI.Domain.Enums;

public enum DeviceType
{
    Light,
    Outlet,
    Climate,
    Cover,
    Radar,
    Tv,
    MediaPlayer,
    Lock,
    Sensor,
    Hood,
    Stove,
    BathHeater
}

/// <summary>
/// 统一能力名。字符串值会落库并暴露给 AI 工具，禁止随意改名。
/// </summary>
public enum Capability
{
    Power,
    Brightness,
    ColorTemperature,
    Color,
    TargetTemperature,
    CurrentTemperature,
    HvacMode,
    FanMode,
    Position,
    Volume,
    Playback,
    LockState,
    Presence,
    Illuminance,
    Temperature,
    Humidity,
    DoorState,
    Alarm,
    Battery
}

public enum CommandStatus
{
    Succeeded,
    Unverified,
    Failed,
    Rejected,
    Timeout,
    Offline,
    Cancelled,
    NotRun
}
