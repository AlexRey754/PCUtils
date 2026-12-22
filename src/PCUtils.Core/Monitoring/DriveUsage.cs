namespace PCUtils.Core.Monitoring;

/// <summary>Заполненность одного диска.</summary>
public sealed record DriveUsage(string Name, long TotalBytes, long FreeBytes)
{
    public double UsedPercent => TotalBytes <= 0 ? 0 : Math.Clamp(100.0 * (TotalBytes - FreeBytes) / TotalBytes, 0, 100);

    public static IReadOnlyList<DriveUsage> ReadAll() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(TryRead).OfType<DriveUsage>().ToList();

    private static DriveUsage? TryRead(DriveInfo drive)
    {
        try
        {
            return drive.IsReady ? new DriveUsage(drive.Name[..2], drive.TotalSize, drive.TotalFreeSpace) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Диск отключили между проверкой и чтением: остальные всё равно показываем.
            return null;
        }
    }
}
