using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Games;

/// <summary>Identifies the PC display program associated with the selected record sources.</summary>
internal static class SkyrimDisplaySource
{
    internal static bool UsesSpecialEdition(string? primaryPath, IReadOnlyList<string> additionalPaths)
    {
        var foundSpecialEdition = false;
        var consulted = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var path in additionalPaths.Prepend(primaryPath))
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var folder = Directory.Exists(path) ? Path.GetFullPath(path)
                : File.Exists(path) ? Path.GetDirectoryName(Path.GetFullPath(path)) : null;
            if (folder is null) continue;
            if (string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), "Data",
                    StringComparison.OrdinalIgnoreCase))
                folder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder));
            if (folder is null || !consulted.Add(folder)) continue;
            if (!File.Exists(HostPath.TryResolveExisting(folder, @"Data\Skyrim.esm"))) continue;
            if (File.Exists(HostPath.TryResolveExisting(folder, "TESV.exe"))) return false;
            foundSpecialEdition |= File.Exists(HostPath.TryResolveExisting(folder, "SkyrimSE.exe"));
        }
        return foundSpecialEdition;
    }
}
