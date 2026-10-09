using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The chasm presentation rules (<see cref="ArenaChasmSurfaces" />), pinned from the chasm RE's numbers
///     (<c>TestOutput/arena-chasm-re-20261009</c> and its verifier): the water line 100 R0 / 64 - 2 below the floor, R0 the
///     first texel row holding palette index 0 (WCAS 19 -> 27.6875, the lava family 22 -> 32.375, RIVER 7 -> 8.9375, none
///     -> 98), read from a raw wall's or a .SET tile's stored bytes; a city's walls at full depth (ACD.EXE leaves BA7F at 0
///     there, so index 0 draws); water in every exterior (0000:A483).
/// </summary>
public sealed class ArenaChasmSurfacesTests
{
    /// <summary>
    ///     The water line is the first row holding ANY index-0 texel, clamped to 0..98. Each fixture also zeroes every row
    ///     from R0 + 3 on, so the near miss, the first ALL-index-0 row, scores differently on every row it can see (R0 19
    ///     would read 32.375, R0 7 would read 13.625).
    /// </summary>
    [Theory]
    [InlineData(19, 27.6875f)]
    [InlineData(22, 32.375f)]
    [InlineData(7, 8.9375f)]
    [InlineData(64, 98f)]
    [InlineData(1, 0f)]
    [InlineData(0, 0f)]
    public void WaterLineDepth_IsTheFirstRowHoldingIndexZero(int firstZeroRow, float expected)
    {
        Assert.Equal(expected, ArenaChasmSurfaces.WaterLineDepth(Band(firstZeroRow), 64, 64));
    }

