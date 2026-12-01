using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>One staged build's <c>Data</c> folder under <c>Sample/Builds</c>, where its Data-relative fixtures live.</summary>
/// <param name="Name">A short name for messages.</param>
/// <param name="DataDirectory">The build's <c>Data</c> directory, relative to <c>Sample/</c>.</param>
/// <param name="TextureArchiveFileNames">
///     The archives in <paramref name="DataDirectory" /> that carry textures, in the mount order
///     <see cref="GameFileSystem.OpenDataFolder" /> uses (alphabetical file name).
/// </param>
internal sealed record BuildDataTree(string Name, string DataDirectory, IReadOnlyList<string> TextureArchiveFileNames);

/// <summary>A resolved fixture: its bytes and where they came from.</summary>
/// <param name="SampleRelativePath">The path the caller asked for.</param>
/// <param name="Tree">The build it belongs to.</param>
/// <param name="DataRelativePath">Its path below the build's <c>Data</c> directory, backslash separated.</param>
/// <param name="Data">The file's bytes.</param>
/// <param name="Source">The archive that served the entry, or the build's Data folder for a loose file the build ships.</param>
/// <param name="FromArchive">Whether <see cref="Source" /> is an archive.</param>
internal sealed record BuildDataFixture(
    string SampleRelativePath,
    BuildDataTree Tree,
    string DataRelativePath,
    byte[] Data,
    string Source,
    bool FromArchive)
{
    /// <summary>A one-line provenance note for test output.</summary>
    public string Provenance => FromArchive
        ? $"archive {Source}, entry {DataRelativePath}"
        : $"loose {DataRelativePath} the build ships in {Source}";
}

/// <summary>
///     Serves a fixture named by its path inside a staged build (<c>Builds/&lt;build&gt;/.../Data/&lt;path&gt;</c>) from
///     that build's <c>Data</c> folder, mounted exactly as production mounts it
///     (<see cref="GameFileSystem.OpenDataFolder" />: the build's own loose files over its archives, archives in file-name
///     order), or skips the calling test with a message that names the path and every archive tried.
///     <para>
///         Owner ruling 2026-10-14: real-asset tests read the builds, never extracted copies. This replaces the former
///         unpacked-tree resolver, which probed <c>Sample/Unpacked_Builds</c>, <c>Sample/Meshes</c> and
///         <c>Sample/Textures</c> before falling back to these same archives. Nothing here looks at those trees: a path
///         spelled under one of them is not below a known build and throws, so a test cannot drift back onto an
///         extracted copy. The fixtures the old resolver served were measured against these archives on 2026-09-29 and
///         2026-10-02 (the PC tree equals the Steam Final build's base <c>Fallout - Meshes.bsa</c> plus
///         <c>Update.bsa</c> and the nine DLC <c>Main</c> archives, 20,542 NIF paths; the July tree the July 2010
///         prototype's <c>Fallout - Meshes.bsa</c>, 22,014) and every pinned SHA-256 reproduces from them.
///     </para>
///     <para>
///         The probe goes through <see cref="RealAssetPaths.SampleDirectory" />, so <c>BETHESDA_TEST_DATA_ROOT</c>
///         redirects it exactly as it redirects every other real-asset fixture.
///     </para>
/// </summary>
internal static class BuildDataFixtures
{
    /// <summary>The Fallout: New Vegas Steam build of 2022-05-24 (patch 1.4, nine DLC), Sample-relative.</summary>
    public const string NewVegasPcData = "Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data";

    /// <summary>The Fallout: New Vegas Xbox 360 July 2010 prototype, Sample-relative.</summary>
    public const string NewVegasX360July2010Data = "Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data";

    /// <summary>The Fallout: New Vegas Xbox 360 retail disc's game partition, Sample-relative.</summary>
    public const string NewVegasX360FinalData = "Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data";

    /// <summary>
    ///     The Fallout: New Vegas PlayStation 3 retail build's data folder, Sample-relative (its archives are named in
    ///     capitals; its textures are 3PZO containers named <c>.ddx</c>).
    /// </summary>
    public const string NewVegasPs3FinalData =
        "Builds/Fallout - New Vegas (2010-9-5, PS3 - Final)/PS3_GAME/USRDIR/DATA";

    /// <summary>
    ///     The Oblivion Steam build of 2022-06-18's data folder, Sample-relative (the PC twin of the Xbox 360 final's
    ///     textures: every texture of OB-X360-MEASURE's pairs is in <c>Oblivion - Textures - Compressed.bsa</c>).
    /// </summary>
    public const string OblivionPcData = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data";

