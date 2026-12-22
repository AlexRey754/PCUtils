using PCUtils.Core.Cleanup;

namespace PCUtils.Tests;

public sealed class TempFileCleanerTests : IDisposable
{
    private static readonly DateTime Old = DateTime.UtcNow.AddDays(-10);
    private readonly string _root = Directory.CreateTempSubdirectory("PCUtilsTests").FullName;
    private readonly string _temp;

    public TempFileCleanerTests()
    {
        _temp = Path.Combine(_root, "Temp");
        Directory.CreateDirectory(_temp);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private TempCleanupResult Clean() => new TempFileCleaner([_temp]).Clean(TestContext.Current.CancellationToken);

    private string CreateFile(string relativePath, bool isOld = true)
    {
        var path = Path.Combine(_temp, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "12345");
        if (isOld)
        {
            File.SetCreationTimeUtc(path, Old);
            File.SetLastWriteTimeUtc(path, Old);
        }

        return path;
    }

    private void MakeFolderOld(string name)
    {
        Directory.SetCreationTimeUtc(Path.Combine(_temp, name), Old);
        Directory.SetLastWriteTimeUtc(Path.Combine(_temp, name), Old);
    }

    [Fact]
    public void Deletes_old_files_and_folders()
    {
        CreateFile("old.tmp");
        CreateFile(@"folder\old.tmp");
        MakeFolderOld("folder");

        Assert.Equal(new TempCleanupResult(2, 10, 0), Clean());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp));
    }

    [Fact]
    public void Estimate_deletes_nothing()
    {
        var file = CreateFile("old.tmp");

        var result = new TempFileCleaner([_temp]).Estimate(TestContext.Current.CancellationToken);

        Assert.Equal(5, result.Bytes);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void One_recent_file_keeps_the_whole_folder()
    {
        var old = CreateFile(@"folder\old.tmp");
        CreateFile(@"folder\new.tmp", isOld: false);
        MakeFolderOld("folder");

        Assert.Equal(1, Clean().SkippedCount);
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void One_file_in_use_keeps_the_whole_folder()
    {
        var free = CreateFile(@"folder\free.tmp");
        var busy = CreateFile(@"folder\busy.tmp");
        MakeFolderOld("folder");
        using var stream = new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal(1, Clean().SkippedCount);
        Assert.True(File.Exists(free));
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Users")]
    [InlineData("Temp")]
    public void Refuses_folders_that_are_not_temporary(string folder) => Assert.False(TempFolders.IsSafeToClean(folder));

    [Fact]
    public void Accepts_a_real_temp_folder() => Assert.True(TempFolders.IsSafeToClean(_temp));
}
