using PCUtils.Core.Processes;

namespace PCUtils.Core.Cleanup;

public sealed record ProgramCloseReport(string Name, CloseResult Result);

public sealed record CleanupReport(TempCleanupResult Files, IReadOnlyList<ProgramCloseReport> Programs);

/// <summary>Очистка в один клик: закрывает отмеченные программы, затем удаляет временные файлы.</summary>
public sealed class CleanupService(ProgramAnalyzer analyzer, ProgramCloser closer, TempFileCleaner fileCleaner)
{
    public async Task<CleanupReport> RunAsync(IReadOnlySet<string> programPaths, CancellationToken cancellationToken)
    {
        // Список процессов читается заново: с момента показа на экране он мог измениться.
        var programs = SelectPrograms(analyzer.Analyze(new ProcessReader().Read(), null), programPaths);
        var results = await Task.WhenAll(programs.Select(async program =>
            new ProgramCloseReport(program.Name, await closer.CloseAsync(program, cancellationToken).ConfigureAwait(false))))
            .ConfigureAwait(false);

        var files = await Task.Run(() => fileCleaner.Clean(cancellationToken), cancellationToken).ConfigureAwait(false);
        return new CleanupReport(files, results);
    }

    public static IReadOnlyList<ProgramUsage> SelectPrograms(IReadOnlyList<ProgramUsage> programs, IReadOnlySet<string> programPaths) =>
        programs.Where(p => p.IsClosable && p.Path is not null && programPaths.Contains(p.Path)).ToList();
}
