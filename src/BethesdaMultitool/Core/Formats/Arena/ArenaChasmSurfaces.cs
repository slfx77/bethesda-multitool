using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     How Arena draws its chasms and how BMT presents them in a static 3D scene: the one place the rules are stated, used
///     by <see cref="ArenaSceneAssembler" /> and every path that textures its assembly.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ READ and EMULATED from ACD.EXE v1.07 (v1.06 and v1.04 instruction-identical), investigator and independent
///         verifier, 2026-10-09 (<c>TestOutput/arena-chasm-re-20261009/REPORT.md</c> and <c>-verify/VERDICT.md</c>). The game
///         draws NO water or lava surface. Every frame, before any geometry, 0000:DEA8 copies one 320 x 100 frame of
///         WATERANI.RCI or LAVAANI.RCI to the screen from the horizon row down (frame row 0 on the horizon, one row per
///         row, unlit in interiors), and the floor caster leaves chasm cells untouched (0000:D78C), so the animation shows
///         through the holes. A dry chasm shows a flat fill of palette index 0x70 there instead (0000:DF10). The .INF's
///         <c>*WETCHASM</c>, <c>*LAVACHASM</c> and <c>*DRYCHASM</c> textures (the file on the line after the directive) go
///         only on the pit walls: the faces of the non-chasm cells that border a chasm, facing into it, never between two
///         chasm cells, from 2 units above the floor to 98 below it whatever the world or <c>*CEILING</c> (0000:D0A1),
///         texture row 0 at the top; in interiors and the wilderness the column renderer skips palette index 0 on them, so
///         the background shows through. The retail wet and lava wall textures are an opaque rocky band over their top 19
///         to 25 rows with index 0 below (the "mostly black" image an opaque draw shows), so the visible water line is the
///         bottom of that band.
///     </para>
///     <para>
///         BMT's static scene (a stated approximation, recorded on the scene): the pit walls are drawn opaque from the floor
///         down to the water line, <see cref="WaterLineDepth(ReadOnlySpan{byte}, int, int)" /> (the first texel row holding
///         index 0; every texel above it
///         is opaque, so nothing behind a wall shows through), with texture v starting <see cref="WallTopAboveFloor" />
///         units above the floor as the game's does (<see cref="SurfaceDepth" />: a city's walls run their full depth,
///         since the game draws their index 0 there); a wet or lava cell gets one horizontal quad at that water line,
///         textured with frame 0 of the .RCI mapped in world space (one texel per native unit, mirrored repeat, rows
///         <see cref="CropFirstRow" /> to <see cref="CropFirstRow" /> + <see cref="CropRowCount" /> - 1, the least
///         foreshortened of the rows 0 to 72 the game ever shows), unlit, water in every exterior
///         (<see cref="SurfaceRecord" />); a dry cell's walls run to
///         <see cref="PitWallDepth" /> and a flat, unlit quad of <see cref="DryFillIndex" /> closes the pit there. The
///         game's own surface is screen space and animates five frames; neither is reproduced.
///     </para>
/// </remarks>
internal static class ArenaChasmSurfaces
{
    /// <summary>How far below the floor a pit wall reaches, in native units: 98 for every chasm, world and ceiling.</summary>
    public const float PitWallDepth = 98f;

    /// <summary>How far above the floor a pit wall's texture row 0 sits, in native units: the game's face starts at -2.</summary>
    public const float WallTopAboveFloor = 2f;

    /// <summary>The native units a pit wall's texture spans top to bottom: -2 to 98.</summary>
    public const float WallTextureSpan = 100f;

    /// <summary>The wet chasm's animated surface: five raw 320 x 100 frames.</summary>
    public const string WaterFileName = "WATERANI.RCI";

    /// <summary>The lava chasm's animated surface: five raw 320 x 100 frames.</summary>
    public const string LavaFileName = "LAVAANI.RCI";

    /// <summary>A surface frame's width in pixels.</summary>
    public const int FrameWidth = 320;

    /// <summary>A surface frame's height in pixels.</summary>
    public const int FrameHeight = 100;

    /// <summary>The frames a surface file holds.</summary>
    public const int FrameCount = 5;

