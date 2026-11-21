using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     A reply's text in the app's link color keeps 4.5 to 1 (QUEST-DIALOGUE-UI R2-4; AppColorContrast.ReplyTextPairs):
///     the reply lost its arrow and its text took App.xaml's AppReplyTextStyle (AppLinkBrush and an underline), the
///     link color only on what navigates (its Button's Click goes on). Under the text: the pane or the opened row's
///     selected fill, with or without a band, and the Button's own fill at rest, under the pointer and pressed, at
///     every backdrop GUI-CONTRAST-P1 composes.
/// </summary>
public sealed class ReplyTextContrastTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] Themes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly Regex StaticResourceReference = new(@"^\{StaticResource (\w+)\}$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>
    ///     Every pair passes: 36 dark, 24 light. The lowest: dark 4.92 (#99EBFF on #5D5D5D, a band over the selected
    ///     row under the pointer's fill, our bound), light 6.15 (#003E92 on #CBCBCB, a band over the selected row, our
    ///     bound); tools/reply_pairs.py of the package computes the same.
    /// </summary>
    [Fact]
    public void Reply_text_keeps_four_and_a_half_in_every_state()
    {
        Assert.Equal(36, AppColorContrast.ReplyTextPairs(ContrastTheme.Dark, AwtCard(ContrastTheme.Dark)).Length);
        Assert.Equal(24, AppColorContrast.ReplyTextPairs(ContrastTheme.Light, AwtCard(ContrastTheme.Light)).Length);
        var failures = Themes.SelectMany(theme => Results(theme, null)).Where(result => !result.Passes)
            .Select(result => result.ToString()).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));

        Assert.Equal(4.92, Results(ContrastTheme.Dark, null).Min(result => result.Ratio), 2);
        Assert.Equal(6.15, Results(ContrastTheme.Light, null).Min(result => result.Ratio), 2);
        Assert.Equal("AppLinkBrush", AppColorContrast.ReplyTextRole.BrushKey);
    }

    /// <summary>
    ///     Near miss, the owner's November 17 complaint: Windows' default accent #0078D4 as the reply's color fails
    ///     every pair, lowest 1.45 dark (on #5D5D5D) and 2.79 light (on #CBCBCB).
    /// </summary>
    [Fact]
    public void The_system_accent_as_the_reply_color_fails()
    {
        var accent = WcagContrast.ParseXamlColor("#FF0078D4");
        var dark = Results(ContrastTheme.Dark, accent);
        var light = Results(ContrastTheme.Light, accent);

        Assert.All(dark.Concat(light), result => Assert.False(result.Passes));
        Assert.Equal(1.45, dark.Min(result => result.Ratio), 2);
        Assert.Equal(2.79, light.Min(result => result.Ratio), 2);
    }

    /// <summary>
    ///     The reply's text takes its color and its underline from App.xaml's AppReplyTextStyle (fix list S2, S3): a
    ///     TextBlock style based on the Body style whose setters read AppLinkBrush by ThemeResource (so it follows its
    ///     own element's theme and High Contrast, as the status styles do) and draw the underline, a cue that is not
    ///     color (WCAG 1.4.1). Near misses: the style without its underline, and its color read by StaticResource.
    /// </summary>
    [Fact]
    public void The_reply_style_reads_the_link_by_theme_and_underlines()
    {
        var app = SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml");
        Assert.Empty(ReplyStyleFailures(app));

        var noUnderline = app.Replace("<Setter Property=\"TextDecorations\"", "<Setter Property=\"Tag\"",
            StringComparison.Ordinal);
        Assert.Equal("AppReplyTextStyle sets no TextDecorations Underline",
            Assert.Single(ReplyStyleFailures(noUnderline)));
        // The near miss: AppReplyTextStyle's own Foreground setter read by StaticResource (the first
        // AppLinkBrush value after the style's key; other styles read the brush too).
        const string ByTheme = "Value=\"{ThemeResource AppLinkBrush}\"";
        var key = app.IndexOf("x:Key=\"AppReplyTextStyle\"", StringComparison.Ordinal);
        var setter = key < 0 ? -1 : app.IndexOf(ByTheme, key, StringComparison.Ordinal);
        Assert.True(setter > key, "App.xaml's AppReplyTextStyle reads no AppLinkBrush by ThemeResource");
        var staticColor = app[..setter] + "Value=\"{StaticResource AppLinkBrush}\"" +
                          app[(setter + ByTheme.Length)..];
        Assert.Contains(ReplyStyleFailures(staticColor), failure => failure.Contains("Foreground",
            StringComparison.Ordinal));
    }

    /// <summary>What App.xaml's AppReplyTextStyle lacks, in words; empty when it is as R2-4 states it.</summary>
    private static List<string> ReplyStyleFailures(string xaml)
    {
        var style = XDocument.Parse(xaml).Root?.Element(Presentation + "Application.Resources")
            ?.Element(Presentation + "ResourceDictionary")?.Elements(Presentation + "Style")
            .SingleOrDefault(element => (string?)element.Attribute(Xaml + "Key") == "AppReplyTextStyle");
        if (style is null)
        {
            return ["App.xaml defines no AppReplyTextStyle"];
        }

        var failures = new List<string>();
        if ((string?)style.Attribute("TargetType") != "TextBlock"
            || (string?)style.Attribute("BasedOn") != "{StaticResource BodyTextBlockStyle}")
        {
            failures.Add("AppReplyTextStyle is not a TextBlock style based on BodyTextBlockStyle");
        }

        string? Setter(string property) => style.Elements(Presentation + "Setter")
            .Where(setter => (string?)setter.Attribute("Property") == property)
            .Select(setter => (string?)setter.Attribute("Value")).SingleOrDefault();
        if (Setter("Foreground") != "{ThemeResource " + AppColorContrast.ReplyTextRole.BrushKey + "}")
        {
            failures.Add("AppReplyTextStyle's Foreground is not {ThemeResource AppLinkBrush}");
        }

        if (Setter("TextDecorations") != "Underline")
        {
            failures.Add("AppReplyTextStyle sets no TextDecorations Underline");
        }

        return failures;
    }

    /// <summary>The pairs, in App.xaml's link color or in <paramref name="replaced" /> (a near miss).</summary>
    private static List<ContrastResult> Results(ContrastTheme theme, ArgbColor? replaced)
    {
        var link = replaced ?? ResolveAppColor(AppDictionary(theme), AppColorContrast.ReplyTextRole.BrushKey);
        return
        [
            .. AppColorContrast.ReplyTextPairs(theme, AwtCard(theme))
                .Select(pair => AppColorContrast.Evaluate(pair, link))
        ];
    }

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
