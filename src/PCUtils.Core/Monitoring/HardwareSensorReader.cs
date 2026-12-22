using LibreHardwareMonitor.Hardware;

namespace PCUtils.Core.Monitoring;

/// <summary>Читает датчики через LibreHardwareMonitor. Не потокобезопасен: вызывать последовательно.</summary>
public sealed class HardwareSensorReader : IDisposable
{
    // Опрос SMART заметно тяжелее остальных датчиков, а температура дисков меняется медленно.
    private const int StorageUpdateInterval = 15;

    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsStorageEnabled = true,
        IsMotherboardEnabled = true,
    };

    private bool _isOpen;
    private int _readCount;

    public IReadOnlyList<SensorReading> Read()
    {
        if (!_isOpen)
        {
            _computer.Open();
            _isOpen = true;
        }

        var shouldUpdateStorage = _readCount++ % StorageUpdateInterval == 0;
        var readings = new List<SensorReading>();
        foreach (var hardware in _computer.Hardware)
        {
            Collect(hardware, shouldUpdateStorage, readings);
        }

        return readings;
    }

    public void Dispose()
    {
        if (_isOpen)
        {
            _computer.Close();
            _isOpen = false;
        }
    }

    private static void Collect(IHardware hardware, bool shouldUpdateStorage, List<SensorReading> readings)
    {
        if (hardware.HardwareType != HardwareType.Storage || shouldUpdateStorage)
        {
            hardware.Update();
        }

        var device = ToDeviceKind(hardware.HardwareType);
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.Value is { } value && float.IsFinite(value))
            {
                readings.Add(new SensorReading(device, hardware.Identifier.ToString(), hardware.Name, ToMetricKind(sensor.SensorType), sensor.Name, value));
            }
        }

        foreach (var subHardware in hardware.SubHardware)
        {
            Collect(subHardware, shouldUpdateStorage, readings);
        }
    }

    private static DeviceKind ToDeviceKind(HardwareType type) => type switch
    {
        HardwareType.Cpu => DeviceKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => DeviceKind.Gpu,
        HardwareType.Memory => DeviceKind.Memory,
        HardwareType.Storage => DeviceKind.Storage,
        _ => DeviceKind.Other,
    };

    private static MetricKind ToMetricKind(SensorType type) => type switch
    {
        SensorType.Temperature => MetricKind.Temperature,
        SensorType.Load => MetricKind.Load,
        SensorType.Fan => MetricKind.Fan,
        SensorType.Clock => MetricKind.Clock,
        SensorType.Power => MetricKind.Power,
        SensorType.Voltage => MetricKind.Voltage,
        SensorType.Data or SensorType.SmallData => MetricKind.Data,
        _ => MetricKind.Other,
    };
}
