using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCUtils.Core.SystemInfo;

/// <summary>Читает характеристики через WMI. Раздел, который Windows не отдала, остаётся пустым.</summary>
public static class ComputerInfoReader
{
    private const string Cimv2 = @"root\cimv2";
    private const string WmiRoot = @"root\wmi";
    private const string Storage = @"root\Microsoft\Windows\Storage";
    private const string DisplayAdaptersKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const int SlotInUse = 4;
    private const double CentimetersPerInch = 2.54;

    // Коды SMBIOS: Portable, Laptop, Notebook, Sub Notebook, Tablet, Convertible, Detachable.
    private static readonly HashSet<ushort> LaptopChassisTypes = [8, 9, 10, 14, 30, 31, 32];

    public static ComputerInfo Read() => new(
        ReadWindows(),
        Query(Cimv2, "SELECT Name, SocketDesignation, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor", o =>
            new CpuInfo(CleanName(Text(o, "Name")), Text(o, "SocketDesignation"), (int)Number(o, "NumberOfCores"),
                (int)Number(o, "NumberOfLogicalProcessors"), (int)Number(o, "MaxClockSpeed"))).FirstOrDefault(),
        ReadBoard(),
        ReadMemory(),
        ReadGpus(),
        ReadMonitors(),
        ReadDisks(),
        Query(Cimv2, "SELECT SlotDesignation, CurrentUsage FROM Win32_SystemSlot", o =>
            new ExpansionSlotInfo(Text(o, "SlotDesignation"), Number(o, "CurrentUsage") == SlotInUse)),
        Query(Cimv2, "SELECT Name FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE", o => Text(o, "Name")),
        Query(Cimv2, "SELECT Name FROM Win32_SoundDevice", o => Text(o, "Name")),
        Query(Cimv2, "SELECT ChassisTypes FROM Win32_SystemEnclosure", o => o["ChassisTypes"] as ushort[] ?? [])
            .Any(types => types.Any(LaptopChassisTypes.Contains)));

    private static WindowsInfo? ReadWindows() =>
        Query(Cimv2, "SELECT Caption, BuildNumber, InstallDate FROM Win32_OperatingSystem", o => new WindowsInfo(
            Text(o, "Caption"), int.TryParse(Text(o, "BuildNumber"), CultureInfo.InvariantCulture, out var build) ? build : 0,
            Date(o, "InstallDate"))).FirstOrDefault();

    private static BoardInfo? ReadBoard()
    {
        var bios = Query(Cimv2, "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS", o =>
            (Version: Text(o, "SMBIOSBIOSVersion"), Date: Date(o, "ReleaseDate"))).FirstOrDefault();
        return Query(Cimv2, "SELECT Manufacturer, Product FROM Win32_BaseBoard", o =>
            new BoardInfo(Text(o, "Manufacturer"), Text(o, "Product"), bios.Version ?? "", bios.Date)).FirstOrDefault();
    }

    private static MemoryInfo ReadMemory()
    {
        var modules = Query(Cimv2, "SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, SMBIOSMemoryType, Speed FROM Win32_PhysicalMemory", o =>
            new MemoryModuleInfo(Text(o, "DeviceLocator"), Text(o, "Manufacturer"), Text(o, "PartNumber"),
                Number(o, "Capacity"), ToMemoryType(Number(o, "SMBIOSMemoryType")), (int)Number(o, "Speed")));
        // MaxCapacity указан в килобайтах.
        var arrays = Query(Cimv2, "SELECT MemoryDevices, MaxCapacity FROM Win32_PhysicalMemoryArray", o =>
            (Slots: (int)Number(o, "MemoryDevices"), MaxBytes: Number(o, "MaxCapacity") * 1024));
        return new MemoryInfo(modules, arrays.Sum(a => a.Slots), arrays.Sum(a => a.MaxBytes));
    }

    private static List<GpuInfo> ReadGpus()
    {
        var memoryByName = ReadGpuMemory();
        return Query(Cimv2, "SELECT Name, AdapterRAM, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController", o =>
        {
            var name = Text(o, "Name");
            return new GpuInfo(name, memoryByName.GetValueOrDefault(name, Number(o, "AdapterRAM")), Text(o, "DriverVersion"),
                (int)Number(o, "CurrentHorizontalResolution"), (int)Number(o, "CurrentVerticalResolution"), (int)Number(o, "CurrentRefreshRate"));
        });
    }

