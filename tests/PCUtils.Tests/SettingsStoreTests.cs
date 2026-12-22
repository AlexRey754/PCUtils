using PCUtils.Core.Settings;
using PCUtils.Core.SystemInfo;

namespace PCUtils.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PCUtilsTests").FullName;

    private string FilePath => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Saved_programs_are_loaded_back()
    {
        new SettingsStore(FilePath).Save(new AppSettings { ProgramsToClose = [@"C:\Игры\steam.exe"] });

        Assert.Equal([@"C:\Игры\steam.exe"], new SettingsStore(FilePath).Load().ProgramsToClose);
    }

    [Fact]
    public void Update_keeps_the_other_settings()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings { ProgramsToClose = ["a.exe"] });

        store.Update(s => s with { PowerSupply = new PowerSupplyInfo("FSP", 500) });

        Assert.Equal(["a.exe"], store.Load().ProgramsToClose);
        Assert.Equal(new PowerSupplyInfo("FSP", 500), store.Load().PowerSupply);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("""{"ProgramsToClose":null}""")]
    public void Damaged_file_gives_an_empty_list(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);

        Assert.Empty(new SettingsStore(FilePath).Load().ProgramsToClose);
    }
}
