using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The raw hex view's color table (HexViewPalette) keeps WCAG AA in every theme: every pair the view draws is
///     computed (text against its background at 4.5 to 1, a non-text mark at 3 to 1) for Dark and for Light, and for
///     High Contrast from sets of system colors. The colors the view had before fail the same checks, so each check
///     can fail. The region colors are FormatRegistry's own and the three gap colors, whatever they are on the day.
/// </summary>
public sealed class HexViewPaletteTests
{
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly ArgbColor White = Color("#FFFFFF");
    private static readonly ArgbColor Black = Color("#000000");
    private static readonly ArgbColor Header = Color("#708090");

    /// <summary>
    ///     Every pair of both themes: 12 of the view's own text and icons, and for each region its bytes, its swatch
    ///     (or the swatch's edge) and the viewport frame over its band, and for each region but the plain gap its
    ///     band against the track and against the well. The search field's edge is WinUI's stroke over the bar.
    /// </summary>
    [Fact]
    public void Every_text_and_mark_pair_of_both_themes_keeps_its_floor()
    {
        var regions = HexViewPalette.RegionBases().Count;
        Assert.Equal(Enum.GetValues<FileCategory>().Length + 3, regions);

        foreach (var theme in Themes)
        {
            var pairs = HexViewPalette.For(theme).Pairs();

            Assert.Equal(12 + (3 * regions) + (2 * (regions - 1)), pairs.Count);
            Assert.All(pairs, pair => Assert.True(pair.Kind is ContrastKind.Text or ContrastKind.NonText, pair.Name));
            Assert.Empty(Failures(theme.ToString(), pairs));
            Assert.Empty(Failures(theme.ToString(), HexViewPalette.SearchFieldEdgePairs(theme)));
        }
    }

    /// <summary>The ratios the stated text colors were set for, to two places.</summary>
    [Fact]
    public void The_stated_text_colors_have_the_ratios_they_were_set_for()
    {
        AssertRatio(11.25, ContrastTheme.Dark, "byte text");
        AssertRatio(5.65, ContrastTheme.Dark, "offset column");
        AssertRatio(4.58, ContrastTheme.Dark, "ASCII column");
        AssertRatio(4.55, ContrastTheme.Dark, "search result count");
        AssertRatio(4.58, ContrastTheme.Dark, "zoom labels");
        AssertRatio(9.54, ContrastTheme.Dark, "position line");

        AssertRatio(11.39, ContrastTheme.Light, "byte text");
        AssertRatio(5.02, ContrastTheme.Light, "offset column");
        AssertRatio(5.67, ContrastTheme.Light, "ASCII column");
        AssertRatio(4.69, ContrastTheme.Light, "search result count");
        AssertRatio(4.60, ContrastTheme.Light, "zoom labels");
        AssertRatio(10.31, ContrastTheme.Light, "position line");
    }

    /// <summary>
    ///     The colors the view had before fail: the dark ASCII gray (which the plain gap's bytes now share), the dark
    ///     zoom labels, the dark result count on the search bar, and the light zoom labels of App.xaml's unused key.
    /// </summary>
    [Fact]
    public void The_text_colors_the_view_had_before_fail()
    {
        var dark = HexViewPalette.Stated(ContrastTheme.Dark);
        var light = HexViewPalette.Stated(ContrastTheme.Light);

        var ascii = Failures(new HexViewPalette(dark with { AsciiText = Color("#808080") }));
        Assert.Equal(2, ascii.Count);
        Assert.Equal("ASCII column: #808080 on #1E1E1E = 4.22, needs 4.5", ascii[0]);
        Assert.Equal("Gap bytes: #808080 on #1E1E1E = 4.22, needs 4.5", ascii[1]);
        Assert.Equal("zoom labels: #666666 on #1E1E1E = 2.90, needs 4.5",
            Assert.Single(Failures(new HexViewPalette(dark with { TertiaryText = Color("#666666") }))));
        Assert.Equal("search result count: #888888 on #252526 = 4.32, needs 4.5",
            Assert.Single(Failures(new HexViewPalette(dark with { SecondaryText = Color("#888888") }))));
        Assert.Equal("zoom labels: #888888 on #F3F3F3 = 3.19, needs 4.5",
            Assert.Single(Failures(new HexViewPalette(light with { TertiaryText = Color("#888888") }))));
    }

