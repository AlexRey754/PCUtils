using Microsoft.Win32;
using PCUtils.Core.Processes;
using PCUtils.Core.Startup;

namespace PCUtils.Tests;

/// <summary>Работают в собственном временном ключе реестра и не трогают настоящую автозагрузку.</summary>
public sealed class StartupManagerTests : IDisposable
{
    private readonly string _root = $@"Software\PCUtilsTests-{Guid.NewGuid():N}";
    private readonly string _folder = Directory.CreateTempSubdirectory("PCUtilsTests").FullName;
    private readonly StartupManager _manager;

    public StartupManagerTests()
    {
        _manager = new StartupManager(
            [
                new(RegistryHive.CurrentUser, _root + @"\Run", null, _root + @"\Approved"),
                new(RegistryHive.CurrentUser, null, _folder, _root + @"\ApprovedFolder"),
            ],
            new ProtectionPolicy(@"C:\Windows", null));
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
        Directory.Delete(_folder, recursive: true);
    }

    private void AddProgram(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_root + @"\Run");
        key.SetValue(name, command);
    }

    [Fact]
    public void Missing_keys_give_an_empty_list() => Assert.Empty(_manager.Read());

    [Fact]
    public void Program_can_be_disabled_and_enabled_again_without_losing_the_command()
    {
        AddProgram("App", @"C:\Apps\app.exe -silent");
        Assert.True(Assert.Single(_manager.Read()).IsEnabled);

        StartupManager.SetEnabled(_manager.Read()[0], false);
        var disabled = Assert.Single(_manager.Read());
        Assert.False(disabled.IsEnabled);
        Assert.Equal(@"C:\Apps\app.exe -silent", disabled.Command);

        StartupManager.SetEnabled(disabled, true);
        Assert.True(Assert.Single(_manager.Read()).IsEnabled);
    }

    [Fact]
    public void Shortcut_in_the_startup_folder_can_be_disabled()
    {
        File.WriteAllText(Path.Combine(_folder, "Notes.lnk"), "");
        File.WriteAllText(Path.Combine(_folder, "desktop.ini"), "");

        StartupManager.SetEnabled(Assert.Single(_manager.Read()), false);

        var entry = Assert.Single(_manager.Read());
        Assert.Equal("Notes", entry.Name);
        Assert.False(entry.IsEnabled);
        Assert.True(File.Exists(Path.Combine(_folder, "Notes.lnk")));
    }

    [Fact]
    public void Windows_component_cannot_be_disabled()
    {
        AddProgram("SecurityHealth", @"C:\Windows\system32\SecurityHealthSystray.exe");

        Assert.Throws<InvalidOperationException>(() => StartupManager.SetEnabled(_manager.Read()[0], false));
        Assert.True(Assert.Single(_manager.Read()).IsEnabled);
    }

    [Theory]
    [InlineData(@"""C:\My Apps\a.exe"" --hidden", @"C:\My Apps\a.exe")]
    [InlineData(@"C:\My Apps\a.exe --hidden", @"C:\My Apps\a.exe")]
    [InlineData(@"C:\my.exe.files\a.exe", @"C:\my.exe.files\a.exe")]
    [InlineData("something", null)]
    [InlineData("\"", null)]
    public void Executable_path_is_found_in_the_command(string command, string? expected) =>
        Assert.Equal(expected, StartupManager.ParseExecutablePath(command));
}