    /// <summary>The New Vegas PC Steam build.</summary>
    public static readonly BuildDataTree NewVegasPc = new(
        "FNV PC Final (Steam, 2022-05-24)",
        NewVegasPcData,
        [
            "CaravanPack - Main.bsa", "ClassicPack - Main.bsa", "DeadMoney - Main.bsa", "Fallout - Textures.bsa",
            "Fallout - Textures2.bsa", "GunRunnersArsenal - Main.bsa", "HonestHearts - Main.bsa",
            "LonesomeRoad - Main.bsa", "MercenaryPack - Main.bsa", "OldWorldBlues - Main.bsa", "TribalPack - Main.bsa",
            "Update.bsa"
        ]);

    /// <summary>The New Vegas Xbox 360 July 2010 prototype; its textures archive ships <c>.ddx</c>.</summary>
    public static readonly BuildDataTree NewVegasX360July2010 = new(
        "FNV Xbox 360 July 2010 prototype",
        NewVegasX360July2010Data,
        ["Fallout - Textures.bsa"]);

    /// <summary>The New Vegas Xbox 360 retail build; its textures archive ships <c>.ddx</c>.</summary>
    public static readonly BuildDataTree NewVegasX360Final = new(
        "FNV Xbox 360 Final",
        NewVegasX360FinalData,
        ["Fallout - Textures.bsa"]);

    /// <summary>
    ///     The New Vegas PlayStation 3 retail build; its two texture archives ship 3PZO containers named <c>.ddx</c>.
    /// </summary>
    public static readonly BuildDataTree NewVegasPs3Final = new(
        "FNV PlayStation 3 Final",
        NewVegasPs3FinalData,
        ["FALLOUT - TEXTURES.BSA", "FALLOUT - TEXTURES2.BSA"]);

    /// <summary>
    ///     The Oblivion Steam build; nine of its archives hold files below <c>textures\</c> (read from their folder
    ///     names on December 1, 2026): <c>Oblivion - Textures - Compressed.bsa</c> (18,040), the Shivering Isles
    ///     archive (1,869), <c>Knights.bsa</c> (142) and six plugin archives (4 to 69 each). (The Xbox 360 final's
    ///     archives sit one folder below its Data folder, which this resolver does not mount: its tests open that
    ///     folder through <c>GameFileSystem.OpenDataFolder</c>, which reads its Oblivion.ini.)
    /// </summary>
    public static readonly BuildDataTree OblivionPc = new(
        "Oblivion PC Final (Steam, 2022-06-18)",
        OblivionPcData,
        [
            "DLCBattlehornCastle.bsa", "DLCFrostcrag.bsa", "DLCHorseArmor.bsa", "DLCOrrery.bsa",
            "DLCShiveringIsles - Textures.bsa", "DLCThievesDen.bsa", "DLCVileLair.bsa", "Knights.bsa",
            "Oblivion - Textures - Compressed.bsa"
        ]);

    /// <summary>Every known build.</summary>
    public static IReadOnlyList<BuildDataTree> Trees { get; } =
        [NewVegasPc, NewVegasX360July2010, NewVegasX360Final, NewVegasPs3Final, OblivionPc];

    /// <summary>
    ///     The facade's own archive-handle registry, kept warm for the life of the test process so each retail archive
    ///     is parsed once however many reads touch it. A registry disposes a reader when its last lease releases unless
    ///     a <see cref="ArchiveHandleRegistry.KeepWarm" /> scope is active, and every read disposes its mount, so
    ///     without the scope each read re-parsed every layer up to its hit. The process-wide
    ///     <see cref="ArchiveHandleRegistry.Shared" /> is deliberately not used: the production paths that tests drive
    ///     over temporary archives open through it, and its dispose-at-zero is what releases their Windows file locks
    ///     before a test deletes its temporary directory.
    /// </summary>
    private static readonly ArchiveHandleRegistry Registry = CreateWarmRegistry();

    private static readonly BuildDataFixtureResolver Resolver = new(RealAssetPaths.SampleDirectory, Trees, Registry);

    /// <summary>Reads a fixture, or skips the calling test with a message naming the path and every archive tried.</summary>
    /// <param name="sampleRelativePath">
    ///     A <c>Sample/</c>-relative path inside a known build; a leading <c>Sample\</c> is accepted.
    /// </param>
    /// <returns>The bytes and their provenance.</returns>
    public static BuildDataFixture Read(string sampleRelativePath)
    {
        return Resolver.Read(sampleRelativePath);
    }

    /// <summary>Reads a fixture, or returns null and the skip text that <see cref="Read" /> would use.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path inside a known build.</param>
    /// <param name="report">Why nothing was found, naming the path and every archive tried.</param>
    /// <returns>The bytes and their provenance, or null.</returns>
    public static BuildDataFixture? TryRead(string sampleRelativePath, out string report)
    {
        return Resolver.TryRead(sampleRelativePath, out report);
    }

