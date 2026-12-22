namespace PCUtils.Core.Monitoring;

public sealed record GpuSummary(string Name, double? Temperature, double? Load);

public sealed record DiskTemperature(string Name, double Celsius);

/// <summary>Главные показатели, выбранные из полного списка датчиков. null значит, что датчик недоступен.</summary>
public sealed record HardwareSummary(
    double? CpuLoad,
    double? CpuTemperature,
    IReadOnlyList<GpuSummary> Gpus,
    IReadOnlyList<DiskTemperature> Disks)
{
    public static HardwareSummary FromReadings(IReadOnlyList<SensorReading> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);

        var disks = readings
            .Where(r => r is { Device: DeviceKind.Storage, Metric: MetricKind.Temperature } && IsPlausibleTemperature(r))
            .GroupBy(r => r.DeviceId)
            .Select(g => new DiskTemperature(g.First().DeviceName, g.First().Value))
            .ToList();

        // В ноутбуках часто две видеокарты: встроенная и отдельная.
        var gpus = readings
            .Where(r => r.Device == DeviceKind.Gpu)
            .GroupBy(r => r.DeviceId)
            .Select(g => g.ToList())
            .Select(g => new GpuSummary(
                g[0].DeviceName,
                Pick(g, DeviceKind.Gpu, MetricKind.Temperature, "GPU Core"),
                Pick(g, DeviceKind.Gpu, MetricKind.Load, "GPU Core")))
            .ToList();

        return new HardwareSummary(
            Pick(readings, DeviceKind.Cpu, MetricKind.Load, "CPU Total"),
            Pick(readings, DeviceKind.Cpu, MetricKind.Temperature, "CPU Package"),
            gpus,
            disks);
    }

    /// <summary>Берёт датчик с известным именем, а если его нет, самый высокий показатель устройства.</summary>
    private static double? Pick(IReadOnlyList<SensorReading> readings, DeviceKind device, MetricKind metric, string preferredName)
    {
        var candidates = readings
            .Where(r => r.Device == device && r.Metric == metric)
            // "Distance to TjMax" это запас до перегрева, а не температура.
            .Where(r => !r.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase))
            .Where(r => metric != MetricKind.Temperature || IsPlausibleTemperature(r))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        return candidates.FirstOrDefault(r => r.Name == preferredName)?.Value ?? candidates.Max(r => r.Value);
    }

    // Без драйвера датчики возвращают 0 вместо ошибки.
    private static bool IsPlausibleTemperature(SensorReading reading) => reading.Value is > 0 and < 150;
}
