using System.Collections.ObjectModel;
using System.IO;
using System.Security;
using PCUtils.Core.Startup;

namespace PCUtils.App;

public sealed class StartupViewModel : ObservableObject
{
    private readonly StartupManager _manager = StartupManager.ForThisComputer();
    private string _statusText = "";

    public StartupViewModel()
    {
        RefreshCommand = new AsyncCommand(RefreshAsync);
        RefreshCommand.Execute(null);
    }

    public AsyncCommand RefreshCommand { get; }

    public ObservableCollection<StartupRow> Entries { get; } = [];

    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    private async Task RefreshAsync()
    {
        try
        {
            var entries = await Task.Run(() => _manager.Read().Select(e => (Entry: e, IsMissing: IsFileMissing(e))).ToList());
            Entries.Clear();
            foreach (var (entry, isMissing) in entries)
            {
                Entries.Add(new StartupRow(entry, isMissing, TrySetEnabled));
            }

            ShowCount();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            StatusText = $"Не удалось прочитать автозагрузку: {e.Message}";
        }
    }

    private bool TrySetEnabled(StartupEntry entry, bool isEnabled)
    {
        try
        {
            StartupManager.SetEnabled(entry, isEnabled);
            StatusText = isEnabled
                ? $"{entry.Name}: будет запускаться вместе с Windows."
                : $"{entry.Name}: больше не запускается вместе с Windows. Сейчас программа не закрыта.";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            StatusText = $"Не удалось изменить {entry.Name}: {e.Message}";
            return false;
        }
    }

    private void ShowCount() =>
        StatusText = $"Включено программ: {Entries.Count(e => e.IsEnabled)} из {Entries.Count}. Изменения действуют со следующего входа в Windows.";

    private static bool IsFileMissing(StartupEntry entry) =>
        Path.IsPathFullyQualified(entry.ExecutablePath ?? "") && !File.Exists(entry.ExecutablePath);
}

public sealed class StartupRow(StartupEntry entry, bool isFileMissing, Func<StartupEntry, bool, bool> trySetEnabled) : ObservableObject
{
    private bool _isEnabled = entry.IsEnabled;

    public string Name => entry.Name;

    public string Command => entry.Command;

    public string Scope => entry.Source.IsForAllUsers ? "Все пользователи" : "Только вы";

    public bool CanChange => entry.ProtectionReason is null && (!entry.Source.IsForAllUsers || Elevation.IsElevated);

    public string Note => entry.ProtectionReason is { } reason ? $"Защищена: {reason}"
        : isFileMissing ? "Файл не найден"
        : CanChange ? ""
        : "Нужны права администратора";

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            // Если записать не удалось, значение не меняется и галочка возвращается на место.
            if (value != _isEnabled && trySetEnabled(entry, value))
            {
                SetField(ref _isEnabled, value);
            }
        }
    }
}
