using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Everything one loaded Redguard level carries: the map, its placed geometry and its textures.</summary>
internal sealed class RedguardLevelAssembly : IDisposable
{
    private readonly RedguardMeshLibrary _meshes;

    public RedguardLevelAssembly(
        RedguardRgmFile map,
        string stem,
        RedguardMeshLibrary meshes,
        RedguardSceneAssembly scene,
        RedguardFlatAssembly flats,
        XnGineMeshInstance? terrain,
        string? terrainName,
        RedguardTextureResolver textures,
        string paletteName,
        IReadOnlyList<XnGineMeshInstance> instances)
    {
        Map = map;
        Stem = stem;
        _meshes = meshes;
        Scene = scene;
        Flats = flats;
        Terrain = terrain;
        TerrainName = terrainName;
        Textures = textures;
        PaletteName = paletteName;
        Instances = instances;
    }

    /// <summary>The parsed map database.</summary>
    public RedguardRgmFile Map { get; }

    /// <summary>The map's upper-case stem (<c>ISLAND</c>).</summary>
    public string Stem { get; }

    /// <summary>The statics and placements.</summary>
    public RedguardSceneAssembly Scene { get; }

    /// <summary>The flat billboards.</summary>
    public RedguardFlatAssembly Flats { get; }

    /// <summary>The terrain, when the map's world is an outdoor one.</summary>
    public XnGineMeshInstance? Terrain { get; }

    /// <summary>The <c>.WLD</c> file the terrain came from, or null.</summary>
    public string? TerrainName { get; }

    /// <summary>The material resolver, over the world's palette.</summary>
    public RedguardTextureResolver Textures { get; }

    /// <summary>The <c>.COL</c> palette the textures were rendered through.</summary>
    public string PaletteName { get; }

    /// <summary>Every instance: statics, placements, flats, then the terrain.</summary>
    public IReadOnlyList<XnGineMeshInstance> Instances { get; }

    /// <summary>The mesh archive's name.</summary>
    public string MeshArchiveName => _meshes.ArchiveName;

    /// <summary>Segments in the mesh archive.</summary>
    public int MeshArchiveCount => _meshes.Count;

    /// <summary>Meshes that would not parse, an empty placeholder's loose file included.</summary>
    public IReadOnlyDictionary<string, string> MeshFailures => _meshes.Failures;

    /// <summary>
    ///     Where each resolved mesh came from, keyed by ROB segment name: the archive's own inline mesh,
    ///     or the loose <c>.3DC</c> an empty ROB placeholder stands for, drawn at frame 0, and each actor still
    ///     (keyed <c>SEGMENT@frame</c>; see <see cref="RedguardMeshLibrary" />).
    /// </summary>
    public IReadOnlyDictionary<string, RedguardMeshOrigin> MeshOrigins => _meshes.Origins;

    /// <summary>
    ///     One line stating the approximations behind <see cref="MeshOrigins" />' loose meshes, or null when
    ///     every mesh is inline (see <see cref="RedguardMeshLibrary.DescribeLooseKeyframes" />). The CLI prints it
    ///     and the GUI's 3D level pane shows it, so an approximated mesh is never drawn silently.
    /// </summary>
    public string? LooseKeyframeNote => RedguardMeshLibrary.DescribeLooseKeyframes(MeshOrigins);

    /// <summary>The actors placed (<see cref="RedguardSceneAssembly.ActorNote" />), or null when the map has none.</summary>
    public string? ActorNote => Scene.ActorNote;

    public void Dispose()
    {
        _meshes.Dispose();
    }
}

