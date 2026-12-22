using PCUtils.Core.Monitoring;

namespace PCUtils.Tests;

public class DriveUsageTests
{
    [Theory]
    [InlineData(100, 25, 75)]
    [InlineData(100, 0, 100)]
    [InlineData(0, 0, 0)]
    public void Used_percent_is_the_occupied_share(long total, long free, double expected) =>
        Assert.Equal(expected, new DriveUsage("C:", total, free).UsedPercent);

    [Fact]
    public void System_drive_is_found() =>
        Assert.Contains(DriveUsage.ReadAll(), d => Environment.SystemDirectory.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase));
}
