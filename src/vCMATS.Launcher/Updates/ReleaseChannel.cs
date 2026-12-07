using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace vCMATS.Launcher.Updates;

/// <summary>A verified package description from the vCMATS release channel.</summary>
public sealed class ClientRelease
{
    internal ClientRelease(Version version, string tag, long size, byte[] digest)
    {
        Version = version;
        Tag = tag;
        Size = size;
        Digest = digest;
    }

    public Version Version { get; }
    internal string Tag { get; }
    internal long Size { get; }
    internal byte[] Digest { get; }
}

internal static class ReleaseChannel
{
    private const string Repository = "maxbelbin/vCMATS-Client";
    private const string AssetName = "vCMATS-win-x64.zip";
    private const string DigestPrefix = "sha256:";
    private const long MaximumDownloadSize = 1024L * 1024 * 1024;

    public static bool TryGetVersion(string? tag, out Version version)
    {
        version = null!;
        if (tag is null) return false;
        var number = tag.StartsWith('v') ? tag[1..] : tag;
        if (!Version.TryParse(number, out var parsed) || parsed.Build < 0 || parsed.Revision >= 0
            || number != parsed.ToString(3))
        {
            return false;
        }

        version = parsed;
        return true;
    }

    public static async Task<ClientRelease?> GetLatestAsync(
        HttpClient httpClient, Version? installedVersion, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = CreateRequest(new Uri($"https://api.github.com/repos/{Repository}/releases/latest"));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        ReleaseMetadata? metadata;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            metadata = await JsonSerializer.DeserializeAsync<ReleaseMetadata>(stream, cancellationToken: deadline.Token)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The update service returned invalid release information.", ex);
        }

        if (metadata is { Draft: true } or { Prerelease: true }) return null;

        if (metadata?.Tag is null || !TryGetVersion(metadata.Tag, out var version))
            throw new InvalidDataException("The latest release does not use a stable version tag such as v0.1.0.");

        if (installedVersion is not null && version <= installedVersion) return null;

        var asset = metadata.Assets?.FirstOrDefault(candidate => candidate?.Name == AssetName);
        if (asset is null)
            throw new InvalidDataException("The latest release does not include a Windows x64 package.");

        if (asset.Size is <= 0 or > MaximumDownloadSize)
            throw new InvalidDataException("The update package has an invalid download size.");

        var digest = asset.Digest;
        if (digest is null || !digest.StartsWith(DigestPrefix, StringComparison.OrdinalIgnoreCase)
            || digest.Length != DigestPrefix.Length + 64 || !digest[DigestPrefix.Length..].All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("The Windows package has no valid SHA-256 digest.");
        }

        return new ClientRelease(version, metadata.Tag, asset.Size, Convert.FromHexString(digest[DigestPrefix.Length..]));
    }

    public static async Task<HttpResponseMessage> OpenDownloadAsync(
        HttpClient httpClient, ClientRelease release, CancellationToken cancellationToken)
    {
        // Never use a caller-supplied URL or send a request to an untrusted redirect location.
        var original = new Uri($"https://github.com/{Repository}/releases/download/{release.Tag}/{AssetName}");
        var location = original;
        for (var redirectCount = 0; redirectCount <= 5; redirectCount++)
        {
            using var request = CreateRequest(location);
            var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri is { } responseUri && !IsDownloadLocation(responseUri, original))
            {
                response.Dispose();
                throw new InvalidDataException("The update download was redirected outside GitHub.");
            }

            if (response.IsSuccessStatusCode) return response;

            using (response)
            {
                if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found
                    or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                {
                    response.EnsureSuccessStatusCode();
                }

                if (response.Headers.Location is not { } target
                    || !Uri.TryCreate(location, target, out var redirect)
                    || !IsDownloadLocation(redirect, original))
                {
                    throw new InvalidDataException("The update download was redirected outside GitHub.");
                }

                location = redirect;
            }
        }

        throw new InvalidDataException("The update download returned too many redirects.");
    }

    private static bool IsDownloadLocation(Uri location, Uri original) =>
        location.Scheme == Uri.UriSchemeHttps && location.IsDefaultPort && location.UserInfo.Length == 0
        && (location == original
            || (location.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"
                && location.AbsolutePath.StartsWith("/github-production-release-asset", StringComparison.Ordinal)));

    private static HttpRequestMessage CreateRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("vCMATS-Launcher", "1.0"));
        return request;
    }

    private sealed record ReleaseMetadata(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] ReleaseAsset?[]? Assets);

    private sealed record ReleaseAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("digest")] string? Digest);
}
