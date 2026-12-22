using System.Diagnostics;
using PCUtils.Core.Processes;

namespace PCUtils.Tests;

/// <summary>Работают с настоящими процессами, но закрывают только собственную копию ping.</summary>
public sealed class ProcessIntegrationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PCUtilsTests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Reader_sees_the_current_process()
    {
        var own = new ProcessReader().Read().Processes.Single(p => p.Id == Environment.ProcessId);

        Assert.Equal(Environment.ProcessPath, own.Path, ignoreCase: true);
        Assert.True(own.IsUserProcess);
        Assert.True(own.MemoryBytes > 0);
    }

    [Fact]
    public async Task Closer_stops_a_background_program()
    {
        var path = Path.Combine(_folder, "background.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), path);
        using var process = Process.Start(new ProcessStartInfo(path, "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            var analyzer = new ProgramAnalyzer(ProtectionPolicy.ForThisComputer(), 1);
            var program = analyzer.Analyze(new ProcessReader().Read(), null).Single(p => p.Path == path);

            var result = await new ProgramCloser().CloseAsync(program, TestContext.Current.CancellationToken);

            Assert.Equal(CloseResult.Closed, result);
            Assert.True(process.HasExited);
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    [Fact]
    public async Task Closer_refuses_protected_programs()
    {
        var program = new ProgramUsage("x", "x", null, [], 0, 0, "Часть Windows");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ProgramCloser().CloseAsync(program, TestContext.Current.CancellationToken));
    }
}
