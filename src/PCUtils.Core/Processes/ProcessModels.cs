namespace PCUtils.Core.Processes;

/// <summary>Состояние одного процесса. Path равен null, если Windows не дала доступ.</summary>
/// <param name="IsUserProcess">Запущен текущим пользователем в текущем сеансе, то есть не служба.</param>
public sealed record ProcessSnapshot(
    int Id,
    int ParentId,
    string Name,
    string? Path,
    DateTime StartTimeUtc,
    TimeSpan CpuTime,
    long MemoryBytes,
    bool IsUserProcess);

public sealed record ProcessSample(TimeSpan Timestamp, IReadOnlyList<ProcessSnapshot> Processes);

/// <summary>Все процессы одного исполняемого файла.</summary>
/// <param name="ProtectionReason">Почему программу нельзя закрыть; null, если можно.</param>
public sealed record ProgramUsage(
    string Key,
    string Name,
    string? Path,
    IReadOnlyList<ProcessSnapshot> Processes,
    double CpuPercent,
    long MemoryBytes,
    string? ProtectionReason)
{
    public const double SlowingCpuPercent = 5;
    public const long SlowingMemoryBytes = 200L * 1024 * 1024;

    public bool IsClosable => ProtectionReason is null;

    public bool IsSlowing => IsClosable && (CpuPercent >= SlowingCpuPercent || MemoryBytes >= SlowingMemoryBytes);
}
