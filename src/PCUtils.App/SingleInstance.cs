using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace PCUtils.App;

/// <summary>Не даёт открыть вторую копию: она лишь просит первую показать своё окно.</summary>
internal sealed class SingleInstance : IDisposable
{
    // Local\ ограничивает имя текущим сеансом: у другого пользователя ПК будет своя копия.
    private const string EventName = @"Local\PCUtils-ShowWindow";
    // По этому имени установщик узнаёт, что программа ещё открыта. То же имя указано в installer\PCUtils.iss.
    private const string RunningMutexName = @"Local\PCUtils-Running";
    private const int AnyProcess = -1;

    private readonly EventWaitHandle _showRequested;
    private readonly Mutex _running = new(initiallyOwned: false, RunningMutexName);
    private RegisteredWaitHandle? _registration;

    private SingleInstance(EventWaitHandle showRequested) => _showRequested = showRequested;

    /// <summary>Возвращает null, если приложение уже запущено; его окно при этом выйдет вперёд.</summary>
    public static SingleInstance? TryAcquire()
    {
        var handle = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, EventName, out var isFirst, CreateSecurity());
        if (isFirst)
        {
            return new SingleInstance(handle);
        }

        using (handle)
        {
            // Windows не даёт фоновой программе выйти вперёд, пока активная ей не разрешит.
            AllowSetForegroundWindow(AnyProcess);
            handle.Set();
        }

        return null;
    }

    public void ListenForShowRequests(Action showWindow) =>
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _showRequested, (_, _) => showWindow(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _registration?.Unregister(null);
        _showRequested.Dispose();
        _running.Dispose();
    }

    /// <summary>Без явного разрешения обычная копия не смогла бы обратиться к запущенной от администратора.</summary>
    private static EventWaitHandleSecurity CreateSecurity()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new EventWaitHandleSecurity();
        security.AddAccessRule(new EventWaitHandleAccessRule(identity.User!, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return security;
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
