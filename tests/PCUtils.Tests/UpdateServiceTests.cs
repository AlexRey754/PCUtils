using System.Net;
using System.Security.Cryptography;
using PCUtils.Core.Updates;

namespace PCUtils.Tests;

public sealed class UpdateServiceTests : IDisposable
{
    private const string GoodUrl = "https://github.com/AlexRey754/PCUtils/releases/download/v1.10.0/PCUtils-1.10.0-setup.exe";
    private static readonly byte[] Installer = [1, 2, 3];
    private static readonly string Hash = Convert.ToHexString(SHA256.HashData(Installer)).ToLowerInvariant();
    private readonly string _folder = Directory.CreateTempSubdirectory("PCUtilsTests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Release(string url = GoodUrl, string digest = "sha256:abc") => $$"""
        {"tag_name":"v1.10.0","assets":[
          {"name":"PCUtils-1.10.0.zip","browser_download_url":"https://github.com/x","size":5,"digest":"sha256:1"},
          {"name":"PCUtils-1.10.0-setup.exe","browser_download_url":"{{url}}","size":3,"digest":"{{digest}}"}]}
        """;

    private static async Task<T> WithService<T>(string currentVersion, HttpContent content, Func<UpdateService, Task<T>> action)
    {
        using var handler = new FakeHandler(content);
        using var http = new HttpClient(handler);
        return await action(new UpdateService(http, new Version(currentVersion)));
    }

    private static Task<AvailableUpdate?> Check(string currentVersion, string json) =>
        WithService(currentVersion, new StringContent(json), s => s.CheckAsync(TestContext.Current.CancellationToken));

    [Theory]
    [InlineData("1.9.0", true)]
    [InlineData("1.10.0", false)]
    [InlineData("2.0.0", false)]
    public async Task Only_a_newer_version_is_offered(string currentVersion, bool isOffered)
    {
        var update = await Check(currentVersion, Release());

        Assert.Equal(isOffered, update is not null);
        Assert.Equal(isOffered ? new Uri(GoodUrl) : null, update?.InstallerUrl);
    }

    [Theory]
    [InlineData("https://github.com/someone/PCUtils/releases/download/v1.10.0/PCUtils-1.10.0-setup.exe", "sha256:abc")]
    [InlineData("http://github.com/AlexRey754/PCUtils/releases/download/v1.10.0/PCUtils-1.10.0-setup.exe", "sha256:abc")]
    [InlineData(GoodUrl, "")]
    public async Task Untrusted_installer_is_rejected(string url, string digest) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Check("1.0.0", Release(url, digest)));

    [Fact]
    public async Task Verified_installer_cannot_be_replaced_before_launch()
    {
        var update = new AvailableUpdate(new Version(1, 10, 0), new Uri(GoodUrl), 3, Hash);

        using var installer = await WithService("1.0.0", new ByteArrayContent(Installer),
            s => s.DownloadAsync(update, _folder, TestContext.Current.CancellationToken));

        Assert.Equal(Installer, await ReadShared(installer.Path));
        Assert.Throws<IOException>(() => File.WriteAllBytes(installer.Path, [9]));
    }

    [Fact]
    public async Task Installer_with_a_wrong_checksum_is_deleted()
    {
        var update = new AvailableUpdate(new Version(1, 10, 0), new Uri(GoodUrl), 3, new string('0', 64));

        await Assert.ThrowsAsync<InvalidDataException>(() => WithService("1.0.0", new ByteArrayContent(Installer),
            s => s.DownloadAsync(update, _folder, TestContext.Current.CancellationToken)));
        Assert.Empty(Directory.EnumerateFiles(_folder));
    }

    private static Task<byte[]> ReadShared(string path) => File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

    private sealed class FakeHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }
}
