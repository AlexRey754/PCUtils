using System.Collections.ObjectModel;
using System.IO;
using PCUtils.Core.Cleanup;
using PCUtils.Core.Monitoring;
using PCUtils.Core.Processes;
using PCUtils.Core.Settings;

namespace PCUtils.App;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    private readonly HardwareSensorReader _sensorReader = new();
    private readonly ProcessReader _processReader = new();
    private readonly ProgramAnalyzer _analyzer = new(ProtectionPolicy.ForThisComputer(), Environment.ProcessorCount);
    private readonly TempFileCleaner _fileCleaner = new(TempFolders.ForThisComputer());
    private readonly SettingsStore _settingsStore = SettingsStore.ForCurrentUser();
    private readonly HashSet<string> _programsToClose;
    private readonly CleanupService _cleanup;

    private ProcessSample? _previousSample;
    private IReadOnlyList<ProgramUsage> _programUsages = [];
    private IReadOnlyList<DriveUsage> _drives = [];
    private string _cpuText = "…";
    private string _gpuText = "…";
    private string _memoryText = "…";
    private string _diskText = "…";
    private string _processText = "Собираю данные…";
    private string _estimateText = "Считаю, сколько можно освободить…";
    private string _statusText = "";
    private bool _showProtected;

    public MainViewModel()
    {
        _programsToClose = new HashSet<string>(_settingsStore.Load().ProgramsToClose, StringComparer.OrdinalIgnoreCase);
        _cleanup = new CleanupService(_analyzer, new ProgramCloser(), _fileCleaner);
        CleanCommand = new AsyncCommand(CleanAsync);
        if (!Elevation.IsElevated)
        {
            StatusText = "Запущено без прав администратора: температура процессора и часть датчиков недоступны.";
        }
    }

    public AsyncCommand CleanCommand { get; }

    public ObservableCollection<ProgramRow> Programs { get; } = [];

    public StartupViewModel Startup { get; } = new();

    public UpdateViewModel Update { get; } = new();

    public SystemViewModel ComputerSystem { get; } = new(SettingsStore.ForCurrentUser());

    /// <summary>Свёрнутое окно никто не видит, поэтому замеры на это время останавливаются.</summary>
    public bool IsPaused { get; set; }

    public IReadOnlyList<DriveUsage> Drives { get => _drives; private set => SetField(ref _drives, value); }

    public string CpuText { get => _cpuText; private set => SetField(ref _cpuText, value); }

    public string GpuText { get => _gpuText; private set => SetField(ref _gpuText, value); }

    public string MemoryText { get => _memoryText; private set => SetField(ref _memoryText, value); }

    public string DiskText { get => _diskText; private set => SetField(ref _diskText, value); }

    public string ProcessText { get => _processText; private set => SetField(ref _processText, value); }

    public string EstimateText { get => _estimateText; private set => SetField(ref _estimateText, value); }

    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    public bool ShowProtected
    {
        get => _showProtected;
        set
        {
            if (SetField(ref _showProtected, value))
            {
                UpdateRows();
            }
        }
    }

    /// <summary>Обновляет экран до отмены. Замеры идут в фоне, свойства меняются в потоке интерфейса.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var estimate = EstimateAsync(cancellationToken);
        var updates = Update.RunAsync(cancellationToken);
        using var timer = new PeriodicTimer(RefreshInterval);
        try
        {
            do
            {
                if (!IsPaused)
                {
                    await RefreshAsync();
                }
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Окно закрывают.
        }

        await Task.WhenAll(estimate, updates);
    }

    /// <summary>Вызывается, когда Windows сообщила о подключении или отключении устройства.</summary>
    public async Task HandleHardwareChangeAsync()
    {
        if (await ComputerSystem.ReloadAsync())
        {
            _sensorReader.RequestRescan();
        }
    }

    public void Dispose()
    {
        _sensorReader.Dispose();
        Update.Dispose();
    }

    private async Task RefreshAsync()
    {
        try
        {
            var previous = _previousSample;
            var (sample, programs, memory, drives) = await Task.Run(() =>
            {
                var current = _processReader.Read();
                return (current, _analyzer.Analyze(current, previous), MemoryStatus.Read(), DriveUsage.ReadAll());
            });
            _previousSample = sample;
            _programUsages = programs;
            Drives = drives;
            MemoryText = $"{memory.UsedPercent:0} %\n{Format.Bytes(memory.UsedBytes)} из {Format.Bytes(memory.TotalBytes)}";
            ProcessText = $"Процессов: {sample.Processes.Count}. Программ, которые можно закрыть: {programs.Count(p => p.IsClosable)}, "
                + $"из них замедляют работу: {programs.Count(p => p.IsSlowing)}.";
            UpdateRows();

            // Первое открытие датчиков занимает секунды, поэтому они идут после процессов.
            ShowSummary(await Task.Run(() => HardwareSummary.FromReadings(_sensorReader.Read())));
        }
        catch (Exception e)
        {
            // Сбой одного замера не должен закрывать утилиту: следующий может пройти успешно.
            StatusText = $"Не удалось обновить данные: {e.Message}";
        }
    }

    private void ShowSummary(HardwareSummary summary)
    {
        CpuText = $"{Format.Temperature(summary.CpuTemperature)}\nнагрузка {Format.Percent(summary.CpuLoad)}";
        GpuText = summary.Gpus switch
        {
            [] => "нет данных",
            [var gpu] => $"{Format.Temperature(gpu.Temperature)}\nнагрузка {Format.Percent(gpu.Load)}",
            var gpus => string.Join("\n", gpus.Select(g => $"{g.Name}: {Format.Temperature(g.Temperature)}, {Format.Percent(g.Load)}")),
        };

        DiskText = summary.Disks.Count == 0
            ? "нет данных"
            : string.Join("\n", summary.Disks.Select(d => Format.Temperature(d.Celsius)));
    }

    /// <summary>Обновляет строки на месте, чтобы не сбрасывались выделение и прокрутка.</summary>
    private void UpdateRows()
    {
        var visible = _programUsages.Where(p => p.IsClosable || ShowProtected).ToList();
        var visibleKeys = visible.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Programs.Where(r => !visibleKeys.Contains(r.Key)).ToList())
        {
            Programs.Remove(row);
        }

        var rowsByKey = Programs.ToDictionary(r => r.Key, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < visible.Count; index++)
        {
            var usage = visible[index];
            if (!rowsByKey.TryGetValue(usage.Key, out var row))
            {
                Programs.Insert(index, CreateRow(usage));
                continue;
            }

            row.Usage = usage;
            var currentIndex = Programs.IndexOf(row);
            if (currentIndex != index)
            {
                Programs.Move(currentIndex, index);
            }
        }
    }

    private ProgramRow CreateRow(ProgramUsage usage)
    {
        ProgramRow? row = null;
        row = new ProgramRow(usage, usage.Path is not null && _programsToClose.Contains(usage.Path), () => SaveSelection(row!));
        return row;
    }

    private void SaveSelection(ProgramRow row)
    {
        if (row.Path is null)
        {
            return;
        }

        _ = row.ShouldClose ? _programsToClose.Add(row.Path) : _programsToClose.Remove(row.Path);
        try
        {
            _settingsStore.Update(s => s with { ProgramsToClose = [.. _programsToClose.Order(StringComparer.OrdinalIgnoreCase)] });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Не удалось сохранить выбор: {e.Message}";
        }
    }

    private async Task EstimateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var estimate = await Task.Run(() => _fileCleaner.Estimate(cancellationToken), cancellationToken);
            EstimateText = $"Временных файлов старше суток: {Format.Bytes(estimate.Bytes)}";
        }
        catch (OperationCanceledException)
        {
            // Окно закрывают.
        }
    }

    private async Task CleanAsync()
    {
        StatusText = "Очищаю…";
        try
        {
            var selected = _programsToClose.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var report = await Task.Run(() => _cleanup.RunAsync(selected, CancellationToken.None));
            StatusText = Describe(report);
        }
        catch (Exception e)
        {
            StatusText = $"Очистка прервана: {e.Message}";
        }

        await EstimateAsync(CancellationToken.None);
    }

    private static string Describe(CleanupReport report)
    {
        var parts = new List<string> { $"Удалено файлов: {report.Files.FileCount}, освобождено {Format.Bytes(report.Files.Bytes)}." };
        AddPrograms(parts, "Закрыты", report, CloseResult.Closed);
        AddPrograms(parts, "Ждут вашего ответа в своём окне", report, CloseResult.WaitingForUser);
        AddPrograms(parts, "Не удалось закрыть", report, CloseResult.Failed);
        if (report.Files.SkippedCount > 0)
        {
            parts.Add($"Пропущено свежих или занятых: {report.Files.SkippedCount}.");
        }

        return string.Join(" ", parts);
    }

    private static void AddPrograms(List<string> parts, string title, CleanupReport report, CloseResult result)
    {
        var names = report.Programs.Where(p => p.Result == result).Select(p => p.Name).ToList();
        if (names.Count > 0)
        {
            parts.Add($"{title}: {string.Join(", ", names)}.");
        }
    }
}
