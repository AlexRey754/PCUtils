using PCUtils.Core.Monitoring;

namespace PCUtils.Tests;

public class HardwareSummaryTests
{
    private static SensorReading CpuTemperature(string name, double value) => new(DeviceKind.Cpu, "/cpu/0", "CPU", MetricKind.Temperature, name, value);

    [Fact]
    public void Prefers_the_package_sensor() =>
        Assert.Equal(50, HardwareSummary.FromReadings([CpuTemperature("CPU Core #1", 60), CpuTemperature("CPU Package", 50)]).CpuTemperature);

    [Fact]
    public void Falls_back_to_the_hottest_core_and_ignores_distance_to_the_limit() =>
        Assert.Equal(60, HardwareSummary.FromReadings(
            [CpuTemperature("CPU Core #1", 60), CpuTemperature("CPU Core #2", 55), CpuTemperature("CPU Core #1 Distance to TjMax", 70)]).CpuTemperature);

    [Fact]
    public void Zero_means_the_sensor_is_unavailable() =>
        Assert.Null(HardwareSummary.FromReadings([CpuTemperature("CPU Package", 0)]).CpuTemperature);

    [Fact]
    public void Every_gpu_is_shown_even_without_a_temperature_sensor()
    {
        var gpus = HardwareSummary.FromReadings(
        [
            new(DeviceKind.Gpu, "/gpu/0", "Intel UHD", MetricKind.Load, "D3D 3D", 7),
            new(DeviceKind.Gpu, "/gpu/1", "GeForce", MetricKind.Temperature, "GPU Core", 45),
        ]).Gpus;

        Assert.Equal([new GpuSummary("Intel UHD", null, 7), new GpuSummary("GeForce", 45, null)], gpus);
    }

    [Fact]
    public void Two_disks_of_the_same_model_are_both_shown()
    {
        SensorReading Disk(string id, double value) => new(DeviceKind.Storage, id, "TOSHIBA", MetricKind.Temperature, "Temperature", value);

        var disks = HardwareSummary.FromReadings([Disk("/hdd/0", 38), Disk("/hdd/1", 37)]).Disks;

        Assert.Equal([38, 37], disks.Select(d => d.Celsius));
    }
}
