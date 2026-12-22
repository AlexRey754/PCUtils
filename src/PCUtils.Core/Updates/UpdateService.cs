using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace PCUtils.Core.Updates;

public sealed record AvailableUpdate(Version Version, Uri InstallerUrl, long Bytes, string Sha256);

/// <summary>Установщик с проверенной суммой. Пока объект не освобождён, файл нельзя подменить.</summary>
public sealed class VerifiedInstaller(string path, FileStream readLock) : IDisposable
{
    public string Path { get; } = path;

    public void Dispose() => readLock.Dispose();
}

/// <summary>Ищет и скачивает новые версии из выпусков на GitHub.</summary>
public sealed class UpdateService(HttpClient http, Version currentVersion)
{
    public const string RepositoryUrl = "https://github.com/AlexRey754/PCUtils";

    private const string LatestReleaseUrl = "https://api.github.com/repos/AlexRey754/PCUtils/releases/latest";
    private const string DownloadPrefix = RepositoryUrl + "/releases/download/";
    private const string DigestPrefix = "sha256:";
    private const long MaxInstallerBytes = 200L * 1024 * 1024;

    /// <summary>Возвращает null, если установлена последняя версия.</summary>
    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        // GitHub отклоняет запросы без названия программы.
        request.Headers.UserAgent.ParseAdd("PCUtils");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>(cancellationToken).ConfigureAwait(false);
        if (!Version.TryParse(release?.TagName?.TrimStart('v'), out var version) || version <= currentVersion)
        {
            return null;
        }

        var asset = release.Assets?.FirstOrDefault(a => a.Name == $"PCUtils-{version}-setup.exe");
        // Права администратора оправдывают только установщик из нашего репозитория с известной суммой.
        return asset?.Url is { } url && url.StartsWith(DownloadPrefix, StringComparison.Ordinal)
            && asset.Digest is { } digest && digest.StartsWith(DigestPrefix, StringComparison.Ordinal)
            && asset.Size is > 0 and <= MaxInstallerBytes
                ? new AvailableUpdate(version, new Uri(url), asset.Size, digest[DigestPrefix.Length..])
                : throw new InvalidDataException($"В выпуске {version} нет подходящего установщика.");
    }

    public async Task<VerifiedInstaller> DownloadAsync(AvailableUpdate update, string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var path = System.IO.Path.Combine(folder, $"PCUtils-{update.Version}-setup.exe");
        using (var response = await http.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }

        // Сумма считается через тот же дескриптор, который потом держит файл: между проверкой и запуском его не заменить.
        var readLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var hash = await SHA256.HashDataAsync(readLock, cancellationToken).ConfigureAwait(false);
            if (!Convert.ToHexString(hash).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Контрольная сумма установщика не совпала. Файл повреждён или подменён, обновление отменено.");
            }

            return new VerifiedInstaller(path, readLock);
        }
        catch
        {
            await readLock.DisposeAsync().ConfigureAwait(false);
            File.Delete(path);
            throw;
        }
    }

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("assets")] IReadOnlyList<Asset>? Assets);

    private sealed record Asset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("browser_download_url")] string? Url,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("digest")] string? Digest);
}