    /// <summary>
    ///     The dark colors drawn on the light surfaces fail, which is why Light has its own: the dark byte color and
    ///     the dark offset blue.
    /// </summary>
    [Fact]
    public void The_dark_text_colors_fail_on_the_light_surface()
    {
        var light = HexViewPalette.Stated(ContrastTheme.Light);
        var dark = HexViewPalette.Stated(ContrastTheme.Dark);

        Assert.Equal("byte text: #D4D4D4 on #F3F3F3 = 1.34, needs 4.5",
            Assert.Single(Failures(new HexViewPalette(light with { ByteText = dark.ByteText }))));
        Assert.Equal("offset column: #569CD6 on #F3F3F3 = 2.66, needs 4.5",
            Assert.Single(Failures(new HexViewPalette(light with { OffsetText = dark.OffsetText }))));
    }

    /// <summary>
    ///     A region color drawn as it is (as the view did) fails where the palette's color for it passes: the header
    ///     gray as bytes on the dark surface (4.11) and on the light one (3.65), the plain gap's own dark gray as
    ///     bytes (1.30), a record signature's white on the light surface (1.11), and the header band on the gray the
    ///     minimap drew where no region was (2.15; the track is the gap color now, 3.16).
    /// </summary>
    [Fact]
    public void A_region_color_drawn_as_it_is_fails_where_the_palettes_color_passes()
    {
        var dark = HexViewPalette.Dark;
        var light = HexViewPalette.Light;

        Assert.Equal(4.11, WcagContrast.Ratio(Header, dark.Colors.Surface), 2);
        Assert.Equal(4.53, WcagContrast.Ratio(dark.RegionText(Header), dark.Colors.Surface), 2);
        Assert.Equal(3.65, WcagContrast.Ratio(Header, light.Colors.Surface), 2);
        Assert.Equal(4.50, WcagContrast.Ratio(light.RegionText(Header), light.Colors.Surface), 2);
        Assert.True(WcagContrast.Ratio(light.RegionText(Header), light.Colors.Surface) >= HexViewPalette.TextFloor);

        Assert.Equal(1.30, WcagContrast.Ratio(HexViewPalette.GapBase, dark.Colors.Surface), 2);
        Assert.Equal(4.58, WcagContrast.Ratio(dark.RegionText(HexViewPalette.GapBase), dark.Colors.Surface), 2);

        Assert.Equal(1.11, WcagContrast.Ratio(HexViewPalette.RecordSignatureBase, light.Colors.Surface), 2);
        Assert.Equal(Black, light.RegionText(HexViewPalette.RecordSignatureBase));
        Assert.Equal(Black, light.RegionMark(HexViewPalette.RecordSignatureBase));

        Assert.Equal(2.15, WcagContrast.Ratio(Header, Color("#4B4B4B")), 2);
        Assert.Equal(3.16, WcagContrast.Ratio(dark.RegionMark(Header), dark.Colors.Track), 2);
    }

    /// <summary>
    ///     Fit moves a color toward the ink only as far as the floor asks: not at all when it passes, to the first
    ///     step that passes otherwise (the step before fails), against every surface named, and to the ink itself
    ///     when no step passes.
    /// </summary>
    [Fact]
    public void Fit_moves_a_color_toward_the_ink_only_as_far_as_the_floor_asks()
    {
        var darkSurface = Color("#1E1E1E");
        var lightSurface = Color("#F3F3F3");

        Assert.Equal(Header, HexViewPalette.Fit(Header, White, 3.0, Color("#323232"), darkSurface, Color("#2D2D2D")));

        Assert.Equal(Color("#788796"), HexViewPalette.Fit(Header, White, 4.5, darkSurface));
        Assert.True(WcagContrast.Ratio(Color("#778696"), darkSurface) < 4.5);

        Assert.Equal(Color("#637180"), HexViewPalette.Fit(Header, Black, 4.5, lightSurface));
        Assert.True(WcagContrast.Ratio(Color("#647280"), lightSurface) < 4.5);

        // On the light surface alone the header gray already keeps 3 to 1; the well beside the strip asks for more.
        Assert.Equal(Header, HexViewPalette.Fit(Header, Black, 3.0, lightSurface));
        Assert.Equal(Color("#6F7E8E"),
            HexViewPalette.Fit(Header, Black, 3.0, Color("#E8E8E8"), lightSurface, Color("#DCDCDC")));

        Assert.Equal(White, HexViewPalette.Fit(Color("#808080"), White, 4.5, White));
        Assert.Equal(Color("#788796"), HexViewPalette.Fit(Color("#80708090"), White, 4.5, darkSurface));
    }

