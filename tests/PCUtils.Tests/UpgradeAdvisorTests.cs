using PCUtils.Core.SystemInfo;

namespace PCUtils.Tests;

public class UpgradeAdvisorTests
{
    private const long Gb = 1024L * 1024 * 1024;

    private static readonly ComputerInfo OldComputer = new(
        new WindowsInfo("Windows 11", 26200, null),
        new CpuInfo("Core i5-3570", "LGA1155", 4, 4, 3400),
        new BoardInfo("ASUS", "B75M-A", "0801", null),
        Memory(slots: 2, 4, 4),
        [new GpuInfo("GT 1030", 2 * Gb, "", 1920, 1080, 100)],
        [], [Disk(DiskMedia.Hdd)], [new ExpansionSlotInfo("PCIEX16_1", true)], [], []);

    private static MemoryInfo Memory(int slots, params int[] modulesGb) =>
        new(modulesGb.Select(gb => new MemoryModuleInfo("", "", "", gb * Gb, "DDR3", 1333)).ToList(), slots, 16 * Gb);

    private static DiskInfo Disk(DiskMedia media, string bus = "SATA", bool isHealthy = true) => new("Disk", media, bus, 1000 * Gb, isHealthy, true, "C:");

    private static UpgradeAdvice Advice(ComputerInfo computer, string component) =>
        UpgradeAdvisor.Analyze(computer).Single(a => a.Component == component);

    [Fact]
    public void Old_computer_gets_disk_and_memory_first()
    {
        var advice = UpgradeAdvisor.Analyze(OldComputer);

        Assert.Equal(["Системный диск", "Оперативная память"], advice.Where(a => a.Level == AdviceLevel.Important).Select(a => a.Component));
        Assert.Equal(advice.OrderBy(a => a.Level), advice);
    }

    [Fact]
    public void Full_slots_mean_replacing_modules() =>
        Assert.Contains("2 × 8 ГБ DDR3", Advice(OldComputer, "Оперативная память").Recommendation, StringComparison.Ordinal);

    [Fact]
    public void Free_slot_means_adding_modules() =>
        Assert.Contains("свободный слот", Advice(OldComputer with { Memory = Memory(4, 4, 4) }, "Оперативная память").Recommendation, StringComparison.Ordinal);

    [Fact]
    public void Enough_memory_is_good() =>
        Assert.Equal(AdviceLevel.Good, Advice(OldComputer with { Memory = Memory(2, 8, 8) }, "Оперативная память").Level);

    [Fact]
    public void System_ssd_is_good() =>
        Assert.Equal(AdviceLevel.Good, Advice(OldComputer with { Disks = [Disk(DiskMedia.Ssd)] }, "Системный диск").Level);

    [Fact]
    public void Failing_disk_is_important() =>
        Assert.Equal(AdviceLevel.Important, Advice(OldComputer with { Disks = [Disk(DiskMedia.Ssd, isHealthy: false)] }, "Состояние диска").Level);

    [Theory]
    [InlineData("LGA1155", "PCIEX16_1", SlotSupport.Absent)]
    [InlineData("Socket 1155", "PCIEX16_1", SlotSupport.Absent)]
    [InlineData("AM4", "PCIEX16_1", SlotSupport.Unknown)]
    [InlineData("LGA1700", "PCIEX16_1", SlotSupport.Unknown)]
    [InlineData("LGA1700", "M.2_1", SlotSupport.Present)]
    [InlineData("LGA1700", "PCIE_M2_1", SlotSupport.Present)]
    [InlineData("LGA1700", "DIMM2", SlotSupport.Unknown)]
    public void M2_is_never_guessed_for_modern_boards(string socket, string slot, SlotSupport expected) =>
        Assert.Equal(expected, (OldComputer with { Cpu = OldComputer.Cpu! with { Socket = socket }, Slots = [new(slot, false)] }).M2Support);

    [Fact]
    public void Laptop_is_not_told_to_replace_its_processor()
    {
        var advice = UpgradeAdvisor.Analyze(OldComputer with { IsLaptop = true });

        Assert.Contains("не меняется", advice.Single(a => a.Component == "Процессор").Recommendation, StringComparison.Ordinal);
        Assert.Contains("распаяна", advice.Single(a => a.Component == "Оперативная память").Recommendation, StringComparison.Ordinal);
    }

    [Fact]
    public void New_disk_or_gpu_requires_a_sensor_rescan_but_a_new_monitor_does_not()
    {
        var key = OldComputer.SensorHardwareKey;

        Assert.NotEqual(key, (OldComputer with { Disks = [Disk(DiskMedia.Hdd), Disk(DiskMedia.Ssd)] }).SensorHardwareKey);
        Assert.NotEqual(key, (OldComputer with { Gpus = [] }).SensorHardwareKey);
        Assert.Equal(key, (OldComputer with { Monitors = [new MonitorInfo("New", 2026, 27)] }).SensorHardwareKey);
    }

    [Theory]
    [InlineData(1920, 100, 24, AdviceLevel.Good)]
    [InlineData(1920, 60, 24, AdviceLevel.Optional)]
    [InlineData(1366, 60, 19, AdviceLevel.Optional)]
    [InlineData(1920, 100, 27, AdviceLevel.Optional)]
    [InlineData(2560, 144, 27, AdviceLevel.Good)]
    public void Monitor_is_judged_by_resolution_refresh_rate_and_size(int width, int refreshRate, double inches, AdviceLevel expected)
    {
        var computer = OldComputer with
        {
            Monitors = [new MonitorInfo("Monitor", 2024, inches)],
            Gpus = [new GpuInfo("GPU", 8 * Gb, "", width, 1080, refreshRate)],
        };

        Assert.Equal(expected, Advice(computer, "Монитор").Level);
    }

    [Fact]
    public void Power_supply_is_asked_for_until_the_user_enters_it()
    {
        UpgradeAdvice Power(PowerSupplyInfo? info) => UpgradeAdvisor.Analyze(OldComputer, info).Single(a => a.Component == "Блок питания");

        Assert.Equal(AdviceLevel.Unknown, Power(null).Level);
        Assert.Equal(AdviceLevel.Unknown, Power(new PowerSupplyInfo("FSP", 0)).Level);
        Assert.Equal(AdviceLevel.Optional, Power(new PowerSupplyInfo("FSP", 350)).Level);
        Assert.Equal(AdviceLevel.Good, Power(new PowerSupplyInfo("FSP", 600)).Level);
    }

    [Fact]
    public void Empty_information_does_not_crash()
    {
        var empty = new ComputerInfo(null, null, null, new MemoryInfo([], 0, 0), [], [], [], [], [], []);

        Assert.Equal("Блок питания", Assert.Single(UpgradeAdvisor.Analyze(empty)).Component);
    }

    [Fact]
    public void Reader_recognizes_this_computer()
    {
        var computer = ComputerInfoReader.Read();

        Assert.NotNull(computer.Windows);
        Assert.NotEmpty(computer.Cpu!.Name);
    }
}
