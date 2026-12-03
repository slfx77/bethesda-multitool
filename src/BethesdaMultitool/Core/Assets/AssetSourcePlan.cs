using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Assets;

internal enum AssetMountKind
{
    Archive,
    LooseDirectory,

    /// <summary>
    ///     A container file read through the file system <see cref="Vfs.GameFileSystem.OpenArchive" /> mounts over it,
    ///     in that mount's own order: a verified Morrowind installer set serves its Data Files, then its named BSAs
    ///     read in place inside the cabinets, for which no file on disk exists (NESTED-ARCHIVE-PREVIEW). Each reader
    ///     reopens the mount from the path, so a plan that names one holds no open handle. Its stat is the container
    ///     file's; the set's other volumes are not stated, the identity limit the archive registry has for the set.
    /// </summary>
    MountedContainer
}

/// <summary>A declared source, not evidence of engine archive activation or priority.</summary>
internal sealed record AssetMount(string Path, AssetMountKind Kind, string Role, string? Origin = null)
{
    internal Vfs.InstallerPluginSource? Installer { get; init; }
    internal long? SourceLength { get; init; }
    internal long? SourceWriteTicks { get; init; }
}

/// <summary>Immutable BMT priority order, kept separate from plugin record order.</summary>
internal sealed class AssetSourcePlan
{
    internal const string DeclaredOrderPolicy = "bmt-declared-order-v1";

    /// <summary>The role a <see cref="ForMountedContainer" /> plan declares for its one mount.</summary>
    internal const string MountedContainerRole = "mounted-container";

    internal AssetSourcePlan(IEnumerable<AssetMount> mounts, string policy = DeclaredOrderPolicy)
    {
        Policy = policy;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Mounts = mounts.Select(Snapshot)
            .Where(m => seen.Add($"{m.Kind}:{m.Path}" )).ToImmutableArray();
        Identity = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            policy + "\n" + string.Join("\n", Mounts.Select(m =>
                $"{m.Kind}|{m.Path}|{m.Role}|{m.Origin}|{m.SourceLength}|{m.SourceWriteTicks}" +
                (m.Installer is null ? string.Empty : "|" + m.Installer.Identity))))));
    }

    internal string Policy { get; }
    internal string Identity { get; }
    internal ImmutableArray<AssetMount> Mounts { get; }
    internal bool EnginePriorityVerified => false;

    internal static AssetSourcePlan FromPaths(IEnumerable<string> paths) => new(paths.Select(path =>
        new AssetMount(path, Directory.Exists(path) ? AssetMountKind.LooseDirectory : AssetMountKind.Archive,
            "explicit")));

    /// <summary>
    ///     One <see cref="AssetMountKind.MountedContainer" /> mount: a container's assets as its mount reads them.
    /// </summary>
    /// <param name="containerPath">The container file (an installer set's data1.hdr).</param>
    internal static AssetSourcePlan ForMountedContainer(string containerPath) =>
        new([new AssetMount(containerPath, AssetMountKind.MountedContainer, MountedContainerRole)]);

    internal static AssetSourcePlan ForInstaller(Vfs.InstallerPluginSource source) =>
        new([new AssetMount(source.HeaderPath, AssetMountKind.MountedContainer, MountedContainerRole) { Installer = source }]);

    private static AssetMount Snapshot(AssetMount mount)
    {
        var info = new FileInfo(System.IO.Path.GetFullPath(mount.Path));
        // An archive and a mounted container are files whose stat the plan states; a loose root is not.
        var stated = mount.Kind != AssetMountKind.LooseDirectory && info.Exists;
        return mount with { Path = info.FullName,
            SourceLength = stated ? info.Length : null,
            SourceWriteTicks = stated ? info.LastWriteTimeUtc.Ticks : null };
    }
}
