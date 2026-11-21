using vCMATS.Client.Core.Platform;

namespace vCMATS.Client.ViewModels;

/// <summary>
/// Placeholder main view: shows what the client detected about the host so a
/// fresh build can be checked by eye on each operating system.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    public MainViewModel(AppPaths paths)
    {
        Paths = paths;
    }

    public AppPaths Paths { get; }

    public string Version { get; } =
        typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    public string Platform { get; } = PlatformInfo.Current.ToString();

    public string OsDescription { get; } = PlatformInfo.OsDescription;

    public string RuntimeIdentifier { get; } = PlatformInfo.RuntimeIdentifier;

    public string Runtime { get; } = PlatformInfo.RuntimeDescription;
}
