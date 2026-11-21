using System.Runtime.InteropServices;

namespace vCMATS.Client.Core.Platform;

/// <summary>Facts about the machine the client is running on.</summary>
public static class PlatformInfo
{
    /// <summary>The operating system family of the current process.</summary>
    /// <exception cref="PlatformNotSupportedException">The OS is not one vCMATS supports.</exception>
    public static HostPlatform Current
    {
        get
        {
            if (OperatingSystem.IsWindows()) return HostPlatform.Windows;
            if (OperatingSystem.IsMacOS()) return HostPlatform.MacOS;
            if (OperatingSystem.IsLinux()) return HostPlatform.Linux;
            throw new PlatformNotSupportedException(
                $"vCMATS does not support {RuntimeInformation.OSDescription}.");
        }
    }

    /// <summary>The .NET runtime identifier the process is running as, for example win-x64 or osx-arm64.</summary>
    public static string RuntimeIdentifier => RuntimeInformation.RuntimeIdentifier;

    /// <summary>Human-readable operating system name and version.</summary>
    public static string OsDescription => RuntimeInformation.OSDescription;

    /// <summary>Name and version of the .NET runtime in use.</summary>
    public static string RuntimeDescription => RuntimeInformation.FrameworkDescription;
}
