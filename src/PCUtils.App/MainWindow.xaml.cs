using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace PCUtils.App;

[SuppressMessage("Reliability", "CA1001", Justification = "WPF не вызывает Dispose у окон: ресурсы освобождаются в OnClosing.")]
public partial class MainWindow : Window
{
    private const int DeviceChangeMessage = 0x0219;
    private const int DisplayChangeMessage = 0x007E;

    // Одно устройство вызывает серию сообщений: ждём, пока она закончится.
    private readonly DispatcherTimer _hardwareChangeTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly MainViewModel _viewModel = new();
    private readonly CancellationTokenSource _cancellation = new();
    private Task _refreshLoop = Task.CompletedTask;
    private bool _isReadyToClose;

    public MainWindow()
    {
        // Без этого WPF пишет числа в американском формате.
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        InitializeComponent();
        Title = $"PCUtils {UpdateViewModel.CurrentVersion}";
        DataContext = _viewModel;
        StateChanged += (_, _) => _viewModel.IsPaused = WindowState == WindowState.Minimized;
        _hardwareChangeTimer.Tick += async (_, _) =>
        {
            _hardwareChangeTimer.Stop();
            await _viewModel.HandleHardwareChangeAsync();
        };
        Loaded += (_, _) => _refreshLoop = _viewModel.RunAsync(_cancellation.Token);
    }

    public void BringToFront()
    {
        // Окно уже закрывается: показывать его снова нельзя.
        if (_cancellation.IsCancellationRequested)
        {
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook(HandleWindowMessage);
    }

    private nint HandleWindowMessage(nint window, int message, nint wParam, nint lParam, ref bool isHandled)
    {
        if (message is DeviceChangeMessage or DisplayChangeMessage)
        {
            _hardwareChangeTimer.Stop();
            _hardwareChangeTimer.Start();
        }

        return 0;
    }

    /// <summary>Датчики нельзя закрывать посреди замера, поэтому окно сначала дожидается его конца.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        if (_isReadyToClose)
        {
            return;
        }

        e.Cancel = true;
        if (_cancellation.IsCancellationRequested)
        {
            return;
        }

        _hardwareChangeTimer.Stop();
        Hide();
        await _cancellation.CancelAsync();
        await _refreshLoop;
        _viewModel.Dispose();
        _cancellation.Dispose();
        _isReadyToClose = true;
        // Close нельзя вызывать, пока не закончилась обработка первого закрытия.
        await Dispatcher.InvokeAsync(Close);
    }
}
