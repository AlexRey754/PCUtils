using System.IO;
using System.Windows.Media;
using PCUtils.Core.Settings;
using PCUtils.Core.SystemInfo;

namespace PCUtils.App;

public sealed record InfoLine(string Label, string Value);

public sealed record InfoSection(string Title, IReadOnlyList<InfoLine> Lines);

public sealed record AdviceRow(string LevelText, Brush LevelBrush, UpgradeAdvice Advice);

public sealed class SystemViewModel : ObservableObject
{
    private const int MaxPowerWatts = 3000;

    private readonly SettingsStore _settingsStore;
    private ComputerInfo? _computer;
    private PowerSupplyInfo? _powerSupply;
    private string _powerModel;
    private string _powerWatts;
    private string _powerStatusText = "Модель и мощность указаны на наклейке блока.";
    private IReadOnlyList<InfoSection> _sections = [];
    private IReadOnlyList<AdviceRow> _advice = [];
    private string _statusText = "Читаю характеристики…";
    private bool _isLoadStarted;
    private string? _sensorHardwareKey;

    public SystemViewModel(SettingsStore settingsStore)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        _settingsStore = settingsStore;
        _powerSupply = settingsStore.Load().PowerSupply;
        _powerModel = _powerSupply?.Model ?? "";
        _powerWatts = _powerSupply is { Watts: > 0 } ? $"{_powerSupply.Watts}" : "";
        SavePowerSupplyCommand = new AsyncCommand(() =>
        {
            SavePowerSupply();
            return Task.CompletedTask;
        });
    }

    public AsyncCommand SavePowerSupplyCommand { get; }

    public string PowerModel { get => _powerModel; set => SetField(ref _powerModel, value); }

    public string PowerWatts { get => _powerWatts; set => SetField(ref _powerWatts, value); }

    public string PowerStatusText { get => _powerStatusText; private set => SetField(ref _powerStatusText, value); }

    public IReadOnlyList<InfoSection> Sections { get => _sections; private set => SetField(ref _sections, value); }

    public IReadOnlyList<AdviceRow> Advice { get => _advice; private set => SetField(ref _advice, value); }

    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    /// <summary>Первое чтение откладывается до открытия вкладки: до этого сведения никому не нужны.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (!_isLoadStarted)
        {
            await ReloadAsync();
        }
    }

    /// <summary>Читает железо заново. Возвращает true, если могли измениться диски или видеокарты.</summary>
    public async Task<bool> ReloadAsync()
    {
        _isLoadStarted = true;
        try
        {
            var computer = await Task.Run(ComputerInfoReader.Read);
            _computer = computer;
            Sections = SystemInfoFormatter.CreateSections(computer);
            ShowAdvice();
            StatusText = $"Данные прочитаны с этого ПК в {DateTime.Now:HH:mm:ss} и обновятся сами, если железо изменится. "
                + "Перед покупкой сверьтесь с руководством платы.";
            var hasChanged = computer.SensorHardwareKey != _sensorHardwareKey;
            _sensorHardwareKey = computer.SensorHardwareKey;
            return hasChanged;
        }
        catch (Exception e)
        {
            StatusText = $"Не удалось прочитать характеристики: {e.Message}";
            _isLoadStarted = false;
            return false;
        }
    }

    private void ShowAdvice()
    {
        if (_computer is not null)
        {
            Advice = UpgradeAdvisor.Analyze(_computer, _powerSupply).Select(CreateRow).ToList();
        }
    }

    private void SavePowerSupply()
    {
        var watts = 0;
        if (PowerWatts.Trim() is { Length: > 0 } text && (!int.TryParse(text, out watts) || watts is <= 0 or > MaxPowerWatts))
        {
            PowerStatusText = $"Мощность нужно указать числом от 1 до {MaxPowerWatts}, например 500.";
            return;
        }

        try
        {
            var powerSupply = new PowerSupplyInfo(PowerModel.Trim(), watts);
            _settingsStore.Update(s => s with { PowerSupply = powerSupply });
            _powerSupply = powerSupply;
            ShowAdvice();
            PowerStatusText = "Сохранено, совет выше обновлён.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            PowerStatusText = $"Не удалось сохранить: {e.Message}";
        }
    }

    private static AdviceRow CreateRow(UpgradeAdvice advice) => advice.Level switch
    {
        AdviceLevel.Important => new AdviceRow("Улучшить в первую очередь", Brushes.IndianRed, advice),
        AdviceLevel.Optional => new AdviceRow("Можно улучшить", Brushes.Goldenrod, advice),
        AdviceLevel.Unknown => new AdviceRow("Нужно уточнить", Brushes.SteelBlue, advice),
        _ => new AdviceRow("Хватает", Brushes.MediumSeaGreen, advice),
    };
}
