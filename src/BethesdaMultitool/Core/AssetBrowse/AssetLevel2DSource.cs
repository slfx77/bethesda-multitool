using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Decides which classic level a browsed file is, and builds the matching
///     <see cref="ILevel2DSource" /> for the 2D map pane.
///     <para>
///         This is the "top-down view of the geometry" route — the equivalent of the terrain layer
///         with meshes drawn on. It exists because several classic level formats ARE grids: an
///         Arena <c>.MIF</c> is a voxel grid and Daggerfall's <c>WOODS.WLD</c> is a heightmap, so
///         building a 3D surface to look at one is a detour through a lossier representation.
///     </para>
///     <para>
///         ⚠
///         <b>
///             The set of openable files is <see cref="Level2DViewPolicy" />'s to state, not this
///             class's.
///         </b>
///         Both used to keep their own extension list and they drifted: the policy
///         admitted <c>.ZMP</c> that this class could not build, so the UI offered a Shadowkey zone
///         a 2D view and then showed an empty pane. One list, here delegated to, is the fix.
///     </para>
///     <para>
///         ⚠ This pane draws an Arena level's layers in DIAGNOSTIC colors (a stable hue per voxel id, 0 = black),
///         not the game's textures: it is reached only when no world adapter opens the install, so no texture is at
///         hand. Explore &gt; Maps and <c>classic map export</c> paint the level's textured top view through the install
///         (owner ruling 2026-10-13, <c>ArenaTopView</c>). A viewer that presented hues as the game's own art would be
///         lying about what has been decoded.
///     </para>
/// </summary>
internal static class AssetLevel2DSource
{
    /// <summary>True for a file this build can show as a 2D level.</summary>
    public static bool CanOpen(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return Level2DViewPolicy.Supports(node.Name);
    }

    /// <summary>
    ///     What the Maps pane says while <paramref name="node" /> is selected, when the 3D level pane claimed it and this
    ///     pane cannot draw it; null otherwise, which leaves the pane's own view or idle prompt in place.
    ///     <para>
    ///         ⛔ For a level that exists only in 3D (a Redguard map, a Daggerfall block, a Battlespire level) the pane
    ///         kept asking to "Select a map file in Assets" while one was selected there, which the owner's review of
    ///         9630ad44 reported as Redguard maps not displaying. Those levels are drawn in the Assets Preview panel.
    ///     </para>
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <param name="isThreeDimensionalLevel">Whether <see cref="ClassicLevelPreviewSource.CanPreview" /> claimed it.</param>
    /// <returns>The line to show, or null.</returns>
    public static string? ThreeDimensionalOnlyNote(AssetNode node, bool isThreeDimensionalLevel)
    {
        ArgumentNullException.ThrowIfNull(node);

        return isThreeDimensionalLevel && node.Kind != AssetNodeKind.Folder && !CanOpen(node)
            ? $"{node.Name} has no 2D map. Its 3D view is in the Assets Preview panel."
            : null;
    }

