using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     App.xaml's theme block is the LAST merged dictionary of the application's resources (GUI-CONTRAST-P1B,
///     FIX-LIST.md M1), and the browser trees' indicator reads the app's own keys with WinUI's exact High Contrast
///     mapping (M3). A dictionary answers from its own keys, then from its merged dictionaries, the last declared
///     first, and only then from its ThemeDictionaries. Microsoft Learn, "ResourceDictionary and XAML resource
///     references": merged dictionaries "are checked in the inverse of the order in which they are declared", and
///     XamlControlsResources "should therefore be added to Application.Resources first so that it doesn't override any
///     other custom styles or resources in your app". With the block in the root's own ThemeDictionaries,
///     AwtTheme.xaml's XamlControlsResources answered every key WinUI also defines, and five overrides failed in the
///     window: the HyperlinkButton's foreground before GUI-CONTRAST-P1, the tree's bar, the list's bar, the
///     SelectorBar's pill and the inline Hyperlink (TestOutput/evidence-20261116/looks/TRIAGE-b39.md). A source
///     contract, CLAUDE.md's last resort: XAML resource lookup and control templates run only in the WinUI process;
///     App.xaml is compiled by no test. The colors are SelectionRouteContrastTests' and AppColorContrastTests'.
/// </summary>
public sealed class AppThemeBlockSourceContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] ThemeOrder = ["Dark", "Light", "HighContrast"];

    private const string AwtTheme = "ms-appx:///Slfx77.Multitool.WinUI/Styles/AwtTheme.xaml";

    /// <summary>The tree template's indicator key per visual state (WinUI's template maps its own keys so).</summary>
    private static readonly (string State, string Key)[] TreeIndicatorStates =
    [
        ("PointerOver", "AppSelectionIndicatorPointerOverBrush"),
        ("Pressed", "AppSelectionIndicatorPressedBrush"),
        ("Selected", "AppSelectionIndicatorBrush"),
        ("PointerOverSelected", "AppSelectionIndicatorPointerOverBrush"),
        ("PressedSelected", "AppSelectionIndicatorPressedBrush")
    ];

    /// <summary>
    ///     WinUI 2.3.6's HighContrast values of TreeViewItemSelectionIndicatorForeground, ...PointerOver and
    ///     ...Pressed (generic.xaml 5302 to 5304), which App.xaml's HighContrast copies for the tree's three keys.
    /// </summary>
    private static readonly (string Key, string SystemColor)[] TreeHighContrast =
    [
        ("AppSelectionIndicatorBrush", "{ThemeResource SystemColorHighlightColor}"),
        ("AppSelectionIndicatorPointerOverBrush", "{ThemeResource SystemColorButtonTextColor}"),
        ("AppSelectionIndicatorPressedBrush", "{ThemeResource SystemColorButtonTextColor}")
    ];

    private static string AppXaml => SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml");

    /// <summary>
    ///     The root has no ThemeDictionaries; its last merged dictionary is inline and holds Dark, Light and
    ///     HighContrast; AwtTheme.xaml (which brings XamlControlsResources) is merged before it. Near misses: the shape
    ///     the nineteen staged packages left (the block in the root's own ThemeDictionaries); AwtTheme merged after the
    ///     block.
    /// </summary>
    [Fact]
    public void The_theme_block_is_the_last_merged_dictionary_after_the_framework()
    {
        Assert.Empty(StructureFailures(AppXaml));

        const string before = "<Application xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
            + "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Application.Resources><ResourceDictionary>"
            + "<ResourceDictionary.MergedDictionaries><ResourceDictionary Source=\"" + AwtTheme + "\" />"
            + "</ResourceDictionary.MergedDictionaries><ResourceDictionary.ThemeDictionaries>"
            + "<ResourceDictionary x:Key=\"Dark\" /><ResourceDictionary x:Key=\"Light\" />"
            + "<ResourceDictionary x:Key=\"HighContrast\" /></ResourceDictionary.ThemeDictionaries>"
            + "</ResourceDictionary></Application.Resources></Application>";
        Assert.Contains("the root defines ThemeDictionaries of its own", StructureFailures(before));

        const string awtLast = "<Application xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
            + "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Application.Resources><ResourceDictionary>"
            + "<ResourceDictionary.MergedDictionaries><ResourceDictionary><ResourceDictionary.ThemeDictionaries>"
            + "<ResourceDictionary x:Key=\"Dark\" /><ResourceDictionary x:Key=\"Light\" />"
            + "<ResourceDictionary x:Key=\"HighContrast\" /></ResourceDictionary.ThemeDictionaries>"
            + "</ResourceDictionary>"
            + "<ResourceDictionary Source=\"" + AwtTheme + "\" /></ResourceDictionary.MergedDictionaries>"
            + "</ResourceDictionary></Application.Resources></Application>";
        Assert.Equal("the last merged dictionary has no ThemeDictionaries", Assert.Single(StructureFailures(awtLast)));
    }

    /// <summary>
    ///     The tree's indicator: its Fill and five state setters read App.xaml's own keys (the disabled two keep
    ///     WinUI's); in Dark and Light the pointer-over and pressed keys are the selection color, in HighContrast the
    ///     three are WinUI's own values. Near misses: the Selected setter as HEAD has it (WinUI's key); the
    ///     pointer-over key in HighContrast set to Highlight (the departure the first staging stated).
    /// </summary>
    [Fact]
    public void The_trees_indicator_reads_the_apps_keys_with_winuis_high_contrast_mapping()
    {
        var tabStyles = SourceContract.ReadAppSource("TabStyles.xaml");
        Assert.Empty(TreeTemplateFailures(tabStyles));
        Assert.Empty(TreeKeyFailures(AppXaml));

        var head = tabStyles.Replace("TreeViewItemForegroundSelected}\" />\n"
            + "                    <Setter Target=\"SelectionIndicator.Fill\"\n"
            + "                            Value=\"{ThemeResource AppSelectionIndicatorBrush}\" />",
            "TreeViewItemForegroundSelected}\" />\n"
            + "                    <Setter Target=\"SelectionIndicator.Fill\"\n"
            + "                            Value=\"{ThemeResource TreeViewItemSelectionIndicatorForeground}\" />",
            StringComparison.Ordinal);
        Assert.NotEqual(tabStyles, head);
        Assert.Equal("Selected reads {ThemeResource TreeViewItemSelectionIndicatorForeground}",
            Assert.Single(TreeTemplateFailures(head)));

        var app = AppXaml;
        var departure = app.Replace("<SolidColorBrush x:Key=\"AppSelectionIndicatorPointerOverBrush\"\n"
            + "                           Color=\"{ThemeResource SystemColorButtonTextColor}\" />",
            "<SolidColorBrush x:Key=\"AppSelectionIndicatorPointerOverBrush\"\n"
            + "                           Color=\"{ThemeResource SystemColorHighlightColor}\" />",
            StringComparison.Ordinal);
        Assert.NotEqual(app, departure);
        Assert.Equal("AppSelectionIndicatorPointerOverBrush in HighContrast is {ThemeResource "
            + "SystemColorHighlightColor}", Assert.Single(TreeKeyFailures(departure)));
    }

    /// <summary>
    ///     No AccentButtonForeground key in the theme block (M4): merged last it would reach every accent button and
    ///     draw its text in one color whatever the person's accent fill is (white on Windows' default dark accent
    ///     #60CDFF is 1.8 to 1). The accent button keeps WinUI's text until the fill and its text are pinned together.
    /// </summary>
    [Fact]
    public void The_theme_block_does_not_override_the_accent_buttons_text()
    {
        Assert.DoesNotContain("x:Key=\"AccentButtonForeground", AppXaml, StringComparison.Ordinal);
    }

    private static List<string> StructureFailures(string xaml)
    {
        var failures = new List<string>();
        var root = XDocument.Parse(xaml).Root!.Element(Presentation + "Application.Resources")!
            .Element(Presentation + "ResourceDictionary")!;
        if (root.Element(Presentation + "ResourceDictionary.ThemeDictionaries") is not null)
        {
            failures.Add("the root defines ThemeDictionaries of its own");
        }

        var merged = root.Element(Presentation + "ResourceDictionary.MergedDictionaries")?
            .Elements(Presentation + "ResourceDictionary").ToList() ?? [];
        if (merged.Count == 0)
        {
            failures.Add("the root merges no dictionary");
            return failures;
        }

        var last = merged[^1];
        var themes = last.Element(Presentation + "ResourceDictionary.ThemeDictionaries");
        if (last.Attribute("Source") is not null || themes is null)
        {
            failures.Add("the last merged dictionary has no ThemeDictionaries");
            return failures;
        }

        var keys = themes.Elements(Presentation + "ResourceDictionary")
            .Select(dictionary => (string?)dictionary.Attribute(Xaml + "Key")).ToList();
        if (!keys.SequenceEqual(ThemeOrder))
        {
            failures.Add("the theme block's dictionaries are " + string.Join(", ", keys));
        }

        if (!merged.Take(merged.Count - 1).Any(dictionary => (string?)dictionary.Attribute("Source") == AwtTheme))
        {
            failures.Add("AwtTheme.xaml is not merged before the theme block");
        }

        return failures;
    }

    private static List<string> TreeTemplateFailures(string tabStyles)
    {
        var style = XDocument.Parse(tabStyles).Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                               (string?)element.Attribute(Xaml + "Key") == "BrowserTreeViewItemStyle");
        var failures = new List<string>();
        var fill = (string?)style.Descendants()
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "SelectionIndicator").Attribute("Fill");
        if (fill != "{ThemeResource AppSelectionIndicatorBrush}")
        {
            failures.Add("SelectionIndicator's Fill is " + fill);
        }

        foreach (var state in style.Descendants().Where(element => element.Name.LocalName == "VisualState"))
        {
            var name = (string?)state.Attribute(Xaml + "Name") ?? "";
            var value = (string?)state.Descendants()
                .Where(element => element.Name.LocalName == "Setter")
                .SingleOrDefault(setter => (string?)setter.Attribute("Target") == "SelectionIndicator.Fill")
                ?.Attribute("Value");
            if (value is null || name.EndsWith("Disabled", StringComparison.Ordinal))
            {
                continue;
            }

            var expected = TreeIndicatorStates.SingleOrDefault(entry => entry.State == name).Key;
            if (value != "{ThemeResource " + expected + "}")
            {
                failures.Add($"{name} reads {value}");
            }
        }

        return failures;
    }

    private static List<string> TreeKeyFailures(string xaml)
    {
        var failures = new List<string>();
        var themes = XDocument.Parse(xaml).Descendants(Presentation + "ResourceDictionary.ThemeDictionaries")
            .Single().Elements(Presentation + "ResourceDictionary")
            .ToDictionary(dictionary => (string?)dictionary.Attribute(Xaml + "Key") ?? "", StringComparer.Ordinal);
        foreach (var theme in new[] { "Dark", "Light" })
        {
            foreach (var key in TreeHighContrast.Skip(1).Select(entry => entry.Key))
            {
                var redirect = themes[theme].Elements(Presentation + "StaticResource")
                    .SingleOrDefault(element => (string?)element.Attribute(Xaml + "Key") == key);
                if ((string?)redirect?.Attribute("ResourceKey") != "AppSelectionIndicatorBrush")
                {
                    failures.Add($"{key} in {theme} is not a StaticResource of AppSelectionIndicatorBrush");
                }
            }
        }

        foreach (var (key, systemColor) in TreeHighContrast)
        {
            var brush = themes["HighContrast"].Elements(Presentation + "SolidColorBrush")
                .SingleOrDefault(element => (string?)element.Attribute(Xaml + "Key") == key);
            var color = (string?)brush?.Attribute("Color");
            if (color != systemColor)
            {
                failures.Add($"{key} in HighContrast is {color}");
            }
        }

        return failures;
    }
}
