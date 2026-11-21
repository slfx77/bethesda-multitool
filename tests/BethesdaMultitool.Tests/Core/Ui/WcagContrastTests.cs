using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     WCAG 2.x contrast arithmetic (WcagContrast) against independently known values: black on white 21.00,
///     #767676 on white 4.54 (the lightest gray that passes 4.5 on white), #777777 on white 4.48 (the next one,
///     which fails), the dark accent link of today on the Details body (#3259A3 on #373737, 1.75, GUI-CONTRAST's
///     measurement), and the compositing of a translucent fill (the hover fill #0FFFFFFF over #373737 is #434343).
/// </summary>
public sealed class WcagContrastTests
{
    private static readonly ArgbColor White = WcagContrast.ParseXamlColor("#FFFFFF");

    [Fact]
    public void Ratio_matches_the_known_values()
    {
        Assert.Equal(21.00, WcagContrast.Ratio(WcagContrast.ParseXamlColor("#000000"), White), 2);
        Assert.Equal(4.54, WcagContrast.Ratio(WcagContrast.ParseXamlColor("#767676"), White), 2);
        Assert.Equal(4.48, WcagContrast.Ratio(WcagContrast.ParseXamlColor("#777777"), White), 2);
        Assert.Equal(1.75, WcagContrast.Ratio(WcagContrast.ParseXamlColor("#3259A3"),
            WcagContrast.ParseXamlColor("#373737")), 2);
        Assert.Equal(1.00, WcagContrast.Ratio(White, White), 2);
    }

    /// <summary>The ratio puts the lighter color on top whatever the order (never below 1).</summary>
    [Fact]
    public void Ratio_does_not_depend_on_the_order()
    {
        var link = WcagContrast.ParseXamlColor("#99EBFF");
        var body = WcagContrast.ParseXamlColor("#373737");

        Assert.Equal(WcagContrast.Ratio(link, body), WcagContrast.Ratio(body, link), 10);
        Assert.Equal(8.89, WcagContrast.Ratio(body, link), 2);
    }

    [Fact]
    public void Relative_luminance_spans_zero_to_one()
    {
        Assert.Equal(0.0, WcagContrast.RelativeLuminance(WcagContrast.ParseXamlColor("#000000")), 10);
        Assert.Equal(1.0, WcagContrast.RelativeLuminance(White), 10);
        Assert.Equal(0.2126, WcagContrast.RelativeLuminance(WcagContrast.ParseXamlColor("#FF0000")), 4);
    }

    /// <summary>
    ///     A translucent color over an opaque one, as the design's stacks compose them: the hover fill over the
    ///     Details body; the AwtTheme card over our two bounds (pane #3A3A3A dark, #DCDCDC light). A translucent
    ///     bottom is refused.
    /// </summary>
    [Fact]
    public void Over_composites_a_translucent_color_on_an_opaque_one()
    {
        Assert.Equal("#434343", Over("#0FFFFFFF", "#373737"));
        Assert.Equal("#3A3A3A", Over("#80202020", "#545454"));
        Assert.Equal("#DCDCDC", Over("#40FFFFFF", "#D0D0D0"));
        Assert.Equal("#373737", Over("#00FFFFFF", "#373737"));
        Assert.Throws<ArgumentException>(() =>
            WcagContrast.Over(WcagContrast.ParseXamlColor("#0FFFFFFF"), WcagContrast.ParseXamlColor("#80373737")));
    }

    /// <summary>A brush's Opacity scales its alpha: the panel's row band (0.05) and section header (0.12).</summary>
    [Fact]
    public void With_opacity_scales_the_alpha()
    {
        var white = WcagContrast.ParseXamlColor("#FFFFFFFF");
        var lightText = WcagContrast.ParseXamlColor("#E4000000");

        Assert.Equal(13, WcagContrast.WithOpacity(white, 0.05).A);
        Assert.Equal(31, WcagContrast.WithOpacity(white, 0.12).A);
        Assert.Equal(11, WcagContrast.WithOpacity(lightText, 0.05).A);
        Assert.Equal(27, WcagContrast.WithOpacity(lightText, 0.12).A);
    }

    [Fact]
    public void Parse_reads_the_two_xaml_hex_forms_and_nothing_else()
    {
        Assert.Equal(new ArgbColor(0xFF, 0x99, 0xEB, 0xFF), WcagContrast.ParseXamlColor("#FF99EBFF"));
        Assert.Equal(new ArgbColor(0xFF, 0x99, 0xEB, 0xFF), WcagContrast.ParseXamlColor("#99EBFF"));
        Assert.Equal(new ArgbColor(0x5D, 0xFF, 0xFF, 0xFF), WcagContrast.ParseXamlColor("#5DFFFFFF"));
        Assert.Equal("#5DFFFFFF", WcagContrast.ParseXamlColor("#5DFFFFFF").ToString());
        Assert.False(WcagContrast.TryParseXamlColor("White", out _));
        Assert.False(WcagContrast.TryParseXamlColor("#12345", out _));
        Assert.False(WcagContrast.TryParseXamlColor("{StaticResource AppLinkColor}", out _));
        Assert.Throws<FormatException>(() => WcagContrast.ParseXamlColor("White"));
    }

    /// <summary>
    ///     The thresholds at their edge: text needs 4.5 (#767676 on white passes at 4.54, #777777 fails at 4.48);
    ///     non-text needs 3 (#949494 passes at 3.03, #959595 fails at 3.00 rounded, 2.995); an exempt role always
    ///     passes.
    /// </summary>
    [Fact]
    public void Evaluate_holds_each_kind_to_its_threshold()
    {
        Assert.True(Evaluate(ContrastKind.Text, "#767676").Passes);
        Assert.False(Evaluate(ContrastKind.Text, "#777777").Passes);
        Assert.True(Evaluate(ContrastKind.NonText, "#949494").Passes);
        Assert.False(Evaluate(ContrastKind.NonText, "#959595").Passes);
        Assert.True(Evaluate(ContrastKind.Exempt, "#FFFFFF").Passes);
        Assert.Equal(3.0, AppColorContrast.Threshold(ContrastKind.LargeText));
    }

    /// <summary>A translucent foreground (the disabled link) is composited over the surface before its ratio.</summary>
    [Fact]
    public void Evaluate_composites_a_translucent_foreground_first()
    {
        var result = Evaluate(ContrastKind.Exempt, "#5C000000");

        Assert.Equal(WcagContrast.Ratio(WcagContrast.ParseXamlColor("#A3A3A3"), White), result.Ratio, 10);
    }

    private static string Over(string top, string bottom) =>
        WcagContrast.Over(WcagContrast.ParseXamlColor(top), WcagContrast.ParseXamlColor(bottom)).ToString();

    private static ContrastResult Evaluate(ContrastKind kind, string foreground)
    {
        var pair = new ContrastPair(new ContrastRole("TestBrush", kind, ContrastState.Rest), ContrastTheme.Light,
            new ContrastBase("white", White, "a constructed pair"), "white", White);
        return AppColorContrast.Evaluate(pair, WcagContrast.ParseXamlColor(foreground));
    }
}
