using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using PCUtils.Core.Updates;

namespace PCUtils.App;

public sealed class UpdateViewModel : ObservableObject, IDisposable
{
    private const string UninstallKey =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{7D0C2B0E-3E0B-4C55-9C57-5B6E2F1A8D34}_is1";

    // Установщик сам дождётся закрытия программы и откроет её снова.
    private const string InstallerArguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE=1";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http = new() { Timeout = DownloadTimeout };
    private readonly UpdateService _service;
    private readonly bool _isInstalled = IsInstalledCopy();
    private AvailableUpdate? _update;
    private string _text = "";
    private Visibility _visibility = Visibility.Collapsed;

    public UpdateViewModel()
    {
        _service = new UpdateService(_http, CurrentVersion);
        UpdateCommand = new AsyncCommand(UpdateAsync);
    }

    public static Version CurrentVersion { get; } = new(typeof(UpdateViewModel).Assembly.GetName().Version!.ToString(3));

    public AsyncCommand UpdateCommand { get; }

    public string ButtonText => _isInstalled ? "Обновить" : "Открыть страницу";

    public string Text { get => _text; private set => SetField(ref _text, value); }

    public Visibility Visibility { get => _visibility; private set => SetField(ref _visibility, value); }

    /// <summary>Проверяет версию при запуске и затем раз в сутки. Без спроса ничего не скачивает.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(CheckInterval);
        try
        {
            do
            {
                await CheckAsync(cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Окно закрывают.
        }
    }

    public void Dispose() => _http.Dispose();

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            _update = await _service.CheckAsync(cancellationToken);
            if (_update is not null)
            {
                Text = $"Доступна версия {_update.Version}, у вас {CurrentVersion}.";
                Visibility = Visibility.Visible;
            }
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested
            && e is HttpRequestException or OperationCanceledException or InvalidDataException or JsonException)
        {
            // Нет сети или GitHub недоступен: мониторингу это не мешает, проверка повторится через сутки.
        }
    }

    private async Task UpdateAsync()
    {
        if (_update is null)
        {
            return;
        }

        try
        {
            if (!_isInstalled)
            {
                // Копию из папки сборки или архива установщик не обновит: он поставит программу в другое место.
                Process.Start(new ProcessStartInfo(UpdateService.RepositoryUrl + "/releases/latest") { UseShellExecute = true })?.Dispose();
                return;
            }

            Text = $"Скачиваю версию {_update.Version}…";
            var folder = Directory.CreateTempSubdirectory("PCUtils-update-").FullName;
            using var installer = await _service.DownloadAsync(_update, folder, CancellationToken.None);
            Text = "Запускаю установку, программа откроется снова сама.";
            Process.Start(new ProcessStartInfo(installer.Path, InstallerArguments) { UseShellExecute = true })?.Dispose();
            Application.Current.MainWindow?.Close();
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException
            or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            Text = $"Обновить не удалось: {e.Message}";
        }
    }

    private static bool IsInstalledCopy()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(UninstallKey);
        return key?.GetValue("InstallLocation") is string location && string.Equals(
            Path.TrimEndingDirectorySeparator(location),
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
            StringComparison.OrdinalIgnoreCase);
    }
}
