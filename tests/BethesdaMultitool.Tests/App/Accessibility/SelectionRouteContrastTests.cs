using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The pairs that start to be drawn once App.xaml's theme block is merged last (GUI-CONTRAST-P1B, FIX-LIST.md M1
///     and M4) keep WCAG AA with the colors App.xaml states (AppColorContrast's SelectionRoutePairs, InlineLinkPairs
///     and MeasuredRoutePairs): the selection indicator of every tree and list (the browser trees' three app keys are
///     the same color in Dark and Light, AppThemeBlockSourceContractTests) on the selected row at rest and under the
///     pointer, and on the pane and the card under a tree or a SelectorBar pill, 3 to 1; an inline link on the pane,
///     the selected row and the Details body, each with and without a band, 4.5 to 1. A HyperlinkButton's pointer-over,
///     pressed and disabled states, which also start to reach, are AppColorContrast.Pairs' (AppColorContrastTests).
///     The near misses are the old blue build 39's look read (2.52 and 1.66) and the owner's accent shades on every
///     composed surface.
/// </summary>
public sealed class SelectionRouteContrastTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly Regex StaticResourceReference = new(@"^\{StaticResource (\w+)\}$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>
    ///     Every pair passes. The lowest at our bound: the bar 5.25 dark (#60CDFF on the selected row #464646)
    ///     and 4.26 light (#005FB8 on #D4D4D4); the inline link (rest, pointer over, pressed) 5.04 dark (pressed
    ///     #8AE0FF on a band over the Details body, #555555) and 4.79 light (pressed #00529E on a band over the
    ///     selected row, #CBCBCB). 12 and 8 bar pairs, 54 and 36 link pairs.
    /// </summary>
    [Fact]
    public void The_bars_pills_and_inline_links_meet_their_thresholds()
    {
        Assert.Equal(12, AppColorContrast.SelectionRoutePairs(ContrastTheme.Dark, AwtCard(ContrastTheme.Dark)).Length);
        Assert.Equal(8, AppColorContrast.SelectionRoutePairs(ContrastTheme.Light, AwtCard(ContrastTheme.Light)).Length);
        Assert.Equal(54, AppColorContrast.InlineLinkPairs(ContrastTheme.Dark, AwtCard(ContrastTheme.Dark)).Length);
        Assert.Equal(36, AppColorContrast.InlineLinkPairs(ContrastTheme.Light, AwtCard(ContrastTheme.Light)).Length);

        var failures = Themes.SelectMany(Results).Where(result => !result.Passes)
            .Select(result => result.ToString()).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));

        Assert.Equal(5.25, Lowest(ContrastTheme.Dark, ContrastKind.NonText), 2);
        Assert.Equal(4.26, Lowest(ContrastTheme.Light, ContrastKind.NonText), 2);
        Assert.Equal(5.04, Lowest(ContrastTheme.Dark, ContrastKind.Text), 2);
        Assert.Equal(4.79, Lowest(ContrastTheme.Light, ContrastKind.Text), 2);
    }

    /// <summary>
    ///     The near misses build 39's look read in the dark theme, measured surfaces: the Quest view's inline Script
    ///     link in the old #3259A3 on #191C1E is 2.52 (under 4.5) and the tree's bar in the old #2A4A88 on its selected
    ///     row #262B2C is 1.66 (under 3); both FAIL the rule. App.xaml's colors on the same surfaces pass: #99EBFF
    ///     12.79, #60CDFF 7.97.
    /// </summary>
    [Fact]
    public void The_old_blue_the_look_read_fails_and_the_apps_colors_pass_on_the_same_surfaces()
    {
        var pairs = AppColorContrast.MeasuredRoutePairs();
        var link = Assert.Single(pairs, pair => pair.Role.Kind == ContrastKind.Text);
        var bar = Assert.Single(pairs, pair => pair.Role.Kind == ContrastKind.NonText);

        var oldLink = AppColorContrast.Evaluate(link, WcagContrast.ParseXamlColor("#3259A3"));
        var oldBar = AppColorContrast.Evaluate(bar, WcagContrast.ParseXamlColor("#2A4A88"));
        Assert.False(oldLink.Passes);
        Assert.Equal(2.52, oldLink.Ratio, 2);
        Assert.False(oldBar.Passes);
        Assert.Equal(1.66, oldBar.Ratio, 2);

        var dark = AppDictionary(ContrastTheme.Dark);
        var newLink = AppColorContrast.Evaluate(link, ResolveAppColor(dark, link.Role.BrushKey));
        var newBar = AppColorContrast.Evaluate(bar, ResolveAppColor(dark, bar.Role.BrushKey));
        Assert.True(newLink.Passes, newLink.ToString());
        Assert.Equal(12.79, newLink.Ratio, 2);
        Assert.True(newBar.Passes, newBar.ToString());
        Assert.Equal(7.97, newBar.Ratio, 2);
    }

    /// <summary>
    ///     Near miss on the composed surfaces: the owner's accent shades WinUI draws where a redirect does not reach
    ///     (dark: link Light3 #3259A3, bar Light2 #2A4A88) fail EVERY dark pair.
    /// </summary>
    [Fact]
    public void The_owners_accent_shades_fail_every_dark_pair()
    {
        var awt = AwtCard(ContrastTheme.Dark);
        Assert.All(AppColorContrast.SelectionRoutePairs(ContrastTheme.Dark, awt), pair =>
            Assert.False(AppColorContrast.Evaluate(pair, WcagContrast.ParseXamlColor("#2A4A88")).Passes));
        Assert.All(AppColorContrast.InlineLinkPairs(ContrastTheme.Dark, awt), pair =>
            Assert.False(AppColorContrast.Evaluate(pair, WcagContrast.ParseXamlColor("#3259A3")).Passes));
    }

    /// <summary>The pairs of a theme with the colors App.xaml states.</summary>
    private static List<ContrastResult> Results(ContrastTheme theme)
    {
        var app = AppDictionary(theme);
        var awt = AwtCard(theme);
        return
        [
            .. AppColorContrast.SelectionRoutePairs(theme, awt).Concat(AppColorContrast.InlineLinkPairs(theme, awt))
                .Select(pair => AppColorContrast.Evaluate(pair, ResolveAppColor(app, pair.Role.BrushKey)))
        ];
    }

    private static double Lowest(ContrastTheme theme, ContrastKind kind) =>
        Results(theme).Where(result => result.Pair.Role.Kind == kind).Min(result => result.Ratio);

    /// <summary>App.xaml's theme dictionary of a theme.</summary>
    private static XElement AppDictionary(ContrastTheme theme) =>
        XDocument.Parse(SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml"))
            .Descendants(Presentation + "ResourceDictionary.ThemeDictionaries")
            .Elements(Presentation + "ResourceDictionary")
            .Single(dictionary => (string?)dictionary.Attribute(Xaml + "Key") == theme.ToString());

    /// <summary>An app brush's color: its {StaticResource App*Color} in the same dictionary.</summary>
    private static ArgbColor ResolveAppColor(XElement dictionary, string brushKey)
    {
        var brush = dictionary.Elements(Presentation + "SolidColorBrush")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == brushKey);
        var colorKey = StaticResourceReference.Match((string?)brush.Attribute("Color") ?? "").Groups[1].Value;
        var color = dictionary.Elements(Presentation + "Color")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == colorKey);
        return WcagContrast.ParseXamlColor(color.Value.Trim());
    }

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
