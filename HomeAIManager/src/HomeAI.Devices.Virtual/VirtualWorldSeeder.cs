using HomeAI.Devices.Capabilities;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;

namespace HomeAI.Devices.Virtual;

/// <summary>
/// 按设计文档生成虚拟家庭：10 灯、15 开关、3 空调、3 窗帘、3 雷达、电视、门锁、油烟机、燃气灶、2 浴霸与传感器。
/// </summary>
public static class VirtualWorldSeeder
{
    public static IReadOnlyList<VirtualDevice> CreateSampleHome()
    {
        var devices = new List<VirtualDevice>();
        var catalog = CapabilityCatalog.Default;

        var lightNames = new[]
        {
            "主卧主灯", "主卧床头灯", "次卧主灯", "第三卧室主灯", "客厅主灯",
            "客厅氛围灯带", "餐厅吊灯", "厨房灯", "主卫镜前灯", "阳台灯"
        };

        for (var index = 0; index < lightNames.Length; index++)
        {
            devices.Add(Device(
                $"virtual.light.{index + 1:00}",
                lightNames[index],
                DeviceType.Light,
                catalog.Describe(DeviceType.Light),
                (Capability.Power, "off"),
                (Capability.Brightness, 60),
                (Capability.ColorTemperature, 4000),
                (Capability.Color, new Dictionary<string, double> { ["h"] = 0, ["s"] = 0 })));
        }

        var switchNames = new[]
        {
            "客厅主灯开关（门口）", "客厅主灯开关（阳台侧）", "客厅氛围灯开关",
            "餐厅吊灯开关", "厨房灯开关", "主卧主灯开关", "主卧床头开关",
            "次卧主灯开关", "第三卧室灯开关", "主卫灯开关", "次卫灯开关",
            "过道灯开关", "过道灯开关（卧室侧）", "阳台灯开关", "洗衣房灯开关"
        };

        for (var index = 0; index < switchNames.Length; index++)
        {
            devices.Add(Device(
                $"virtual.switch.{index + 1:00}",
                switchNames[index],
                DeviceType.Outlet,
                catalog.Describe(DeviceType.Outlet),
                attributes: new Dictionary<string, string>
                {
                    ["role"] = "wall_switch",
                    ["hidden"] = "true"
                },
                (Capability.Power, "off")));
        }

        for (var index = 0; index < 3; index++)
        {
            var name = index switch { 0 => "客厅空调", 1 => "主卧空调", _ => "次卧空调" };
            devices.Add(Device(
                $"virtual.climate.{index + 1:00}",
                name,
                DeviceType.Climate,
                catalog.Describe(DeviceType.Climate),
                (Capability.Power, "off"),
                (Capability.TargetTemperature, 26.0),
                (Capability.HvacMode, "off"),
                (Capability.FanMode, "auto"),
                (Capability.CurrentTemperature, 25.0)));
        }

        for (var index = 0; index < 3; index++)
        {
            var name = index switch { 0 => "客厅窗帘", 1 => "主卧窗帘", _ => "次卧窗帘" };
            devices.Add(Device(
                $"virtual.cover.{index + 1:00}",
                name,
                DeviceType.Cover,
                catalog.Describe(DeviceType.Cover),
                (Capability.Power, "off"),
                (Capability.Position, 0)));
        }

        for (var index = 0; index < 3; index++)
        {
            var name = index switch { 0 => "客厅雷达", 1 => "主卧雷达", _ => "主卫雷达" };
            devices.Add(Device(
                $"virtual.radar.{index + 1:00}",
                name,
                DeviceType.Radar,
                catalog.Describe(DeviceType.Radar),
                (Capability.Presence, false)));
        }

        devices.Add(Device(
            "virtual.tv.01", "客厅电视", DeviceType.MediaPlayer,
            catalog.Describe(DeviceType.MediaPlayer),
            (Capability.Power, "off"),
            (Capability.Volume, 20),
            (Capability.Playback, "idle")));

        devices.Add(Device(
            "virtual.lock.01", "入户门锁", DeviceType.Lock,
            catalog.Describe(DeviceType.Lock),
            (Capability.LockState, "locked"),
            (Capability.Battery, 90)));

        devices.Add(Device(
            "virtual.hood.01", "厨房油烟机", DeviceType.Hood,
            catalog.Describe(DeviceType.Hood),
            (Capability.Power, "off"),
            (Capability.FanMode, "low")));

        devices.Add(Device(
            "virtual.stove.01", "厨房燃气灶", DeviceType.Stove,
            catalog.Describe(DeviceType.Stove),
            (Capability.Power, "off")));

        devices.Add(Device(
            "virtual.bath.01", "主卫浴霸", DeviceType.BathHeater,
            catalog.Describe(DeviceType.BathHeater),
            (Capability.Power, "off"),
            (Capability.TargetTemperature, 26.0),
            (Capability.FanMode, "low")));

        devices.Add(Device(
            "virtual.bath.02", "次卫浴霸", DeviceType.BathHeater,
            catalog.Describe(DeviceType.BathHeater),
            (Capability.Power, "off"),
            (Capability.TargetTemperature, 26.0),
            (Capability.FanMode, "low")));

        var sensorNames = new[] { "客厅", "主卧", "次卧", "厨房", "阳台" };
        foreach (var room in sensorNames)
        {
            var sensor = Device(
                $"virtual.sensor.th.{room}",
                $"{room}温湿度",
                DeviceType.Sensor,
                SensorCapabilities(Capability.Temperature, Capability.Humidity),
                (Capability.Temperature, 24.0),
                (Capability.Humidity, 50.0));
            devices.Add(sensor);
        }

        devices.Add(Device(
            "virtual.sensor.door.entry", "入户门磁", DeviceType.Sensor,
            SensorCapabilities(Capability.DoorState), (Capability.DoorState, "closed")));
        devices.Add(Device(
            "virtual.sensor.door.bedroom", "主卧窗磁", DeviceType.Sensor,
            SensorCapabilities(Capability.DoorState), (Capability.DoorState, "closed")));
        devices.Add(Device(
            "virtual.sensor.door.balcony", "阳台门磁", DeviceType.Sensor,
            SensorCapabilities(Capability.DoorState), (Capability.DoorState, "closed")));

        devices.Add(Device(
            "virtual.sensor.lux.living", "客厅光照", DeviceType.Sensor,
            SensorCapabilities(Capability.Illuminance), (Capability.Illuminance, 120.0)));
        devices.Add(Device(
            "virtual.sensor.lux.bedroom", "主卧光照", DeviceType.Sensor,
            SensorCapabilities(Capability.Illuminance), (Capability.Illuminance, 40.0)));

        devices.Add(Device(
            "virtual.sensor.alarm.smoke", "厨房烟雾", DeviceType.Sensor,
            SensorCapabilities(Capability.Alarm), (Capability.Alarm, "none")));
        devices.Add(Device(
            "virtual.sensor.alarm.gas", "厨房燃气", DeviceType.Sensor,
            SensorCapabilities(Capability.Alarm), (Capability.Alarm, "none")));
        devices.Add(Device(
            "virtual.sensor.alarm.water", "主卫水浸", DeviceType.Sensor,
            SensorCapabilities(Capability.Alarm), (Capability.Alarm, "none")));

        foreach (var device in devices)
        {
            device.RoomName = InferRoom(device.Name);
        }

        return devices;
    }