    /// <summary>
    ///     A region whose base color keeps its floors is drawn in that color, in either theme: the dark theme keeps
    ///     the header band, and its stated colors that already passed are the ones the view had.
    /// </summary>
    [Fact]
    public void A_color_that_keeps_its_floor_is_not_moved()
    {
        foreach (var theme in Themes)
        {
            var palette = HexViewPalette.For(theme);
            var colors = palette.Colors;
            foreach (var (name, baseColor) in HexViewPalette.RegionBases())
            {
                if (baseColor == HexViewPalette.GapBase || baseColor == HexViewPalette.RecordSignatureBase)
                {
                    continue;
                }

                if (WcagContrast.Ratio(baseColor, colors.Surface) >= HexViewPalette.TextFloor)
                {
                    Assert.True(palette.RegionText(baseColor) == baseColor, $"{theme}: {name} bytes were moved");
                }

                if (new[] { colors.Track, colors.Surface, colors.Well }
                    .All(under => WcagContrast.Ratio(baseColor, under) >= HexViewPalette.MarkFloor))
                {
                    Assert.True(palette.RegionMark(baseColor) == baseColor, $"{theme}: {name} band was moved");
                }
            }
        }

        var dark = HexViewPalette.Dark;
        Assert.Equal(Header, dark.RegionMark(Header));
        Assert.Equal(White, dark.RegionMark(HexViewPalette.RecordSignatureBase));
        Assert.Equal(White, dark.RegionText(HexViewPalette.RecordSignatureBase));
        Assert.Equal(Color("#1E1E1E"), dark.Colors.Surface);
        Assert.Equal(Color("#252526"), dark.Colors.Bar);
        Assert.Equal(Color("#2D2D2D"), dark.Colors.Well);
        Assert.Equal(Color("#D4D4D4"), dark.Colors.ByteText);
        Assert.Equal(Color("#569CD6"), dark.Colors.OffsetText);
        Assert.Equal(Color("#CCCCCC"), dark.Colors.PositionText);
        Assert.Equal(Color("#FF8C00"), dark.HighlightText);
    }

    /// <summary>
    ///     The plain gap and the record signature gap are not fitted: the gap is the track and the muted text, and
    ///     its swatch is the only one that needs an edge (its fill is 1.30 on the dark surface, 1.10 on the light);
    ///     the record signature gap is the theme's ink.
    /// </summary>
    [Fact]
    public void The_gap_is_the_track_and_the_record_signature_gap_is_the_ink()
    {
        foreach (var theme in Themes)
        {
            var palette = HexViewPalette.For(theme);

            Assert.Equal(palette.Colors.Track, palette.RegionMark(HexViewPalette.GapBase));
            Assert.Equal(palette.Colors.AsciiText, palette.RegionText(HexViewPalette.GapBase));
            Assert.Equal(palette.Colors.Ink, palette.RegionMark(HexViewPalette.RecordSignatureBase));
            Assert.Equal(palette.Colors.Ink, palette.RegionText(HexViewPalette.RecordSignatureBase));
            Assert.Equal("Gap", Assert.Single(HexViewPalette.RegionBases()
                .Where(region => palette.SwatchNeedsEdge(region.Base)).Select(region => region.Name)));
            Assert.True(WcagContrast.Ratio(palette.SwatchEdge, palette.Colors.Surface) >= HexViewPalette.MarkFloor);
        }
    }

