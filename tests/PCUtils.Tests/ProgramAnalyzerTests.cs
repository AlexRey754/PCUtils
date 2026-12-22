using PCUtils.Core.Cleanup;
using PCUtils.Core.Processes;

namespace PCUtils.Tests;

public class ProgramAnalyzerTests
{
    private const string AppPath = @"C:\Apps\app.exe";
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ProgramAnalyzer Analyzer = new(new ProtectionPolicy(@"C:\Windows", @"C:\Tools\PCUtils.exe"), 4);

    private static ProcessSnapshot Snapshot(
        int id, string? path = AppPath, int parentId = 0, int startMinute = 0, double cpuSeconds = 0, long memory = 0, bool isUser = true) =>
        new(id, parentId, Path.GetFileNameWithoutExtension(path) ?? "unknown", path, Start.AddMinutes(startMinute),
            TimeSpan.FromSeconds(cpuSeconds), memory, isUser);

    private static IReadOnlyList<ProgramUsage> Analyze(params ProcessSnapshot[] processes) =>
        Analyzer.Analyze(new ProcessSample(TimeSpan.Zero, processes), null);

    [Theory]
    [InlineData(null, true)]
    [InlineData(@"C:\Windows\explorer.exe", true)]
    [InlineData(@"c:\WINDOWS\System32\svchost.exe", true)]
    [InlineData(@"C:\Tools\PCUtils.exe", true)]
    [InlineData(@"C:\Program Files\NVIDIA Corporation\NVDisplay.Container.exe", true)]
    [InlineData(@"F:\MyBot\.venv\Scripts\python.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Microsoft\EdgeWebView\msedgewebview2.exe", true)]
    [InlineData(AppPath, false)]
    public void Protects_everything_that_may_be_important(string? path, bool isProtected) =>
        Assert.Equal(isProtected, !Assert.Single(Analyze(Snapshot(1, path))).IsClosable);

    [Fact]
    public void A_folder_that_only_starts_like_windows_is_not_windows() =>
        Assert.True(Assert.Single(Analyze(Snapshot(1, @"C:\WindowsGames\game.exe"))).IsClosable);

    [Fact]
    public void Services_are_protected() =>
        Assert.False(Assert.Single(Analyze(Snapshot(1, isUser: false))).IsClosable);

    [Fact]
    public void One_protected_process_protects_the_whole_program() =>
        Assert.False(Assert.Single(Analyze(Snapshot(1), Snapshot(2, isUser: false))).IsClosable);

    [Fact]
    public void Program_with_a_script_deep_inside_is_protected()
    {
        var programs = Analyze(
            Snapshot(1), Snapshot(2, @"C:\Apps\helper.exe", 1, 1), Snapshot(3, @"C:\Python\python.exe", 2, 2));

        Assert.All(programs, p => Assert.False(p.IsClosable));
    }

    [Fact]
    public void Reused_parent_id_does_not_count_as_a_parent()
    {
        var programs = Analyze(Snapshot(1, startMinute: 10), Snapshot(2, @"C:\Python\python.exe", 1));

        Assert.True(programs.Single(p => p.Path == AppPath).IsClosable);
    }

    [Fact]
    public void Cpu_is_a_share_of_all_cores_and_adds_up_across_processes()
    {
        var before = new ProcessSample(TimeSpan.Zero, [Snapshot(1, cpuSeconds: 1), Snapshot(2, cpuSeconds: 1)]);
        var after = new ProcessSample(TimeSpan.FromSeconds(10), [Snapshot(1, cpuSeconds: 5), Snapshot(2, cpuSeconds: 3)]);

        var program = Assert.Single(Analyzer.Analyze(after, before));

        Assert.Equal(15, program.CpuPercent, 3);
        Assert.True(program.IsSlowing);
    }

    [Fact]
    public void New_process_with_a_reused_id_has_no_cpu_history()
    {
        var before = new ProcessSample(TimeSpan.Zero, [Snapshot(1)]);
        var after = new ProcessSample(TimeSpan.FromSeconds(1), [Snapshot(1, startMinute: 5, cpuSeconds: 3)]);

        Assert.Equal(0, Assert.Single(Analyzer.Analyze(after, before)).CpuPercent);
    }

    [Fact]
    public void Protected_program_is_never_called_slowing() =>
        Assert.False(Assert.Single(Analyze(Snapshot(1, @"C:\Windows\a.exe", memory: long.MaxValue / 2))).IsSlowing);

    [Fact]
    public void Cleanup_takes_only_selected_programs_that_are_still_closable()
    {
        var programs = Analyze(Snapshot(1), Snapshot(2, @"C:\Apps\other.exe"), Snapshot(3, @"C:\Windows\explorer.exe"));
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { AppPath, @"C:\Windows\explorer.exe" };

        Assert.Equal(AppPath, Assert.Single(CleanupService.SelectPrograms(programs, selected)).Path);
    }
}
