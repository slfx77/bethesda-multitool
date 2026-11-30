using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Assembles a whole classic LEVEL — many placed meshes — into a viewer scene, so a level can be
///     explored in the GUI rather than only exported to GLB.
///     <para>
///         Battlespire is the first backer because its level geometry is held BY REFERENCE: a
///         <c>.BS6</c> level carries a mesh list (LFIL) plus placements that index it (OBJD.IDFI
///         with POSI/ANGS), and <c>Bs6SceneAssembler</c> already resolves those against the mesh
///         archives. Reusing it means the GUI and <c>classic level export</c> place geometry
///         identically — the ANGS convention in particular was settled by measurement and must not
///         be re-derived here.
///     </para>
///     <para>
///         ⚑ Daggerfall joined it on 2026-09-06 and brings both halves of that game: the exterior
///         city blocks (<c>*.RMB</c>) and the dungeon blocks (<c>*.RDB</c>), assembled by
///         <see cref="DaggerfallBlockSceneAssembler" /> and <see cref="DaggerfallRdbSceneAssembler" />
///         respectively. They are textured the way <c>classic block export</c> textures its GLB: each
///         material is <c>TEXTURE.nnn</c> record r, first frame, through <c>ART_PAL.COL</c>, decoded by
///         <see cref="DaggerfallMeshTextureSource" /> and handed to the viewer as RGBA. ⛔ Until 2026-10-07
///         this comment said they came out textured while no texture lookup was wired for them, so the
///         pane drew them bare. Since B12 (2026-10-09) each material is the set FALL.EXE draws in a context
///         (<see cref="DaggerfallTextureVariants" />): an RMB block the exterior default (climate 231, weather not
///         5), an RDB block the default of a block read alone (climate 231, the game-start table), as the scene
///         readers take them. Battlespire is textured too (since 2026-09-08), through <c>BSI.BSA</c>.
///     </para>
///     <para>
///         ⚠ Companion archives are found through <see cref="ClassicCompanionDirectory" />. Daggerfall's and
///         Battlespire's are read from the directory holding the opened archive (<c>BLOCKS.BSA</c>,
///         <c>BS6.BSA</c>) or, when Explore opened the INSTALL ROOT, from the profile's loose root
///         (<c>ARENA2</c>, <c>GAMEDATA</c>), where they actually live; reading them from the root itself
///         resolved nothing. Arena is handed the opened directory and walks from there to <c>GLOBAL.BSA</c>.
///         Redguard walks to <c>WORLD.INI</c> from the map's own file when it sits loose
///         (<see cref="ClassicCompanionDirectory.LooseFilePath" />), and from the opened directory otherwise. A
///         level copied somewhere on its own still resolves nothing, the same rule <c>classic level export</c>
///         follows.
///     </para>
/// </summary>
internal static class ClassicLevelPreviewSource
{
    /// <summary>
    ///     Largest payload this will probe. Retail levels are ~60 KB (BS6.BSA is 2.8 MB across 47
    ///     entries); the cap keeps the probe from pulling a multi-megabyte entry just to read four
    ///     bytes, and a payload over it is not a level.
    /// </summary>
    private const int LevelProbeBudget = 4 * 1024 * 1024;

    /// <summary>The four bytes every Battlespire level opens with.</summary>
    private static ReadOnlySpan<byte> LevelTag => "GNRL"u8;

    /// <summary>
    ///     True when a node's CONTENT is a level this can assemble.
    ///     <para>
    ///         ⛔⛔ <b>Do NOT gate this on the source's <c>.bs6</c> extension.</b> That was the
    ///         original test and it is wrong in BOTH directions, because Battlespire's archive
    ///         naming is inverted: <c>3D.BS6</c> is the MESH archive (2,115 <c>.3D</c> entries)
    ///         while <c>BS6.BSA</c> is the LEVEL archive (47 entries, 45 levels). The extension
    ///         test therefore claimed all 2,115 meshes as levels — every one of which then failed
    ///         to assemble — and rejected the only archive that actually holds levels, so the GUI's
    ///         3D level pane could never open one. CLAUDE.md flags exactly this trap for this game:
    ///         "3D.BS6 is a BSA despite the extension".
    ///     </para>
    ///     <para>
    ///         The content is the honest test: a level's first chunk tag is <c>GNRL</c>, which is
    ///         what <see cref="Bs6File.Parse" /> itself requires.
    ///     </para>
    /// </summary>
    public static bool CanPreview(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (node.Kind == AssetNodeKind.Folder)
        {
            return false;
        }

        var head = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, LevelProbeBudget);
        if (head is null)
        {
            return false;
        }

