using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>The game lens's art map: where a side wall reads the flattened tile at full strength.</summary>
public sealed class TravelsGameLensArtMapTests
{
    /// <summary>
    ///     A Stormhold-shaped map: the right wall read left to right at sheet column = screen column - 36, the left wall
    ///     its mirror image about column 90, the point at (58, 41), the tile starting 86 columns from it, 0.5 log units
    ///     long, slopes -0.5 to 1.
    /// </summary>
    private static readonly ScenePaletteLightArtMap Map =
        new("digest", 88f, 78f, -36f, 1f, 58f, 41f, 1f, 86f, 0.5f, -0.5f, 1f, 90f, 176f, 156f);

    /// <summary>
    ///     The right edge's last pixel (x = 175.5) reads sheet column 139.5, 81.5 from the point: u = ln(86 / 81.5) / 0.5
    ///     = 0.107478; the point's row reads slope 0, so v = 0.5 / 1.5. Rules out the distance from the near end (u 0
    ///     at d = 0) and the slope range reversed (v 2/3).
    /// </summary>
    [Fact]
    public void RightEdge_ReadsTheTilesNearEnd()
    {
        var (u, v) = Map.Coordinate(175.5f, 41f, false)!.Value;

        Assert.Equal(Math.Log(86 / 81.5) / 0.5, u, 1e-5);
        Assert.Equal(1 / 3.0, v, 1e-6);
    }

    /// <summary>
    ///     The left wall is the right wall's mirror image about the mirror column, not the view's middle: x = 0.5 reads
    ///     what x = 179.5 would on the right (2 x 90 - 0.5), sheet column 143.5, 85.5 from the point, as the game's
    ///     left column 0 reads its piece 7 from column 143 down. Mirrored about 88 it would read 139.5 (u 0.107478).
    ///     Read unmirrored, x = 0.5 would lie left of the point (sheet column -35.5), which has no coordinate.
    /// </summary>
    [Fact]
    public void LeftEdge_ReadsTheMirrorImageAboutTheMirrorColumn()
    {
        var (u, _) = Map.Coordinate(0.5f, 60f, true)!.Value;

        Assert.Equal(Map.Coordinate(179.5f, 60f, false), Map.Coordinate(0.5f, 60f, true));
        Assert.Equal(Math.Log(86 / 85.5) / 0.5, u, 1e-5);
        Assert.Null(Map.Coordinate(0.5f, 60f, false));
    }

    /// <summary>
    ///     One log period nearer the point (d = 86 e^-0.5 = 52.161, sheet column 110.161, screen column 146.161) the
    ///     coordinate is one whole tile on; a row below the tile's slopes (155: slope 114 / 52.161 = 2.18555, so
    ///     (2.18555 + 0.5) / 1.5 = 1.79037) reads the tile again, v = 0.79037 (clamped it would be 1).
    /// </summary>
    [Fact]
    public void OnePeriodOn_IsOneTileOn_AndVRepeats()
    {
        var x = (float)(36 + 58 + 86 * Math.Exp(-0.5));
        var (u, v) = Map.Coordinate(x, 155f, false)!.Value;
        var slope = (114 / (86 * Math.Exp(-0.5)) + 0.5) / 1.5;

        Assert.Equal(1.0, u, 1e-4);
        Assert.Equal(slope - Math.Floor(slope), v, 1e-4);
    }
}