    /// <summary>Builds the source for a node, or returns null when it is not a level this can show.</summary>
    public static ILevel2DSource? TryOpen(
        AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (!CanOpen(node))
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

            var extension = Path.GetExtension(node.Name);
            if (extension.Equals(".mif", StringComparison.OrdinalIgnoreCase))
            {
                // The level the 3D pane shows, the one the player enters on: a hard-coded level 0 drew a
                // different level from the 3D view for a map that starts elsewhere. ⚠ There is no level
                // picker yet, so the other levels of a multi-level map are not reachable from this pane.
                var map = ArenaMifFile.Parse(bytes, node.Name);
                return ArenaMapLevel2DSource.ForMifLevel(map, ArenaLevelPreview.PreviewLevelIndex(map));
            }

            if (extension.Equals(".rmd", StringComparison.OrdinalIgnoreCase))
            {
                return ArenaMapLevel2DSource.ForRmd(ArenaRmdFile.Parse(bytes, node.Name), node.Name);
            }

            if (extension.Equals(".zmp", StringComparison.OrdinalIgnoreCase))
            {
                return OpenShadowkeyZone(session, node, bytes, cancellationToken);
            }

            if (extension.Equals(".jtm", StringComparison.OrdinalIgnoreCase))
            {
                return OpenOblivionMobileLevel(session, node, bytes, cancellationToken);
            }

            if (extension.Equals(".emap", StringComparison.OrdinalIgnoreCase))
            {
                return OpenVanBurenMap(session, node, bytes);
            }

            if (extension.Equals(".mis", StringComparison.OrdinalIgnoreCase))
            {
                return OpenTacticsMission(session, node, bytes);
            }

            if (extension.Equals(".map", StringComparison.OrdinalIgnoreCase))
            {
                // Van Buren's levels carry the same extension, and open with their own tag.
                if (VanBurenMapFile.IsMapFile(bytes))
                {
                    return OpenVanBurenMap(session, node, bytes);
                }

                return FalloutMapFile.IsMapFile(bytes) ? OpenFalloutMap(session, node, bytes) : null;
            }

            // WOODS is the heightmap; a PAK is a single-plane overlay over the same grid.
            return Path.GetExtension(node.Name).Equals(".wld", StringComparison.OrdinalIgnoreCase)
                ? new DaggerfallMapLevel2DSource(DaggerfallWoodsFile.Parse(bytes, node.Name), null)
                : new DaggerfallMapLevel2DSource(null, DaggerfallPakFile.Parse(bytes, node.Name));
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException
                                      or IOException or ArgumentException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The classic 2D Maps pane's load of a file: <see cref="TryOpen" />, with any other failure of the readers
    ///     reported and answered as "cannot open", so the Maps pane says the file could not be read and, outside an
    ///     installed game, the Assets pane keeps the file's own preview (<see cref="AssetLevel2DOpenStates" />).
    ///     <para>
    ///         Cancellation is decided by the token alone. Once it is signaled, whatever the readers throw belongs to a
    ///         superseded load and is rethrown for the preview job to drop. Before that, every exception is this file's
    ///         fault, an <see cref="OperationCanceledException" /> a reader raised for its own reasons and an
    ///         <see cref="OutOfMemoryException" /> included: the job drops an uncanceled cancellation without applying
    ///         anything, which would leave the card provisional and the previous file's map on the Maps pane, and an
    ///         allocation past the runtime's array limit (a corrupt size field) surfaces as an out-of-memory exception.
    ///         Each fault is reported, never swallowed.
    ///     </para>
    /// </summary>
    /// <param name="session">The opened source.</param>
    /// <param name="node">The file.</param>
    /// <param name="report">Told of each fault, on the worker that runs the load.</param>
    /// <param name="cancellationToken">The preview job's token.</param>
    /// <returns>The source, or null when the file cannot be opened.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="OperationCanceledException">
    ///     The token was signaled; any other failure after that is rethrown as it was raised.
    /// </exception>
    public static ILevel2DSource? TryOpenForPane(AssetBrowseSession session, AssetNode node, Action<Exception> report,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(report);
        try
        {
            return TryOpen(session, node, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            report(exception);
            return null;
        }
    }

    /// <summary>
    ///     A Shadowkey zone: the <c>.zmp</c> cell grid plus the <c>.zcp</c> prototype table it
    ///     indexes, both size-prefixed zlib.
    ///     <para>
    ///         ⚠ The <c>.zcp</c> is REQUIRED, not an enrichment — a cell carries only an index into
    ///         it, so without the table there are no corner heights and nothing to draw.
    ///         <c>ForZone</c> validates the grid against it. The <c>.ent</c> placements are genuinely
    ///         optional and simply drop the overlay layer when absent.
    ///     </para>
    ///     <para>
    ///         The <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c> are optional too: with all three the floor layer is the
    ///         game-colored floor plan (<see cref="ShadowkeyZoneFloorPlan" />), else, or when one does not read, a
    ///         <c>.zcp</c> surface byte names a missing row or a drawn surface a missing texture, the height ramp.
    ///     </para>
    ///     <para>
    ///         The floor plan is rendered HERE, once (<see cref="ShadowkeyZoneLevel2DSource.ForZone" />, under the
    ///         preview job's token): the pane runs <see cref="TryOpen" /> off the UI thread and its layer picker calls
    ///         <c>Render</c> on the UI thread at every selection (package review SF2, 2026-10-27).
    ///     </para>
    /// </summary>
    private static ShadowkeyZoneLevel2DSource? OpenShadowkeyZone(
        AssetBrowseSession session, AssetNode node, byte[] gridBytes, CancellationToken cancellationToken)
    {
        var prototypeName = SiblingName(node.Name, ".zcp");
        if (ReadSibling(session, node, ".zcp") is not { } prototypeBytes)
        {
            return null;
        }

        var map = ShadowkeyZoneMap.Parse(
            ShadowkeyCompressedFile.Inflate(gridBytes, node.Name), node.Name);
        var prototypes = ShadowkeyCellPrototypes.Parse(
            ShadowkeyCompressedFile.Inflate(prototypeBytes, prototypeName), prototypeName);

        var entityName = SiblingName(node.Name, ".ent");
        var entities = ReadSibling(session, node, ".ent") is { } entityBytes
            ? ShadowkeyZoneFiles.ParseEnt(entityBytes, entityName)
            : null;

        if (ReadShadowkeyFloorPlan(session, node, prototypes) is { } floorPlan)
        {
            try
            {
                return ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, entities, floorPlan: floorPlan,
                    cancellationToken: cancellationToken);
            }
            catch (InvalidDataException error)
            {
                // The floor plan does not render (a drawn surface names a texture the .ztx lacks): the height ramp,
                // as for a sibling that does not read.
                Logger.Instance.Warn(
                    "[AssetLevel2DSource] {0}: no floor plan ({1}); the floor layer is the height ramp", node.Name,
                    error.Message);
            }
        }

        return ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, entities, cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     The floor-plan input from the zone's <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c> siblings, or null when one is absent
    ///     or does not read, or a surface byte of the <c>.zcp</c> names a missing <c>.sur</c> row; the pane then draws the
    ///     height ramp.
    /// </summary>
    private static ShadowkeyFloorPlanInput? ReadShadowkeyFloorPlan(AssetBrowseSession session, AssetNode node,
        ShadowkeyCellPrototypes prototypes)
    {
        if (ReadSibling(session, node, ".sur") is not { } sur || ReadSibling(session, node, ".ztx") is not { } ztx ||
            ReadSibling(session, node, ".zlu") is not { } zlu)
        {
            return null;
        }

        try
        {
            var surfaces = ShadowkeyZoneFiles.ParseSur(sur, SiblingName(node.Name, ".sur"));
            prototypes.ValidateSurfaces(surfaces.Count, prototypes.Name);
            return ShadowkeyFloorPlanInput.Read(surfaces, ztx, SiblingName(node.Name, ".ztx"), zlu,
                SiblingName(node.Name, ".zlu"));
        }
        catch (InvalidDataException error)
        {
            Logger.Instance.Warn("[AssetLevel2DSource] {0}: no floor plan ({1}); the floor layer is the height ramp",
                node.Name, error.Message);
            return null;
        }
    }

    /// <summary>
    ///     An Oblivion mobile level: the <c>.jtm</c> tile grid drawn through its <c>.cml</c> atlas.
    ///     <para>
    ///         ⚠⚠ <b>The atlas is NOT the same-stem file.</b> A <c>.jtm</c> never names its atlas;
    ///         the <c>.scr</c> scripts do, so every script in the install is read to resolve the
    ///         pairing through <see cref="OblivionMobileAtlasPairing" /> — the same index the record
    ///         browser uses. Pairing by stem instead would draw <c>l04_1</c>, <c>l06_1</c> and
    ///         <c>l10_1</c> with the wrong tileset, and the result would look entirely plausible.
    ///     </para>
    ///     <para>
    ///         A map no script mentions (retail: <c>l01_r.jtm</c>) resolves to no atlas and gets no
    ///         view, rather than being drawn with a guessed one.
    ///     </para>
    /// </summary>
    private static OblivionMobileLevel2DSource? OpenOblivionMobileLevel(
        AssetBrowseSession session, AssetNode node, byte[] mapBytes, CancellationToken cancellationToken)
    {
        var assets = IndexAssets(session.FileSystem);

        var scripts = new List<OblivionMobileScript>();
        foreach (var (name, path) in assets)
        {
            if (!name.EndsWith(".scr", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (session.FileSystem.TryReadAllBytes(path) is { } scriptBytes)
            {
                scripts.Add(OblivionMobileScript.Parse(scriptBytes, name));
            }
        }

        var pairing = OblivionMobileAtlasPairing.Build(scripts);
        if (OblivionMobileAtlasPairing.ResolveSingle(pairing, node.Name) is not { } atlasName ||
            !assets.TryGetValue(atlasName, out var atlasPath) ||
            session.FileSystem.TryReadAllBytes(atlasPath) is not { } atlasBytes)
        {
            return null;
        }

        return OblivionMobileLevel2DSource.ForMap(
            OblivionMobileTileMap.Parse(mapBytes, node.Name),
            OblivionMobileAtlas.Parse(atlasBytes, atlasName),
            sheet => assets.TryGetValue(OblivionMobileAtlasPairing.FileNameOf(sheet), out var sheetPath)
                ? session.FileSystem.TryReadAllBytes(sheetPath)
                : null,
            node.Name);
    }

    /// <summary>
    ///     A Van Buren level: the <c>EMAP</c> plus the <c>8TRE</c> scene and walk grid its header
    ///     names, both other entries of the same <c>.grp</c>. The pairing goes through
    ///     <c>resource.rht</c> beside the build's <c>data/</c>, which also names the entries, when the
    ///     session was opened on a file there, and otherwise through the scene's own texture names.
    /// </summary>
    private static VanBurenMapLevel2DSource? OpenVanBurenMap(AssetBrowseSession session, AssetNode node, byte[] mapBytes)
    {
        var map = VanBurenMapFile.Parse(mapBytes, node.Name);
        var index = File.Exists(session.SourcePath) ? VanBurenResourceIndex.TryLoadBeside(session.SourcePath) : null;
        var group = Path.GetFileNameWithoutExtension(session.SourcePath);
        var candidates = new List<VanBurenMapCompanions.Candidate>();
        foreach (var entry in session.FileSystem.EnumerateFiles())
        {
            // Without an index the GRP backend names entries NNNNN.<TAG>, the tag being the payload's own four
            // bytes with unprintable ones as dots; that is enough to skip the tagged families. An authored name
            // gives the position through the index, and its type says which family it is.
            var name = Path.GetFileName(entry.Path);
            var extension = Path.GetExtension(name).TrimStart('.');
            if (index is not null && VanBurenResourceNames.Find(index, group, name) is { } named)
            {
                candidates.Add(new VanBurenMapCompanions.Candidate(named.Index, entry.Path, named.TypeId switch
                {
                    VanBurenResourceIndex.SceneType => VanBurenSceneFile.Tag,
                    VanBurenResourceIndex.WalkGridType => "....",
                    _ => extension
                }));
            }
            else if (VanBurenPicture.TryPosition(name, out var position))
            {
                candidates.Add(
                    new VanBurenMapCompanions.Candidate(position, entry.Path, extension == "BIN" ? "...." : extension));
            }
        }

        var level = VanBurenMapCompanions.Resolve(map, group, candidates,
            path => session.FileSystem.TryReadAllBytes(path), index);
        return new VanBurenMapLevel2DSource(level);
    }

    /// <summary>
    ///     A Fallout Tactics mission: the inflated world's tile grid drawn from the <c>.til</c> art
    ///     each tile names, resolved through the session's file system — the <c>tiles/…</c> paths
    ///     are relative to the <c>core</c> mount, where <c>tiles_0.bos</c> supplies every one the
    ///     retail missions place. A world with no grid (a save's) yields no view.
    /// </summary>
    private static TacticsMissionLevel2DSource? OpenTacticsMission(AssetBrowseSession session, AssetNode node, byte[] bytes)
    {
        if (!TacticsMissionFile.TryParse(bytes, node.Name, out var mission, out _)
            || !TacticsMissionWorld.TryParse(mission, out var world, out _))
        {
            return null;
        }

        return new TacticsMissionLevel2DSource(
            world,
            path => session.FileSystem.TryReadAllBytes(path),
            Path.GetFileNameWithoutExtension(node.Name));
    }

    /// <summary>
    ///     A Fallout 1/2 map: its tile grids and placed objects drawn in the game's own art
    ///     (<see cref="FalloutMapLevel2DSource" />). The object section sizes its records by the prototypes
    ///     they point at, and the art is named by <c>ART\*\*.LST</c>, so both come from the install the map
    ///     belongs to: the session's own mount when it was opened on an install root, otherwise the install
    ///     found around the opened file — a map browsed inside a lone <c>MASTER.DAT</c> still draws its
    ///     critters, which live in <c>CRITTER.DAT</c> beside it. A map with no install around it (a stray
    ///     copy in a scratch folder) gets no view rather than a floor with nothing on it.
    /// </summary>
    private static ILevel2DSource? OpenFalloutMap(AssetBrowseSession session, AssetNode node, byte[] bytes)
    {
        var files = session.FileSystem;
        if (session.Profile is null || File.Exists(session.SourcePath))
        {
            if (ClassicGameLocator.DetectRootForFile(session.SourcePath) is not { } detected
                || detected.Profile.Game is not (BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
            {
                return null;
            }

            // Transfer the private mount to the preview; failed opens and discarded previews
            // must release the archive handles as well as successfully displayed previews.
            files = GameFileSystem.OpenGameRoot(detected.Profile, detected.Root);
            return OwnedLevel2DSource.Create(files, () => ParseFalloutMap(files, node, bytes),
                session.RetainFailedPreviewCleanup);
        }

        return ParseFalloutMap(files, node, bytes);
    }

    private static FalloutMapLevel2DSource? ParseFalloutMap(IGameFileSystem files, AssetNode node, byte[] bytes)
    {
        byte[]? Read(string path)
        {
            return files.TryReadAllBytes(path);
        }

        var prototypes = FalloutMapPrototypes.Load(Read, false);
        if (!FalloutMapFile.TryParse(bytes, node.Name, out var map, out _, prototypes.SubtypeOf))
        {
            return null;
        }

        return new FalloutMapLevel2DSource(map, new FalloutMapArt(Read));
    }

    /// <summary>
    ///     Every file in the install keyed by BARE NAME. A JAR nests its resources in folders and an
    ///     unpacked copy is the same tree, so the bare name is the identity both mounts agree on —
    ///     which is also how the scripts write their references.
    /// </summary>
    private static Dictionary<string, string> IndexAssets(IGameFileSystem install)
    {
        var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in install.EnumerateFiles().OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase))
        {
            assets.TryAdd(OblivionMobileAtlasPairing.FileNameOf(entry.Path), entry.Path);
        }

        return assets;
    }

    /// <summary>The node's name with a different extension.</summary>
    private static string SiblingName(string fileName, string extension)
    {
        return Path.ChangeExtension(fileName, extension);
    }

    /// <summary>
    ///     A file beside <paramref name="node" /> with the same stem, or null when it is absent.
    ///     Resolved through the node's own virtual path so it works for a loose tree and an archive
    ///     mount alike.
    /// </summary>
    private static byte[]? ReadSibling(AssetBrowseSession session, AssetNode node, string extension)
    {
        var sibling = Path.ChangeExtension(node.VirtualPath, extension);
        return sibling is null ? null : session.FileSystem.TryReadAllBytes(sibling);
    }
}
