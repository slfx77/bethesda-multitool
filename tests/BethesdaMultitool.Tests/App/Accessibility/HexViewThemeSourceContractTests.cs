using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The raw hex view draws the colors HexViewPaletteTests computes. The palette (Core/Ui/HexViewPalette) is a
///     plain class and its pairs are tested without a window; what joins it to the view is source text, read here
///     because the view compiles only in the Windows target, which this test project cannot load: App.xaml's theme
///     brushes hold the palette's stated colors in Dark and Light and the system colors it assumes in HighContrast,
///     the view's markup takes every brush from a theme resource and reads each of those keys, and the three files
///     that draw in code state no color of their own. Each check is a function over the text, so each near miss runs
///     on the real file with one change.
/// </summary>
public sealed class HexViewThemeSourceContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly string[] BrushProperties = ["Background", "Foreground", "BorderBrush", "Fill", "Stroke"];
    private static readonly ArgbColor ProbeWindow = WcagContrast.ParseXamlColor("#010203");
    private static readonly ArgbColor ProbeWindowText = WcagContrast.ParseXamlColor("#040506");
    private static readonly ArgbColor ProbeHotlight = WcagContrast.ParseXamlColor("#070809");

    /// <summary>A color stated in C#: a FromArgb call, or a named color other than Transparent.</summary>
    private static readonly Regex LiteralColor = new(
        @"FromArgb\(|(?<![\w.])Colors\.(?!Transparent\b)\w+|\bMicrosoft\.UI\.Colors\.(?!Transparent\b)\w+",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static string AppXaml => SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml");

    private static string Markup => SourceContract.ReadAppSource("HexViewerControl.xaml");

    /// <summary>
    ///     Every brush of HexViewPalette.AppBrushes holds the palette's stated color in Dark and in Light, and in
    ///     HighContrast the system color HexViewPalette.ForSystemColors draws it as (the window color for a surface,
    ///     the window text color for a text). Near misses: the dark ASCII gray of before; the plain byte brush
    ///     missing from HighContrast; the offset column in the hotlight color.
    /// </summary>
    [Fact]
    public void App_xaml_holds_the_palettes_colors_in_every_theme()
    {
        Assert.Empty(BrushFailures(ThemeBrushes(AppXaml)));

        var before = ThemeBrushes(AppXaml);
        before["Dark"]["HexAsciiForegroundBrush"] = "#FF808080";
        Assert.Equal("HexAsciiForegroundBrush in Dark is #808080, the palette states #868686",
            Assert.Single(BrushFailures(before)));

        var missing = ThemeBrushes(AppXaml);
        Assert.True(missing["HighContrast"].Remove("HexByteForegroundBrush"));
        Assert.Equal("HexByteForegroundBrush is not in HighContrast", Assert.Single(BrushFailures(missing)));

        var hotlight = ThemeBrushes(AppXaml);
        hotlight["HighContrast"]["HexOffsetForegroundBrush"] = "{ThemeResource SystemColorHotlightColor}";
        Assert.Equal("HexOffsetForegroundBrush in HighContrast is {ThemeResource SystemColorHotlightColor}, "
            + "the palette draws SystemColorWindowTextColor", Assert.Single(BrushFailures(hotlight)));
    }

    /// <summary>
    ///     The markup states no color: every Background, Foreground, BorderBrush, Fill and Stroke (an attribute, or
    ///     a style setter's value) is Transparent or a theme resource, and every brush of HexViewPalette.AppBrushes
    ///     is read. Near miss: the ASCII column back at its literal gray.
    /// </summary>
    [Fact]
    public void The_markup_takes_every_brush_from_a_theme_resource()
    {
        Assert.Empty(MarkupFailures(Markup));

        const string themed = "Foreground=\"{ThemeResource HexAsciiForegroundBrush}\"";
        Assert.Equal(1, SourceContract.CountOccurrences(Markup, themed));
        var literal = MarkupFailures(Markup.Replace(themed, "Foreground=\"#FF808080\"", StringComparison.Ordinal));
        Assert.Equal(2, literal.Count);
        Assert.Equal("TextBlock Foreground is #FF808080, not a theme resource", literal[0]);
        Assert.Equal("HexAsciiForegroundBrush is not read by the markup", literal[1]);
    }

    /// <summary>
    ///     The three columns whose runs the code colors (offset, hex, ASCII) turn off WinUI's own contrast
    ///     adjustment. Left on, it draws every run in the window text color under a Windows contrast theme, so a
    ///     search match looks like every other byte (build 21 in the Windows Sandbox, December 7). Under a contrast
    ///     theme their colors are already the system's (ForSystemColors). Near miss: the hex column without it.
    /// </summary>
    [Fact]
    public void The_code_colored_columns_keep_their_colors_under_a_contrast_theme()
    {
        Assert.Empty(AdjustedColumns(Markup));

        var document = XDocument.Parse(Markup);
        var hex = document.Descendants(Presentation + "TextBlock")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "HexTextBlock");
        hex.Attribute("HighContrastAdjustment")!.Remove();
        Assert.Equal("HexTextBlock", Assert.Single(AdjustedColumns(document.ToString())));
    }

    /// <summary>
    ///     A switch into or out of a Windows contrast theme while the app's theme setting is Light or Dark changes no
    ///     ActualTheme, so the view also repaints its code-drawn parts when the system's colors change, and lets go of
    ///     that event when it is disposed. Near miss: the subscription without its release.
    /// </summary>
    [Fact]
    public void A_system_color_change_repaints_the_code_drawn_parts()
    {
        var code = ContrastSourceScanner.StripCSharpComments(SourceContract.ReadAppSource("HexViewerControl.xaml.cs"));
        Assert.Empty(SystemColorFailures(code));

        const string release = "_systemColors.ColorValuesChanged -= OnSystemColorsChanged;";
        Assert.Equal(1, SourceContract.CountOccurrences(code, release));
        Assert.Equal("the view does not let go of ColorValuesChanged",
            Assert.Single(SystemColorFailures(code.Replace(release, "", StringComparison.Ordinal))));
    }

    /// <summary>
    ///     The files that draw in code (the legend and the search button, the hex rows, the minimap) state no color
    ///     of their own (what they draw comes from the palette). The scan reads no formatting, only a FromArgb call
    ///     or a named color; the tree's files before this change held seven.
    /// </summary>
    [Theory]
    [InlineData("HexViewerControl.xaml.cs")]
    [InlineData("HexRowRenderer.cs")]
    [InlineData("HexMinimapRenderer.cs")]
    public void The_code_drawn_parts_state_no_color(string fileName)
    {
        Assert.Empty(LiteralColors(SourceContract.ReadAppSource(fileName)));
    }

    /// <summary>
    ///     The scan of the check above sees a FromArgb call and a named color, with or without its namespace, and
    ///     passes Transparent, the palette's own Colors member and a comment.
    /// </summary>
    [Fact]
    public void The_scan_sees_a_color_stated_in_code()
    {
        const string code = """
            rect.Fill = new SolidColorBrush(Color.FromArgb(255, 30, 30, 30));
            var edge = Colors.White;
            var ink = Microsoft.UI.Colors.Black;
            var none = Microsoft.UI.Colors.Transparent;
            var track = _palette.Colors.Track; // Colors.Red
            var legend = FileTypeColors.LegendCategories;
            """;

        var hits = LiteralColors(code);

        Assert.Equal(3, hits.Count);
        Assert.Equal("FromArgb(", hits[0]);
        Assert.Equal("Colors.White", hits[1]);
        Assert.Equal("Microsoft.UI.Colors.Black", hits[2]);
    }

    /// <summary>What each SolidColorBrush of App.xaml's theme dictionaries takes as its Color.</summary>
    private static Dictionary<string, Dictionary<string, string>> ThemeBrushes(string xaml) =>
        XDocument.Parse(xaml)
            .Descendants(Presentation + "ResourceDictionary.ThemeDictionaries")
            .Elements(Presentation + "ResourceDictionary")
            .ToDictionary(
                dictionary => (string?)dictionary.Attribute(Xaml + "Key") ?? "",
                dictionary => dictionary.Elements(Presentation + "SolidColorBrush").ToDictionary(
                    brush => (string?)brush.Attribute(Xaml + "Key") ?? "",
                    brush => (string?)brush.Attribute("Color") ?? "",
                    StringComparer.Ordinal),
                StringComparer.Ordinal);

    private static List<string> BrushFailures(Dictionary<string, Dictionary<string, string>> app)
    {
        var failures = new List<string>();
        var probe = HexViewPalette.ForSystemColors(ProbeWindow, ProbeWindowText, ProbeHotlight).Colors;
        foreach (var (key, color) in HexViewPalette.AppBrushes)
        {
            foreach (var theme in Themes)
            {
                var stated = color(HexViewPalette.Stated(theme));
                if (!app[theme.ToString()].TryGetValue(key, out var text)
                    || !WcagContrast.TryParseXamlColor(text, out var drawn))
                {
                    failures.Add($"{key} has no color in {theme}");
                }
                else if (drawn != stated)
                {
                    failures.Add($"{key} in {theme} is {drawn}, the palette states {stated}");
                }
            }

            var system = color(probe) == ProbeWindow ? "SystemColorWindowColor" : "SystemColorWindowTextColor";
            if (!app["HighContrast"].TryGetValue(key, out var highContrast))
            {
                failures.Add($"{key} is not in HighContrast");
            }
            else if (highContrast != $"{{ThemeResource {system}}}")
            {
                failures.Add($"{key} in HighContrast is {highContrast}, the palette draws {system}");
            }
        }

        return failures;
    }

    private static List<string> MarkupFailures(string markup)
    {
        var failures = new List<string>();
        foreach (var element in XDocument.Parse(markup).Descendants())
        {
            foreach (var attribute in element.Attributes())
            {
                var property = element.Name.LocalName == "Setter" && attribute.Name.LocalName == "Value"
                    ? (string?)element.Attribute("Property") ?? ""
                    : attribute.Name.LocalName;
                if (BrushProperties.Contains(property, StringComparer.Ordinal)
                    && attribute.Value != "Transparent"
                    && !attribute.Value.StartsWith("{ThemeResource ", StringComparison.Ordinal))
                {
                    failures.Add($"{element.Name.LocalName} {property} is {attribute.Value}, not a theme resource");
                }
            }
        }

        failures.AddRange(HexViewPalette.AppBrushes
            .Where(brush => !markup.Contains($"{{ThemeResource {brush.BrushKey}}}", StringComparison.Ordinal))
            .Select(brush => $"{brush.BrushKey} is not read by the markup"));
        return failures;
    }

    /// <summary>The code-colored columns whose markup leaves WinUI's contrast adjustment on.</summary>
    private static List<string> AdjustedColumns(string markup)
    {
        string[] columns = ["OffsetTextBlock", "HexTextBlock", "AsciiTextBlock"];
        var blocks = XDocument.Parse(markup).Descendants(Presentation + "TextBlock")
            .Where(element => columns.Contains((string?)element.Attribute(Xaml + "Name"), StringComparer.Ordinal))
            .ToDictionary(element => (string)element.Attribute(Xaml + "Name")!, StringComparer.Ordinal);
        return
        [
            .. columns.Where(name => !blocks.TryGetValue(name, out var block)
                                     || (string?)block.Attribute("HighContrastAdjustment") != "None")
        ];
    }

    /// <summary>What the view lacks to repaint on a change of the system's colors.</summary>
    private static List<string> SystemColorFailures(string code)
    {
        var failures = new List<string>();
        if (!code.Contains("_systemColors.ColorValuesChanged += OnSystemColorsChanged;", StringComparison.Ordinal))
            failures.Add("the view does not listen to ColorValuesChanged");
        if (!code.Contains("_systemColors.ColorValuesChanged -= OnSystemColorsChanged;", StringComparison.Ordinal))
            failures.Add("the view does not let go of ColorValuesChanged");
        var handler = code.IndexOf("private void OnSystemColorsChanged(", StringComparison.Ordinal);
        var body = handler < 0 ? "" : code.Substring(handler, Math.Min(400, code.Length - handler));
        if (!body.Contains("ApplyPalette();", StringComparison.Ordinal))
            failures.Add("OnSystemColorsChanged does not apply the palette");
        return failures;
    }

    private static List<string> LiteralColors(string code) =>
        [.. LiteralColor.Matches(ContrastSourceScanner.StripCSharpComments(code)).Select(match => match.Value)];
}
