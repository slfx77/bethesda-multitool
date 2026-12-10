using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Formats.Zip;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>Mounts the original Fallout Tactics CD data in the same virtual core tree as an installed game.</summary>
internal static class TacticsDiscFileSystem
{
    private const string HeaderName = "data1.hdr";
    private const string CabinetCoreSuffix = "|core";
    private const int MaxNearbyDirectories = 26;
    private const int MaxContentAncestors = 5;
    private const string Disc2Marker = @"cd2\cd2.vol";
    private const string Disc3Marker = @"cd3\cd3.vol";
    private static readonly string[] Disc3Core = [@"Install\core", @"cd3\core"];
    private static readonly string[] Disc2Core = [@"cd2\core", @"Install\core"];

    internal static bool IsDiscRoot(string root) =>
        HostPath.FileExists(root, "BOS.ex_") && HostPath.FileExists(root, HeaderName);

    internal static bool IsCabinetLooseLayer(IGameFileSystem layer) =>
        layer.Label.EndsWith(HeaderName + CabinetCoreSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds the Disc 1 mount for a mission or archive opened directly from a recognized companion disc.</summary>
    internal static string? TryFindAnchorForContent(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        for (var depth = 0; depth < MaxContentAncestors && directory is not null; depth++)
        {
            var relative = VfsPath.Normalize(Path.GetRelativePath(directory, fullPath));
            if (IsDiscContent(directory, relative, Disc2Marker, Disc2Core))
            {
                return FindAnchor(directory, Disc2Marker);
            }

            if (IsDiscContent(directory, relative, Disc3Marker, Disc3Core))
            {
                return FindAnchor(directory, Disc3Marker);
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    private static bool IsDiscContent(string directory, string relative, string marker, IReadOnlyList<string> coreFolders) =>
        HostPath.FileExists(directory, marker) &&
        coreFolders.Any(folder => VfsPath.MatchesPrefix(relative, folder + '\\'));

    private static string? FindAnchor(string contentDisc, string marker)
    {
        var nearby = NearbyDirectories(contentDisc);
        var comparer = HostPath.HostIgnoresCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var matching = nearby.Where(anchor => IsDiscRoot(anchor) && HostPath.FileExists(anchor, "data1.cab") &&
                                                  comparer.Equals(FindDisc(anchor, nearby, marker), contentDisc))
            .Take(2).ToArray();
        return matching.Length == 1 ? matching[0] : null;
    }

    private static string? FindDisc(string anchor, IReadOnlyList<string> nearby, string marker) =>
        HostPath.FileExists(anchor, marker)
            ? anchor
            : nearby.FirstOrDefault(directory => HostPath.FileExists(directory, marker));

    private static string[] NearbyDirectories(string root)
    {
        if (Directory.GetParent(root) is not { } parent)
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(parent.FullName)
                .OrderBy(static path => path, StringComparer.OrdinalIgnoreCase).Take(MaxNearbyDirectories).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    internal static LayeredGameFileSystem Open(string root, bool includeLooseFiles, ArchiveHandleRegistry? registry)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var layers = new List<IGameFileSystem>();
        var archives = new Dictionary<string, ArchiveFileSystem>(StringComparer.OrdinalIgnoreCase);
        var nearby = NearbyDirectories(root);

        AddDirectory(HostPath.ResolveDirectory(root, "core"));
        AddDisc(Disc3Marker, Disc3Core);
        AddDisc(Disc2Marker, Disc2Core);

        var header = HostPath.TryResolveExisting(root, HeaderName) ?? Path.Combine(root, HeaderName);
        try
        {
            var cabinet = InstallShieldCabinet.Parse(header);
            if (includeLooseFiles)
            {
                layers.Add(ArchiveFileSystem.CreateLazyFrom(header + CabinetCoreSuffix,
                    () => new ArchiveHandle(new InstallShieldBackend(cabinet, mountTacticsCore: true))));
            }

            foreach (var entry in cabinet.Files)
            {
                if (!entry.IsValid || !entry.Name.EndsWith(".bos", StringComparison.OrdinalIgnoreCase) ||
                    !cabinet.Directories[entry.DirectoryIndex].Equals("core", StringComparison.OrdinalIgnoreCase) ||
                    archives.ContainsKey(entry.Name))
                {
                    continue;
                }

                var label = header + "|core/" + entry.Name;
                archives.Add(entry.Name, ArchiveFileSystem.CreateLazyFrom(label, () => OpenNestedZip(cabinet, entry, label)));
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Logger.Instance.Info("Fallout Tactics Disc 1 data is unavailable: {0} ({1})", header, error.Message);
        }

        layers.AddRange(archives.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(static item => item.Value));
        return new LayeredGameFileSystem(layers);

        void AddDisc(string marker, IReadOnlyList<string> coreFolders)
        {
            var disc = FindDisc(root, nearby, marker);
            if (disc is null)
            {
                Logger.Instance.Info("Fallout Tactics disc marker was not found: {0}", marker);
                return;
            }

            foreach (var folder in coreFolders)
            {
                AddDirectory(HostPath.ResolveDirectory(disc, folder));
            }
        }

        void AddDirectory(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            if (includeLooseFiles)
            {
                layers.Add(new LooseFileSystem(directory));
            }

            foreach (var path in HostPath.EnumerateFiles(directory, "*.bos"))
            {
                var name = Path.GetFileName(path);
                if (!archives.ContainsKey(name))
                {
                    archives.Add(name, ArchiveFileSystem.CreateLazy(path, registry));
                }
            }
        }
    }

    private static ArchiveHandle OpenNestedZip(
        InstallShieldCabinet cabinet, InstallShieldFileDescriptor entry, string label)
    {
        var source = File.OpenHandle(cabinet.FilePath);
        try
        {
            var member = cabinet.OpenTacticsMember(source, entry);
            return new ArchiveHandle(new ZipArchiveBackend(PkZipParser.Parse(label, member.OpenRead), source));
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }
}