    /// <summary>The build's <c>Data</c> directory when it exists and holds at least one archive.</summary>
    /// <param name="tree">The build.</param>
    /// <returns>The directory, or null.</returns>
    public static string? DataDirectory(BuildDataTree tree)
    {
        return Resolver.DataDirectory(tree);
    }

    /// <summary>
    ///     Opens the build's <c>Data</c> folder as the production layered mount, or returns null when the folder holds
    ///     no archive. The caller disposes it.
    /// </summary>
    /// <param name="tree">The build.</param>
    /// <param name="dataDirectory">The mounted directory, or null.</param>
    /// <returns>The mount, or null.</returns>
    public static LayeredGameFileSystem? OpenData(BuildDataTree tree, out string? dataDirectory)
    {
        return Resolver.OpenData(tree, out dataDirectory);
    }

    /// <summary>
    ///     Texture sources for a build: its <c>Data</c> directory first when the build itself ships a loose texture
    ///     (none of the three New Vegas builds does), then every texture archive of the build that exists, in mount
    ///     order. Empty when neither is present. Each entry is accepted by <c>NifTextureResolver(params string[])</c>,
    ///     which tries them in order.
    /// </summary>
    /// <param name="tree">The build.</param>
    /// <param name="description">Where the sources came from, for skip text and receipts.</param>
    /// <returns>The sources, in resolution order.</returns>
    public static string[] TextureSources(BuildDataTree tree, out string description)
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
///     The resolution rules behind <see cref="BuildDataFixtures" />, over an injectable <c>Sample/</c> directory probe
///     so the default suite can exercise them against a synthetic build and synthetic archives.
/// </summary>
internal sealed class BuildDataFixtureResolver
{
    /// <summary>The largest fixture a read will materialize (the biggest retail LOD mesh is a few megabytes).</summary>
    public const long MaximumFixtureBytes = 256L * 1024 * 1024;

    private const string Advice =
        "Set " + RealAssetPaths.RootVariable + " to a directory containing the staged build.";

    private readonly Func<string, string?> _sampleDirectory;
    private readonly IReadOnlyList<BuildDataTree> _trees;
    private readonly ArchiveHandleRegistry? _registry;

    /// <summary>Creates a resolver over the given probe and builds.</summary>
    /// <param name="sampleDirectory">Resolves a <c>Sample/</c>-relative directory to a full path, or null.</param>
    /// <param name="trees">The builds a path may belong to.</param>
    /// <param name="registry">
    ///     The archive-handle registry the Data mounts share. The facade passes one it keeps warm for the whole run, so a
    ///     retail archive is parsed once however many reads touch it, while a registry without a keep-warm scope closes
    ///     each reader when the read's mount releases it. Null opens archives privately and closes them with the mount,
    ///     which a test over temporary archives needs before it can delete them.
    /// </param>
    public BuildDataFixtureResolver(
        Func<string, string?> sampleDirectory,
        IReadOnlyList<BuildDataTree> trees,
        ArchiveHandleRegistry? registry = null)
    {
        _sampleDirectory = sampleDirectory;
        _trees = trees;
        _registry = registry;
    }

