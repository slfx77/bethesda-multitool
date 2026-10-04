using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     One unpacked build tree under <c>Sample/Unpacked_Builds</c> and the staged retail build whose archives carry
///     the same files, so a fixture named by its unpacked path can be served from either.
/// </summary>
/// <param name="Name">A short name for messages.</param>
/// <param name="LooseDataDirectory">The unpacked <c>Data</c> directory, relative to <c>Sample/</c>.</param>
/// <param name="ArchiveDataDirectory">The staged build's <c>Data</c> directory, relative to <c>Sample/</c>.</param>
/// <param name="TextureArchiveFileNames">
///     The archives in <paramref name="ArchiveDataDirectory" /> that carry textures, in the mount order
///     <see cref="GameFileSystem.OpenDataFolder" /> uses (alphabetical file name).
/// </param>
/// <param name="LegacyRoots">
///     Older <c>Sample/</c>-relative roots whose children are the same <c>Data</c>-relative paths (the pre-2026
///     <c>Sample/Meshes/meshes_pc</c> extracts); probed loose before the unpacked tree.
/// </param>
/// <param name="ConvertedTextureNote">
///     Added to a miss on a <c>.dds</c> when the tree's loose textures were conversions no archive ships, or null.
/// </param>
internal sealed record UnpackedBuildTree(
    string Name,
    string LooseDataDirectory,
    string ArchiveDataDirectory,
    IReadOnlyList<string> TextureArchiveFileNames,
    IReadOnlyList<string> LegacyRoots,
    string? ConvertedTextureNote);

/// <summary>A resolved fixture: its bytes and where they came from.</summary>
/// <param name="SampleRelativePath">The path the caller asked for.</param>
/// <param name="Tree">The tree it belongs to.</param>
/// <param name="DataRelativePath">Its path below the tree's <c>Data</c> directory, backslash separated.</param>
/// <param name="Data">The file's bytes.</param>
/// <param name="Source">The loose file, or the archive that served the entry.</param>
/// <param name="FromArchive">Whether <see cref="Source" /> is an archive.</param>
internal sealed record UnpackedBuildFixture(
    string SampleRelativePath,
    UnpackedBuildTree Tree,
    string DataRelativePath,
    byte[] Data,
    string Source,
    bool FromArchive)
{
    /// <summary>A one-line provenance note for test output.</summary>
    public string Provenance => FromArchive
        ? $"archive {Source}, entry {DataRelativePath}"
        : $"loose file {Source}";
}

/// <summary>
///     Serves a <c>Sample/Unpacked_Builds</c> fixture from the unpacked tree when the FILE exists there, else from
///     the retail archives of the build the tree was unpacked from, else skips the calling test with a message that
///     names the path and every archive tried.
///     <para>
///         The unpacked trees were emptied of meshes on 2026-09-24 while their directories were left in place, so a
///         <see cref="Directory.Exists" /> gate passes and a test then fails on a missing file. This resolver never
///         consults a directory alone: the loose probe is for the file itself, and the archive probe reads the entry.
///         Measured 2026-09-29 and again 2026-10-02 against the archive name tables: the PC tree equals the Steam
///         Final build's base <c>Fallout - Meshes.bsa</c> plus <c>Update.bsa</c> and the nine DLC <c>Main</c>
///         archives (20,542 NIF paths), the July tree equals the July 2010 prototype's <c>Fallout - Meshes.bsa</c>
///         (22,014), and every pinned SHA-256 reproduces from the archives.
///     </para>
///     <para>
///         Both probes go through <see cref="RealAssetPaths" />, so <c>BETHESDA_TEST_DATA_ROOT</c> redirects them
///         exactly as it redirects every other real-asset fixture. The archive probe mounts the staged build's
///         <c>Data</c> folder through <see cref="GameFileSystem.OpenDataFolder" />, the production mount, so archive
///         precedence is the engine-faithful one (loose over archives, archives in file-name order).
///     </para>
/// </summary>
internal static class UnpackedBuildFixtures
{
    /// <summary>The PC Final tree: patch 1.4, unpacked from the Steam depot of 2022-05-24.</summary>
    public static readonly UnpackedBuildTree PcFinal = new(
        "FNV PC Final",
        "Unpacked_Builds/PC_Final_Unpacked/Data",
        "Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data",
        [
            "CaravanPack - Main.bsa", "ClassicPack - Main.bsa", "DeadMoney - Main.bsa", "Fallout - Textures.bsa",
            "Fallout - Textures2.bsa", "GunRunnersArsenal - Main.bsa", "HonestHearts - Main.bsa",
            "LonesomeRoad - Main.bsa", "MercenaryPack - Main.bsa", "OldWorldBlues - Main.bsa", "TribalPack - Main.bsa",
            "Update.bsa"
        ],
        ["Meshes/meshes_pc"],
        null);