    private static string? InferRoom(string name)
    {
        var rooms = new[]
        {
            "第三卧室", "主卧", "次卧", "客厅", "餐厅", "厨房",
            "主卫", "次卫", "阳台", "洗衣房", "过道"
        };

        return rooms.FirstOrDefault(name.Contains);
    }

    private static VirtualDevice Device(
        string externalId,
        string name,
        DeviceType deviceType,
        IReadOnlyList<DeviceCapability> capabilities,
        params (Capability Capability, object? Value)[] values)
        => Device(externalId, name, deviceType, capabilities, attributes: null, values);

    private static VirtualDevice Device(
        string externalId,
        string name,
        DeviceType deviceType,
        IReadOnlyList<DeviceCapability> capabilities,
        IReadOnlyDictionary<string, string>? attributes,
        params (Capability Capability, object? Value)[] values)
    {
        var device = new VirtualDevice(externalId, name, deviceType, capabilities, attributes);

        foreach (var (capability, value) in values)
        {
            device.Values[capability] = value;
        }

        return device;
    }

    private static IReadOnlyList<DeviceCapability> SensorCapabilities(params Capability[] capabilities)
        => capabilities
            .Select(capability =>
            {
                var definition = CapabilityCatalog.Default.Get(capability);
                return new DeviceCapability(
                    definition.Capability,
                    definition.Writable,
                    definition.ValueKind,
                    definition.Min,
                    definition.Max,
                    definition.Unit,
                    definition.AllowedValues);
            })
            .ToList();
}
