using BethesdaMultitool.Core.Rendering.TopDown;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The looks a top view's height paint colors its 8-bit ramp code with (<see cref="TopDownHeightLook" />; owner note of
///     2026-10-28: the presets of the later 3D games, Gray the default, from a dropdown). Each case carries the near miss it
///     rules out.
/// </summary>
public sealed class TopDownHeightLookTests
{
    /// <summary>
    ///     ⚑ The looks in the dropdown's and the CLI's order, Gray first, and Gray is the code itself on every code (the
    ///     World tab's White: 255 / 255f is exactly 1). ⛔ Near misses: Amber or Green first (the World tab's per-game
    ///     defaults); gray drawn through a tint that moves any byte.
    /// </summary>
    [Fact]
    public void All_IsGrayFirst_AndGrayIsIdentity()
    {
        Assert.Equal(["gray", "amber", "green", "blue", "red", "colorful"],
            TopDownHeightLook.All.Select(static look => look.Id));
        Assert.Same(TopDownHeightLook.Gray, TopDownHeightLook.All[0]);
        Assert.Same(HeightmapColorScheme.White, TopDownHeightLook.Gray.Scheme);
        Assert.Same(HeightmapColorScheme.HudAlt, TopDownHeightLook.Red.Scheme);
        for (var code = 0; code < 256; code++)
        {
            var value = (byte)code;
            Assert.Equal((value, value, value), TopDownHeightLook.Gray.Color(value));
        }

        Assert.Equal(
            ["ClassicMapHeightColors_Gray", "ClassicMapHeightColors_Amber", "ClassicMapHeightColors_Green",
                "ClassicMapHeightColors_Blue", "ClassicMapHeightColors_Red", "ClassicMapHeightColors_Colorful"],
            TopDownHeightLook.All.Select(static look => look.ResourceKey));
    }

    /// <summary>
    ///     ⚑ Every look's color of every code, and the World tab's heightmap pixel of that gray
    ///     (<c>HeightmapRenderer.ApplyTintAndWater</c> over one pixel, no water), equal the World tab's expressions from
    ///     before the shade table, written out here without <see cref="HeightmapColorScheme.Shade" />: per channel
    ///     (byte)(code x (tint / 255f)), truncated, or <c>HeightmapColorRenderer.HeightToColor(code / 255f)</c> for
    ///     Colorful. So a change to <c>Shade</c> fails here even though both the look and the World tab read it. Literal
    ///     pins, one or more a look: Amber 64 = (64, 45, 16) ((byte)(64 x 182 / 255f) = 45, (byte)(64 x 66 / 255f) = 16);
    ///     Green 245 = (24, 245, 122) (24.98 and 122.98 truncated); Blue 200 = (78, 141, 200); Red 200 = (200, 52, 32);
    ///     Colorful 0 = (6, 44, 121) (hue 220, saturation 0.9, lightness 0.25) and 255 = (242, 241, 242) (hue 320,
    ///     saturation 0.05, lightness 0.95). The six looks differ at code 200. ⛔ Near misses: rounding instead of
    ///     truncation (Amber blue 17, Green (25, 245, 123)); Colorful over code / 256f (255 gives red 240); another preset's
    ///     colors (Blue and Red swapped).
    /// </summary>
    [Fact]
    public void Color_IsTheWorldTabsShade()
    {
        foreach (var look in TopDownHeightLook.All)
        {
            var scheme = look.Scheme;
            for (var code = 0; code < 256; code++)
            {
                var gray = (byte)code;
                var expected = scheme.Mode == HeightmapRenderMode.Colorful
                    ? BethesdaMultitool.Core.Formats.Esm.Export.Heightmap.HeightmapColorRenderer.HeightToColor(gray / 255f)
                    : ((byte)(gray * (scheme.R / 255f)), (byte)(gray * (scheme.G / 255f)),
                        (byte)(gray * (scheme.B / 255f)));
                Assert.Equal(expected, look.Color(gray));

                var rgba = HeightmapRenderer.ApplyTintAndWater([gray], [0], 1, 1, scheme, false);
                Assert.Equal(expected, (rgba[0], rgba[1], rgba[2]));
            }
        }

        Assert.Equal(((byte)64, (byte)45, (byte)16), TopDownHeightLook.Amber.Color(64));
        Assert.NotEqual(((byte)64, (byte)45, (byte)17), TopDownHeightLook.Amber.Color(64));
        Assert.Equal(((byte)24, (byte)245, (byte)122), TopDownHeightLook.Green.Color(245));
        Assert.Equal(((byte)78, (byte)141, (byte)200), TopDownHeightLook.Blue.Color(200));
        Assert.Equal(((byte)200, (byte)52, (byte)32), TopDownHeightLook.Red.Color(200));
        Assert.Equal(((byte)6, (byte)44, (byte)121), TopDownHeightLook.Colorful.Color(0));
        Assert.Equal(((byte)242, (byte)241, (byte)242), TopDownHeightLook.Colorful.Color(255));
        Assert.Equal(6, TopDownHeightLook.All.Select(static look => look.Color(200)).Distinct().Count());
    }

    /// <summary>
    ///     The table the World tab reads is <see cref="HeightmapColorScheme.Shade" /> at every stride, a new array per call,
    ///     and building it leaves the record's equality alone. ⛔ Near misses: a table cached in a field (a fresh preset no
    ///     longer equals the one whose table was built); an off-by-one stride.
    /// </summary>
    [Fact]
    public void ShadeTable_IsShade()
    {
        foreach (var scheme in HeightmapColorScheme.Presets)
        {
            var table = scheme.ShadeTable();
            Assert.Equal(768, table.Length);
            for (var code = 0; code < 256; code++)
            {
                Assert.Equal(scheme.Shade((byte)code), (table[3 * code], table[3 * code + 1], table[3 * code + 2]));
            }

            Assert.NotSame(table, scheme.ShadeTable());
        }

        Assert.Equal(new HeightmapColorScheme("Amber", 255, 182, 66), HeightmapColorScheme.Amber);
    }

    /// <summary>
    ///     A <c>--height-colors</c> value names a look exactly. ⛔ Near misses: a case-folded match (Amber); the World tab's
    ///     preset name White, which is gray here; an empty value.
    /// </summary>
    [Fact]
    public void FromId_IsExact()
    {
        Assert.Same(TopDownHeightLook.Amber, TopDownHeightLook.FromId("amber"));
        Assert.Same(TopDownHeightLook.Colorful, TopDownHeightLook.FromId("colorful"));
        Assert.Null(TopDownHeightLook.FromId("Amber"));
        Assert.Null(TopDownHeightLook.FromId("white"));
        Assert.Null(TopDownHeightLook.FromId(""));
    }

    /// <summary>The choice is offered for Brotherhood of Steel alone, whose height layer streams through a tile source.</summary>
    [Fact]
    public void IsOfferedFor_BrotherhoodOfSteelOnly()
    {
        Assert.True(TopDownHeightLook.IsOfferedFor(BethesdaMultitool.Core.Games.BethesdaGame.FalloutBrotherhoodOfSteel));
        Assert.False(TopDownHeightLook.IsOfferedFor(BethesdaMultitool.Core.Games.BethesdaGame.Redguard));
        Assert.False(TopDownHeightLook.IsOfferedFor(BethesdaMultitool.Core.Games.BethesdaGame.Daggerfall));
        Assert.False(TopDownHeightLook.IsOfferedFor(BethesdaMultitool.Core.Games.BethesdaGame.Shadowkey));
    }
}
