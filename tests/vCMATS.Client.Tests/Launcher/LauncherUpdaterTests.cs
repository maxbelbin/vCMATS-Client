using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using vCMATS.Launcher.Updates;

namespace vCMATS.Client.Tests.Launcher;

public sealed class LauncherUpdaterTests : IDisposable
{
    private const string ReleaseApi = "https://api.github.com/repos/maxbelbin/vCMATS-Client/releases/latest";
    private const string AssetName = "vCMATS-win-x64.zip";
    private static readonly string[] ClientFiles =
    [
        "vCMATS.exe",
        "vCMATS.dll",
        "vCMATS.deps.json",
        "vCMATS.runtimeconfig.json",
    ];

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("vcmats-launcher-tests-");
    private string InstallRoot => Path.Combine(_temp.FullName, "installed");
    private string BundledClient => Path.Combine(_temp.FullName, "bundle");

    [Fact]
    public async Task Offline_check_leaves_the_bundled_client_ready_to_launch()
    {
        CreateBundledClient();
        using var http = new HttpClient(new StubHandler(_ => throw new HttpRequestException("Offline")));
        var updater = CreateUpdater(http);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        var installed = Assert.IsType<ClientInstallation>(updater.GetInstalledClient());
        Assert.Equal(new Version(0, 1, 0), installed.Version);
        Assert.Equal(Path.Combine(BundledClient, "vCMATS.exe"), installed.ExecutablePath);
    }

    [Fact]
    public async Task Repository_without_a_release_has_no_available_update()
    {
        using var http = new HttpClient(new StubHandler(request =>
        {
            Assert.Equal(ReleaseApi, request.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        Assert.Null(await CreateUpdater(http).CheckForUpdateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Older_release_does_not_replace_a_newer_bundled_client()
    {
        CreateBundledClient("0.3.0");
        using var http = ReleaseClient(CreateArchive());

        Assert.Null(await CreateUpdater(http).CheckForUpdateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Release_without_a_digest_is_not_offered()
    {
        CreateBundledClient();
        using var http = ReleaseClient(CreateArchive(), includeDigest: false);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            CreateUpdater(http).CheckForUpdateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Verified_update_becomes_the_client_on_the_next_start()
    {
        CreateBundledClient();
        using var http = ReleaseClient(CreateArchive());
        var updater = CreateUpdater(http);

        var offered = Assert.IsType<ClientRelease>(
            await updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));
        var installed = await updater.InstallAsync(offered, cancellationToken: TestContext.Current.CancellationToken);
        var nextStart = Assert.IsType<ClientInstallation>(CreateUpdater(http).GetInstalledClient());

        Assert.Equal(new Version(0, 2, 0), installed.Version);
        Assert.Equal(installed.ExecutablePath, nextStart.ExecutablePath);
        Assert.Equal("updated", File.ReadAllText(installed.ExecutablePath));
        Assert.Equal("bundled", File.ReadAllText(Path.Combine(BundledClient, "vCMATS.exe")));
        Assert.Null(await updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Download_rejects_redirects_to_a_different_host()
    {
        CreateBundledClient();
        using var http = ReleaseClient(CreateArchive(), downloadResponse: () =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://example.invalid/untrusted.zip");
            return redirect;
        });
        var updater = CreateUpdater(http);
        var offered = Assert.IsType<ClientRelease>(
            await updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            updater.InstallAsync(offered, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(Path.Combine(BundledClient, "vCMATS.exe"), updater.GetInstalledClient()?.ExecutablePath);
    }

    [Fact]
    public async Task Verified_archive_with_a_reserved_windows_filename_is_rejected()
    {
        CreateBundledClient();
        using var http = ReleaseClient(CreateArchive(extraEntry: "data/CON.txt"));
        var updater = CreateUpdater(http);
        var offered = Assert.IsType<ClientRelease>(
            await updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            updater.InstallAsync(offered, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(Path.Combine(BundledClient, "vCMATS.exe"), updater.GetInstalledClient()?.ExecutablePath);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Invalid_update_preserves_the_previous_client(bool wrongDigest)
    {
        CreateBundledClient();
        var archive = CreateArchive(omitExecutable: !wrongDigest);
        using var http = ReleaseClient(archive, wrongDigest ? new string('0', 64) : null);
        var updater = CreateUpdater(http);
        var offered = Assert.IsType<ClientRelease>(
            await updater.CheckForUpdateAsync(TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            updater.InstallAsync(offered, cancellationToken: TestContext.Current.CancellationToken));

        var installed = Assert.IsType<ClientInstallation>(CreateUpdater(http).GetInstalledClient());
        Assert.Equal(new Version(0, 1, 0), installed.Version);
        Assert.Equal(Path.Combine(BundledClient, "vCMATS.exe"), installed.ExecutablePath);
    }

    private LauncherUpdater CreateUpdater(HttpClient http) => new(http, InstallRoot, BundledClient);

    private void CreateBundledClient(string version = "0.1.0")
    {
        Directory.CreateDirectory(BundledClient);
        File.WriteAllText(Path.Combine(BundledClient, "version.txt"), version);
        foreach (var file in ClientFiles)
        {
            File.WriteAllText(Path.Combine(BundledClient, file), "bundled");
        }
    }

    private static byte[] CreateArchive(bool omitExecutable = false, string? extraEntry = null)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in ClientFiles)
            {
                if (omitExecutable && file == "vCMATS.exe") continue;
                using var writer = new StreamWriter(zip.CreateEntry(file).Open());
                writer.Write("updated");
            }

            if (extraEntry is not null) zip.CreateEntry(extraEntry);
        }
        return bytes.ToArray();
    }

    private static HttpClient ReleaseClient(
        byte[] archive, string? digest = null, Func<HttpResponseMessage>? downloadResponse = null,
        bool includeDigest = true)
    {
        const string tag = "v0.2.0";
        digest ??= Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        var release = JsonSerializer.Serialize(new
        {
            tag_name = tag,
            draft = false,
            prerelease = false,
            assets = new[]
            {
                new
                {
                    name = AssetName,
                    state = "uploaded",
                    size = archive.Length,
                    digest = includeDigest ? $"sha256:{digest}" : null,
                    browser_download_url = "https://example.invalid/untrusted.zip",
                },
            },
        });
        return new HttpClient(new StubHandler(request =>
        {
            if (request.AbsoluteUri == ReleaseApi)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release) };
            Assert.Equal($"https://github.com/maxbelbin/vCMATS-Client/releases/download/{tag}/{AssetName}", request.AbsoluteUri);
            return downloadResponse?.Invoke()
                ?? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) };
        }));
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private sealed class StubHandler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal(HttpMethod.Get, request.Method);
            var response = respond(Assert.IsType<Uri>(request.RequestUri));
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
