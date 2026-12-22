namespace PCUtils.Core.Cleanup;

public static class TempFolders
{
    private static readonly string[] AllowedNames = ["Temp", "Tmp", "CrashDumps"];

    public static IReadOnlyList<string> ForThisComputer()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return new[] { Path.GetTempPath(), Path.Combine(localAppData, "CrashDumps"), Path.Combine(windows, "Temp") }
            .Select(Path.TrimEndingDirectorySeparator)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(IsSafeToClean)
            .ToList();
    }

    /// <summary>Переменная TEMP может указывать куда угодно, даже на корень диска. Такие папки не чистим.</summary>
    public static bool IsSafeToClean(string folder) =>
        Path.IsPathFullyQualified(folder)
        && AllowedNames.Contains(Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)
        && Directory.Exists(folder)
        && !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);
}
