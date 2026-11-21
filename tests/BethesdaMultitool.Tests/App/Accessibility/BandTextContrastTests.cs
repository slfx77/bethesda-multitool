using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     Text on the bands of the content lists keeps 4.5 to 1 (QUEST-DIALOGUE-UI R2-3; AppColorContrast.BandTextPairs):
///     WinUI's primary and secondary text and the app's link (App.xaml's AppLinkBrush), on a band over the pane, the
///     card and the Details body and on each under the pointer-over fill, at every backdrop GUI-CONTRAST-P1 composes.
///     The band is P1's constant (PropertyRowBanding.RowBandOpacity), no new color. P1's "selected row" link pairs
///     are R2-2's.
/// </summary>
public sealed class BandTextContrastTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly Regex StaticResourceReference = new(@"^\{StaticResource (\w+)\}$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>
    ///     Every pair passes; the lowest of each role on band + hover at our bound: dark secondary 4.61, link 4.77
    ///     (#5F5F5F, over the Details body: the fix pass's S5); light secondary 5.18, link 6.21 (#CCCCCC, over the
    ///     pane). 54 dark pairs, 36 light.
    /// </summary>
    [Fact]
    public void Text_on_a_band_and_under_the_pointer_keeps_four_and_a_half()
    {
        Assert.Equal(54, AppColorContrast.BandTextPairs(ContrastTheme.Dark, AwtCard(ContrastTheme.Dark)).Length);
        Assert.Equal(36, AppColorContrast.BandTextPairs(ContrastTheme.Light, AwtCard(ContrastTheme.Light)).Length);
        var failures = Themes.SelectMany(theme => Results(theme, null)).Where(result => !result.Passes)
            .Select(result => result.ToString()).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));

        Assert.Equal(4.61, Lowest(ContrastTheme.Dark, "TextFillColorSecondaryBrush"), 2);
        Assert.Equal(4.77, Lowest(ContrastTheme.Dark, "AppLinkBrush"), 2);
        Assert.Equal(5.18, Lowest(ContrastTheme.Light, "TextFillColorSecondaryBrush"), 2);
        Assert.Equal(6.21, Lowest(ContrastTheme.Light, "AppLinkBrush"), 2);
    }

    /// <summary>
    ///     Near miss: WinUI's tertiary text (#87FFFFFF dark, #72000000 light) as the secondary role fails on band +
    ///     hover, 3.08 dark (over the Details body) and 3.04 light (the band itself stays P1's 0.05).
    /// </summary>
    [Fact]
    public void Tertiary_text_on_a_band_fails()
    {
        var dark = Results(ContrastTheme.Dark, WcagContrast.ParseXamlColor("#87FFFFFF"));
        var light = Results(ContrastTheme.Light, WcagContrast.ParseXamlColor("#72000000"));

        Assert.Equal(3.08, dark.Where(result => !result.Passes).Min(result => result.Ratio), 2);
        Assert.Equal(3.04, light.Where(result => !result.Passes).Min(result => result.Ratio), 2);
        Assert.Equal(0.05, PropertyRowBanding.RowBandOpacity);
    }

    /// <summary>The pairs; <paramref name="secondary" /> replaces the secondary role's color (a near miss).</summary>
    private static List<ContrastResult> Results(ContrastTheme theme, ArgbColor? secondary)
    {
        var app = AppDictionary(theme);
        return
        [
            .. AppColorContrast.BandTextPairs(theme, AwtCard(theme)).Select(pair => AppColorContrast.Evaluate(pair,
                Foreground(pair.Role, theme, app, secondary)))
        ];
    }

    private static ArgbColor Foreground(ContrastRole role, ContrastTheme theme, XElement app, ArgbColor? secondary)
    {
        if (role.BrushKey == "TextFillColorSecondaryBrush" && secondary is { } replaced)
        {
            return replaced;
        }

        return AppColorContrast.BandTextForeground(role, theme) ?? ResolveAppColor(app, role.BrushKey);
    }

    private static double Lowest(ContrastTheme theme, string brushKey) =>
        Results(theme, null).Where(result => result.Pair.Role.BrushKey == brushKey).Min(result => result.Ratio);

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
