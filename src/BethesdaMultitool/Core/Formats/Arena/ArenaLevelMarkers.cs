namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>What a MAP1 voxel marks when a level is read for the placements the game never draws as geometry.</summary>
internal enum ArenaVoxelMarkerKind
{
    /// <summary>A door voxel: MAP1 high nibble 0xB.</summary>
    Door,

    /// <summary>A wall whose texture is the .INF's <c>*LEVELUP</c> slot.</summary>
    LevelUp,

    /// <summary>A wall whose texture is the .INF's <c>*LEVELDOWN</c> slot.</summary>
    LevelDown,

    /// <summary>A wall whose texture is a slot a <c>*MENU</c> directive names.</summary>
    Menu,

    /// <summary>A flat (a sprite): MAP1 high nibble 0x8.</summary>
    Flat
}

/// <summary>One voxel a level's MAP1 plane marks (see <see cref="ArenaLevelMarkers" />).</summary>
/// <param name="Kind">What the voxel marks.</param>
/// <param name="Column">The voxel column (0 is the east edge).</param>
/// <param name="Row">The voxel row (0 is the north edge).</param>
/// <param name="Voxel">The MAP1 word.</param>
/// <param name="TextureId">
///     The texture id the rule read: <c>(voxel &amp; 0x3F) - 1</c> for a door, the wall id
///     <c>((voxel &amp; 0x7F00) &gt;&gt; 8) - 1</c> for a level transition or a menu wall, and -1 for a flat.
/// </param>
/// <param name="Index">The <c>*MENU</c> id of a menu wall, the <c>@FLATS</c> index of a flat, else -1.</param>
internal readonly record struct ArenaVoxelMarker(
    ArenaVoxelMarkerKind Kind,
    int Column,
    int Row,
    ushort Voxel,
    int TextureId,
    int Index);

/// <summary>
///     The voxel placements of one Arena level, read off its MAP1 plane by the rules the scene readers' markers row
///     states: one scan, shared by that row (<c>ArenaSceneMarkers</c>) and the world viewer's map markers, so the two never
///     disagree about which voxel is a door, a level transition or a menu wall. Its flats are every type-8 voxel, for the
///     2D map; the 3D scene reads its flats by the game's rules instead (<see cref="ArenaFlatRules.Declarations" />).
/// </summary>
/// <remarks>
///     <para>
///         Doors and walls are classified by <see cref="ArenaSceneAssembler.Classify" />, the voxel mesher's own rule. A wall
///         (high byte equal to low byte) whose texture id, the high byte minus 1 before any wrap, is the .INF's
///         <c>*LEVELUP</c> or <c>*LEVELDOWN</c> slot is a level transition, and one whose id is a slot a <c>*MENU</c> directive
///         names is a menu wall (OpenTESArena's MapGeneration reading, Assumed). A flat's low byte indexes the level's
///         <c>@FLATS</c> list (read from ACD.EXE 2026-10-09). <see cref="Flats" /> lists every type-8 voxel; the 3D scene
///         classifies them further by the game's rules (<see cref="ArenaFlatRules.Declarations" />: entities, entity-hook
///         words and FLOR flats), which this 2D scan does not apply.
///     </para>
///     <para>
///         Order: row by row from the north edge, each row from column 0 (the east edge), the plane's own order. A level
///         without an .INF has no transition or menu slot, so only its doors are listed.
///     </para>
/// </remarks>
internal static class ArenaLevelMarkers
{
    /// <summary>The doors, level transitions and menu walls of a level, row by row.</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="textures">The level's voxel-texture index, or null when its .INF is unavailable.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The markers, in plane order.</returns>
    public static List<ArenaVoxelMarker> Transitions(ArenaLevelPlanes planes, ArenaInfVoxelTextures? textures,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(planes);
        var markers = new List<ArenaVoxelMarker>();
        for (var row = 0; row < planes.Depth; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < planes.Width; column++)
            {
                var voxel = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                var kind = ArenaSceneAssembler.Classify(voxel);
                if (kind == ArenaVoxelKind.Door)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.Door, column, row, voxel,
                        (voxel & 0x003F) - 1, -1));
                    continue;
                }

                if (kind != ArenaVoxelKind.Wall || textures is null)
                {
                    continue;
                }

                var textureId = ((voxel & 0x7F00) >> 8) - 1;
                if (textures.LevelUpIndex == textureId)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.LevelUp, column, row, voxel, textureId, -1));
                }
                else if (textures.LevelDownIndex == textureId)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.LevelDown, column, row, voxel, textureId,
                        -1));
                }
                else if (MenuId(textures, textureId) is { } menu)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.Menu, column, row, voxel, textureId, menu));
                }
            }
        }

        return markers;
    }

    /// <summary>The flats of a level, row by row, each with the <c>@FLATS</c> index its low byte names.</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The flats, in plane order.</returns>
    public static List<ArenaVoxelMarker> Flats(ArenaLevelPlanes planes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(planes);
        var markers = new List<ArenaVoxelMarker>();
        for (var row = 0; row < planes.Depth; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < planes.Width; column++)
            {
                var voxel = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                if (ArenaSceneAssembler.Classify(voxel) == ArenaVoxelKind.Flat)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.Flat, column, row, voxel, -1,
                        voxel & 0x00FF));
                }
            }
        }

        return markers;
    }

    /// <summary>The <c>*MENU</c> id whose slot is <paramref name="textureId" />, or null.</summary>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <param name="textureId">A wall's texture id.</param>
    /// <returns>The first matching id, or null.</returns>
    public static int? MenuId(ArenaInfVoxelTextures textures, int textureId)
    {
        ArgumentNullException.ThrowIfNull(textures);
        for (var id = 0; id < ArenaInfVoxelTextures.DirectiveTableSize; id++)
        {
            if (textures.Menu(id) == textureId)
            {
                return id;
            }
        }

        return null;
    }
}
