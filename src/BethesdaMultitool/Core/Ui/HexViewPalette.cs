using System.Globalization;
using BethesdaMultitool.Core.Formats;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The colors the raw hex view (Raw View: the legend, the offset, hex and ASCII columns, the search bar, the
///     position line and the minimap) states for one theme. The surfaces and the text colors are the ones App.xaml's
///     theme dictionaries hold under the keys of <see cref="HexViewPalette.AppBrushes" />, which the markup reads as
///     theme resources; the others are drawn in code from here.
/// </summary>
internal sealed record HexViewColors
{
    /// <summary>The background of the legend, the hex area, the search field and the minimap panel.</summary>
    public required ArgbColor Surface { get; init; }

    /// <summary>The background of the search bar and the position line.</summary>
    public required ArgbColor Bar { get; init; }

    /// <summary>The minimap's container, seen beside and under the drawn strip.</summary>
    public required ArgbColor Well { get; init; }

    /// <summary>The minimap strip where no file was found: bytes no region covers, and plain gaps.</summary>
    public required ArgbColor Track { get; init; }

    /// <summary>
    ///     The theme's strongest text color. A region color is moved toward it until it keeps its floor, and it is
    ///     the color of a record signature region and of the viewport frame's outer line.
    /// </summary>
    public required ArgbColor Ink { get; init; }

    /// <summary>A hex byte no region colors.</summary>
    public required ArgbColor ByteText { get; init; }

    /// <summary>The offset column.</summary>
    public required ArgbColor OffsetText { get; init; }

    /// <summary>The ASCII column, and the bytes of a plain gap.</summary>
    public required ArgbColor AsciiText { get; init; }

    /// <summary>The minimap's caption, the search result count and the search button's icon.</summary>
    public required ArgbColor SecondaryText { get; init; }

    /// <summary>The two labels of the minimap's zoom slider.</summary>
    public required ArgbColor TertiaryText { get; init; }

    /// <summary>The previous and next icons of the search field.</summary>
    public required ArgbColor Icon { get; init; }

    /// <summary>The position line, the legend's text and the edge of a swatch that needs one.</summary>
    public required ArgbColor PositionText { get; init; }

    /// <summary>The base color of a search match's bytes, fitted to the surface as a region color is.</summary>
    public required ArgbColor Highlight { get; init; }

    /// <summary>The translucent fill of the minimap's viewport frame; none under High Contrast.</summary>
    public ArgbColor? ViewportFill { get; init; }

    /// <summary>The translucent fill under the search button while the bar is open; none under High Contrast.</summary>
    public ArgbColor? SearchOpenFill { get; init; }

    /// <summary>Whether a region colors its bytes. Under High Contrast every byte is the system's text color.</summary>
    public bool TintsText { get; init; } = true;
}

/// <summary>One pair the raw hex view draws: what, on what, and the WCAG criterion it answers to.</summary>
internal sealed record HexViewPair(string Name, ArgbColor Foreground, ArgbColor Background, ContrastKind Kind)
{
    /// <summary>The contrast ratio of the two colors.</summary>
    internal double Ratio => WcagContrast.Ratio(Foreground, Background);

    /// <summary>Whether the ratio meets the criterion's floor: 4.5 for text, 3 for a non-text mark.</summary>
    internal bool Passes => Ratio >= AppColorContrast.Threshold(Kind);

    /// <summary>The name, both colors, the ratio and the floor.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Name}: {Foreground} on {Background} = {Ratio:F2}, needs {AppColorContrast.Threshold(Kind):F1}");
}

/// <summary>
///     The raw hex view's color table: its stated colors per theme (<see cref="HexViewColors" />) and the rule that
///     gives every region color of the view its text color and its mark color in that theme. A region keeps one base
///     color in every theme (FormatRegistry's category color, or one of the three gap colors below, as
///     MemoryMapColors hands them out); the palette moves that base toward the theme's <see cref="HexViewColors.Ink" />
///     only as far as WCAG AA asks: 4.5 to 1 for the bytes on the surface, 3 to 1 for a minimap band against the
///     track and the well and for a legend swatch against the surface. A base that already keeps its floor is drawn
///     unchanged, so the dark theme keeps the bands and swatches it had. HexViewPaletteTests computes every pair of
///     both themes.
/// </summary>
internal sealed class HexViewPalette
{
    /// <summary>WCAG AA for text (1.4.3).</summary>
    internal const double TextFloor = 4.5;

    /// <summary>WCAG AA for a non-text mark (1.4.11).</summary>
    internal const double MarkFloor = 3.0;

    /// <summary>
    ///     A plain gap's base color (MemoryMapColors.GapColor). It is not moved: its band is the
    ///     <see cref="HexViewColors.Track" /> and its bytes are the muted <see cref="HexViewColors.AsciiText" />.
    /// </summary>
    internal static readonly ArgbColor GapBase = WcagContrast.ParseXamlColor("#323232");

    /// <summary>
    ///     The base color of a gap that holds record signatures. It is not moved either: it is the theme's
    ///     <see cref="HexViewColors.Ink" /> (white on the dark surface, black on the light one).
    /// </summary>
    internal static readonly ArgbColor RecordSignatureBase = WcagContrast.ParseXamlColor("#FFFFFF");

    /// <summary>
    ///     The base color of an asset management gap: OKLCH hue 216 at lightness 0.60 and chroma 0.06, a blue gray in
    ///     the widest space between two category hues.
    /// </summary>
    internal static readonly ArgbColor AssetManagementBase = FromArgb(FormatRegistry.OklchToArgb(0.60, 0.06, 216));

    /// <summary>
    ///     The App.xaml brushes the view's markup reads, each with the stated color it must hold in Dark and Light
    ///     (HexViewThemeSourceContractTests compares them). In HighContrast App.xaml maps each to a system color.
    /// </summary>
    internal static readonly (string BrushKey, Func<HexViewColors, ArgbColor> Color)[] AppBrushes =
    [
        ("CardBackgroundSolidBrush", colors => colors.Surface),
        ("CardBackgroundAltBrush", colors => colors.Bar),
        ("CardBackgroundAlt2Brush", colors => colors.Well),
        ("HexByteForegroundBrush", colors => colors.ByteText),
        ("HexOffsetForegroundBrush", colors => colors.OffsetText),
        ("HexAsciiForegroundBrush", colors => colors.AsciiText),
        ("HexSecondaryForegroundBrush", colors => colors.SecondaryText),
        ("HexTertiaryForegroundBrush", colors => colors.TertiaryText),
        ("HexButtonIconForegroundBrush", colors => colors.Icon),
        ("HexPositionForegroundBrush", colors => colors.PositionText)
    ];

    private static readonly HexViewColors DarkColors = new()
    {
        Surface = WcagContrast.ParseXamlColor("#1E1E1E"),
        Bar = WcagContrast.ParseXamlColor("#252526"),
        Well = WcagContrast.ParseXamlColor("#2D2D2D"),
        Track = GapBase,
        Ink = WcagContrast.ParseXamlColor("#FFFFFF"),
        ByteText = WcagContrast.ParseXamlColor("#D4D4D4"),
        OffsetText = WcagContrast.ParseXamlColor("#569CD6"),
        AsciiText = WcagContrast.ParseXamlColor("#868686"),
        SecondaryText = WcagContrast.ParseXamlColor("#8C8C8C"),
        TertiaryText = WcagContrast.ParseXamlColor("#868686"),
        Icon = WcagContrast.ParseXamlColor("#AAAAAA"),
        PositionText = WcagContrast.ParseXamlColor("#CCCCCC"),
        Highlight = WcagContrast.ParseXamlColor("#FF8C00"),
        ViewportFill = WcagContrast.ParseXamlColor("#40FFFFFF"),
        SearchOpenFill = WcagContrast.ParseXamlColor("#40888888")
    };

    private static readonly HexViewColors LightColors = new()
    {
        Surface = WcagContrast.ParseXamlColor("#F3F3F3"),
        Bar = WcagContrast.ParseXamlColor("#E8E8E8"),
        Well = WcagContrast.ParseXamlColor("#DCDCDC"),
        Track = WcagContrast.ParseXamlColor("#E8E8E8"),
        Ink = WcagContrast.ParseXamlColor("#000000"),
        ByteText = WcagContrast.ParseXamlColor("#333333"),
        OffsetText = WcagContrast.ParseXamlColor("#0066CC"),
        AsciiText = WcagContrast.ParseXamlColor("#606060"),
        SecondaryText = WcagContrast.ParseXamlColor("#666666"),
        TertiaryText = WcagContrast.ParseXamlColor("#6E6E6E"),
        Icon = WcagContrast.ParseXamlColor("#555555"),
        PositionText = WcagContrast.ParseXamlColor("#333333"),
        Highlight = WcagContrast.ParseXamlColor("#FF8C00"),
        ViewportFill = WcagContrast.ParseXamlColor("#40000000"),
        SearchOpenFill = WcagContrast.ParseXamlColor("#40888888")
    };

    /// <summary>Builds the palette of a set of stated colors.</summary>
    /// <param name="colors">The theme's stated colors.</param>
    internal HexViewPalette(HexViewColors colors)
    {
        ArgumentNullException.ThrowIfNull(colors);
        Colors = colors;
        HighlightText = Fit(colors.Highlight, colors.Ink, TextFloor, colors.Surface);
    }

    /// <summary>The dark theme's palette.</summary>
    internal static HexViewPalette Dark { get; } = new(DarkColors);

    /// <summary>The light theme's palette.</summary>
    internal static HexViewPalette Light { get; } = new(LightColors);

    /// <summary>The stated colors this palette was built from.</summary>
    internal HexViewColors Colors { get; }

    /// <summary>The bytes of a search match: the stated highlight, fitted to 4.5 to 1 on the surface.</summary>
    internal ArgbColor HighlightText { get; }

    /// <summary>The outer line of the minimap's viewport frame.</summary>
    internal ArgbColor ViewportEdge => Colors.Ink;

    /// <summary>
    ///     The inner line of the viewport frame: the surface color. Over a band of the outer line's own color (a white
    ///     band under the white line) the inner line still shows the frame.
    /// </summary>
    internal ArgbColor ViewportInnerEdge => Colors.Surface;

    /// <summary>The edge of a legend swatch whose own fill is too near the surface.</summary>
    internal ArgbColor SwatchEdge => Colors.PositionText;

    /// <summary>The stated colors of an app theme.</summary>
    internal static HexViewColors Stated(ContrastTheme theme) =>
        theme == ContrastTheme.Dark ? DarkColors : LightColors;

    /// <summary>The palette of an app theme.</summary>
    internal static HexViewPalette For(ContrastTheme theme) => theme == ContrastTheme.Dark ? Dark : Light;

    /// <summary>
    ///     The palette under High Contrast, from the system's colors: every surface is the window color and every
    ///     text the window text color (as App.xaml's HighContrast dictionary maps the markup's brushes), no region
    ///     colors its bytes, a search match is the hotlight color (the system's pair with the window color for text
    ///     that stands out), and nothing is translucent. The minimap's bands and the legend's swatches keep their
    ///     category hues, each moved toward the window text color until it keeps 3 to 1 against the window color.
    /// </summary>
    /// <param name="window">SystemColorWindowColor.</param>
    /// <param name="windowText">SystemColorWindowTextColor.</param>
    /// <param name="hotlight">SystemColorHotlightColor.</param>
    internal static HexViewPalette ForSystemColors(ArgbColor window, ArgbColor windowText, ArgbColor hotlight)
    {
        var surface = window with { A = 0xFF };
        var text = windowText with { A = 0xFF };
        return new HexViewPalette(new HexViewColors
        {
            Surface = surface,
            Bar = surface,
            Well = surface,
            Track = surface,
            Ink = text,
            ByteText = text,
            OffsetText = text,
            AsciiText = text,
            SecondaryText = text,
            TertiaryText = text,
            Icon = text,
            PositionText = text,
            Highlight = hotlight with { A = 0xFF },
            TintsText = false
        });
    }

    /// <summary>
    ///     Every region base color the view draws, with a name for a test's message: each file category's
    ///     (FormatRegistry.CategoryColors, in the enumeration's order) and the three gap colors.
    /// </summary>
    internal static IReadOnlyList<(string Name, ArgbColor Base)> RegionBases() =>
    [
        .. Enum.GetValues<FileCategory>().Select(category => (category.ToString(),
            FromArgb(FormatRegistry.CategoryColors.GetValueOrDefault(category, FormatRegistry.UnknownColor)))),
        ("RecordSignature", RecordSignatureBase),
        ("AssetManagement", AssetManagementBase),
        ("Gap", GapBase)
    ];

    /// <summary>
    ///     <paramref name="color" /> moved toward <paramref name="ink" /> in 255 even steps of each channel, as far
    ///     as the first step whose color keeps <paramref name="floor" /> against every color of
    ///     <paramref name="against" />: unchanged when it already does, the ink itself when no step does.
    /// </summary>
    internal static ArgbColor Fit(ArgbColor color, ArgbColor ink, double floor, params ArgbColor[] against)
    {
        ArgumentNullException.ThrowIfNull(against);
        for (var step = 0; step < 255; step++)
        {
            var candidate = new ArgbColor(0xFF, Toward(color.R, ink.R, step), Toward(color.G, ink.G, step),
                Toward(color.B, ink.B, step));
            if (KeepsFloor(candidate, floor, against))
            {
                return candidate;
            }
        }

        return ink with { A = 0xFF };
    }

    /// <summary>
    ///     The color of a region's hex bytes: the base fitted to 4.5 to 1 on the surface; the muted text color for a
    ///     plain gap; the ink for a record signature gap; the plain byte color where regions do not color text.
    /// </summary>
    /// <param name="baseColor">The region's base color.</param>
    internal ArgbColor RegionText(ArgbColor baseColor)
    {
        if (!Colors.TintsText)
        {
            return Colors.ByteText;
        }

        if (baseColor == GapBase)
        {
            return Colors.AsciiText;
        }

        return baseColor == RecordSignatureBase
            ? Colors.Ink
            : Fit(baseColor, Colors.Ink, TextFloor, Colors.Surface);
    }

    /// <summary>
    ///     The color of a region's minimap band and legend swatch: the base fitted to 3 to 1 against the track, the
    ///     surface and the well; the track itself for a plain gap; the ink for a record signature gap.
    /// </summary>
    /// <param name="baseColor">The region's base color.</param>
    internal ArgbColor RegionMark(ArgbColor baseColor)
    {
        if (baseColor == GapBase)
        {
            return Colors.Track;
        }

        return baseColor == RecordSignatureBase
            ? Colors.Ink
            : Fit(baseColor, Colors.Ink, MarkFloor, Colors.Track, Colors.Surface, Colors.Well);
    }

    /// <summary>
    ///     Whether a region's legend swatch needs an edge (<see cref="SwatchEdge" />): its fill does not keep 3 to 1
    ///     on the surface. That is the plain gap, whose fill is the track.
    /// </summary>
    /// <param name="baseColor">The region's base color.</param>
    internal bool SwatchNeedsEdge(ArgbColor baseColor) =>
        WcagContrast.Ratio(RegionMark(baseColor), Colors.Surface) < MarkFloor;

    /// <summary>The line of the viewport frame that stands out more over a color of the minimap strip.</summary>
    /// <param name="under">The band or track color under the frame.</param>
    internal ArgbColor ViewportEdgeOver(ArgbColor under) =>
        WcagContrast.Ratio(ViewportEdge, under) >= WcagContrast.Ratio(ViewportInnerEdge, under)
            ? ViewportEdge
            : ViewportInnerEdge;

    /// <summary>
    ///     Every pair the view draws from this palette. Text (4.5): the plain bytes, the offset and ASCII columns,
    ///     the minimap's caption, the search result count on the bar, the zoom labels, the position line on the bar,
    ///     the legend's text, a search match, and each region's bytes. Non-text (3): the search field's icons, the
    ///     search button's icon (also over its open fill), and for each region its swatch (or the swatch's edge), the
    ///     viewport frame over its band, and its band against the track and against the well (a plain gap's band is
    ///     the track, so it has neither).
    /// </summary>
    internal IReadOnlyList<HexViewPair> Pairs()
    {
        var pairs = new List<HexViewPair>
        {
            new("byte text", Colors.ByteText, Colors.Surface, ContrastKind.Text),
            new("offset column", Colors.OffsetText, Colors.Surface, ContrastKind.Text),
            new("ASCII column", Colors.AsciiText, Colors.Surface, ContrastKind.Text),
            new("minimap caption", Colors.SecondaryText, Colors.Surface, ContrastKind.Text),
            new("search result count", Colors.SecondaryText, Colors.Bar, ContrastKind.Text),
            new("zoom labels", Colors.TertiaryText, Colors.Surface, ContrastKind.Text),
            new("position line", Colors.PositionText, Colors.Bar, ContrastKind.Text),
            new("legend text", Colors.PositionText, Colors.Surface, ContrastKind.Text),
            new("search match", HighlightText, Colors.Surface, ContrastKind.Text),
            new("search field icons", Colors.Icon, Colors.Surface, ContrastKind.NonText),
            new("search button icon", Colors.SecondaryText, Colors.Surface, ContrastKind.NonText)
        };
        if (Colors.SearchOpenFill is { } openFill)
        {
            pairs.Add(new HexViewPair("search button icon on its open fill", Colors.SecondaryText,
                WcagContrast.Over(openFill, Colors.Surface), ContrastKind.NonText));
        }

        foreach (var (name, baseColor) in RegionBases())
        {
            var mark = RegionMark(baseColor);
            pairs.Add(new HexViewPair(name + " bytes", RegionText(baseColor), Colors.Surface, ContrastKind.Text));
            pairs.Add(SwatchNeedsEdge(baseColor)
                ? new HexViewPair(name + " swatch edge", SwatchEdge, Colors.Surface, ContrastKind.NonText)
                : new HexViewPair(name + " swatch", mark, Colors.Surface, ContrastKind.NonText));
            pairs.Add(new HexViewPair("viewport frame over " + name, ViewportEdgeOver(mark), mark,
                ContrastKind.NonText));
            if (baseColor != GapBase)
            {
                pairs.Add(new HexViewPair(name + " band on the track", mark, Colors.Track, ContrastKind.NonText));
                pairs.Add(new HexViewPair(name + " band beside the well", mark, Colors.Well, ContrastKind.NonText));
            }
        }

        return pairs;
    }

    /// <summary>
    ///     The search field's edge in an app theme: WinUI's ControlStrongStrokeColorDefault, drawn over the bar
    ///     (a Border's fill stops inside its stroke), against the bar outside it and the field inside it.
    /// </summary>
    internal static HexViewPair[] SearchFieldEdgePairs(ContrastTheme theme)
    {
        var colors = Stated(theme);
        var edge = WcagContrast.Over(AppColorContrast.ControlStrongStrokeColorDefault(theme), colors.Bar);
        return
        [
            new HexViewPair("search field edge against the bar", edge, colors.Bar, ContrastKind.NonText),
            new HexViewPair("search field edge against the field", edge, colors.Surface, ContrastKind.NonText)
        ];
    }

    private static bool KeepsFloor(ArgbColor candidate, double floor, ArgbColor[] against)
    {
        foreach (var surface in against)
        {
            if (WcagContrast.Ratio(candidate, surface) < floor)
            {
                return false;
            }
        }

        return true;
    }

    private static byte Toward(byte from, byte to, int step) =>
        (byte)Math.Round(from + ((to - from) * step / 255.0), MidpointRounding.ToEven);

    private static ArgbColor FromArgb(uint argb) =>
        new((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
