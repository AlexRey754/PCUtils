using Microsoft.Win32;
using PCUtils.Core.Processes;

namespace PCUtils.Core.Startup;

/// <summary>
/// Показывает и переключает автозагрузку так же, как Диспетчер задач: сама запись остаётся на месте,
/// меняется только признак в StartupApproved, поэтому любое отключение обратимо.
/// </summary>
public sealed class StartupManager(IReadOnlyList<StartupSource> sources, ProtectionPolicy policy)
{
    private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion";
    private const string Approved = CurrentVersion + @"\Explorer\StartupApproved";
    private const int ApprovalLength = 12;
    private const int DisabledTimeOffset = 4;
    private const byte EnabledFlag = 2;
    private const byte DisabledFlag = 3;

    public static StartupManager ForThisComputer() => new(
        [
            new(RegistryHive.CurrentUser, CurrentVersion + @"\Run", null, Approved + @"\Run"),
            new(RegistryHive.LocalMachine, CurrentVersion + @"\Run", null, Approved + @"\Run"),
            new(RegistryHive.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", null, Approved + @"\Run32"),
            new(RegistryHive.CurrentUser, null, Environment.GetFolderPath(Environment.SpecialFolder.Startup), Approved + @"\StartupFolder"),
            new(RegistryHive.LocalMachine, null, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Approved + @"\StartupFolder"),
        ],
        ProtectionPolicy.ForThisComputer());

    public IReadOnlyList<StartupEntry> Read() =>
        sources.SelectMany(ReadSource).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static void SetEnabled(StartupEntry entry, bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!isEnabled && entry.ProtectionReason is not null)
        {
            throw new InvalidOperationException($"Запись {entry.Name} защищена: {entry.ProtectionReason}");
        }

        var data = new byte[ApprovalLength];
        data[0] = isEnabled ? EnabledFlag : DisabledFlag;
        if (!isEnabled)
        {
            BitConverter.TryWriteBytes(data.AsSpan(DisabledTimeOffset), DateTime.UtcNow.ToFileTimeUtc());
        }

        using var root = OpenRoot(entry.Source);
        using var key = root.CreateSubKey(entry.Source.ApprovalKey);
        key.SetValue(entry.Id, data, RegistryValueKind.Binary);
    }

    /// <summary>Достаёт путь к программе из команды запуска, в том числе записанной без кавычек.</summary>
    public static string? ParseExecutablePath(string command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var text = Environment.ExpandEnvironmentVariables(command).Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }

        const string Extension = ".exe";
        for (var index = text.IndexOf(Extension, StringComparison.OrdinalIgnoreCase);
             index >= 0;
             index = text.IndexOf(Extension, index + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = index + Extension.Length;
            if (end == text.Length || char.IsWhiteSpace(text[end]))
            {
                return text[..end];
            }
        }

        return null;
    }

    private List<StartupEntry> ReadSource(StartupSource source)
    {
        using var root = OpenRoot(source);
        using var approvals = root.OpenSubKey(source.ApprovalKey);
        var entries = new List<StartupEntry>();
        if (source.RunKey is not null)
        {
            using var run = root.OpenSubKey(source.RunKey);
            foreach (var name in run?.GetValueNames() ?? [])
            {
                // Безымянное значение по умолчанию Windows не запускает.
                if (name.Length > 0 && run!.GetValue(name) is string command && command.Length > 0)
                {
                    entries.Add(CreateEntry(source, name, name, command, ParseExecutablePath(command), approvals));
                }
            }
        }

        if (Directory.Exists(source.Folder))
        {
            foreach (var path in Directory.EnumerateFiles(source.Folder))
            {
                var fileName = Path.GetFileName(path);
                if (!fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    entries.Add(CreateEntry(source, fileName, Path.GetFileNameWithoutExtension(path), path, path, approvals));
                }
            }
        }

        return entries;
    }

    private StartupEntry CreateEntry(
        StartupSource source, string id, string name, string command, string? executablePath, RegistryKey? approvals)
    {
        // Нечётный первый байт означает «отключено»; если записи нет, программа включена.
        var isEnabled = approvals?.GetValue(id) is not byte[] { Length: > 0 } data || data[0] % 2 == 0;
        var protection = executablePath is null ? null : policy.GetPathProtectionReason(executablePath);
        return new StartupEntry(source, id, name, command, executablePath, isEnabled, protection);
    }

    private static RegistryKey OpenRoot(StartupSource source) => RegistryKey.OpenBaseKey(source.Hive, RegistryView.Registry64);
}