/// <summary>
///     Turns one <c>maps\*.RGM</c> into a placed scene by finding everything the map needs in its
///     install: the mesh archive <c>3dart\&lt;MAP&gt;.ROB</c> (and, for each of its empty placeholders,
///     the loose <c>3dart\&lt;NAME&gt;.3DC</c> it stands for), the world's palette and terrain from
///     <c>WORLD.INI</c>, the software art under <c>3dart</c> and — when the install has one (Disc 1's tree, the 1998
///     demo) — the 3dfx art in its <c>fxart</c> folder (<see cref="RedguardFxArtDirectory" />). Shared by
///     <c>classic level info|export</c> and the GUI's 3D level pane so both place geometry identically.
///     <para>
///         <b>Which world a map belongs to</b> comes from <c>WORLD.INI</c>'s <c>world_map</c>
///         entries; the FIRST world registering the map wins, which for ISLAND is world 1 (day —
///         <c>island.COL</c>, <c>ISLAND.WLD</c>) rather than its night and sunset re-registrations.
///         A map no world registers (<c>HIDEOUT.RGM</c> on retail) falls back to a same-stem
///         <c>.COL</c> and <c>.WLD</c> beside its files, then to <c>art_pal.col</c> and no terrain.
///     </para>
/// </summary>
internal static class RedguardLevelLoader
{
    /// <summary>The registry every install carries at its data root.</summary>
    public const string RegistryFileName = RedguardWorldIni.FileName;

    private const string MapsDirectoryName = "maps";
    private const string DefaultPaletteName = "art_pal.col";
    private const string StartupPaletteName = "REDGUARD.COL";
    private const int MaxAncestorProbes = 4;

    /// <summary>
    ///     The data root — the directory holding <c>WORLD.INI</c> — for a path inside an install,
    ///     probing the path itself and up to four ancestors. Null when none holds the registry.
    /// </summary>
    public static string? FindDataRoot(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string? current;
        try
        {
            var full = Path.GetFullPath(path);
            current = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        for (var depth = 0; current is not null && depth <= MaxAncestorProbes; depth++)
        {
            if (HostPath.FileExists(current, RegistryFileName))
            {
                return current;
            }

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    /// <summary>Resolves the game directory for an actor opened from an install or its distribution wrapper.</summary>
    internal static string ResolveActorDataRoot(string install) =>
        FindDataRoot(install) ?? FindDataRoot(HostPath.ResolveDirectory(install, "Redguard"))
        ?? throw new DirectoryNotFoundException($"Redguard's {RegistryFileName} is unavailable.");

    /// <summary>
    ///     Loads a map from its file, resolving the install from the file's own location.
    ///     <paramref name="cancellationToken" /> is observed by the mesh library (each loose <c>.3DC</c>'s UV-word
    ///     recovery included).
    /// </summary>
    public static RedguardLevelAssembly Load(string rgmPath, string? fxArtDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rgmPath);

        var dataRoot = FindDataRoot(rgmPath)
                       ?? throw new FileNotFoundException(
                           $"No {RegistryFileName} above '{rgmPath}' — a Redguard map resolves its meshes, palette and terrain through its install.",
                           rgmPath);
        return Load(File.ReadAllBytes(rgmPath), Path.GetFileName(rgmPath), dataRoot, fxArtDirectory,
            cancellationToken);
    }

    /// <summary>
    ///     Loads a map from its bytes and a data root. <paramref name="fxArtDirectory" /> overrides
    ///     the 3dfx art location; by default the install's <c>fxart</c> folder is used when it has one
    ///     (<see cref="RedguardFxArtDirectory.Find" />).
    ///     <paramref name="cancellationToken" /> is observed by the mesh library (each loose <c>.3DC</c>'s UV-word
    ///     recovery included); a canceled load throws <see cref="OperationCanceledException" />.
    /// </summary>
    public static RedguardLevelAssembly Load(
        byte[] rgmBytes, string name, string dataRoot, string? fxArtDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rgmBytes);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(dataRoot);

        var stem = Path.GetFileNameWithoutExtension(name).ToUpperInvariant();
        var map = RedguardRgmFile.Parse(rgmBytes, name);

        var robPath = RedguardMeshLibrary.FindArchive(dataRoot, stem)
                      ?? throw new FileNotFoundException(
                          $"No {RedguardMeshLibrary.ArtDirectoryName}\\{stem}.ROB under '{dataRoot}': a map's own archive names every mesh it places.",
                          Path.Combine(dataRoot, RedguardMeshLibrary.ArtDirectoryName, stem + ".ROB"));

        var meshes = RedguardMeshLibrary.Open(robPath, dataRoot, cancellationToken);
        try
        {
            var world = RegisteringWorld(dataRoot, stem);
            var palette = ResolvePalette(dataRoot, stem, world);
            var textures = OpenTextures(dataRoot, palette, fxArtDirectory);

            var scene = RedguardSceneAssembler.Assemble(map, meshes.Resolve, meshes.ResolveFrame);
            var flats = RedguardSceneAssembler.AssembleFlats(map.Flats, textures.FlatTextureOf);

            XnGineMeshInstance? terrain = null;
            var terrainPath = ResolveTerrain(dataRoot, stem, world);
            if (terrainPath is not null)
            {
                var wld = RedguardWldFile.Parse(File.ReadAllBytes(terrainPath), Path.GetFileName(terrainPath));
                terrain = new XnGineMeshInstance(
                    RedguardTerrainMeshBuilder.Build(wld, textures.SizeOf),
                    System.Numerics.Matrix4x4.Identity,
                    "terrain_" + Path.GetFileNameWithoutExtension(terrainPath).ToUpperInvariant());
            }

            var instances = new List<XnGineMeshInstance>(scene.Instances.Count + flats.Instances.Count + 1);
            instances.AddRange(scene.Instances);
            instances.AddRange(flats.Instances);
            if (terrain is not null)
            {
                instances.Add(terrain);
            }

            return new RedguardLevelAssembly(
                map, stem, meshes, scene, flats, terrain,
                terrainPath is null ? null : Path.GetFileName(terrainPath),
                textures, palette.FileName, instances);
        }
        catch
        {
            meshes.Dispose();
            throw;
        }
    }

    /// <summary>The first <c>WORLD.INI</c> world whose <c>world_map</c> names the map, or null.</summary>
    public static RedguardWorld? RegisteringWorld(string dataRoot, string stem)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(stem);

        var registryPath = Path.Combine(dataRoot, RegistryFileName);
        if (!File.Exists(registryPath))
        {
            return null;
        }

        var registry = RedguardWorldIni.Load(dataRoot);
        foreach (var world in registry.Worlds)
        {
            if (world.MapPath is { } mapPath &&
                Path.GetFileNameWithoutExtension(mapPath).Equals(stem, StringComparison.OrdinalIgnoreCase))
            {
                return world;
            }
        }

        return null;
    }