        // Arena's compressed .RMD wilderness chunks join by their word-RLE tiling (2026-10-09; the four raw
        // city quarters are not claimed, see ArenaLevelPreview.IsCompressedRmd).
        var data = head.Data.AsSpan();
        return (data.Length >= LevelTag.Length && data[..LevelTag.Length].SequenceEqual(LevelTag))
               || DaggerfallRdbBlock.IsRdb(data)
               || DaggerfallRmbBlock.IsRmb(data)
               || RedguardRgmFile.IsRgmFile(data)
               || ArenaLevelPreview.IsMif(data)
               || ArenaLevelPreview.IsCompressedRmd(data);
    }

    /// <summary>
    ///     Assembles the level, or returns null when it is not one or resolves no geometry.
    ///     <para>
    ///         A level that resolves NONE of its placements returns null rather than an empty scene:
    ///         an empty viewer looks like a working viewer pointed at an empty level, which is a
    ///         worse report than saying nothing loaded.
    ///     </para>
    /// </summary>
    public static BethesdaViewerScene? TryLoad(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        return TryLoadFrom(session, node, null, cancellationToken);
    }

    /// <summary>
    ///     <see cref="TryLoad" /> with the Daggerfall and Battlespire archive directory stated instead of
    ///     resolved. Internal for tests: a control hands over the directory the replaced rule read from (an
    ///     opened install root itself) and must get nothing back, which is what lets the install-root tests
    ///     fail.
    /// </summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">The level to assemble.</param>
    /// <param name="archiveDirectory">
    ///     Where <c>ARCH3D.BSA</c>, <c>TEXTURE.nnn</c>, <c>3D.BSA</c> and <c>BSI.BSA</c> are read from, or null
    ///     to resolve it through <see cref="ClassicCompanionDirectory.ArchiveDirectory" />.
    /// </param>
    /// <param name="cancellationToken">
    ///     Observed before and after assembly, and during a Redguard level's assembly by its mesh library (each loose
    ///     <c>.3DC</c>'s UV-word recovery included).
    /// </param>
    /// <returns>The scene, or null when the node is not a level or resolves no geometry.</returns>
    internal static BethesdaViewerScene? TryLoadFrom(
        AssetBrowseSession session, AssetNode node, string? archiveDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (!CanPreview(session, node))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var bytes = session.FileSystem.TryReadAllBytes(node.VirtualPath);
            if (bytes is null || bytes.Length == 0)
            {
                return null;
            }

            var sourceDirectory = ClassicCompanionDirectory.SourceDirectory(session.SourcePath);
            var archives = archiveDirectory
                           ?? ClassicCompanionDirectory.ArchiveDirectory(session.SourcePath, session.Profile);
            if (sourceDirectory is null || archives is null)
            {
                return null;
            }

            var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
            var notes = new List<string>();
            var mapFile = ClassicCompanionDirectory.LooseFilePath(session, node);
            var instances = Assemble(
                bytes, node.Name, sourceDirectory, mapFile, archives, generated, notes, out var textureFor,
                out var frame, cancellationToken);
            if (instances.Count == 0)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var stem = Path.GetFileNameWithoutExtension(node.Name).ToUpperInvariant();
            var scene = XnGineViewerSceneAdapter.ToViewerScene(stem, instances, textureFor, frame);
            var viewerScene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
                scene, stem, BethesdaViewerScenePurpose.ClassicLevel);
            foreach (var (path, texture) in generated)
            {
                viewerScene.AddGeneratedTexture(path, texture);
            }

            viewerScene.SourceNotes.AddRange(notes);
            return viewerScene;
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException
                                      or IOException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Routes the payload to its game's assembler by CONTENT and returns the placed instances,
    ///     empty when nothing resolved. <paramref name="sourceDirectory" /> is the opened directory (or
    ///     the opened file's), which Arena walks from to its data root, and Redguard too when
    ///     <paramref name="mapFile" /> (the level's own file on disk; null for an archive entry) is null;
    ///     <paramref name="archiveDirectory" /> is where Daggerfall's and Battlespire's archives are read
    ///     (<see cref="ClassicCompanionDirectory" />). <paramref name="generated" /> collects the RGBA
    ///     textures the scene must register (keyed by the lookup path <paramref name="textureFor" /> hands
    ///     out), <paramref name="notes" /> collects the approximations the assembler states (the scene
    ///     carries them as <see cref="BethesdaViewerScene.SourceNotes" />),
    ///     <paramref name="textureFor" /> is null for a game whose art is not resolved here, and
    ///     <paramref name="frame" /> is the frame the instances are stored in, which the viewer adapter
    ///     needs as the GLB exporter does: the XnGine half turn for every game but Arena.
    /// </summary>
    private static IReadOnlyList<XnGineMeshInstance> Assemble(
        byte[] bytes, string name, string sourceDirectory, string? mapFile, string archiveDirectory,
        Dictionary<string, DecodedTexture> generated, List<string> notes,
        out Func<int, int, XnGineViewerTexture?>? textureFor, out XnGineGlbFrame frame,
        CancellationToken cancellationToken)
    {
        textureFor = null;
        frame = XnGineGlbFrame.HalfTurnAboutX;
        if (RedguardRgmFile.IsRgmFile(bytes))
        {
            return AssembleRedguard(bytes, name, mapFile, sourceDirectory, generated, notes, out textureFor,
                cancellationToken);
        }

        // Arena .MIF, or a compressed .RMD wilderness chunk: a voxel level, built (not placed) by
        // ArenaSceneAssembler and textured through the install's .INF + GLOBAL.BSA/PAL.COL, the route classic
        // level export also takes. Its faces are stored in Arena's own frame, the one classic level export
        // writes the GLB through (ArenaLevelCommandSupport.Export); read through the XnGine half turn the pane
        // showed every Arena level as the game's mirror image with every face turned away from the walkable
        // side (until 2026-10-07).
        if (ArenaLevelPreview.IsMif(bytes) || ArenaLevelPreview.IsCompressedRmd(bytes))
        {
            frame = XnGineGlbFrame.ArenaYFlip;
            return ArenaLevelPreview.Assemble(ArchiveReader.Opener, bytes, name, sourceDirectory, generated, out textureFor);
        }

        if (DaggerfallRdbBlock.IsRdb(bytes))
        {
            var rdb = DaggerfallRdbBlock.Parse(bytes, name);
            var library = DaggerfallMeshLibrary.Open(archiveDirectory);
            var dungeon = DaggerfallRdbSceneAssembler
                .Assemble(rdb.Name, rdb.ModelReferences, rdb.AllObjects, library.Resolve).Instances;
            textureFor = ResolveDaggerfallTextures(dungeon.Select(i => i.Mesh),
                new DaggerfallMeshTextureSource(archiveDirectory, DaggerfallTextureVariants.DungeonBlockAlone), generated);
            return dungeon;
        }

        if (DaggerfallRmbBlock.IsRmb(bytes))
        {
            var rmb = DaggerfallRmbBlock.Parse(bytes, name);
            var library = DaggerfallMeshLibrary.Open(archiveDirectory);
            var city = DaggerfallBlockSceneAssembler
                .Assemble(rmb.Name, rmb.SubRecords, library.Resolve).Instances;
            textureFor = ResolveDaggerfallTextures(city.Select(i => i.Mesh),
                new DaggerfallMeshTextureSource(archiveDirectory, DaggerfallTextureVariants.ExteriorDefault), generated);
            return city;
        }

        var level = Bs6File.Parse(bytes, name);
        using var meshes = BattlespireMeshLibrary.Open(archiveDirectory);
        var assembly = Bs6SceneAssembler.Assemble(level, meshes.Resolve);

        // ⚑ Textured since 2026-09-08, the same way `classic level export` is: a plane's 32-bit key
        // NAMES its BSI image (base-40, GAME.EXE FUN_00075154), and the flats name theirs in FILN.
        // The pixels are handed to the viewer as generated textures, so no file is written.
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, archiveDirectory);
        using var sprites = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, archiveDirectory);
        var flats = Bs6SceneAssembler.AssembleFlats(level.Flats, sprites.SizeOf, sprites.Register);
        IReadOnlyList<XnGineMeshInstance> instances = [.. assembly.Instances, .. flats.Instances];

        // ⚠ Resolved EAGERLY, here, because both sources are disposed when this method returns and
        // the adapter asks for textures afterwards; a lazy closure would read a closed archive.
        var lookup = new Dictionary<(int Archive, int Record), XnGineViewerTexture>();
        foreach (var material in instances.SelectMany(i => i.Mesh.SubMeshes)
                     .Select(s => (s.TextureArchive, s.TextureRecord)).Distinct())
        {
            var (archive, record) = material;
            var isFlat = archive == Bs6FlatBillboard.FlatTextureArchive;
            var path = isFlat
                ? sprites.TexturePathFor(record)
                : BattlespireTextureResolver.TexturePathFor(archive, record);
            if (path is null)
            {
                continue;
            }

            if (!generated.TryGetValue(path, out var texture))
            {
                texture = isFlat ? sprites.ResolveDecoded(archive, record) : textures.ResolveDecoded(archive, record);
                if (texture is null)
                {
                    continue;
                }

                generated[path] = texture;
            }

            lookup[material] = new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        textureFor = (archive, record) => lookup.GetValueOrDefault((archive, record));
        return instances;
    }

    /// <summary>
    ///     Daggerfall's materials: <c>TEXTURE.nnn</c> record r, first frame, through <c>ART_PAL.COL</c>,
    ///     read by <paramref name="textures" /> (a <see cref="DaggerfallMeshTextureSource" /> over the directory
    ///     <c>ARCH3D.BSA</c> came from), the source <c>classic block export</c> and <c>classic mesh export</c>
    ///     write their GLBs through, so the panes and the GLBs carry the same art. A material that does not
    ///     resolve stays untextured, as it does in the GLB. Internal because the single-mesh pane
    ///     (<see cref="ClassicMeshPreviewSource" />) textures a Daggerfall record through this same call.
    ///     <para>
    ///         Resolved EAGERLY like the other games' lookups, so every texture is registered in
    ///         <paramref name="generated" /> before the adapter asks for it.
    ///     </para>
    ///     <para>
    ///         The viewer path names the set the texture is drawn from
    ///         (<see cref="DaggerfallMeshTextureSource.DrawnArchive" />, B5), not the stored set, so one path always
    ///         holds one set's pixels: a city block draws its stored 112 from 312 while a dungeon block draws 112.
    ///     </para>
    /// </summary>
    /// <param name="meshes">The decomposed meshes whose materials are resolved.</param>
    /// <param name="textures">The texture source over the archive directory.</param>
    /// <param name="generated">Receives the RGBA textures the scene must register, keyed by viewer path.</param>
    /// <returns>Material (archive, record) to its registered texture, or null for one that did not resolve.</returns>
    internal static Func<int, int, XnGineViewerTexture?> ResolveDaggerfallTextures(
        IEnumerable<XnGineTriangleMesh> meshes, DaggerfallMeshTextureSource textures,
        Dictionary<string, DecodedTexture> generated)
    {
        var lookup = new Dictionary<(int Archive, int Record), XnGineViewerTexture>();
        foreach (var material in meshes.SelectMany(m => m.SubMeshes)
                     .Select(s => (s.TextureArchive, s.TextureRecord)).Distinct())
        {
            var (archive, record) = material;
            if (textures.ResolveDecoded(archive, record) is not { } texture)
            {
                continue;
            }

            var path = DaggerfallMeshTextureSource.TexturePathFor(textures.DrawnArchive(archive, record), record);
            generated[path] = texture;
            lookup[material] = new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        return (archive, record) => lookup.GetValueOrDefault((archive, record));
    }

    /// <summary>
    ///     Redguard's materials: <c>3dart\TEXTURE.nnn</c> (or the 3dfx <c>fxart</c> TEXBSI sets) through the
    ///     palette <paramref name="textures" /> was opened with, resolved EAGERLY for the same reason as the
    ///     other games' lookups: the level (and its ROB) is disposed when the assembly returns, and the adapter
    ///     asks for textures afterwards. Internal because the single-mesh pane textures a <c>.ROB</c> segment
    ///     or a loose <c>.3D</c> through this same call.
    /// </summary>
    /// <param name="meshes">The decomposed meshes whose materials are resolved.</param>
    /// <param name="textures">The resolver <see cref="RedguardLevelLoader.OpenTextures" /> built.</param>
    /// <param name="generated">Receives the RGBA textures the scene must register, keyed by viewer path.</param>
    /// <param name="cancellationToken">Stops a superseded selection between material reads.</param>
    /// <param name="maximumNewTextureBytes">Optional limit on newly decoded textures retained by this call.</param>
    /// <returns>Material (archive, record) to its registered texture, or null for one that did not resolve.</returns>
    internal static Func<int, int, XnGineViewerTexture?> ResolveRedguardTextures(
        IEnumerable<XnGineTriangleMesh> meshes, RedguardTextureResolver textures,
        Dictionary<string, DecodedTexture> generated, CancellationToken cancellationToken = default,
        long maximumNewTextureBytes = long.MaxValue)
    {
        var lookup = new Dictionary<(int Archive, int Record), XnGineViewerTexture>();
        foreach (var material in meshes.SelectMany(m => m.SubMeshes)
                     .Select(s => (s.TextureArchive, s.TextureRecord)).Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (archive, record) = material;
            var path = RedguardTextureResolver.TexturePathFor(archive, record);
            if (!generated.TryGetValue(path, out var texture))
            {
                texture = textures.ResolveDecoded(archive, record);
                if (texture is null)
                {
                    continue;
                }

                if (maximumNewTextureBytes != long.MaxValue)
                {
                    foreach (var mip in texture.MipLevels) maximumNewTextureBytes -= mip.Pixels.LongLength;
                    if (maximumNewTextureBytes < 0)
                        throw new NotSupportedException("The selected Redguard textures exceed the viewer's texture budget.");
                }

                generated[path] = texture;
            }

            lookup[material] = new XnGineViewerTexture(path, texture.Width, texture.Height);
        }

        return (archive, record) => lookup.GetValueOrDefault((archive, record));
    }

    /// <summary>
    ///     Redguard: a <c>maps\*.RGM</c> resolves its meshes, palette and terrain through its
    ///     INSTALL, not through the directory beside it — the ROB lives in <c>3dart</c>, the palette
    ///     and terrain are named by <c>WORLD.INI</c> at the data root — so the root is found by
    ///     walking up to the directory holding <c>WORLD.INI</c>, from the map's own file
    ///     (<paramref name="mapFile" />) when it sits loose and from the opened directory otherwise. Placed by
    ///     <see cref="RedguardSceneAssembler" />, textured through <c>3dart\TEXTURE.nnn</c> (or the
    ///     3dfx <c>fxart</c> when the install has one, <see cref="RedguardFxArtDirectory" />: Disc 1's tree, the
    ///     1998 demo), the same route <c>classic level export</c> takes. What the CLI reports about an
    ///     approximated mesh (an empty ROB placeholder drawn from its
    ///     loose <c>.3DC</c> at frame 0, <see cref="RedguardLevelAssembly.LooseKeyframeNote" />), about the actors drawn
    ///     as stills of their RAGR rest frame (<see cref="RedguardLevelAssembly.ActorNote" />) and
    ///     about a flat drawn with RG.EXE's 16-bit size wrap (<see cref="RedguardFlatAssembly.WrappedScaleNote" />)
    ///     goes into <paramref name="notes" />, so the pane shows the same line.
    ///     <para>
    ///         ⛔ The walk started only at the opened directory. A Steam install opened at its wrapper folder
    ///         (<c>The Elder Scrolls Adventures Redguard</c>) holds <c>WORLD.INI</c> one level DOWN, in
    ///         <c>Redguard</c>; Explore opens that wrapper as a plain folder (it is not an install root), so every map
    ///         in it reported "resolved no geometry". From the map's own directory (<c>Redguard\maps</c>) the root is
    ///         the first step up.
    ///     </para>
    /// </summary>
    private static IReadOnlyList<XnGineMeshInstance> AssembleRedguard(
        byte[] bytes, string name, string? mapFile, string sourceDirectory,
        Dictionary<string, DecodedTexture> generated, List<string> notes,
        out Func<int, int, XnGineViewerTexture?>? textureFor, CancellationToken cancellationToken)
    {
        textureFor = null;
        var dataRoot = (mapFile is null ? null : RedguardLevelLoader.FindDataRoot(mapFile))
                       ?? RedguardLevelLoader.FindDataRoot(sourceDirectory);
        if (dataRoot is null)
        {
            return [];
        }

        using var level = RedguardLevelLoader.Load(bytes, name, dataRoot, cancellationToken: cancellationToken);
        if (level.Scene.Instances.Count == 0)
        {
            return [];
        }

        if (level.LooseKeyframeNote is { } looseNote)
        {
            notes.Add(looseNote);
        }

        if (level.ActorNote is { } actorNote)
        {
            notes.Add(actorNote);
        }

        if (level.Flats.WrappedScaleNote is { } wrappedNote)
        {
            notes.Add(wrappedNote);
        }

        // Resolved EAGERLY for the same reason as Battlespire's: the level (and its ROB) is disposed
        // when this returns, and the adapter asks for textures afterwards.
        textureFor = ResolveRedguardTextures(level.Instances.Select(i => i.Mesh), level.Textures, generated);
        return level.Instances;
    }
}
