namespace vCMATS.Client.Core.Platform;

/// <summary>
/// Where vCMATS keeps its files for the current user, following each operating
/// system's own convention. All client code takes its directories from here
/// rather than building paths itself.
/// </summary>
/// <param name="Config">Settings the user has chosen. Small, worth backing up.</param>
/// <param name="Data">Downloaded datasets and other files the client needs to run.</param>
/// <param name="Cache">Files that can be deleted at any time and rebuilt.</param>
/// <param name="Logs">Log files.</param>
public sealed record AppPaths(string Config, string Data, string Cache, string Logs)
{
    private const string AppName = "vCMATS";

    /// <summary>Paths for the user running the current process.</summary>
    public static AppPaths ForCurrentUser() => Resolve(
        PlatformInfo.Current,
        Environment.GetEnvironmentVariable,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// Works out the paths for a given platform. Takes the environment and home
    /// directory as arguments so every platform's layout can be tested on any host.
    /// </summary>
    /// <param name="platform">The platform whose convention to follow.</param>
    /// <param name="environment">Looks up an environment variable, returning null when unset.</param>
    /// <param name="home">The user's home directory.</param>
    public static AppPaths Resolve(HostPlatform platform, Func<string, string?> environment, string home)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrEmpty(home);

        switch (platform)
        {
            case HostPlatform.Windows:
            {
                var roaming = NonEmpty(environment("APPDATA")) ?? Path.Combine(home, "AppData", "Roaming");
                var local = NonEmpty(environment("LOCALAPPDATA")) ?? Path.Combine(home, "AppData", "Local");
                var root = Path.Combine(local, AppName);
                return new AppPaths(
                    Config: Path.Combine(roaming, AppName),
                    Data: Path.Combine(root, "Data"),
                    Cache: Path.Combine(root, "Cache"),
                    Logs: Path.Combine(root, "Logs"));
            }

            case HostPlatform.MacOS:
            {
                var library = Path.Combine(home, "Library");
                var support = Path.Combine(library, "Application Support", AppName);
                return new AppPaths(
                    Config: support,
                    Data: Path.Combine(support, "Data"),
                    Cache: Path.Combine(library, "Caches", AppName),
                    Logs: Path.Combine(library, "Logs", AppName));
            }

            case HostPlatform.Linux:
            {
                // XDG Base Directory Specification. Directory names are lower case
                // by convention, and a relative value in an XDG variable is ignored.
                var name = AppName.ToLowerInvariant();
                return new AppPaths(
                    Config: Path.Combine(Xdg(environment, "XDG_CONFIG_HOME") ?? Path.Combine(home, ".config"), name),
                    Data: Path.Combine(Xdg(environment, "XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share"), name),
                    Cache: Path.Combine(Xdg(environment, "XDG_CACHE_HOME") ?? Path.Combine(home, ".cache"), name),
                    Logs: Path.Combine(Xdg(environment, "XDG_STATE_HOME") ?? Path.Combine(home, ".local", "state"), name, "logs"));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(platform), platform, null);
        }
    }

    /// <summary>Creates any of the directories that do not exist yet.</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(Config);
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Cache);
        Directory.CreateDirectory(Logs);
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string? Xdg(Func<string, string?> environment, string variable)
    {
        var value = NonEmpty(environment(variable));
        return value is not null && value.StartsWith('/') ? value : null;
    }
}
