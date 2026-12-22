using System.ComponentModel;
using System.Diagnostics;

namespace PCUtils.Core.Processes;

public enum CloseResult { Closed, WaitingForUser, Failed }

/// <summary>Закрывает программу: сначала просит по-хорошему, принудительно завершает только процессы без окна.</summary>
public sealed class ProgramCloser(TimeSpan gracePeriod)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan KillTimeout = TimeSpan.FromSeconds(3);

    public ProgramCloser() : this(TimeSpan.FromSeconds(5))
    {
    }

    public async Task<CloseResult> CloseAsync(ProgramUsage program, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (!program.IsClosable)
        {
            throw new InvalidOperationException($"Программа {program.Name} защищена: {program.ProtectionReason}");
        }

        var processes = program.Processes.Select(TryOpen).OfType<Process>().ToList();
        try
        {
            // ToList: просьбу закрыться должен получить каждый процесс, а не только первый.
            if (processes.Where(p => !p.HasExited).Select(p => p.CloseMainWindow()).ToList().Contains(true))
            {
                await WaitForExitAsync(processes, cancellationToken).ConfigureAwait(false);
            }

            // Окно осталось: скорее всего, программа спрашивает о несохранённых данных.
            // Дочерние процессы тоже не трогаем, иначе она сломается.
            if (processes.Any(HasOpenWindow))
            {
                return CloseResult.WaitingForUser;
            }

            foreach (var process in processes.Where(p => !p.HasExited))
            {
                process.Kill();
            }

            return processes.All(p => p.WaitForExit(KillTimeout)) ? CloseResult.Closed : CloseResult.Failed;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // Процесс успел завершиться сам или Windows отказала в доступе.
            return processes.All(HasExitedSafely) ? CloseResult.Closed : CloseResult.Failed;
        }
        finally
        {
            processes.ForEach(p => p.Dispose());
        }
    }

    private async Task WaitForExitAsync(List<Process> processes, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < gracePeriod && processes.Any(p => !p.HasExited))
        {
            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Открывает процесс и проверяет, что его номер не достался другой программе.</summary>
    private static Process? TryOpen(ProcessSnapshot snapshot)
    {
        Process? process = null;
        try
        {
            process = Process.GetProcessById(snapshot.Id);
            if (process.StartTime.ToUniversalTime() == snapshot.StartTimeUtc)
            {
                return process;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // Процесс уже завершился, закрывать нечего.
        }

        process?.Dispose();
        return null;
    }

    private static bool HasOpenWindow(Process process)
    {
        process.Refresh();
        return !process.HasExited && process.MainWindowHandle != 0;
    }

    private static bool HasExitedSafely(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
