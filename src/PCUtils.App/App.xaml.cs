using System.Windows;

namespace PCUtils.App;

public partial class App : Application
{
    // Запуск без запроса прав: для разработки и для перезапуска после отказа.
    private const string NoElevationArgument = "--no-elevate";

    protected override void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnStartup(e);

        if (!Elevation.IsElevated && !e.Args.Contains(NoElevationArgument) && Elevation.TryRestartElevated())
        {
            Shutdown();
            return;
        }

        new MainWindow().Show();
    }
}
