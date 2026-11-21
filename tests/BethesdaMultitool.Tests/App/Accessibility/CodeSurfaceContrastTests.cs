using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The code block's colors (QUEST-DIALOGUE-UI R2-1, design R2 section 1; AppColorContrast.CodeSurfacePairs): its
///     text on WinUI's secondary solid fill meets 4.5 to 1, and its edge, WinUI's strong stroke drawn over the parent,
///     meets the stated floor of 2.90 against the parent outside and the surface inside, on every surface of every
///     backdrop GUI-CONTRAST-P1 composes. In the light theme the edge falls short of 3 to 1 (lowest 2.94); dark is
///     at 3.75 or more. App.xaml's AppCodeBlockStyle must name exactly the two keys the pairs are computed from, so a
///     key change that lowers the edge fails here.
/// </summary>
public sealed class CodeSurfaceContrastTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];

    /// <summary>The setters AppCodeBlockStyle must hold: the surface and edge the pairs are computed from.</summary>
    private static readonly (string Property, string Key)[] StyleSetters =
    [
        ("Background", "SolidBackgroundFillColorSecondaryBrush"),
        ("BorderBrush", "ControlStrongStrokeColorDefaultBrush")
    ];

    /// <summary>
    ///     Every pair passes; the lowest edge pair of each theme is the one the design names: light 2.94 (the stroke
    ///     over the card, #8B8B8B against the surface #EEEEEE), dark 3.75 (over the band at our bound, #AEAEAE
    ///     against #4E4E4E). 27 dark pairs, 18 light ones; the text is 17.04 dark and 15.15 light.
    /// </summary>
    [Fact]
    public void The_code_surface_text_and_edge_meet_their_thresholds()
    {
        Assert.Equal(27, AppColorContrast.CodeSurfacePairs(ContrastTheme.Dark, AwtCard(ContrastTheme.Dark)).Length);
        Assert.Equal(18, AppColorContrast.CodeSurfacePairs(ContrastTheme.Light, AwtCard(ContrastTheme.Light)).Length);
        var failures = Themes.SelectMany(theme => Results(theme, null)).Where(result => !result.Passes)
            .Select(result => result.ToString()).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));

        Assert.Equal(2.94, Lowest(ContrastTheme.Light, ContrastKind.SurfaceEdge), 2);
        Assert.Equal(3.75, Lowest(ContrastTheme.Dark, ContrastKind.SurfaceEdge), 2);
        Assert.Equal(17.04, Lowest(ContrastTheme.Dark, ContrastKind.Text), 2);
        Assert.Equal(15.15, Lowest(ContrastTheme.Light, ContrastKind.Text), 2);
        Assert.True(Lowest(ContrastTheme.Light, ContrastKind.SurfaceEdge) < 3.0);
    }

    /// <summary>
    ///     Near miss: WinUI's SurfaceStrokeColorDefault (#66757575, the review's first proposal) fails the floor in
    ///     both themes, at 1.47 light and 1.28 dark; the message names the pair and both colors.
    /// </summary>
    [Fact]
    public void A_weaker_stroke_fails_the_floor()
    {
        var weaker = WcagContrast.ParseXamlColor("#66757575");

        var light = Results(ContrastTheme.Light, weaker).Where(result => !result.Passes).ToList();
        var dark = Results(ContrastTheme.Dark, weaker).Where(result => !result.Passes).ToList();

        Assert.NotEmpty(light);
        Assert.NotEmpty(dark);
        Assert.Equal(1.47, light.Min(result => result.Ratio), 2);
        Assert.Equal(1.28, dark.Min(result => result.Ratio), 2);
        Assert.Contains(light, result => result.ToString().Contains("needs 2.9", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The style the code block is drawn with names the pairs' keys, by ThemeResource (it follows the theme and
    ///     High Contrast); the code face is one key. Near miss: SurfaceStrokeColorDefaultBrush as the edge.
    /// </summary>
    [Fact]
    public void The_code_block_style_names_the_keys_the_pairs_hold()
    {
        var app = SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml");

        Assert.Empty(StyleFailures(app));
        Assert.Equal("Consolas", RootElement(app, "FontFamily", "AppCodeFontFamily")?.Value.Trim());

        var weaker = app.Replace("{ThemeResource ControlStrongStrokeColorDefaultBrush}",
            "{ThemeResource SurfaceStrokeColorDefaultBrush}", StringComparison.Ordinal);
        Assert.Equal("AppCodeBlockStyle's BorderBrush is {ThemeResource SurfaceStrokeColorDefaultBrush}, not "
            + "{ThemeResource ControlStrongStrokeColorDefaultBrush}", Assert.Single(StyleFailures(weaker)));
    }

    private static List<ContrastResult> Results(ContrastTheme theme, ArgbColor? edge) =>
    [
        .. AppColorContrast.CodeSurfacePairs(theme, AwtCard(theme)).Select(pair => AppColorContrast.Evaluate(pair,
            pair.Role.Kind == ContrastKind.SurfaceEdge && edge is { } replaced
                ? replaced
                : AppColorContrast.CodeSurfaceForeground(pair.Role, theme)))
    ];

    private static double Lowest(ContrastTheme theme, ContrastKind kind) =>
        Results(theme, null).Where(result => result.Pair.Role.Kind == kind).Min(result => result.Ratio);

    private static List<string> StyleFailures(string app)
    {
        var style = RootElement(app, "Style", "AppCodeBlockStyle");
        if (style is null || (string?)style.Attribute("TargetType") != "Border")
        {
            return ["AppCodeBlockStyle is not a Border style of App.xaml's root dictionary"];
        }

        var failures = new List<string>();
        foreach (var (property, key) in StyleSetters)
        {
            var value = style.Elements(Presentation + "Setter")
                .Where(setter => (string?)setter.Attribute("Property") == property)
                .Select(setter => (string?)setter.Attribute("Value")).SingleOrDefault();
            if (value != "{ThemeResource " + key + "}")
            {
                failures.Add($"AppCodeBlockStyle's {property} is {value}, not {{ThemeResource {key}}}");
            }
        }

        return failures;
    }

    private static XElement? RootElement(string app, string element, string key) =>
        XDocument.Parse(app).Root?.Element(Presentation + "Application.Resources")
            ?.Element(Presentation + "ResourceDictionary")?.Elements(Presentation + element)
            .SingleOrDefault(candidate => (string?)candidate.Attribute(Xaml + "Key") == key);

    /// <summary>AwtTheme.xaml's CardBackgroundBrush of a theme (the pane is composed from it).</summary>
    private static ArgbColor AwtCard(ContrastTheme theme)
    {
        var awt = SourceContract.ReadSource(
            "shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI", "Styles", "AwtTheme.xaml");
        var color = XDocument.Parse(awt).Descendants(Presentation + "ResourceDictionary")
            .Where(dictionary => (string?)dictionary.Attribute(Xaml + "Key") == theme.ToString())
            .Elements(Presentation + "SolidColorBrush")
            .Where(brush => (string?)brush.Attribute(Xaml + "Key") == "CardBackgroundBrush")
            .Select(brush => (string?)brush.Attribute("Color")).Single();
        return WcagContrast.ParseXamlColor(color!);
    }
}
