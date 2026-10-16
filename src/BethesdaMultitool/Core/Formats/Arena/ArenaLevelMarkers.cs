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
///     The texture slot the rule read: <c>(voxel &amp; 0x3F) - 1</c> for a door, and for a level transition or a menu wall
///     the 0-based slot of its 1-based wall id, likewise <c>(voxel &amp; 0x3F) - 1</c>; -1 for a flat.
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
///         (high byte equal to low byte) is matched by its wall id, the word's low six bits (<c>voxel &amp; 0x3F</c>), against
///         the .INF's 1-based ids (the slot plus 1; <see cref="ArenaAutomapIds" />): the <c>*LEVELDOWN</c> id makes a level
///         transition down, else the <c>*LEVELUP</c> id one up, else one of the <c>*MENU</c> ids a menu wall. That is the
///         order and the id ACD.EXE's automap colors a wall by (0000:3825, read and emulated 2026-10-14,
///         <see cref="ArenaAutomapColors.WallColor" />), and the id the 3D view's texture lookup wraps at 64. Until 2026-10-15
///         the id was the high byte &amp; 0x7F minus 1 (OpenTESArena's MapGeneration reading), which agrees on every retail
///         wall but the 66 of BLANK.MIF level 0 whose low byte is 0x40 or more: 18 of them are menu walls the old rule
///         missed. ⚠ Open: how the game ACTS on a menu wall whose low byte is 0x40 or more (its interaction rule) was not
///         read; the map marks it as the automap draws it. A flat's low byte indexes the level's <c>@FLATS</c> list (read
///         from ACD.EXE 2026-10-09). <see cref="Flats" /> lists every type-8 voxel; the 3D scene classifies them further by
///         the game's rules (<see cref="ArenaFlatRules.Declarations" />: entities, entity-hook words and FLOR flats), which
///         this 2D scan does not apply.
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

                // The 1-based wall id (voxel & 0x3F) is slot + 1, so its slot is the id minus 1 (0000:3825).
                var textureId = (voxel & ArenaAutomapColors.IdMask) - 1;
                if (textures.LevelDownIndex == textureId)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.LevelDown, column, row, voxel, textureId,
                        -1));
                }
                else if (textures.LevelUpIndex == textureId)
                {
                    markers.Add(new ArenaVoxelMarker(ArenaVoxelMarkerKind.LevelUp, column, row, voxel, textureId, -1));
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
