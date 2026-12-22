using System.Text.Json;
using PCUtils.Core.SystemInfo;

namespace PCUtils.Core.Settings;

public sealed record AppSettings
{
    /// <summary>Полные пути программ, которые пользователь разрешил закрывать при очистке.</summary>
    public IReadOnlyList<string> ProgramsToClose { get; init; } = [];

    /// <summary>Вписывает пользователь: блок питания не передаёт компьютеру сведений о себе.</summary>
    public PowerSupplyInfo? PowerSupply { get; init; }
}

public sealed class SettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static SettingsStore ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCUtils", "settings.json"));

    /// <summary>Повреждённый файл откладывается в сторону, и утилита стартует с пустым списком: это безопаснее.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(filePath))
        {
            return new AppSettings();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(filePath));
            return settings?.ProgramsToClose is null ? new AppSettings() : settings;
        }
        catch (JsonException)
        {
            File.Move(filePath, filePath + ".broken", overwrite: true);
            return new AppSettings();
        }
    }

    /// <summary>Меняет часть настроек, сохраняя остальные.</summary>
    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Save(change(Load()));
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        // Запись через временный файл: сбой посередине не испортит настройки.
        var temporaryPath = filePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, Options));
        File.Move(temporaryPath, filePath, overwrite: true);
    }
}