    /// <summary>Indices that do not cover the stated size are refused, not read past.</summary>
    [Fact]
    public void WaterLineDepth_RefusesIndicesShorterThanTheTexture()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaChasmSurfaces.WaterLineDepth(new byte[4095], 64, 64));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaChasmSurfaces.WaterLineDepth(new byte[1], 0, 64));
    }

    /// <summary>
    ///     A raw 64 x 64 wall and each tile of a .SET are read as stored (tile t at byte 4,096 t); a tile past the set, a
    ///     raw wall's tile 1 and a headered image (which would need its decoder; no retail chasm wall is one) read nothing.
    /// </summary>
    [Fact]
    public void WaterLineDepth_ReadsARawWallAndASetTileAsStored_AndNothingElse()
    {
        var wall = Band(19);
        var wallLayout = ArenaImgDecoder.ReadLayout(wall, "WET.IMG");
        Assert.Equal(27.6875f, ArenaChasmSurfaces.WaterLineDepth(wall, wallLayout, 0));
        Assert.Null(ArenaChasmSurfaces.WaterLineDepth(wall, wallLayout, 1));

        var set = new byte[3 * 4096];
        Band(64).CopyTo(set, 0);
        Band(7).CopyTo(set, 4096);
        Band(22).CopyTo(set, 8192);
        var setLayout = ArenaImgDecoder.ReadLayout(set, "WET.SET");
        Assert.Equal(98f, ArenaChasmSurfaces.WaterLineDepth(set, setLayout, 0));
        Assert.Equal(8.9375f, ArenaChasmSurfaces.WaterLineDepth(set, setLayout, 1));
        Assert.Equal(32.375f, ArenaChasmSurfaces.WaterLineDepth(set, setLayout, 2));
        Assert.Null(ArenaChasmSurfaces.WaterLineDepth(set, setLayout, 3));

        var headered = ArenaSceneTestData.FlatImg(64, 64, 3);
        Assert.Null(ArenaChasmSurfaces.WaterLineDepth(headered, ArenaImgDecoder.ReadLayout(headered, "HEAD.IMG"), 0));
    }

    /// <summary>
    ///     A dry pit's walls run 98 deep everywhere and every chasm's walls do in a city; elsewhere a wet or lava chasm's
    ///     walls end at its own water line.
    /// </summary>
    [Theory]
    [InlineData(0xC, ArenaMapKind.Interior, 98f)]
    [InlineData(0xD, ArenaMapKind.Interior, 27.6875f)]
    [InlineData(0xE, ArenaMapKind.Interior, 32.375f)]
    [InlineData(0xD, ArenaMapKind.Wilderness, 27.6875f)]
    [InlineData(0xE, ArenaMapKind.Wilderness, 32.375f)]
    [InlineData(0xC, ArenaMapKind.City, 98f)]
    [InlineData(0xD, ArenaMapKind.City, 98f)]
    [InlineData(0xE, ArenaMapKind.City, 98f)]
    internal void SurfaceDepth_FollowsTheWorldKind(int chasmId, ArenaMapKind kind, float expected)
    {
        Assert.Equal(expected, ArenaChasmSurfaces.SurfaceDepth(chasmId, kind, new ArenaChasmWaterLines(27.6875f, 32.375f)));
    }

    /// <summary>A dry pit closes with the dry fill; water draws water everywhere; lava draws lava only in an interior.</summary>
    [Theory]
    [InlineData(0xC, ArenaMapKind.Interior, ArenaChasmSurfaces.DryBottomRecord)]
    [InlineData(0xD, ArenaMapKind.Interior, ArenaChasmSurfaces.WaterRecord)]
    [InlineData(0xE, ArenaMapKind.Interior, ArenaChasmSurfaces.LavaRecord)]
    [InlineData(0xD, ArenaMapKind.City, ArenaChasmSurfaces.WaterRecord)]
    [InlineData(0xE, ArenaMapKind.City, ArenaChasmSurfaces.WaterRecord)]
    [InlineData(0xE, ArenaMapKind.Wilderness, ArenaChasmSurfaces.WaterRecord)]
    internal void SurfaceRecord_DrawsWaterInEveryExterior(int chasmId, ArenaMapKind kind, int expected)
    {
        Assert.Equal(expected, ArenaChasmSurfaces.SurfaceRecord(chasmId, kind));
    }

    /// <summary>
    ///     The surfaces keep rows 36 to 72 of frame 0, inside the rows 0 to 72 the game ever shows; their texel coordinates
    ///     span that 320 x 37 crop, every other record's a 64 x 64 texture; only the three surface records are surfaces.
    /// </summary>
    [Fact]
    public void Surfaces_KeepRows36To72_AndOnlyTheirRecordsAreSurfaces()
    {
        Assert.Equal(36 * 320, ArenaChasmSurfaces.CropOffset);
        Assert.Equal(37 * 320, ArenaChasmSurfaces.CropLength);
        Assert.Equal(73 * 320, ArenaChasmSurfaces.CropOffset + ArenaChasmSurfaces.CropLength);
        Assert.Equal((320, 37), ArenaChasmSurfaces.TexelSize(ArenaChasmSurfaces.WaterRecord));
        Assert.Equal((320, 37), ArenaChasmSurfaces.TexelSize(ArenaChasmSurfaces.LavaRecord));
        Assert.Equal((64, 64), ArenaChasmSurfaces.TexelSize(ArenaChasmSurfaces.DryBottomRecord));
        Assert.Equal((64, 64), ArenaChasmSurfaces.TexelSize(3));
        Assert.Equal("WATERANI.RCI", ArenaChasmSurfaces.SurfaceFile(ArenaChasmSurfaces.WaterRecord));
        Assert.Equal("LAVAANI.RCI", ArenaChasmSurfaces.SurfaceFile(ArenaChasmSurfaces.LavaRecord));
        Assert.Null(ArenaChasmSurfaces.SurfaceFile(ArenaChasmSurfaces.DryBottomRecord));
        Assert.True(ArenaChasmSurfaces.IsSurfaceRecord(ArenaChasmSurfaces.DryBottomRecord));
        Assert.False(ArenaChasmSurfaces.IsSurfaceRecord(ArenaSceneAssembler.MissingTextureRecord));
        Assert.False(ArenaChasmSurfaces.IsSurfaceRecord(0));
    }

    /// <summary>
    ///     A 64 x 64 texture of index 9 with one index-0 texel at (5, R0) and every row from R0 + 3 on all index 0, so the
    ///     first row holding any index 0 and the first all-index-0 row differ. R0 of 64 holds no index 0.
    /// </summary>
    internal static byte[] Band(int firstZeroRow)
    {
        var bytes = new byte[64 * 64];
        Array.Fill(bytes, (byte)9);
        if (firstZeroRow < 64)
        {
            bytes[firstZeroRow * 64 + 5] = 0;
        }

        for (var y = firstZeroRow + 3; y < 64; y++)
        {
            bytes.AsSpan(y * 64, 64).Clear();
        }

        return bytes;
    }
}