    /// <summary>
    ///     Splits a <c>Sample/</c>-relative path into its build and its <c>Data</c>-relative remainder. A leading
    ///     <c>Sample\</c> is dropped; either separator is accepted.
    /// </summary>
    /// <param name="sampleRelativePath">The path.</param>
    /// <param name="tree">The build it is inside.</param>
    /// <param name="dataRelativePath">The remainder, backslash separated.</param>
    /// <returns>Whether the path lies inside a known build's <c>Data</c> folder.</returns>
    public bool TryParse(string sampleRelativePath, [NotNullWhen(true)] out BuildDataTree? tree,
        out string dataRelativePath)
    {
        var normalized = Normalize(sampleRelativePath);
        if (normalized.StartsWith(@"Sample\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["Sample\\".Length..];
        }

        foreach (var candidate in _trees)
        {
            var prefix = Normalize(candidate.DataDirectory) + "\\";
            if (normalized.Length > prefix.Length &&
                normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                tree = candidate;
                dataRelativePath = normalized[prefix.Length..];
                return true;
            }
        }

        tree = null;
        dataRelativePath = string.Empty;
        return false;
    }

    /// <summary>Reads a fixture or skips the calling test.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path inside a known build.</param>
    /// <returns>The bytes and their provenance.</returns>
    public BuildDataFixture Read(string sampleRelativePath)
    {
        var fixture = TryRead(sampleRelativePath, out var report);
        Assert.SkipWhen(fixture is null, report);
        return fixture;
    }

    /// <summary>Reads a fixture from the build's Data mount; null with a report when the build or the entry is absent.</summary>
    /// <param name="sampleRelativePath">A <c>Sample/</c>-relative path inside a known build.</param>
    /// <param name="report">The skip text when nothing was found; empty on success.</param>
    /// <returns>The bytes and their provenance, or null.</returns>
    /// <exception cref="ArgumentException">
    ///     The path is not inside any known build: a test naming the wrong place is a defect, not a skip.
    /// </exception>
    public BuildDataFixture? TryRead(string sampleRelativePath, out string report)
    {
        if (!TryParse(sampleRelativePath, out var tree, out var dataRelativePath))
        {
            throw new ArgumentException(
                $"{sampleRelativePath} is not inside a known build's Data folder. Known: " +
                string.Join(", ", _trees.Select(static t => t.DataDirectory)) + ".",
                nameof(sampleRelativePath));
        }

        var dataDirectory = _sampleDirectory(tree.DataDirectory);
        string[] archiveNames = dataDirectory is null ? [] : ArchiveNames(dataDirectory);
        if (dataDirectory is not null && archiveNames.Length > 0)
        {
            using var files = GameFileSystem.OpenDataFolder(dataDirectory, includeBa2: false, registry: _registry);
            if (files.TryReadAllBytesBounded(dataRelativePath, MaximumFixtureBytes) is { } read)
            {
                report = string.Empty;
                var fromArchive = read.Entry.Source.EndsWith(".bsa", StringComparison.OrdinalIgnoreCase);
                return new BuildDataFixture(sampleRelativePath, tree, dataRelativePath, read.Data, read.Entry.Source,
                    fromArchive);
            }
        }

        string archiveText;
        if (dataDirectory is null)
        {
            archiveText = $"No staged {tree.Name} build at {tree.DataDirectory}.";
        }
        else if (archiveNames.Length == 0)
        {
            archiveText = $"No archive in {dataDirectory}.";
        }
        else
        {
            archiveText = $"Archives tried in {dataDirectory}: " + string.Join(", ", archiveNames) + ".";
        }

        report = $"{sampleRelativePath} not found. {archiveText} {Advice}";
        return null;
    }

    /// <summary>The build's <c>Data</c> directory when it exists and holds at least one archive.</summary>
    /// <param name="tree">The build.</param>
    /// <returns>The directory, or null.</returns>
    public string? DataDirectory(BuildDataTree tree)
    {
        var directory = _sampleDirectory(tree.DataDirectory);
        return directory is not null && ArchiveNames(directory).Length > 0 ? directory : null;
    }

    /// <summary>Opens the build's <c>Data</c> folder as the production layered mount, or null.</summary>
    /// <param name="tree">The build.</param>
    /// <param name="dataDirectory">The mounted directory, or null.</param>
    /// <returns>The mount, which the caller disposes, or null.</returns>
    public LayeredGameFileSystem? OpenData(BuildDataTree tree, out string? dataDirectory)
    {
        dataDirectory = DataDirectory(tree);
        return dataDirectory is null
            ? null
            : GameFileSystem.OpenDataFolder(dataDirectory, includeBa2: false, registry: _registry);
    }

    /// <summary>
    ///     Texture sources for a build: its <c>Data</c> directory when it ships a loose texture, then the texture
    ///     archives that exist, in mount order.
    /// </summary>
    /// <param name="tree">The build.</param>
    /// <param name="description">Where the sources came from.</param>
    /// <returns>The sources in resolution order, empty when none exists.</returns>
    public string[] TextureSources(BuildDataTree tree, out string description)
    {
        var dataDirectory = _sampleDirectory(tree.DataDirectory);
        if (dataDirectory is null)
        {
            description = $"No staged {tree.Name} build at {tree.DataDirectory}. {Advice}";
            return [];
        }

        var archives = tree.TextureArchiveFileNames
            .Select(name => Path.Combine(dataDirectory, name))
            .Where(File.Exists)
            .ToArray();
        var archiveText = "texture archives " +
                          string.Join(", ", archives.Select(static path => Path.GetFileName(path))) +
                          $" in {dataDirectory}";
        if (HoldsTextures(dataDirectory))
        {
            description = $"loose textures the build ships below {dataDirectory}" +
                          (archives.Length == 0 ? string.Empty : ", then " + archiveText);
            return [dataDirectory, .. archives];
        }

        if (archives.Length > 0)
        {
            description = archiveText;
            return archives;
        }

        description = $"{tree.Name}: no texture archive (" + string.Join(", ", tree.TextureArchiveFileNames) +
                      $") in {dataDirectory}. {Advice}";
        return [];
    }

    /// <summary>Whether a <c>Data</c> directory holds at least one <c>.dds</c> or <c>.ddx</c> below <c>textures</c>.</summary>
    /// <param name="dataDirectory">The directory.</param>
    /// <returns>True when a texture file exists; any other file below <c>textures</c> does not count.</returns>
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

    private static string Normalize(string path)
    {
        return path.Replace('/', '\\').Trim('\\');
    }
}
