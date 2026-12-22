using PCUtils.Core.Processes;

namespace PCUtils.App;

public sealed class ProgramRow(ProgramUsage usage, bool shouldClose, Action selectionChanged) : ObservableObject
{
    private ProgramUsage _usage = usage;
    private bool _shouldClose = shouldClose;

    public string Key => _usage.Key;

    public string Name => _usage.Name;

    public string? Path => _usage.Path;

    public ProgramUsage Usage
    {
        get => _usage;
        set => SetField(ref _usage, value);
    }

    /// <summary>Разрешение закрывать программу при очистке.</summary>
    public bool ShouldClose
    {
        get => _shouldClose;
        set
        {
            if (SetField(ref _shouldClose, value))
            {
                selectionChanged();
            }
        }
    }
}

/// <summary>Переводит числа и состояние программы в текст для таблицы.</summary>
public sealed class ProgramStatusConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        value switch
        {
            ProgramUsage { ProtectionReason: { } reason } => $"Защищена: {reason}",
            ProgramUsage { IsSlowing: true, CpuPercent: >= ProgramUsage.SlowingCpuPercent } => "Нагружает процессор, можно закрыть",
            ProgramUsage { IsSlowing: true } => "Занимает много памяти, можно закрыть",
            ProgramUsage => "Можно закрыть",
            long bytes => Format.Bytes(bytes),
            _ => "",
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