    /// <summary>
    ///     The July 2010 Xbox 360 prototype tree. Its loose <c>textures</c> are DDX to DDS conversions: the archive
    ///     ships only <c>.ddx</c>, so a loose <c>.dds</c> has no archive stand-in.
    /// </summary>
    public static readonly UnpackedBuildTree July2010 = new(
        "FNV Xbox 360 July 2010 prototype",
        "Unpacked_Builds/360_July_Unpacked/FalloutNV/Data",
        "Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data",
        ["Fallout - Textures.bsa"],
        ["Meshes/meshes_360_proto"],
        "The July 2010 archive ships .ddx; the loose .dds was a DDX to DDS conversion that no archive carries.");

    /// <summary>The Xbox 360 retail tree, which only ever existed as the legacy <c>Sample/Meshes</c> extracts.</summary>
    public static readonly UnpackedBuildTree Xbox360Final = new(
        "FNV Xbox 360 Final",
        "Unpacked_Builds/360_Final_Unpacked/Data",
        "Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data",
        ["Fallout - Textures.bsa"],
        ["Meshes/meshes_360_final", "Textures/textures_360_final"],
        null);

    /// <summary>Every known tree.</summary>
    public static IReadOnlyList<UnpackedBuildTree> Trees { get; } = [PcFinal, July2010, Xbox360Final];

    /// <summary>
    ///     The facade's own archive-handle registry, kept warm for the life of the test process so each retail archive
    ///     is parsed once however many reads touch it. A registry disposes a reader when its last lease releases unless
    ///     a <see cref="ArchiveHandleRegistry.KeepWarm" /> scope is active, and every read disposes its mount, so
    ///     without the scope each read re-parsed every layer up to its hit (five archives for a PC mesh, eight for a
    ///     PC texture). The process-wide <see cref="ArchiveHandleRegistry.Shared" /> is deliberately not used: the
    ///     production paths that tests drive over temporary archives (the NIF browser service, the texture archive
    ///     factory, the Data folder index) open through it, and its dispose-at-zero is what releases their Windows
    ///     file locks before a test deletes its temporary directory.
    /// </summary>
    private static readonly ArchiveHandleRegistry Registry = CreateWarmRegistry();

    private static readonly UnpackedBuildFixtureResolver Resolver =
        new(RealAssetPaths.SampleFile, RealAssetPaths.SampleDirectory, Trees, Registry);

    /// <summary>Reads a fixture, or skips the calling test with a message naming the path and every archive tried.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path (a leading <c>Sample\</c> is accepted).</param>
    /// <returns>The bytes and their provenance.</returns>
    public static UnpackedBuildFixture Read(string sampleRelativePath)
    {
        return Resolver.Read(sampleRelativePath);
    }

    /// <summary>Reads a fixture, or returns null and the skip text that <see cref="Read" /> would use.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <param name="report">Why nothing was found, naming the path, the loose candidates and every archive tried.</param>
    /// <returns>The bytes and their provenance, or null.</returns>
    public static UnpackedBuildFixture? TryRead(string sampleRelativePath, out string report)
    {
        return Resolver.TryRead(sampleRelativePath, out report);
    }

    /// <summary>Reads a fixture from the archives only, ignoring any loose copy; null with a report when absent.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <param name="report">Why nothing was found.</param>
    /// <returns>The bytes and their archive provenance, or null.</returns>
    public static UnpackedBuildFixture? TryReadFromArchives(string sampleRelativePath, out string report)
    {
        return Resolver.TryReadFromArchives(sampleRelativePath, out report);
    }

