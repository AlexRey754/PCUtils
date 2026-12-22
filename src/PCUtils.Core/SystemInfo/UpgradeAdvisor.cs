namespace PCUtils.Core.SystemInfo;

/// <summary>Порядок значений задаёт порядок на экране: сначала самое важное.</summary>
public enum AdviceLevel { Important, Optional, Unknown, Good }

public sealed record UpgradeAdvice(AdviceLevel Level, string Component, string Current, string Recommendation);

/// <summary>Сравнивает характеристики с разумным минимумом и предлагает, что улучшить.</summary>
public static class UpgradeAdvisor
{
    private const long Gibibyte = 1024L * 1024 * 1024;
    private const int ComfortableMemoryGb = 16;
    private const long ComfortableGpuMemory = 6 * Gibibyte;
    private const int ComfortableThreads = 8;
    private const int FirstWindows11Build = 22000;
    private const int FullHdWidth = 1920;
    private const int SmoothRefreshRate = 75;
    private const double LargeMonitorInches = 26.5;
    private const int ComfortablePowerWatts = 500;

    // Потолок сокета. Пополнять только проверенными данными.
    private static readonly Dictionary<string, string> BestCpuBySocketNumber = new()
    {
        ["1155"] = "Core i7-3770 или Xeon E3-1230 v2: те же 4 ядра, но 8 потоков. У этого Xeon нет встроенной графики",
    };

    public static IReadOnlyList<UpgradeAdvice> Analyze(ComputerInfo computer, PowerSupplyInfo? powerSupply = null)
    {
        ArgumentNullException.ThrowIfNull(computer);

        return new[]
            {
                CheckSystemDisk(computer), CheckMemory(computer), CheckCpu(computer), CheckGpu(computer),
                CheckMonitor(computer), CheckPowerSupply(computer, powerSupply), CheckWindows(computer),
            }
            .Concat(computer.Disks.Select(CheckHealth))
            .OfType<UpgradeAdvice>()
            .OrderBy(a => a.Level)
            .ToList();
    }

    private static UpgradeAdvice? CheckHealth(DiskInfo disk) => disk.IsHealthy
        ? null
        : new UpgradeAdvice(AdviceLevel.Important, "Состояние диска", $"{disk.Name} ({disk.Letters})",
            "Windows сообщает о неполадках диска. Сначала сделайте копию важных файлов, затем замените диск.");

    private static UpgradeAdvice? CheckSystemDisk(ComputerInfo computer)
    {
        var disk = computer.Disks.FirstOrDefault(d => d.IsSystem);
        if (disk is null || disk.Media == DiskMedia.Unknown)
        {
            return null;
        }

        if (disk.Media == DiskMedia.Ssd)
        {
            return new UpgradeAdvice(AdviceLevel.Good, "Системный диск", $"{disk.Name}, SSD", "Windows стоит на SSD, менять не нужно.");
        }

        var recommendation = computer.M2Support switch
        {
            SlotSupport.Present => "Поставьте SSD M.2 и перенесите на него Windows. Проверьте в руководстве платы, какие M.2 подходят: NVMe или SATA.",
            SlotSupport.Absent => "Поставьте SSD 2,5″ SATA и перенесите на него Windows. Слота M.2 на этой платформе нет. Подключайте к порту SATA 6 Гбит/с.",
            _ => "Поставьте SSD и перенесите на него Windows. SATA подойдёт точно, а наличие M.2 проверьте в руководстве платы.",
        };
        return new UpgradeAdvice(AdviceLevel.Important, "Системный диск", $"{disk.Name}, жёсткий диск",
            recommendation + " Это даст самый заметный прирост скорости.");
    }

    private static UpgradeAdvice? CheckMemory(ComputerInfo computer)
    {
        var memory = computer.Memory;
        if (memory.TotalBytes == 0)
        {
            return null;
        }

        var type = memory.Modules[0].Type;
        var current = $"{ToGb(memory.TotalBytes)} ГБ {type}, занято слотов: {memory.Modules.Count} из {memory.SlotCount}";
        if (memory.TotalBytes >= ComfortableMemoryGb * Gibibyte)
        {
            return new UpgradeAdvice(AdviceLevel.Good, "Оперативная память", current, "Для обычной работы и большинства игр хватает.");
        }

        if (memory.MaxBytes > 0 && memory.TotalBytes >= memory.MaxBytes)
        {
            return new UpgradeAdvice(AdviceLevel.Optional, "Оперативная память", current, "Это предел платы. Больше памяти даст только замена платформы.");
        }

        var targetGb = memory.MaxBytes > 0 ? Math.Min(ComfortableMemoryGb, ToGb(memory.MaxBytes)) : ComfortableMemoryGb;
        var limit = memory.MaxBytes > 0 ? $" Предел платы по данным BIOS: {ToGb(memory.MaxBytes)} ГБ." : "";
        var hasFreeSlot = memory.SlotCount > memory.Modules.Count;
        var action = hasFreeSlot || memory.SlotCount == 0
            ? $"Увеличьте до {targetGb} ГБ: есть свободный слот, добавьте планки {type}."
            : $"Увеличьте до {targetGb} ГБ: слоты заняты, поэтому замените планки на {memory.SlotCount} × {targetGb / memory.SlotCount} ГБ {type}.";
        return new UpgradeAdvice(AdviceLevel.Important, "Оперативная память", current,
            action + limit + (computer.IsLaptop ? " В ноутбуке память бывает распаяна: сначала проверьте модель." : ""));
    }