    /// <summary>WMI хранит видеопамять в 32 битах и не показывает больше 4 ГБ, а драйвер пишет в реестр точный объём.</summary>
    private static Dictionary<string, long> ReadGpuMemory()
    {
        var result = new Dictionary<string, long>();
        using var adapters = Registry.LocalMachine.OpenSubKey(DisplayAdaptersKey);
        // Нумерованные подключи: 0000, 0001... Остальные закрыты для чтения.
        foreach (var name in adapters?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
        {
            using var adapter = adapters!.OpenSubKey(name);
            if (adapter?.GetValue("DriverDesc") is string description && adapter.GetValue("HardwareInformation.qwMemorySize") is long bytes)
            {
                result[description] = bytes;
            }
        }

        return result;
    }

    private static List<MonitorInfo> ReadMonitors()
    {
        var diagonals = Query(WmiRoot, "SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams", o =>
            (Id: Text(o, "InstanceName"),
             Inches: Math.Sqrt(Math.Pow(Number(o, "MaxHorizontalImageSize"), 2) + Math.Pow(Number(o, "MaxVerticalImageSize"), 2)) / CentimetersPerInch));
        return Query(WmiRoot, "SELECT InstanceName, UserFriendlyName, YearOfManufacture FROM WmiMonitorID WHERE Active = TRUE", o =>
        {
            var name = o["UserFriendlyName"] is ushort[] codes ? new string(codes.Where(c => c != 0).Select(c => (char)c).ToArray()) : "";
            var id = Text(o, "InstanceName");
            return new MonitorInfo(name.Length > 0 ? name : "Встроенный или неизвестный", (int)Number(o, "YearOfManufacture"),
                diagonals.FirstOrDefault(d => d.Id == id).Inches);
        });
    }

    private static List<DiskInfo> ReadDisks()
    {
        var partitions = Query(Storage, "SELECT DiskNumber, DriveLetter FROM MSFT_Partition", o =>
            (Disk: Number(o, "DiskNumber"), Letter: o["DriveLetter"] is char letter ? letter : '\0')).Where(p => char.IsLetter(p.Letter)).ToList();
        var systemLetter = Environment.GetFolderPath(Environment.SpecialFolder.Windows)[0];
        return Query(Storage, "SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk", o =>
        {
            var letters = partitions.Where(p => p.Disk == Number(o, "DeviceId")).Select(p => p.Letter).Order().ToList();
            return new DiskInfo(Text(o, "FriendlyName"), ToMedia(Number(o, "MediaType")), ToBus(Number(o, "BusType")), Number(o, "Size"),
                Number(o, "HealthStatus") == 0, letters.Contains(systemLetter), string.Join(", ", letters.Select(l => $"{l}:")));
        });
    }

    private static List<T> Query<T>(string scope, string query, Func<ManagementBaseObject, T> convert)
    {
        var result = new List<T>();
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var items = searcher.Get();
            foreach (var item in items)
            {
                using (item)
                {
                    result.Add(convert(item));
                }
            }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
        {
            // Не каждый ПК отдаёт все сведения: например, на виртуальной машине нет монитора.
        }

        return result;
    }

    private static string Text(ManagementBaseObject item, string property) => item[property]?.ToString()?.Trim() ?? "";

    private static long Number(ManagementBaseObject item, string property) =>
        item[property] is { } value && long.TryParse(value.ToString(), CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static DateTime? Date(ManagementBaseObject item, string property) =>
        item[property] is string value ? ManagementDateTimeConverter.ToDateTime(value) : null;

    private static string CleanName(string name) =>
        name.Replace("(R)", "", StringComparison.OrdinalIgnoreCase).Replace("(TM)", "", StringComparison.OrdinalIgnoreCase);

    private static string ToMemoryType(long code) => code switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => "",
    };

    private static DiskMedia ToMedia(long code) => code switch { 3 => DiskMedia.Hdd, 4 => DiskMedia.Ssd, _ => DiskMedia.Unknown };

    private static string ToBus(long code) => code switch { 7 => "USB", 8 => "RAID", 11 => "SATA", 17 => "NVMe", _ => "" };
}