    /// <summary>The loose file itself, for a test whose subject is the loose tree; null when no loose copy exists.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <returns>The full loose path, or null.</returns>
    public static string? LooseFile(string sampleRelativePath)
    {
        return Resolver.LooseFile(sampleRelativePath);
    }

    /// <summary>The skip text for a fixture that must be loose, naming the candidates probed.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <returns>The message.</returns>
    public static string LooseSkipMessage(string sampleRelativePath)
    {
        return Resolver.LooseSkipMessage(sampleRelativePath);
    }

    /// <summary>The unpacked <c>Data</c> directory when it exists on this machine; its contents are not checked.</summary>
    /// <param name="tree">The tree.</param>
    /// <returns>The directory, or null.</returns>
    public static string? LooseDataDirectory(UnpackedBuildTree tree)
    {
        return Resolver.LooseDataDirectory(tree);
    }

    /// <summary>The staged build's <c>Data</c> directory when it exists and holds at least one archive.</summary>
    /// <param name="tree">The tree.</param>
    /// <returns>The directory, or null.</returns>
    public static string? ArchiveDataDirectory(UnpackedBuildTree tree)
    {
        return Resolver.ArchiveDataDirectory(tree);
    }

    /// <summary>
    ///     Opens the staged build's <c>Data</c> folder as the production layered mount (loose files over archives in
    ///     file-name order), or returns null when the folder holds no archive. The caller disposes it.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="dataDirectory">The mounted directory, or null.</param>
    /// <returns>The mount, or null.</returns>
    public static LayeredGameFileSystem? OpenArchiveData(UnpackedBuildTree tree, out string? dataDirectory)
    {
        return Resolver.OpenArchiveData(tree, out dataDirectory);
    }

    /// <summary>
    ///     Texture sources for a tree, loose first: the loose <c>Data</c> directory when at least one <c>.dds</c> or
    ///     <c>.ddx</c> exists below its <c>textures</c>, followed by every texture archive of the staged build that
    ///     exists, in mount order, so an archive backs a loose set that is only a partial conversion (the July tree
    ///     holds 11,701 converted <c>.dds</c> against the 26,182 entries of its textures archive). Empty when neither
    ///     is present. Each entry is accepted by <c>NifTextureResolver(params string[])</c>, which tries them in order.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="description">Where the sources came from, for skip text and receipts.</param>
    /// <returns>The sources, in resolution order.</returns>
    public static string[] TextureSources(UnpackedBuildTree tree, out string description)
    {
        return Resolver.TextureSources(tree, out description);
    }

    /// <summary>A registry whose keep-warm scope is held for the whole run and, on purpose, never disposed.</summary>
    /// <returns>The registry.</returns>
    private static ArchiveHandleRegistry CreateWarmRegistry()
    {
        var registry = new ArchiveHandleRegistry();
        // A process-lifetime hold, the shape of the production disk caches' registrations: a handle whose last lease
        // releases is parked open instead of closed, and the test host's exit closes the files.
        _ = registry.KeepWarm();
        return registry;
    }
}

/// <summary>
///     The resolution rules behind <see cref="UnpackedBuildFixtures" />, over injectable <c>Sample/</c> probes so the
///     default suite can exercise them against a synthetic tree and a synthetic archive.
/// </summary>
internal sealed class UnpackedBuildFixtureResolver
{
    /// <summary>The largest fixture a read will materialize (the biggest retail LOD mesh is a few megabytes).</summary>
    public const long MaximumFixtureBytes = 256L * 1024 * 1024;

    private readonly Func<string, string?> _sampleFile;
    private readonly Func<string, string?> _sampleDirectory;
    private readonly IReadOnlyList<UnpackedBuildTree> _trees;
    private readonly ArchiveHandleRegistry? _registry;