    /// <summary>The legend tells the regions apart: no two have the same band color, or the same byte color.</summary>
    [Fact]
    public void Every_region_has_its_own_band_color_and_byte_color()
    {
        var regions = HexViewPalette.RegionBases();
        foreach (var theme in Themes)
        {
            var palette = HexViewPalette.For(theme);

            Assert.Equal(regions.Count, regions.Select(region => palette.RegionMark(region.Base)).Distinct().Count());
            Assert.Equal(regions.Count, regions.Select(region => palette.RegionText(region.Base)).Distinct().Count());
        }
    }

    /// <summary>
    ///     The viewport frame shows over a band of its own outer color: over the white record signature band of the
    ///     dark theme the white line is 1.00, the inner line (the surface color) 16.67.
    /// </summary>
    [Fact]
    public void The_viewport_frame_shows_over_a_band_of_its_outer_lines_color()
    {
        var dark = HexViewPalette.Dark;
        var band = dark.RegionMark(HexViewPalette.RecordSignatureBase);

        Assert.Equal(1.00, WcagContrast.Ratio(dark.ViewportEdge, band), 2);
        Assert.Equal(dark.ViewportInnerEdge, dark.ViewportEdgeOver(band));
        Assert.Equal(16.67, WcagContrast.Ratio(dark.ViewportEdgeOver(band), band), 2);
        Assert.Equal(dark.ViewportEdge, dark.ViewportEdgeOver(dark.Colors.Track));
    }

    /// <summary>
    ///     Under High Contrast the view is drawn from the system's colors: every surface the window color, every
    ///     text the window text color, no region coloring its bytes, nothing translucent, a search match in the
    ///     hotlight color (moved when it does not keep 4.5 on the window color: yellow on white becomes #7A7A00),
    ///     and the bands and swatches keeping 3 to 1 against the window color. Synthetic sets: light on black, dark
    ///     on white, two tinted ones, and a hotlight that fails on its window.
    /// </summary>
    [Theory]
    [InlineData("#000000", "#FFFFFF", "#FFFF00", "#FFFF00")]
    [InlineData("#FFFFFF", "#000000", "#00009F", "#00009F")]
    [InlineData("#2D3236", "#FFFFFF", "#70EBDE", "#70EBDE")]
    [InlineData("#FFFAEF", "#3D3D3D", "#1C5E75", "#1C5E75")]
    [InlineData("#FFFFFF", "#000000", "#FFFF00", "#7A7A00")]
    public void Under_high_contrast_every_pair_is_drawn_from_the_system_colors(
        string window, string windowText, string hotlight, string match)
    {
        var palette = HexViewPalette.ForSystemColors(Color(window), Color(windowText), Color(hotlight));
        var regions = HexViewPalette.RegionBases();
        var pairs = palette.Pairs();

        Assert.Equal(11 + (3 * regions.Count) + (2 * (regions.Count - 1)), pairs.Count);
        Assert.Empty(Failures("HighContrast", pairs));
        Assert.All(pairs.Where(pair => pair.Kind == ContrastKind.Text),
            pair => Assert.Equal(Color(window), pair.Background));
        Assert.All(regions, region => Assert.Equal(Color(windowText), palette.RegionText(region.Base)));
        Assert.False(palette.Colors.TintsText);
        Assert.Null(palette.Colors.ViewportFill);
        Assert.Null(palette.Colors.SearchOpenFill);
        Assert.Equal(Color(match), palette.HighlightText);
        Assert.Equal(regions.Count, regions.Select(region => palette.RegionMark(region.Base)).Distinct().Count());
    }

    private static ArgbColor Color(string text) => WcagContrast.ParseXamlColor(text);

    private static List<string> Failures(HexViewPalette palette) =>
        [.. palette.Pairs().Where(pair => !pair.Passes).Select(pair => pair.ToString())];

    private static List<string> Failures(string theme, IEnumerable<HexViewPair> pairs) =>
        [.. pairs.Where(pair => !pair.Passes).Select(pair => $"{theme}: {pair}")];

    private static void AssertRatio(double expected, ContrastTheme theme, string name)
    {
        var pair = Assert.Single(HexViewPalette.For(theme).Pairs(), candidate => candidate.Name == name);
        Assert.Equal(expected, pair.Ratio, 2);
    }
}
