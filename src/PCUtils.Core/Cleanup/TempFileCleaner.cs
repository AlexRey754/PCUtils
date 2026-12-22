namespace PCUtils.Core.Cleanup;

public sealed record TempCleanupResult(int FileCount, long Bytes, int SkippedCount);

/// <summary>
/// Удаляет старые временные файлы. Папка внутри Temp удаляется только целиком: если в ней есть
/// хоть один свежий или занятый файл, ею пользуется работающая программа, и её не трогаем.
/// </summary>
public sealed class TempFileCleaner(IReadOnlyList<string> folders, TimeSpan minimumAge)
{
    private static readonly EnumerationOptions TopLevel = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    // Недоступную вложенную папку пропускать нельзя: нужно знать всё содержимое.
    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
    };

    public TempFileCleaner(IReadOnlyList<string> folders) : this(folders, TimeSpan.FromDays(1))
    {
    }

    /// <summary>Считает, сколько можно освободить, ничего не удаляя.</summary>
    public TempCleanupResult Estimate(CancellationToken cancellationToken) => Process(shouldDelete: false, cancellationToken);

    public TempCleanupResult Clean(CancellationToken cancellationToken) => Process(shouldDelete: true, cancellationToken);

    private TempCleanupResult Process(bool shouldDelete, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.UtcNow - minimumAge;
        var fileCount = 0;
        var bytes = 0L;
        var skipped = 0;
        foreach (var entry in folders.SelectMany(EnumerateTopLevel))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var files = GetFilesIfUnused(entry, cutoff, cancellationToken);
                if (files is null)
                {
                    skipped++;
                    continue;
                }

                var size = files.Sum(f => f.Length);
                if (shouldDelete)
                {
                    Delete(entry);
                }

                fileCount += files.Count;
                bytes += size;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        return new TempCleanupResult(fileCount, bytes, skipped);
    }

    private static IEnumerable<FileSystemInfo> EnumerateTopLevel(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFileSystemInfos("*", TopLevel).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Без прав администратора C:\Windows\Temp не читается: это ожидаемо.
            return [];
        }
    }

    /// <summary>Возвращает файлы элемента или null, если его нельзя удалять.</summary>
    private static List<FileInfo>? GetFilesIfUnused(FileSystemInfo root, DateTime cutoff, CancellationToken cancellationToken)
    {
        var files = new List<FileInfo>();
        var pending = new Stack<FileSystemInfo>([root]);
        while (pending.TryPop(out var item))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Ссылка может вести к настоящим документам, поэтому по ссылкам не ходим.
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || IsRecent(item, cutoff))
            {
                return null;
            }

            if (item is DirectoryInfo directory)
            {
                foreach (var child in directory.EnumerateFileSystemInfos("*", Everything))
                {
                    pending.Push(child);
                }
            }
            else if (item is FileInfo file)
            {
                files.Add(file);
            }
        }

        return files.Any(IsInUse) ? null : files;
    }

    // Дата изменения у распакованных файлов бывает старой, поэтому смотрим и на дату создания.
    private static bool IsRecent(FileSystemInfo item, DateTime cutoff) =>
        item.CreationTimeUtc > cutoff || item.LastWriteTimeUtc > cutoff;

    private static bool IsInUse(FileInfo file)
    {
        if (file.IsReadOnly)
        {
            return true;
        }

        try
        {
            // Доступ на запись нужен, чтобы обнаружить и загруженные в память библиотеки.
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void Delete(FileSystemInfo entry)
    {
        if (entry is DirectoryInfo directory)
        {
            directory.Delete(recursive: true);
        }
        else
        {
            entry.Delete();
        }
    }
}