    /// <summary>Creates a resolver over the given probes and trees.</summary>
    /// <param name="sampleFile">Resolves a <c>Sample/</c>-relative file to a full path, or null.</param>
    /// <param name="sampleDirectory">Resolves a <c>Sample/</c>-relative directory to a full path, or null.</param>
    /// <param name="trees">The trees a path may belong to.</param>
    /// <param name="registry">
    ///     The archive-handle registry the Data mounts share. A reader lives as long as the registry keeps it: the
    ///     facade passes one it keeps warm for the whole run, so a retail archive is parsed once however many reads
    ///     touch it, while a registry without a keep-warm scope closes each reader when the read's mount releases it.
    ///     Null opens archives privately and closes them with the mount, which a test over temporary archives needs
    ///     before it can delete them.
    /// </param>
    public UnpackedBuildFixtureResolver(
        Func<string, string?> sampleFile,
        Func<string, string?> sampleDirectory,
        IReadOnlyList<UnpackedBuildTree> trees,
        ArchiveHandleRegistry? registry = null)
    {
        _sampleFile = sampleFile;
        _sampleDirectory = sampleDirectory;
        _trees = trees;
        _registry = registry;
    }

    /// <summary>
    ///     Splits a <c>Sample/</c>-relative path into its tree and its <c>Data</c>-relative remainder. A leading
    ///     <c>Sample\</c> is dropped; either separator is accepted.
    /// </summary>
    /// <param name="sampleRelativePath">The path.</param>
    /// <param name="tree">The tree it is below.</param>
    /// <param name="dataRelativePath">The remainder, backslash separated.</param>
    /// <param name="legacyRoot">The legacy root it was spelled under, or null when spelled under the unpacked tree.</param>
    /// <returns>Whether the path lies below a known tree.</returns>
    public bool TryParse(string sampleRelativePath, [NotNullWhen(true)] out UnpackedBuildTree? tree,
        out string dataRelativePath, out string? legacyRoot)
    {
        var normalized = Normalize(sampleRelativePath);
        if (normalized.StartsWith(@"Sample\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["Sample\\".Length..];
        }

        foreach (var candidate in _trees)
        {
            if (TryStrip(normalized, candidate.LooseDataDirectory, out dataRelativePath))
            {
                tree = candidate;
                legacyRoot = null;
                return true;
            }

            foreach (var root in candidate.LegacyRoots)
            {
                if (TryStrip(normalized, root, out dataRelativePath))
                {
                    tree = candidate;
                    legacyRoot = root;
                    return true;
                }
            }
        }

        tree = null;
        dataRelativePath = string.Empty;
        legacyRoot = null;
        return false;
    }

    /// <summary>Reads a fixture or skips the calling test.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <returns>The bytes and their provenance.</returns>
    public UnpackedBuildFixture Read(string sampleRelativePath)
    {
        var fixture = TryRead(sampleRelativePath, out var report);
        Assert.SkipWhen(fixture is null, report);
        return fixture!;
    }

    /// <summary>Reads a fixture loose first, then from the archives; null with a report when neither has it.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <param name="report">The skip text when nothing was found; empty on success.</param>
    /// <returns>The bytes and their provenance, or null.</returns>
    /// <exception cref="ArgumentException">The path is not below any known tree: a test naming the wrong place is a defect, not a skip.</exception>
    public UnpackedBuildFixture? TryRead(string sampleRelativePath, out string report)
    {
        return TryRead(sampleRelativePath, true, out report);
    }

    /// <summary>Reads a fixture from the archives only; null with a report when absent.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <param name="report">The skip text when nothing was found; empty on success.</param>
    /// <returns>The bytes and their archive provenance, or null.</returns>
    public UnpackedBuildFixture? TryReadFromArchives(string sampleRelativePath, out string report)
    {
        return TryRead(sampleRelativePath, false, out report);
    }

    /// <summary>The loose file when one of its spellings exists, else null.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <returns>The full path, or null.</returns>
    public string? LooseFile(string sampleRelativePath)
    {
        var (tree, dataRelativePath, legacyRoot) = Parse(sampleRelativePath);
        foreach (var candidate in LooseCandidates(tree, dataRelativePath, legacyRoot))
        {
            if (_sampleFile(candidate) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The skip text for a fixture that must be loose.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path.</param>
    /// <returns>The message.</returns>
    public string LooseSkipMessage(string sampleRelativePath)
    {
        var (tree, dataRelativePath, legacyRoot) = Parse(sampleRelativePath);
        return $"{sampleRelativePath} not found loose. Probed: " +
               string.Join(", ", LooseCandidates(tree, dataRelativePath, legacyRoot)) + ". " +
               Advice;
    }

    /// <summary>The unpacked <c>Data</c> directory when it exists.</summary>
    /// <param name="tree">The tree.</param>
    /// <returns>The directory, or null.</returns>
    public string? LooseDataDirectory(UnpackedBuildTree tree)
    {
        return _sampleDirectory(tree.LooseDataDirectory);
    }

    /// <summary>The staged build's <c>Data</c> directory when it exists and holds at least one archive.</summary>
    /// <param name="tree">The tree.</param>
    /// <returns>The directory, or null.</returns>
    public string? ArchiveDataDirectory(UnpackedBuildTree tree)
    {
        var directory = _sampleDirectory(tree.ArchiveDataDirectory);
        return directory is not null && ArchiveNames(directory).Length > 0 ? directory : null;
    }

    /// <summary>Opens the staged build's <c>Data</c> folder as the production layered mount, or null.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="dataDirectory">The mounted directory, or null.</param>
    /// <returns>The mount, which the caller disposes, or null.</returns>
    public LayeredGameFileSystem? OpenArchiveData(UnpackedBuildTree tree, out string? dataDirectory)
    {
        dataDirectory = ArchiveDataDirectory(tree);
        return dataDirectory is null
            ? null
            : GameFileSystem.OpenDataFolder(dataDirectory, includeBa2: false, registry: _registry);
    }

    /// <summary>
    ///     Texture sources for a tree, loose first: the loose <c>Data</c> when it holds a texture, then the texture
    ///     archives that exist, which back a loose set that is only a partial conversion.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="description">Where the sources came from.</param>
    /// <returns>The sources in resolution order, empty when none exists.</returns>
    public string[] TextureSources(UnpackedBuildTree tree, out string description)
    {
        var loose = LooseDataDirectory(tree);
        var archiveData = _sampleDirectory(tree.ArchiveDataDirectory);
        string[] archives = [];
        if (archiveData is not null)
        {
            archives = tree.TextureArchiveFileNames
                .Select(name => Path.Combine(archiveData, name))
                .Where(File.Exists)
                .ToArray();
        }

        var archiveText = archives.Length == 0
            ? string.Empty
            : "texture archives " + string.Join(", ", archives.Select(static path => Path.GetFileName(path))) +
              $" in {archiveData}";
        if (loose is not null && HoldsTextures(loose))
        {
            description = $"loose textures below {loose}" +
                          (archives.Length == 0 ? string.Empty : ", backed by " + archiveText);
            return [loose, .. archives];
        }

        if (archives.Length > 0)
        {
            description = (loose is null
                              ? $"no loose {tree.Name} Data directory; "
                              : $"no texture below {loose}; ") +
                          archiveText;
            return archives;
        }

        description = $"{tree.Name}: no texture below " + (loose ?? tree.LooseDataDirectory) +
                      " and no texture archive (" + string.Join(", ", tree.TextureArchiveFileNames) + ") in " +
                      (archiveData ?? tree.ArchiveDataDirectory) + ". " + Advice;
        return [];
    }

    /// <summary>Whether a <c>Data</c> directory holds at least one <c>.dds</c> or <c>.ddx</c> below <c>textures</c>.</summary>
    /// <param name="dataDirectory">The directory.</param>
    /// <returns>True when a texture file exists; a directory of PNG mip dumps alone does not count.</returns>
    public static bool HoldsTextures(string dataDirectory)
    {
        var textures = Path.Combine(dataDirectory, "textures");
        if (!Directory.Exists(textures))
        {
            return false;
        }

        return Directory.EnumerateFiles(textures, "*.*", SearchOption.AllDirectories).Any(static file =>
            file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase));
    }

    private const string Advice =
        "Set " + RealAssetPaths.RootVariable + " to a directory containing the unpacked tree or the staged build.";

    private UnpackedBuildFixture? TryRead(string sampleRelativePath, bool probeLoose, out string report)
    {
        var (tree, dataRelativePath, legacyRoot) = Parse(sampleRelativePath);
        var looseCandidates = LooseCandidates(tree, dataRelativePath, legacyRoot);
        if (probeLoose)
        {
            foreach (var candidate in looseCandidates)
            {
                if (_sampleFile(candidate) is { } loose)
                {
                    report = string.Empty;
                    return new UnpackedBuildFixture(sampleRelativePath, tree, dataRelativePath,
                        File.ReadAllBytes(loose), loose, false);
                }
            }
        }

        var archiveData = _sampleDirectory(tree.ArchiveDataDirectory);
        string[] archiveNames = archiveData is null ? [] : ArchiveNames(archiveData);
        if (archiveData is not null && archiveNames.Length > 0)
        {
            // The production mount: the staged build's own loose files over its archives in file-name order.
            // FromArchive reports which layer won, so a loose file in the staged Data folder is never mislabeled.
            using var files = GameFileSystem.OpenDataFolder(archiveData, includeBa2: false,
                registry: _registry);
            if (files.TryReadAllBytesBounded(dataRelativePath, MaximumFixtureBytes) is { } read)
            {
                report = string.Empty;
                var fromArchive = read.Entry.Source.EndsWith(".bsa", StringComparison.OrdinalIgnoreCase);
                return new UnpackedBuildFixture(sampleRelativePath, tree, dataRelativePath, read.Data,
                    read.Entry.Source, fromArchive);
            }
        }

        var looseText = probeLoose
            ? "Loose candidates: " + string.Join(", ", looseCandidates) + "."
            : "Loose copies were not consulted.";
        var archiveText = archiveData is null
            ? $"No staged {tree.Name} build at {tree.ArchiveDataDirectory}."
            : archiveNames.Length == 0
                ? $"No archive in {archiveData}."
                : $"Archives tried in {archiveData}: " + string.Join(", ", archiveNames) + ".";
        var note = tree.ConvertedTextureNote is { } convertedNote &&
                   dataRelativePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)
            ? " " + convertedNote
            : string.Empty;
        report = $"{sampleRelativePath} not found. {looseText} {archiveText}{note} {Advice}";
        return null;
    }

    private (UnpackedBuildTree Tree, string DataRelativePath, string? LegacyRoot) Parse(string sampleRelativePath)
    {
        if (!TryParse(sampleRelativePath, out var tree, out var dataRelativePath, out var legacyRoot))
        {
            throw new ArgumentException(
                $"{sampleRelativePath} is not below a known unpacked tree. Known roots: " +
                string.Join(", ", _trees.SelectMany(static t => t.LegacyRoots.Prepend(t.LooseDataDirectory))) + ".",
                nameof(sampleRelativePath));
        }

        return (tree, dataRelativePath, legacyRoot);
    }

    private static string[] LooseCandidates(UnpackedBuildTree tree, string dataRelativePath, string? legacyRoot)
    {
        var candidates = new List<string>(2);
        if (legacyRoot is not null)
        {
            candidates.Add(Normalize(legacyRoot) + "\\" + dataRelativePath);
        }

        candidates.Add(Normalize(tree.LooseDataDirectory) + "\\" + dataRelativePath);
        return candidates.ToArray();
    }

    private static string[] ArchiveNames(string dataDirectory)
    {
        if (!Directory.Exists(dataDirectory))
        {
            return [];
        }

        // The plain *.bsa pattern also matches longer extensions on Windows, so the name is re-checked.
        return Directory.EnumerateFiles(dataDirectory, "*.bsa")
            .Select(static path => Path.GetFileName(path))
            .Where(static name => name.EndsWith(".bsa", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool TryStrip(string normalizedPath, string root, out string remainder)
    {
        var prefix = Normalize(root) + "\\";
        if (normalizedPath.Length > prefix.Length &&
            normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            remainder = normalizedPath[prefix.Length..];
            return true;
        }

        remainder = string.Empty;
        return false;
    }

    private static string Normalize(string path)
    {
        return path.Replace('/', '\\').Trim('\\');
    }
}
