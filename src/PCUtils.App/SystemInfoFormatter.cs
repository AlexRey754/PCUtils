using PCUtils.Core.SystemInfo;

namespace PCUtils.App;

/// <summary>Превращает характеристики в подписанные строки для экрана.</summary>
internal static class SystemInfoFormatter
{
    private const string NoData = "нет данных";

    public static IReadOnlyList<InfoSection> CreateSections(ComputerInfo computer) =>
    [
        new("Процессор", computer.Cpu is not { } cpu ? Missing() :
        [
            new("Название", cpu.Name),
            new("Ядра и потоки", $"{cpu.Cores} / {cpu.Threads}"),
            new("Базовая частота", $"{cpu.MaxClockMhz / 1000.0:0.0} ГГц"),
            new("Сокет", cpu.Socket),
        ]),
        new("Материнская плата", computer.Board is not { } board ? Missing() :
        [
            new("Производитель", board.Manufacturer),
            new("Модель", board.Model),
            new("BIOS", $"{board.BiosVersion} от {board.BiosDate:dd.MM.yyyy}"),
            new("Слот M.2", DescribeM2(computer.M2Support)),
            .. computer.Slots.Select(s => new InfoLine($"Слот {s.Name}", s.IsInUse ? "занят" : "свободен")),
        ]),
        new("Видеокарта", OrMissing(computer.Gpus.SelectMany(g => new InfoLine[]
        {
            new("Название", g.Name),
            new("Видеопамять", Format.Bytes(g.MemoryBytes)),
            new("Драйвер", g.DriverVersion),
        }))),
        new("Монитор", OrMissing(
        [
            .. computer.Monitors.SelectMany(m => new InfoLine[]
            {
                new("Название", m.Name),
                new("Диагональ", m.DiagonalInches > 0 ? $"около {m.DiagonalInches:0}″" : NoData),
                new("Год выпуска", m.Year > 0 ? $"{m.Year}" : NoData),
            }),
            .. computer.Gpus.Where(g => g.Width > 0).Select(g => new InfoLine("Текущий режим", $"{g.Width} × {g.Height}, {g.RefreshRate} Гц")),
        ])),
        new("Оперативная память",
        [
            new("Всего", Format.Bytes(computer.Memory.TotalBytes)),
            new("Слоты", $"занято {computer.Memory.Modules.Count} из {computer.Memory.SlotCount}"),
            new("Предел платы", computer.Memory.MaxBytes > 0 ? Format.Bytes(computer.Memory.MaxBytes) : NoData),
            .. computer.Memory.Modules.Select(m => new InfoLine(
                m.Slot, $"{m.Manufacturer} {m.PartNumber}, {Format.Bytes(m.Bytes)} {m.Type}, {m.SpeedMhz} МГц")),
        ]),
        new("Диски", OrMissing(computer.Disks.Select(d => new InfoLine(
            d.Letters.Length > 0 ? d.Letters : "Без буквы",
            $"{d.Name}, {DescribeMedia(d.Media)} {d.Bus}, {Format.Bytes(d.Bytes)}{(d.IsSystem ? ", системный" : "")}")))),
        new("Windows", computer.Windows is not { } windows ? Missing() :
        [
            new("Версия", windows.Name),
            new("Сборка", $"{windows.Build}"),
            new("Установлена", $"{windows.InstalledAt:dd.MM.yyyy}"),
        ]),
        new("Сеть и звук", OrMissing(
        [
            .. computer.NetworkAdapters.Select(n => new InfoLine("Сеть", n)),
            .. computer.SoundDevices.Select(n => new InfoLine("Звук", n)),
        ])),
    ];

    private static IReadOnlyList<InfoLine> Missing() => [new InfoLine("Сведения", NoData)];

    private static IReadOnlyList<InfoLine> OrMissing(IEnumerable<InfoLine> lines) => lines.ToList() is { Count: > 0 } list ? list : Missing();

    private static string DescribeM2(SlotSupport support) => support switch
    {
        SlotSupport.Present => "есть",
        SlotSupport.Absent => "нет: платформа старше M.2",
        _ => "плата не сообщает, проверьте руководство",
    };

    private static string DescribeMedia(DiskMedia media) => media switch
    {
        DiskMedia.Hdd => "жёсткий диск",
        DiskMedia.Ssd => "SSD",
        _ => "диск",
    };
}