    /// <summary>
    ///     <b>The map palette rule.</b> The <c>.COL</c> a map's textures are rendered through: the palette
    ///     <c>WORLD.INI</c> declares for the world that registers the map (<paramref name="world" />, from
    ///     <see cref="RegisteringWorld" />), else a same-stem <c>3dart\&lt;STEM&gt;.COL</c> for a map no world
    ///     registers (<c>HIDEOUT.RGM</c> on retail), else <c>3dart\art_pal.col</c>, the loader's last resort.
    ///     The choice states which clause chose it, so a scene can say so beside its art. Shared by
    ///     <see cref="Load(byte[], string, string, string, CancellationToken)" />, by <see cref="ResolveArchivePalette" /> for a <c>.ROB</c>'s meshes and, through
    ///     those, by the CLI's exports and the GUI's panes, so every route renders one map's art alike.
    /// </summary>
    /// <param name="dataRoot">The directory holding <c>WORLD.INI</c>.</param>
    /// <param name="stem">The map's upper-case stem (<c>ISLAND</c>).</param>
    /// <param name="world">The world registering the map, or null when none does.</param>
    /// <returns>The palette and the clause that chose it.</returns>
    /// <exception cref="FileNotFoundException">No clause names a file that exists.</exception>
    internal static RedguardPaletteChoice ResolvePalette(string dataRoot, string stem, RedguardWorld? world)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(stem);

        if (world?.PalettePath is { } declared && ResolveRelative(dataRoot, declared) is { } declaredPath)
        {
            return new RedguardPaletteChoice(declaredPath,
                $"{Path.GetFileName(declaredPath)} · WORLD.INI world {world.Index} ({stem})");
        }

        var art = Path.Combine(dataRoot, RedguardMeshLibrary.ArtDirectoryName);
        if (FindFile(art, stem + ".COL") is { } sameStem)
        {
            return new RedguardPaletteChoice(sameStem,
                $"{Path.GetFileName(sameStem)} · same-stem palette for {stem}");
        }

        if (FindFile(art, DefaultPaletteName) is { } fallback)
        {
            return new RedguardPaletteChoice(fallback,
                $"{Path.GetFileName(fallback)} · fallback palette for {stem}");
        }

