using vCMATS.Client.Core.Platform;

namespace vCMATS.Client.Tests.Platform;

public class AppPathsTests
{
    private static readonly Func<string, string?> NoEnv = _ => null;

    private static Func<string, string?> Env(params (string Name, string Value)[] variables)
    {
        var map = variables.ToDictionary(v => v.Name, v => v.Value);
        return name => map.GetValueOrDefault(name);
    }

    [Fact]
    public void Windows_uses_roaming_for_settings_and_local_for_everything_else()
    {
        var paths = AppPaths.Resolve(
            HostPlatform.Windows,
            Env(("APPDATA", @"C:\Users\kai\AppData\Roaming"), ("LOCALAPPDATA", @"C:\Users\kai\AppData\Local")),
            @"C:\Users\kai");

        Assert.Equal(Path.Combine(@"C:\Users\kai\AppData\Roaming", "vCMATS"), paths.Config);
        Assert.Equal(Path.Combine(@"C:\Users\kai\AppData\Local", "vCMATS", "Data"), paths.Data);
        Assert.Equal(Path.Combine(@"C:\Users\kai\AppData\Local", "vCMATS", "Cache"), paths.Cache);
        Assert.Equal(Path.Combine(@"C:\Users\kai\AppData\Local", "vCMATS", "Logs"), paths.Logs);
    }

    [Fact]
    public void Windows_falls_back_to_the_home_directory_when_variables_are_missing()
    {
        var paths = AppPaths.Resolve(HostPlatform.Windows, NoEnv, @"C:\Users\kai");

        Assert.Equal(Path.Combine(@"C:\Users\kai", "AppData", "Roaming", "vCMATS"), paths.Config);
        Assert.Equal(Path.Combine(@"C:\Users\kai", "AppData", "Local", "vCMATS", "Data"), paths.Data);
    }

    [Fact]
    public void MacOS_uses_the_user_library()
    {
        var paths = AppPaths.Resolve(HostPlatform.MacOS, NoEnv, "/Users/kai");

        Assert.Equal(Path.Combine("/Users/kai", "Library", "Application Support", "vCMATS"), paths.Config);
        Assert.Equal(Path.Combine("/Users/kai", "Library", "Application Support", "vCMATS", "Data"), paths.Data);
        Assert.Equal(Path.Combine("/Users/kai", "Library", "Caches", "vCMATS"), paths.Cache);
        Assert.Equal(Path.Combine("/Users/kai", "Library", "Logs", "vCMATS"), paths.Logs);
    }

    [Fact]
    public void Linux_uses_xdg_defaults_when_no_variables_are_set()
    {
        var paths = AppPaths.Resolve(HostPlatform.Linux, NoEnv, "/home/kai");

        Assert.Equal(Path.Combine("/home/kai", ".config", "vcmats"), paths.Config);
        Assert.Equal(Path.Combine("/home/kai", ".local", "share", "vcmats"), paths.Data);
        Assert.Equal(Path.Combine("/home/kai", ".cache", "vcmats"), paths.Cache);
        Assert.Equal(Path.Combine("/home/kai", ".local", "state", "vcmats", "logs"), paths.Logs);
    }

    [Fact]
    public void Linux_honours_xdg_variables()
    {
        var paths = AppPaths.Resolve(
            HostPlatform.Linux,
            Env(
                ("XDG_CONFIG_HOME", "/cfg"),
                ("XDG_DATA_HOME", "/data"),
                ("XDG_CACHE_HOME", "/cache"),
                ("XDG_STATE_HOME", "/state")),
            "/home/kai");

        Assert.Equal(Path.Combine("/cfg", "vcmats"), paths.Config);
        Assert.Equal(Path.Combine("/data", "vcmats"), paths.Data);
        Assert.Equal(Path.Combine("/cache", "vcmats"), paths.Cache);
        Assert.Equal(Path.Combine("/state", "vcmats", "logs"), paths.Logs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative/path")]
    public void Linux_ignores_empty_and_relative_xdg_values(string value)
    {
        var paths = AppPaths.Resolve(HostPlatform.Linux, Env(("XDG_CONFIG_HOME", value)), "/home/kai");

        Assert.Equal(Path.Combine("/home/kai", ".config", "vcmats"), paths.Config);
    }

    [Fact]
    public void Current_user_paths_resolve_on_this_host()
    {
        var paths = AppPaths.ForCurrentUser();

        Assert.All(
            new[] { paths.Config, paths.Data, paths.Cache, paths.Logs },
            path => Assert.True(Path.IsPathFullyQualified(path), $"'{path}' is not an absolute path"));
    }
}