    /// <summary>The first frame row the scene's surface texture keeps (the game shows rows 0 to 72 only).</summary>
    public const int CropFirstRow = 36;

    /// <summary>The frame rows the scene's surface texture keeps: 36 to 72.</summary>
    public const int CropRowCount = 37;

    /// <summary>The palette index of the dry chasm's flat fill (PAL.COL 0x70 = 15, 15, 27).</summary>
    public const byte DryFillIndex = 0x70;

    /// <summary>The assembly record of a wet chasm's surface quads.</summary>
    public const int WaterRecord = 0x7FFE;

    /// <summary>The assembly record of a lava chasm's surface quads.</summary>
    public const int LavaRecord = 0x7FFD;

    /// <summary>The assembly record of a dry chasm's bottom quads.</summary>
    public const int DryBottomRecord = 0x7FFC;

    /// <summary>The rule id the scene records for this presentation.</summary>
    public const string RuleId = "bmt.arena.chasm.surfaces/1";

    /// <summary>
    ///     How far below the floor a chasm cell's walls end and its surface lies, in native units: <see cref="PitWallDepth" />
    ///     for a dry pit, and for every chasm in a city, whose pit walls draw palette index 0 opaque (ACD.EXE leaves
    ///     DGROUP:BA7F at 0 there, 0000:D0D9..D0E9, so the water shows only below their bottom edge); elsewhere the water
    ///     line of the chasm's wall texture.
    /// </summary>
    /// <param name="chasmId">The FLOR texture id: <see cref="ArenaSceneAssembler.DryChasmId" />, wet or lava.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="waterLines">The level's water lines.</param>
    /// <returns>The depth.</returns>
    public static float SurfaceDepth(int chasmId, ArenaMapKind kind, ArenaChasmWaterLines waterLines)
    {
        ArgumentNullException.ThrowIfNull(waterLines);
        if (chasmId == ArenaSceneAssembler.DryChasmId || kind == ArenaMapKind.City)
        {
            return PitWallDepth;
        }

        return chasmId == ArenaSceneAssembler.WetChasmId ? waterLines.Water : waterLines.Lava;
    }

    /// <summary>
    ///     The surface record a chasm cell draws: <see cref="DryBottomRecord" /> for a dry pit (0x0C) in every world,
    ///     <see cref="WaterRecord" /> for a wet chasm (0x0D) anywhere and for a lava chasm (0x0E) outside an interior
    ///     (0000:A483 picks the water in every exterior), else <see cref="LavaRecord" /> (a lava chasm in an interior).
    /// </summary>
    /// <param name="chasmId">The FLOR texture id.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>The record.</returns>
    public static int SurfaceRecord(int chasmId, ArenaMapKind kind)
    {
        if (chasmId == ArenaSceneAssembler.DryChasmId)
        {
            return DryBottomRecord;
        }

        return chasmId == ArenaSceneAssembler.WetChasmId || kind != ArenaMapKind.Interior ? WaterRecord : LavaRecord;
    }

    /// <summary>Whether an assembly record is one of the chasm surfaces rather than an .INF slot.</summary>
    /// <param name="record">The record.</param>
    /// <returns>True for <see cref="WaterRecord" />, <see cref="LavaRecord" /> and <see cref="DryBottomRecord" />.</returns>
    public static bool IsSurfaceRecord(int record)
    {
        return record is WaterRecord or LavaRecord or DryBottomRecord;
    }

    /// <summary>The surface file a record draws, or null for the dry bottom and every other record.</summary>
    /// <param name="record">The assembly record.</param>
    /// <returns>The file name.</returns>
    public static string? SurfaceFile(int record)
    {
        return record switch
        {
            WaterRecord => WaterFileName,
            LavaRecord => LavaFileName,
            _ => null
        };
    }

    /// <summary>The texels one unit of a record's texture coordinates spans: the cropped frame for a surface, else 64.</summary>
    /// <param name="record">The assembly record.</param>
    /// <returns>The width and height its texel coordinates are divided by.</returns>
    public static (int Width, int Height) TexelSize(int record)
    {
        return record is WaterRecord or LavaRecord
            ? (FrameWidth, CropRowCount)
            : (ArenaSceneAssembler.TextureSize, ArenaSceneAssembler.TextureSize);
    }

