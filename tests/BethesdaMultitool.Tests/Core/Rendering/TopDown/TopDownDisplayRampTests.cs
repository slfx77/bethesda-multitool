using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The display ramp of a finished top-view picture (<see cref="TopDownDisplayRamp" />; for the Xbox Brotherhood of
///     Steel rule <c>bmt.bos.level.xbox-display-gamma/1</c>): RGB through one 256-entry table after the picture is composed
///     and reduced, exactly once, alpha untouched. The table is the Xbox's at the default Brightness, which
///     <see cref="BosXboxDisplayGamma" />'s own tests pin byte for byte; the entries these cases read are written out here
///     from BOS-XBOX-LIGHT tools/m01_gamma_ramp.out.txt: 128 shows as 95, 64 as 35, 95 as 62, 0 and 255 as themselves.
///     Each case carries the near miss it rules out.
/// </summary>
public sealed class TopDownDisplayRampTests
{
    private const string RuleId = "bmt.test.display-ramp/1";

    private static readonly byte[] Shown128 = [95, 95, 95, 255];

    private static readonly byte[] Stored128 = [128, 128, 128, 255];

    /// <summary>
    ///     ⚑ Premultiplied pixels: an opaque (128, 64, 255) shows (95, 35, 255); a half-covered gray (64, 64, 64, 128),
    ///     whose shown color is 128, shows 95 and is premultiplied again: round(95 x 128 / 255) = 48; a transparent pixel
    ///     stays transparent black; alpha never changes.
    ///     ⛔ Near miss: ramping the premultiplied byte itself gives the half-covered pixel 35, not 48.
    /// </summary>
    [Fact]
    public void ApplyPremultiplied_RampsTheShownColor()
    {
        var ramp = new TopDownDisplayRamp(BosXboxDisplayGamma.Default, RuleId);
        byte[] pixels = [128, 64, 255, 255, 64, 64, 64, 128, 0, 0, 0, 0];

        ramp.ApplyPremultiplied(pixels);

        byte[] expected = [95, 35, 255, 255, 48, 48, 48, 128, 0, 0, 0, 0];
        Assert.Equal(expected, pixels);
        Assert.Equal(RuleId, ramp.RuleId);

        // ⛔ Near miss: the premultiplied byte through the table.
        Assert.Equal(35, ramp[64]);
        Assert.NotEqual(ramp[64], pixels[4]);
    }

    /// <summary>
    ///     ⚑ Straight pixels (the export's rows): RGB through the table, alpha as it was: (128, 64, 95, 77) shows (95, 35,
    ///     62, 77). ⛔ Near miss: a table that also took alpha would write 77 as 45.
    /// </summary>
    [Fact]
    public void ApplyStraight_RampsRgbAndKeepsAlpha()
    {
        var ramp = new TopDownDisplayRamp(BosXboxDisplayGamma.Default, RuleId);
        byte[] pixels = [128, 64, 95, 77];

        ramp.ApplyStraight(pixels);

        byte[] expected = [95, 35, 62, 77];
        Assert.Equal(expected, pixels);

        // ⛔ Near miss: alpha through the table.
        Assert.Equal(45, ramp[77]);
    }

    /// <summary>
    ///     The ramp holds exactly 256 entries and names its rule, and takes whole pixels only. ⛔ Near misses: a 255-entry
    ///     table, a blank rule, and a span that ends inside a pixel are refused rather than read past or half applied.
    /// </summary>
    [Fact]
    public void Ramp_RefusesAShortTableABlankRuleAndPartialPixels()
    {
        var table = BosXboxDisplayGamma.Default.ToArray();

        Assert.Throws<ArgumentException>(() => new TopDownDisplayRamp(table.AsSpan(0, 255), RuleId));
        Assert.Throws<ArgumentException>(() => new TopDownDisplayRamp(table, " "));
        var ramp = new TopDownDisplayRamp(table, RuleId);
        Assert.Throws<ArgumentException>(() => ramp.ApplyStraight(new byte[6]));
        Assert.Throws<ArgumentException>(() => ramp.ApplyPremultiplied(new byte[5]));
    }

    /// <summary>
    ///     ⚑ A surface tile source with a ramp passes every finished tile through it AFTER the render and its reduction: a
    ///     black and white 2 x 2 checker at one pixel a unit reduces to 128 at level 1, which shows as 95; level 0's black
    ///     and white stay 0 and 255. Without a ramp the level-1 pixel stays 128. A height source takes no ramp.
    ///     ⛔ Near misses: a ramp before the reduction gives 128 at level 1 (0 and 255 are fixed points), and a ramp applied
    ///     twice gives 62.
    /// </summary>
    [Fact]
    public async Task TileSource_RampsTheFinishedTileOnce()
    {
        var token = TestContext.Current.CancellationToken;
        var set = Checker();
        var ramp = new TopDownDisplayRamp(BosXboxDisplayGamma.Default, RuleId);
        using var ramped = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set), display: ramp);
        using var plain = new TopDownTileSource(set.Ladder, _ => Task.FromResult(set));

        var coarse = await ramped.LoadTileAsync(new MapTileKey(1, 0, 0), token);
        var fine = await ramped.LoadTileAsync(new MapTileKey(0, 0, 0), token);
        var stored = await plain.LoadTileAsync(new MapTileKey(1, 0, 0), token);

        Assert.NotNull(coarse);
        Assert.NotNull(fine);
        Assert.NotNull(stored);
        Assert.Same(ramp, ramped.Display);
        Assert.Null(plain.Display);
        Assert.Equal(Shown128, coarse.Image.Pixels.ToArray()[..4]);
        Assert.Equal((0, 0, 0, 255), Pixel(fine, 0, 0));
        Assert.Equal((255, 255, 255, 255), Pixel(fine, 1, 0));
        Assert.Equal(Stored128, stored.Image.Pixels.ToArray()[..4]);
        Assert.Throws<ArgumentException>(() => new TopDownTileSource(set.Ladder, _ => Task.FromResult(set),
            paint: TopDownPaint.Height, ramp: static surfaces => TopDownHeightRamp.Of(surfaces), display: ramp));

        // ⛔ Near miss: the ramp applied twice.
        Assert.Equal(62, ramp[ramp[128]]);
    }

    /// <summary>A black and white 2 x 2 checker over (0, 0) to (2, 2) at one pixel a unit, two levels, a 4-unit extent.</summary>
    private static TopDownSurfaceSet Checker()
    {
        var scene = new TopDownTestScene();
        var board = scene.AddImage(2, 2,
            static (x, y) => (x + y) % 2 == 0 ? ((byte)0, (byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)255, (byte)255));
        scene.AddQuad((0, 0, 2, 2), 0, scene.AddTextured("checker", board));
        return scene.Set(TopDownTestScene.Options(1, 2, 4));
    }

    private static (int R, int G, int B, int A) Pixel(MapRaster raster, int x, int y)
    {
        var (r, g, b, a) = TopDownTestScene.Pixel(raster.Image.Pixels.ToArray(), raster.Image.Width, x, y);
        return (r, g, b, a);
    }
}