    private static UpgradeAdvice? CheckCpu(ComputerInfo computer)
    {
        if (computer.Cpu is not { } cpu)
        {
            return null;
        }

        var current = $"{cpu.Name}, ядер {cpu.Cores}, потоков {cpu.Threads}, {cpu.Socket}";
        if (cpu.Threads >= ComfortableThreads)
        {
            return new UpgradeAdvice(AdviceLevel.Good, "Процессор", current, "Потоков достаточно для современных программ.");
        }

        if (computer.IsLaptop)
        {
            return new UpgradeAdvice(AdviceLevel.Optional, "Процессор", current, "В ноутбуке процессор обычно не меняется. Ускорить помогут SSD и память.");
        }

        var best = BestCpuBySocketNumber.FirstOrDefault(b => cpu.Socket.Contains(b.Key, StringComparison.Ordinal)).Value;
        var recommendation = best is not null
            ? $"Без замены платы можно поставить {best}. Сверьтесь со списком процессоров на сайте производителя платы. Прирост умеренный, SSD и память важнее."
            : "Посмотрите список поддерживаемых процессоров на сайте производителя платы.";
        return new UpgradeAdvice(AdviceLevel.Optional, "Процессор", current, recommendation);
    }

    private static UpgradeAdvice? CheckGpu(ComputerInfo computer)
    {
        var gpu = computer.Gpus.MaxBy(g => g.MemoryBytes);
        if (gpu is null || gpu.MemoryBytes == 0)
        {
            return null;
        }

        var current = $"{gpu.Name}, {ToGb(gpu.MemoryBytes)} ГБ";
        if (computer.IsLaptop)
        {
            return new UpgradeAdvice(AdviceLevel.Good, "Видеокарта", current, "В ноутбуке видеокарта не меняется.");
        }

        return gpu.MemoryBytes >= ComfortableGpuMemory
            ? new UpgradeAdvice(AdviceLevel.Good, "Видеокарта", current, "Видеопамяти достаточно.")
            : new UpgradeAdvice(AdviceLevel.Optional, "Видеокарта", current,
                "Для работы и видео хватает. Для современных игр мало видеопамяти. Перед заменой проверьте мощность блока питания и место в корпусе"
                + (computer.IsLegacyPlatform ? ", а также не упрётся ли новая карта в старый процессор." : "."));
    }

    private static UpgradeAdvice? CheckMonitor(ComputerInfo computer)
    {
        // Windows не связывает режим видеокарты с конкретным монитором, поэтому судить можно только об одном.
        if (computer.Monitors is not [var monitor] || computer.Gpus.FirstOrDefault(g => g.Width > 0) is not { } mode)
        {
            return null;
        }

        var current = $"{monitor.Name}, {mode.Width} × {mode.Height}, {mode.RefreshRate} Гц";
        if (mode.Width < FullHdWidth)
        {
            return new UpgradeAdvice(AdviceLevel.Optional, "Монитор", current,
                "Разрешение ниже Full HD. Проверьте параметры экрана: если это предел монитора, более чёткий заметно удобнее.");
        }

        if (mode.RefreshRate is > 0 and < SmoothRefreshRate)
        {
            return new UpgradeAdvice(AdviceLevel.Optional, "Монитор", current,
                "Посмотрите в дополнительных параметрах дисплея, нет ли частоты выше: иногда она просто не включена.");
        }

        return mode.Width == FullHdWidth && monitor.DiagonalInches >= LargeMonitorInches
            ? new UpgradeAdvice(AdviceLevel.Optional, "Монитор", current, "Для такой диагонали чётче будет разрешение 2560 × 1440. Учтите, что оно сильнее нагружает видеокарту в играх.")
            : new UpgradeAdvice(AdviceLevel.Good, "Монитор", current, "Разрешения и частоты достаточно, менять не нужно.");
    }

    private static UpgradeAdvice? CheckPowerSupply(ComputerInfo computer, PowerSupplyInfo? powerSupply)
    {
        const string Component = "Блок питания";
        if (computer.IsLaptop)
        {
            return null;
        }

        if (powerSupply is null || powerSupply.Watts <= 0)
        {
            return new UpgradeAdvice(AdviceLevel.Unknown, Component, powerSupply?.Model is { Length: > 0 } model ? model : "неизвестен",
                "Программы не видят блок питания. Посмотрите модель и мощность на наклейке внутри корпуса и впишите ниже: это важно перед заменой видеокарты.");
        }

        var current = $"{powerSupply.Model} {powerSupply.Watts} Вт".Trim();
        return powerSupply.Watts >= ComfortablePowerWatts
            ? new UpgradeAdvice(AdviceLevel.Good, Component, current, "Запас есть для большинства видеокарт среднего уровня. Точное требование указано в характеристиках карты.")
            : new UpgradeAdvice(AdviceLevel.Optional, Component, current, "Для нынешнего ПК менять его ради мощности не нужно. Перед покупкой видеокарты сравните мощность с её требованиями.");
    }

    private static UpgradeAdvice? CheckWindows(ComputerInfo computer) =>
        computer is { IsLegacyPlatform: true, Windows: { Build: >= FirstWindows11Build } windows }
            ? new UpgradeAdvice(AdviceLevel.Optional, "Windows", windows.Name,
                "Процессор старше официального списка поддержки Windows 11. Система работает, но крупные обновления могут не предлагаться. Держите копию важных файлов.")
            : null;

    private static long ToGb(long bytes) => (long)Math.Round((double)bytes / Gibibyte);
}
