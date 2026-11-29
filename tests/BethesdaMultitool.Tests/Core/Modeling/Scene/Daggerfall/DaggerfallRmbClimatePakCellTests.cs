using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     DF-DEMO-DETECT S6: FALL.EXE's CLIMATE.PAK cell (<see cref="DaggerfallRmbClimate.PakCell" />) is taken in the
///     overlay's own size: column (X &gt;&gt; 15) + 1 and row H - 1 - (Z &gt;&gt; 15), clamped to the overlay with the
///     row kept off row 0.
/// </summary>
public sealed class DaggerfallRmbClimatePakCellTests
{
    /// <summary>An engine X whose map column is 6 (X &gt;&gt; 15 = 6, the 1996 demos' Warborne).</summary>
    private const int ColumnSixX = 210944;

    /// <summary>An engine Z whose Z &gt;&gt; 15 is 21 (Warborne's header Z).</summary>
    private const int RowTwentyOneZ = 700417;

    /// <summary>
    ///     On the 1996 demos' 29 x 25 overlay Warborne's header (X &gt;&gt; 15 = 6, Z &gt;&gt; 15 = 21) reads column
    ///     7, row 3, its own map pixel (6, 3) one stored column east, and the climate stored there; on retail's
    ///     1,001 x 500 the same position reads row 478, as before (the literal row 499 - 21). Near miss: the retail
    ///     rule's row 478 on the demo overlay, outside its 25 rows.
    /// </summary>
    [Fact]
    public void PakCell_IsTakenInTheOverlaysOwnSize()
    {
        var demo = DaggerfallPakFile.Parse(DaggerfallDeclaredWorldFixture.Pak(29, 25, 223, (7, 3, 231)),
            "CLIMATE.PAK");
        var retail = DaggerfallPakFile.Parse(DaggerfallWorldTestData.Pak(223), "CLIMATE.PAK");

        Assert.Equal((7, 3), DaggerfallRmbClimate.PakCell(demo, ColumnSixX, RowTwentyOneZ));
        Assert.True(DaggerfallRmbClimate.TryFromPak(demo, ColumnSixX, RowTwentyOneZ, DaggerfallRmbGroundVariant.Dry,
            out var climate, out var value));
        Assert.Equal(231, value);
        Assert.Equal(231, climate.Climate);
        Assert.Equal((7, 478), DaggerfallRmbClimate.PakCell(retail, ColumnSixX, RowTwentyOneZ));
    }

    /// <summary>
    ///     The clamps keep their retail meaning at any size: a column past the east edge reads the last stored column,
    ///     a row north of the overlay reads row 1 (never row 0), a row south of it the last row. Retail's 1,001 x 500
    ///     keeps column 1,000 and rows 1 and 499.
    /// </summary>
    [Fact]
    public void PakCell_ClampsToTheOverlay()
    {
        var demo = DaggerfallPakFile.Parse(DaggerfallDeclaredWorldFixture.Pak(29, 25, 223), "CLIMATE.PAK");
        var retail = DaggerfallPakFile.Parse(DaggerfallWorldTestData.Pak(223), "CLIMATE.PAK");

        Assert.Equal((28, 1), DaggerfallRmbClimate.PakCell(demo, 100 << 15, 40 << 15));
        Assert.Equal((0, 24), DaggerfallRmbClimate.PakCell(demo, -(2 << 15), -(1 << 15)));
        Assert.Equal((1000, 1), DaggerfallRmbClimate.PakCell(retail, 5000 << 15, 600 << 15));
        Assert.Equal((0, 499), DaggerfallRmbClimate.PakCell(retail, -(2 << 15), -(1 << 15)));
    }
}
