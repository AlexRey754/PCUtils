namespace PCUtils.Core.Processes;

/// <summary>Собирает процессы в программы, считает нагрузку и применяет правила защиты.</summary>
public sealed class ProgramAnalyzer(ProtectionPolicy policy, int processorCount)
{
    public IReadOnlyList<ProgramUsage> Analyze(ProcessSample current, ProcessSample? previous)
    {
        ArgumentNullException.ThrowIfNull(current);

        var cpuByProcess = CalculateCpuPercent(current, previous);
        var idsRunningScripts = FindProcessesRunningScripts(current.Processes);

        return current.Processes
            .GroupBy(p => p.Path ?? p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var processes = group.ToList();
                return new ProgramUsage(
                    group.Key,
                    processes[0].Name,
                    processes[0].Path,
                    processes,
                    processes.Sum(p => cpuByProcess.GetValueOrDefault(p.Id)),
                    processes.Sum(p => p.MemoryBytes),
                    GetGroupProtection(processes, idsRunningScripts));
            })
            .OrderByDescending(p => p.IsSlowing)
            .ThenByDescending(p => p.MemoryBytes)
            .ToList();
    }

    private string? GetGroupProtection(List<ProcessSnapshot> processes, HashSet<int> idsRunningScripts)
    {
        var reason = processes.Select(policy.GetProtectionReason).FirstOrDefault(r => r is not null);
        if (reason is not null)
        {
            return reason;
        }

        return processes.Any(p => idsRunningScripts.Contains(p.Id)) ? "Внутри работает скрипт" : null;
    }

    private Dictionary<int, double> CalculateCpuPercent(ProcessSample current, ProcessSample? previous)
    {
        var result = new Dictionary<int, double>();
        var elapsed = previous is null ? TimeSpan.Zero : current.Timestamp - previous.Timestamp;
        if (previous is null || elapsed <= TimeSpan.Zero)
        {
            return result;
        }

        var previousCpu = previous.Processes.ToDictionary(p => (p.Id, p.StartTimeUtc), p => p.CpuTime);
        foreach (var process in current.Processes)
        {
            if (previousCpu.TryGetValue((process.Id, process.StartTimeUtc), out var before))
            {
                var share = (process.CpuTime - before) / elapsed / processorCount * 100;
                result[process.Id] = Math.Clamp(share, 0, 100);
            }
        }

        return result;
    }

    /// <summary>
    /// Находит всех предков интерпретаторов. Если закрыть, например, редактор,
    /// вместе с ним погибнет скрипт, запущенный в его терминале.
    /// </summary>
    private static HashSet<int> FindProcessesRunningScripts(IReadOnlyList<ProcessSnapshot> processes)
    {
        var byId = processes.ToDictionary(p => p.Id);
        var ancestors = new HashSet<int>();
        foreach (var interpreter in processes.Where(p => ProtectionPolicy.IsInterpreter(p.Name)))
        {
            var child = interpreter;
            // Windows переиспользует номера процессов: настоящий родитель не может быть моложе потомка.
            while (byId.TryGetValue(child.ParentId, out var parent)
                   && parent.StartTimeUtc <= child.StartTimeUtc
                   && ancestors.Add(parent.Id))
            {
                child = parent;
            }
        }

        return ancestors;
    }
}
