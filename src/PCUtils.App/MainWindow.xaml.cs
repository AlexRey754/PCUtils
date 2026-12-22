using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace PCUtils.App;

[SuppressMessage("Reliability", "CA1001", Justification = "WPF не вызывает Dispose у окон: ресурсы освобождаются в OnClosing.")]
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly CancellationTokenSource _cancellation = new();
    private Task _refreshLoop = Task.CompletedTask;
    private bool _isReadyToClose;

    public MainWindow()
    {
        // Без этого WPF пишет числа в американском формате.
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => _refreshLoop = _viewModel.RunAsync(_cancellation.Token);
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
