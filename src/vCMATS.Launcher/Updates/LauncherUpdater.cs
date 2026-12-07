using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;

namespace vCMATS.Launcher.Updates;

public sealed record ClientInstallation(Version Version, string ExecutablePath);

public sealed record UpdateProgress(string Message, double? Fraction);

/// <summary>Checks, verifies and installs Windows client updates without modifying the running client.</summary>
public sealed class LauncherUpdater
{
    private const string ClientExecutable = "vCMATS.exe";
    private const string VersionFile = "version.txt";
    private const int BufferSize = 128 * 1024;
    private const long MaximumExtractedSize = 3L * 1024 * 1024 * 1024;
    private const int MaximumEntries = 10_000;
    private static readonly string[] ClientFiles =
        [ClientExecutable, "vCMATS.dll", "vCMATS.deps.json", "vCMATS.runtimeconfig.json"];

    private readonly HttpClient _httpClient;
    private readonly string _versionsPath;
    private readonly string _bundledClientPath;

    public LauncherUpdater(HttpClient httpClient, string? installRoot = null, string? bundledClientPath = null)
    {
        _httpClient = httpClient;
        installRoot ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "vCMATS", "Launcher");
        _versionsPath = Path.Combine(installRoot, "versions");
        _bundledClientPath = bundledClientPath ?? Path.Combine(AppContext.BaseDirectory, "Client");
    }

    /// <summary>Creates a client whose redirects the release channel can validate before following.</summary>
    public static HttpClient CreateHttpClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false });

    public ClientInstallation? GetInstalledClient()
    {
        var current = ReadInstallation(_bundledClientPath);
        if (!Directory.Exists(_versionsPath)) return current;

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(_versionsPath, "v*"))
            {
                var candidate = ReadInstallation(directory);
                // Prefer a downloaded package over a bundled copy at the same version.
                if (candidate is not null && (current is null || candidate.Version >= current.Version))
                    current = candidate;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // An inaccessible update directory should not prevent launching an available client.
        }

        return current;
    }

    public Task<ClientRelease?> CheckForUpdateAsync(CancellationToken cancellationToken = default) =>
        ReleaseChannel.GetLatestAsync(_httpClient, GetInstalledClient()?.Version, cancellationToken);

    public async Task<ClientInstallation> InstallAsync(
        ClientRelease release, IProgress<UpdateProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        cancellationToken.ThrowIfCancellationRequested();
        var current = GetInstalledClient();
        if (current is not null && current.Version >= release.Version) return current;

        Directory.CreateDirectory(_versionsPath);
        var identifier = Guid.NewGuid().ToString("N");
        // Staging is on the same volume as the installed version. A move publishes the complete directory at once.
        var stage = Path.Combine(_versionsPath, ".staging-" + identifier);
        var package = Path.Combine(stage, "package.zip");
        var extracted = Path.Combine(stage, "client");
        var destination = Path.Combine(_versionsPath, $"v{release.Version}-{identifier}");
        Directory.CreateDirectory(extracted);

        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            progress?.Report(new UpdateProgress("Downloading the update…", 0));
            await DownloadVerifiedAsync(release, package, progress, deadline.Token).ConfigureAwait(false);

            progress?.Report(new UpdateProgress("Preparing the new client…", 0.8));
            await ExtractAsync(package, extracted, cancellationToken).ConfigureAwait(false);
            if (!HasClientFiles(extracted))
                throw new InvalidDataException("The update archive does not contain a complete vCMATS client.");

            await File.WriteAllTextAsync(Path.Combine(extracted, VersionFile), release.Version.ToString(3), cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            current = GetInstalledClient();
            if (current is not null && current.Version >= release.Version) return current;

            Directory.Move(extracted, destination);
            progress?.Report(new UpdateProgress("Update installed.", 1));
            return new ClientInstallation(release.Version, Path.Combine(destination, ClientExecutable));
        }
        finally
        {
            try
            {
                Directory.Delete(stage, recursive: true);
            }
            catch (IOException)
            {
                // Antivirus or an unexpected shutdown can leave a stage behind, but stages are never launched.
            }
            catch (UnauthorizedAccessException)
            {
                // A cleanup error should not hide the update result.
            }
        }
    }

    private async Task DownloadVerifiedAsync(
        ClientRelease release, string package, IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        using var response = await ReleaseChannel.OpenDownloadAsync(_httpClient, release, cancellationToken)
            .ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is { } contentLength && contentLength != release.Size)
            throw new InvalidDataException("The update download size does not match the release.");

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = new FileStream(package, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long received = 0;
            var previousPercent = 0;
            int count;
            while ((count = await source.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false)) > 0)
            {
                received += count;
                if (received > release.Size)
                    throw new InvalidDataException("The update download is larger than the release package.");

                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                var percent = (int)(received * 100 / release.Size);
                if (percent > previousPercent)
                {
                    previousPercent = percent;
                    progress?.Report(new UpdateProgress("Downloading the update…", percent * 0.0075));
                }
            }

            if (received != release.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), release.Digest))
                throw new InvalidDataException("The download does not match the published SHA-256 digest.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task ExtractAsync(string package, string destination, CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(package);
        if (archive.Entries.Count > MaximumEntries)
            throw new InvalidDataException("The update archive contains too many files.");

        long expanded = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = GetEntryPath(entry, destination, seen, out var directory);
                if (directory)
                {
                    if (entry.Length != 0) throw new InvalidDataException("An archive directory contains file data.");
                    Directory.CreateDirectory(path);
                    continue;
                }

                if (entry.Length > MaximumExtractedSize - expanded)
                    throw new InvalidDataException("The extracted update would exceed its maximum allowed size.");

                expanded += entry.Length;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
                using var source = entry.Open();
                long written = 0;
                int count;
                while ((count = await source.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    written += count;
                    if (written > entry.Length)
                        throw new InvalidDataException("An extracted file is larger than its archive entry.");

                    await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                }

                if (written != entry.Length)
                    throw new InvalidDataException("An extracted file is shorter than its archive entry.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static string GetEntryPath(ZipArchiveEntry entry, string destination, HashSet<string> seen, out bool directory)
    {
        var name = entry.FullName.Replace('\\', '/');
        directory = name.EndsWith('/');
        var relative = directory ? name[..^1] : name;
        var parts = relative.Split('/');
        var unixType = (entry.ExternalAttributes >> 16) & 0xf000;
        if (parts.Any(IsUnsafeName) || !seen.Add(relative) || unixType == 0xa000
            || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("The update archive contains an unsafe or duplicate path.");
        }

        return Path.Combine(destination, Path.Combine(parts));
    }

    private static bool IsUnsafeName(string part)
    {
        if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ')
            || part.Any(c => c < 32 || "<>:\"|?*".Contains(c)))
        {
            return true;
        }

        // Windows device aliases are reserved even when followed by an extension.
        var stem = part.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && "123456789¹²³".Contains(stem[3]));
    }

    private static ClientInstallation? ReadInstallation(string path)
    {
        if (!HasClientFiles(path) || !File.Exists(Path.Combine(path, VersionFile))) return null;
        try
        {
            var stamp = File.ReadAllText(Path.Combine(path, VersionFile)).Trim();
            return ReleaseChannel.TryGetVersion(stamp, out var version)
                ? new ClientInstallation(version, Path.Combine(path, ClientExecutable))
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool HasClientFiles(string path) => ClientFiles.All(file => File.Exists(Path.Combine(path, file)));
}
