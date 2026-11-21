using vCMATS.Client.Core.Platform;

namespace vCMATS.Client.Core.Datasets.VatSys;

/// <summary>Finds vatSys profiles already on this machine.</summary>
public static class VatSysProfileLocator
{
    /// <summary>
    /// Folders that hold one sub-folder per profile, in the order they are searched:
    /// vCMATS's own data folder first, then the place vatSys keeps its profiles
    /// (<c>Documents/vatSys Files/Profiles</c>), so a Windows user with vatSys
    /// installed shares the copy it keeps up to date.
    /// </summary>
    public static IReadOnlyList<string> SearchRoots(AppPaths paths)
    {
        var roots = new List<string> { Path.Combine(paths.Data, "Profiles") };

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrEmpty(documents))
        {
            roots.Add(Path.Combine(documents, "vatSys Files", "Profiles"));
        }

        return roots;
    }

    /// <summary>Every profile folder found under the search roots.</summary>
    public static IReadOnlyList<string> FindProfiles(AppPaths paths) => FindProfiles(SearchRoots(paths));

    /// <summary>Every profile folder found directly under the given folders.</summary>
    public static IReadOnlyList<string> FindProfiles(IEnumerable<string> roots)
    {
        var found = new List<string>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;

            try
            {
                found.AddRange(Directory.EnumerateDirectories(root)
                    .Where(VatSysProfileLoader.IsProfileDirectory)
                    .OrderBy(d => d, StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A folder we cannot list simply contributes no profiles.
            }
        }

        return found;
    }
}
