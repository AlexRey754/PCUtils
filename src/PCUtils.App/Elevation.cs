using System.ComponentModel;
using System.Diagnostics;

namespace PCUtils.App;

internal static class Elevation
{
    private const int ErrorCancelled = 1223;

    public static bool IsElevated => Environment.IsPrivilegedProcess;

    /// <summary>Возвращает false, если пользователь отказал: тогда утилита работает без датчиков процессора.</summary>
    public static bool TryRestartElevated()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            return process is not null;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
    }
}
