using LibreHardwareMonitor.Hardware;

namespace PCUtils.Core.Monitoring;

/// <summary>Читает датчики через LibreHardwareMonitor. Вызывать последовательно; из другого потока можно только RequestRescan.</summary>
public sealed class HardwareSensorReader : IDisposable
{
    // Опрос SMART заметно тяжелее остальных датчиков, а температура дисков меняется медленно.
    private const int StorageUpdateInterval = 15;

    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsStorageEnabled = true,
    };

    private bool _isOpen;
    private int _readCount;
    private volatile bool _isRescanRequested;

    /// <summary>Следующее чтение заново найдёт устройства: нужно после подключения диска или видеокарты.</summary>
    public void RequestRescan() => _isRescanRequested = true;

    public IReadOnlyList<SensorReading> Read()
    {
        if (_isRescanRequested)
        {
            _isRescanRequested = false;
            Dispose();
            _readCount = 0;
        }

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
            if (device is { } kind && ToMetricKind(sensor.SensorType) is { } metric && sensor.Value is { } value && float.IsFinite(value))
            {
                readings.Add(new SensorReading(kind, hardware.Identifier.ToString(), hardware.Name, metric, sensor.Name, value));
            }
        }

        foreach (var subHardware in hardware.SubHardware)
        {
            Collect(subHardware, shouldUpdateStorage, readings);
        }
    }

    private static DeviceKind? ToDeviceKind(HardwareType type) => type switch
    {
        HardwareType.Cpu => DeviceKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => DeviceKind.Gpu,
        HardwareType.Storage => DeviceKind.Storage,
        _ => null,
    };

    private static MetricKind? ToMetricKind(SensorType type) => type switch
    {
        SensorType.Temperature => MetricKind.Temperature,
        SensorType.Load => MetricKind.Load,
        _ => null,
    };
}
