using System.Text.RegularExpressions;

namespace PCUtils.Core.SystemInfo;

public enum DiskMedia { Unknown, Hdd, Ssd }

public enum SlotSupport { Unknown, Absent, Present }

public sealed record WindowsInfo(string Name, int Build, DateTime? InstalledAt);

public sealed record CpuInfo(string Name, string Socket, int Cores, int Threads, int MaxClockMhz);

public sealed record BoardInfo(string Manufacturer, string Model, string BiosVersion, DateTime? BiosDate);

public sealed record MemoryModuleInfo(string Slot, string Manufacturer, string PartNumber, long Bytes, string Type, int SpeedMhz);

/// <param name="MaxBytes">Предел платы по данным BIOS; 0, если неизвестен.</param>
public sealed record MemoryInfo(IReadOnlyList<MemoryModuleInfo> Modules, int SlotCount, long MaxBytes)
{
    public long TotalBytes => Modules.Sum(m => m.Bytes);
}

public sealed record GpuInfo(string Name, long MemoryBytes, string DriverVersion, int Width, int Height, int RefreshRate);

public sealed record MonitorInfo(string Name, int Year, double DiagonalInches);

/// <param name="Watts">Мощность; 0, если не указана.</param>
public sealed record PowerSupplyInfo(string Model, int Watts);

public sealed record DiskInfo(string Name, DiskMedia Media, string Bus, long Bytes, bool IsHealthy, bool IsSystem, string Letters);

public sealed record ExpansionSlotInfo(string Name, bool IsInUse);

public sealed partial record ComputerInfo(
    WindowsInfo? Windows,
    CpuInfo? Cpu,
    BoardInfo? Board,
    MemoryInfo Memory,
    IReadOnlyList<GpuInfo> Gpus,
    IReadOnlyList<MonitorInfo> Monitors,
    IReadOnlyList<DiskInfo> Disks,
    IReadOnlyList<ExpansionSlotInfo> Slots,
    IReadOnlyList<string> NetworkAdapters,
    IReadOnlyList<string> SoundDevices,
    bool IsLaptop = false)
{
    /// <summary>Платформа вышла раньше стандарта M.2 и задолго до списка поддержки Windows 11.</summary>
    public bool IsLegacyPlatform => Cpu is not null && LegacySocket().IsMatch(Cpu.Socket);

    /// <summary>Меняется, когда подключили или отключили диск или видеокарту: тогда датчики нужно искать заново.</summary>
    public string SensorHardwareKey => string.Join("|", Disks.Select(d => $"{d.Name}:{d.Bytes}").Concat(Gpus.Select(g => g.Name)));

    public SlotSupport M2Support =>
        Slots.Any(s => M2Name().IsMatch(s.Name)) || Disks.Any(d => d.Bus == "NVMe") ? SlotSupport.Present
        : IsLegacyPlatform ? SlotSupport.Absent
        : SlotSupport.Unknown;

    // Производители пишут сокет по-разному: "LGA1155", "Socket 1155". AM3 и FM2 здесь нет:
    // поздние платы с их обновлёнными версиями уже получали M.2.
    [GeneratedRegex(@"(?<!\d)(775|1155|1156|1366)(?!\d)|\b(AM2|FM1)(?![A-Z0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex LegacySocket();

    [GeneratedRegex(@"(?<![A-Z])M\.?2", RegexOptions.IgnoreCase)]
    private static partial Regex M2Name();
}
