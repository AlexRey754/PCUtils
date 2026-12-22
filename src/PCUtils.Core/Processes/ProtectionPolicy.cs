namespace PCUtils.Core.Processes;

/// <summary>
/// Решает, какие программы закрывать нельзя. Правило по умолчанию: если о процессе
/// что-то неизвестно, он защищён.
/// </summary>
public sealed class ProtectionPolicy(string windowsDirectory, string? ownPath)
{
    // Папки драйверов и защиты, которые работают от имени пользователя.
    private static readonly string[] ProtectedFolders =
    [
        @"\NVIDIA Corporation\", @"\NVIDIA\", @"\AMD\", @"\Intel\", @"\Realtek\",
        @"\Windows Defender\", @"\Windows Defender Advanced Threat Protection\", @"\Microsoft.SecHealthUI",
    ];

    // По имени интерпретатора нельзя понять, что он выполняет: это может быть бот, сервер или сборка.
    private static readonly HashSet<string> Interpreters = new(StringComparer.OrdinalIgnoreCase)
    {
        "python", "pythonw", "node", "java", "javaw", "ruby", "perl", "php", "deno", "bun",
        "powershell", "pwsh", "cmd", "bash", "wsl", "dotnet",
    };

    // Компонент, который показывает окна чужих программ.
    private static readonly HashSet<string> SharedComponents = new(StringComparer.OrdinalIgnoreCase) { "msedgewebview2" };

    private readonly string _windowsPrefix = System.IO.Path.TrimEndingDirectorySeparator(windowsDirectory) + @"\";

    public static ProtectionPolicy ForThisComputer() =>
        new(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.ProcessPath);

    public static bool IsInterpreter(string processName) => Interpreters.Contains(processName);

    /// <summary>Проверяет только расположение файла: годится и для программ, которые сейчас не запущены.</summary>
    public string? GetPathProtectionReason(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (path.StartsWith(_windowsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return "Часть Windows";
        }

        return ProtectedFolders.Any(folder => path.Contains(folder, StringComparison.OrdinalIgnoreCase)) ? "Драйвер или защита" : null;
    }

    public string? GetProtectionReason(ProcessSnapshot process)
    {
        ArgumentNullException.ThrowIfNull(process);

        if (process.Path is null)
        {
            return "Нет доступа к сведениям";
        }

        if (string.Equals(process.Path, ownPath, StringComparison.OrdinalIgnoreCase))
        {
            return "Сама утилита";
        }

        if (GetPathProtectionReason(process.Path) is { } reason)
        {
            return reason;
        }

        if (!process.IsUserProcess)
        {
            return "Служба или другой пользователь";
        }

        if (IsInterpreter(process.Name))
        {
            return "Выполняет чужой скрипт";
        }

        return SharedComponents.Contains(process.Name) ? "Нужен другим программам" : null;
    }
}
