using System.Diagnostics.CodeAnalysis;
using System.Windows;

namespace PCUtils.App;

[SuppressMessage("Reliability", "CA1001", Justification = "WPF не вызывает Dispose у приложения: ресурс освобождается в OnExit.")]
public partial class App : Application
{
    // Запуск без запроса прав: нужен для разработки.
    private const string NoElevationArgument = "--no-elevate";

    private SingleInstance? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnStartup(e);

        // Проверка идёт до запроса прав, чтобы вторая копия не спрашивала их зря.
        _instance = SingleInstance.TryAcquire();
        if (_instance is not null && !Elevation.IsElevated && !e.Args.Contains(NoElevationArgument))
        {
            // Копия с правами администратора должна сама стать первой, поэтому место освобождается заранее.
            _instance.Dispose();
            _instance = Elevation.TryRestartElevated() ? null : SingleInstance.TryAcquire();
        }

        if (_instance is null)
        {
            Shutdown();
            return;
        }

        var window = new MainWindow();
        _instance.ListenForShowRequests(() => Dispatcher.BeginInvoke(window.BringToFront));
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }
}