    /// <summary>The byte offset of the kept rows of frame 0 in a surface file.</summary>
    public static int CropOffset => CropFirstRow * FrameWidth;

    /// <summary>The byte length of the kept rows.</summary>
    public static int CropLength => CropRowCount * FrameWidth;

    /// <summary>
    ///     The water line of a pit wall texture: how far below the floor its opaque band ends, in native units,
    ///     <see cref="WallTextureSpan" /> x R0 / height - <see cref="WallTopAboveFloor" />, R0 being the first texel row that
    ///     holds palette index 0 (the height when none does, which gives <see cref="PitWallDepth" />), clamped to 0 to
    ///     <see cref="PitWallDepth" />. Retail: the WCAS family 27.6875 (R0 19), the lava family 32.375 (22), RIVER 8.9375
    ///     (7), SEAWALL and PIT 98.
    /// </summary>
    /// <param name="indices">The texture's palette indices, row-major, row 0 at the top.</param>
    /// <param name="width">The texture's width.</param>
    /// <param name="height">The texture's height.</param>
    /// <returns>The depth.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or the indices do not cover them.</exception>
    public static float WaterLineDepth(ReadOnlySpan<byte> indices, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (indices.Length < (long)width * height)
            throw new ArgumentOutOfRangeException(nameof(indices), string.Create(CultureInfo.InvariantCulture,
                $"{indices.Length} indices do not cover a {width} x {height} texture."));
        var row = height;
        for (var y = 0; y < height && row == height; y++)
        {
            if (indices.Slice(y * width, width).Contains((byte)0)) row = y;
        }

        var depth = WallTextureSpan * row / height - WallTopAboveFloor;
        return Math.Clamp(depth, 0f, PitWallDepth);
    }

    /// <summary>
    ///     The water line of a raw voxel texture straight from its file, without decoding pixels: a raw 64 x 64 wall or one
    ///     tile of a .SET holds its indices as stored. Null for any other form (a headered image would need its decoder; no
    ///     retail chasm wall is one).
    /// </summary>
    /// <param name="bytes">The texture file.</param>
    /// <param name="layout">Its layout (<see cref="ArenaImgDecoder.ReadLayout" />).</param>
    /// <param name="tile">The image index (a .SET tile), 0 for a raw wall.</param>
    /// <returns>The depth, or null.</returns>
    public static float? WaterLineDepth(ReadOnlySpan<byte> bytes, ArenaImgLayout layout, int tile)
    {
        if (layout.Width != ArenaSceneAssembler.TextureSize || layout.Height != ArenaSceneAssembler.TextureSize)
            return null;
        const int tileBytes = ArenaSceneAssembler.TextureSize * ArenaSceneAssembler.TextureSize;
        var start = layout.Form switch
        {
            ArenaImgForm.RawWall when tile == 0 => 0L,
            ArenaImgForm.SetTiles when tile >= 0 && tile < layout.ImageCount => (long)tile * tileBytes,
            _ => -1L
        };
        if (start < 0 || start + tileBytes > bytes.Length) return null;
        return WaterLineDepth(bytes.Slice((int)start, tileBytes), ArenaSceneAssembler.TextureSize,
            ArenaSceneAssembler.TextureSize);
    }
}

/// <summary>
///     The water lines one level's wet and lava chasms draw at, in native units below the floor
///     (<see cref="ArenaChasmSurfaces.WaterLineDepth(ReadOnlySpan{byte}, int, int)" />).
/// </summary>
/// <param name="Water">The wet chasm's water line.</param>
/// <param name="Lava">The lava chasm's.</param>
internal sealed record ArenaChasmWaterLines(float Water, float Lava)
{
    /// <summary>
    ///     Both at <see cref="ArenaChasmSurfaces.PitWallDepth" />: the walls run their full depth and the surface sits under
    ///     them, what a wall texture without an index-0 texel gives and what a level with no readable texture falls back to.
    /// </summary>
    public static ArenaChasmWaterLines FullDepth { get; } = new(ArenaChasmSurfaces.PitWallDepth, ArenaChasmSurfaces.PitWallDepth);
}