        throw new FileNotFoundException(
            $"No palette for {stem}: neither WORLD.INI names one nor does {RedguardMeshLibrary.ArtDirectoryName} hold {stem}.COL or {DefaultPaletteName}.",
            Path.Combine(art, DefaultPaletteName));
    }

    /// <summary>
    ///     <b>The archive palette rule.</b> A <c>.ROB</c> is one map's object archive
    ///     (<c>3dart\&lt;MAP&gt;.ROB</c>), so its meshes take that map's palette through
    ///     <see cref="ResolvePalette" />: the archive's stem is the map stem, and the world registering it
    ///     (or the same-stem and last-resort clauses, for the 14 retail archives no map names) decides. A
    ///     segment previewed on its own therefore shows the art its map shows.
    /// </summary>
    /// <param name="dataRoot">The directory holding <c>WORLD.INI</c>.</param>
    /// <param name="robPath">The archive's path; only its file stem is read.</param>
    /// <returns>The palette and the clause that chose it.</returns>
    /// <exception cref="FileNotFoundException">No clause names a file that exists.</exception>
    public static RedguardPaletteChoice ResolveArchivePalette(string dataRoot, string robPath)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(robPath);

        var stem = Path.GetFileNameWithoutExtension(robPath).ToUpperInvariant();
        return ResolvePalette(dataRoot, stem, RegisteringWorld(dataRoot, stem));
    }

    /// <summary>
    ///     <b>The standalone palette rule.</b> The <c>.COL</c> a mesh that belongs to no map (a loose
    ///     <c>3dart\*.3D</c> or <c>.3DC</c>) is rendered through: <c>3dart\REDGUARD.COL</c>, the palette RG.EXE holds
    ///     before any world (C8, Read 2026-10-28: SysStart passes <c>REDGUARD.COL</c> to 0xA810C and 0xAF4B3, "Loading the
    ///     startup palette", loads it through 0x18B60; byte-identical to <c>island.col</c> on retail); else, as Assumed
    ///     fallbacks, the palette of the FIRST <c>WORLD.INI</c> world, in ascending index order, whose
    ///     <c>world_palette</c> names a file that exists, else <c>3dart\art_pal.col</c>, the loader's last resort.
    ///     <para>
    ///         That a mesh outside any world is drawn through the startup palette is a stated choice resting on the Read
    ///         fact (RG.EXE draws no loose mesh; design review D6). The choice's <see cref="RedguardPaletteChoice.Origin" />
    ///         says exactly which clause applied, and a consumer shows it beside the art rather than implying the palette
    ///         is the mesh's own. ⛔ Near miss: world 0's <c>sunset.COL</c> (this rule's former first clause) differs from
    ///         <c>redguard.col</c> on 47 of 256 entries.
    ///     </para>
    /// </summary>
    /// <param name="dataRoot">The directory holding <c>WORLD.INI</c>.</param>
    /// <returns>The palette and the clause that chose it.</returns>
    /// <exception cref="FileNotFoundException">No clause names a file that exists.</exception>
    public static RedguardPaletteChoice ResolveStandalonePalette(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);

        var startup = FindFile(Path.Combine(dataRoot, RedguardMeshLibrary.ArtDirectoryName), StartupPaletteName);
        if (startup is not null)
        {
            return new RedguardPaletteChoice(startup,
                $"{Path.GetFileName(startup)} · RG.EXE's startup palette: SysStart → 0xAF4B3 → 0x18B60, read 2026-10-28");
        }

        if (File.Exists(Path.Combine(dataRoot, RegistryFileName)))
        {
            foreach (var world in RedguardWorldIni.Load(dataRoot).Worlds)
            {
                if (world.PalettePath is { } declared && ResolveRelative(dataRoot, declared) is { } declaredPath)
                {
                    return new RedguardPaletteChoice(declaredPath,
                        $"{Path.GetFileName(declaredPath)} · standalone fallback (Assumed): no REDGUARD.COL, first available WORLD.INI palette (world {world.Index})");
                }
            }
        }

        var art = Path.Combine(dataRoot, RedguardMeshLibrary.ArtDirectoryName);
        if (FindFile(art, DefaultPaletteName) is { } fallback)
        {
            return new RedguardPaletteChoice(fallback,
                $"{Path.GetFileName(fallback)} · standalone fallback palette");
        }

        throw new FileNotFoundException(
            $"No standalone palette: no WORLD.INI world names a palette that exists and {RedguardMeshLibrary.ArtDirectoryName} holds no {DefaultPaletteName}.",
            Path.Combine(art, DefaultPaletteName));
    }

    /// <summary>
    ///     The material resolver over an install's art for one palette choice: <c>3dart\TEXTURE.nnn</c>
    ///     through the palette, preferring the 3dfx <c>fxart</c> TEXBSI sets when the install has them
    ///     (<paramref name="fxArtDirectory" /> overrides where they are looked for). The one way a
    ///     <see cref="RedguardTextureResolver" /> is built for a map, a <c>.ROB</c> segment or a loose mesh,
    ///     so the CLI's exports and the GUI's panes decode the same art.
    /// </summary>
    /// <param name="dataRoot">The directory holding <c>WORLD.INI</c>.</param>
    /// <param name="palette">The palette one of the rules above chose.</param>
    /// <param name="fxArtDirectory">
    ///     Where the TEXBSI sets are, or null for the install's <c>fxart</c> folder
    ///     (<see cref="RedguardFxArtDirectory.Find" />: beside <c>maps</c>, or the demo's <c>3DFX_Art</c> file group
    ///     beside its <c>Common_Files</c>).
    /// </param>
    /// <returns>The resolver.</returns>
    public static RedguardTextureResolver OpenTextures(
        string dataRoot, RedguardPaletteChoice palette, string? fxArtDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(palette);

        var colors = Palette.LoadDaggerfallCol(File.ReadAllBytes(palette.FilePath));
        var fxArt = fxArtDirectory ?? RedguardFxArtDirectory.Find(dataRoot);
        return new RedguardTextureResolver(
            Path.Combine(dataRoot, RedguardMeshLibrary.ArtDirectoryName), colors,
            fxArt is not null && Directory.Exists(fxArt) ? fxArt : null);
    }

    private static string? ResolveTerrain(string dataRoot, string stem, RedguardWorld? world)
    {
        if (world is not null)
        {
            // A registered map takes its world's terrain — or none, for the 22 interiors.
            return world.TerrainPath is { } declared ? ResolveRelative(dataRoot, declared) : null;
        }

        return FindFile(Path.Combine(dataRoot, MapsDirectoryName), stem + ".WLD");
    }

    /// <summary>A registry path like <c>3DART\island.COL</c> resolved under the data root, case-insensitively.</summary>
    private static string? ResolveRelative(string dataRoot, string relative)
    {
        var normalised = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var direct = Path.Combine(dataRoot, normalised);
        if (File.Exists(direct))
        {
            return direct;
        }

        var directory = Path.GetDirectoryName(direct);
        return directory is null ? null : FindFile(FindDirectory(dataRoot, directory) ?? directory, Path.GetFileName(direct));
    }

    private static string? FindDirectory(string dataRoot, string wanted)
    {
        if (Directory.Exists(wanted))
        {
            return wanted;
        }

        var name = Path.GetFileName(wanted);
        foreach (var candidate in Directory.EnumerateDirectories(dataRoot))
        {
            if (Path.GetFileName(candidate).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindFile(string directory, string fileName)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var direct = Path.Combine(directory, fileName);
        if (File.Exists(direct))
        {
            return direct;
        }

        foreach (var path in Directory.EnumerateFiles(directory))
        {
            if (Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return null;
    }
}

/// <summary>
///     A palette one of <see cref="RedguardLevelLoader" />'s rules chose, with the clause that chose it
///     stated for a note beside the art: <c>island.COL, the palette WORLD.INI world 1 declares (the world
///     registering ISLAND)</c>. The CLI prints <see cref="Origin" /> and the Assets pane shows it, so a
///     mesh drawn in a palette that is not provably its own is never drawn silently.
/// </summary>
/// <param name="FilePath">The <c>.COL</c> file.</param>
/// <param name="Origin">The file name and the clause that chose it, in one line.</param>
internal sealed record RedguardPaletteChoice(string FilePath, string Origin)
{
    /// <summary>The file name alone (<c>island.COL</c>).</summary>
    public string FileName => Path.GetFileName(FilePath);
}
