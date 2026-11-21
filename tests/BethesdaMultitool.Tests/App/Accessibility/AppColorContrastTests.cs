using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The app's own link and selection colors stay at WCAG AA (GUI-CONTRAST package 1, design section C, items 1 to
///     8), strict from the first day: every pair of AppColorContrast meets its threshold with the colors App.xaml
///     states; every App*Color has a role; Dark, Light and HighContrast hold the same keys; HighContrast holds system
///     colors only; the WinUI keys are redirected to the app's brushes; the link styles are in place; the WinUI
///     version the constants were read from is the one BMT's lock file restores; and the source scan finds no color
///     that bypasses the roles. Each check is a function over the parsed files, so every near miss runs on the real
///     text with one change. App.xaml and AwtTheme.xaml are read through SourceContract.ReadSource (App.xaml is
///     outside App/, which ReadAppSource indexes; AwtTheme.xaml is in the Shared submodule).
/// </summary>
public sealed class AppColorContrastTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly ContrastTheme[] StatedThemes = [ContrastTheme.Dark, ContrastTheme.Light];
    private static readonly string[] DarkMeasuredStack =
        ["#232323", "#2E2E2E", "#303030", "#363636", "#3B3B3B", "#393939", "#474747"];
    private static readonly string[] DarkBoundStack =
        ["#3A3A3A", "#444444", "#464646", "#4C4C4C", "#4F4F4F", "#4E4E4E", "#5B5B5B"];
    private static readonly string[] LightBoundStack =
        ["#DCDCDC", "#F5F5F5", "#D4D4D4", "#E5E5E5", "#F2F2F2", "#EAEAEA", "#DBDBDB"];
    private static readonly HashSet<string> WinUiKeyNames =
        AppColorContrast.WinUiKeys.Select(redirect => redirect.WinUiKey).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    ///     Keys App.xaml's Dark and Light override that WinUI defines in its own HighContrast dictionary (generic.xaml
    ///     3348 to 3351): App.xaml's HighContrast must not hold them, so WinUI's own mapping of the accent button's
    ///     states stays (fix pass M1).
    /// </summary>
    private static readonly HashSet<string> WinUiHighContrastKeyNames = new(StringComparer.Ordinal)
    {
        "AccentButtonForeground",
        "AccentButtonForegroundPointerOver",
        "AccentButtonForegroundPressed",
        "AccentButtonForegroundDisabled"
    };

    /// <summary>The status styles of App.xaml's root: key, target type, property and its WinUI brush.</summary>
    private static readonly (string Key, string TargetType, string Property, string Brush)[] StatusStyles =
    [
        ("AppCautionIconStyle", "FontIcon", "Foreground", "SystemFillColorCautionBrush"),
        ("AppSuccessIconStyle", "FontIcon", "Foreground", "SystemFillColorSuccessBrush"),
        ("AppCautionPanelStyle", "Border", "Background", "SystemFillColorCautionBackgroundBrush"),
        ("AppSuccessPanelStyle", "Border", "Background", "SystemFillColorSuccessBackgroundBrush")
    ];

    /// <summary>
    ///     The text styles of App.xaml's root (LIGHT-THEME-FIX): key, target type, the ramp style it is BasedOn (none
    ///     for the plain text and the icon) and its WinUI text brush.
    /// </summary>
    private static readonly (string Key, string TargetType, string? BasedOn, string Brush)[] TextStyles =
    [
        ("AppSecondaryTextStyle", "TextBlock", null, "TextFillColorSecondaryBrush"),
        ("AppSecondaryBodyTextStyle", "TextBlock", "BodyTextBlockStyle", "TextFillColorSecondaryBrush"),
        ("AppSecondaryCaptionTextStyle", "TextBlock", "CaptionTextBlockStyle", "TextFillColorSecondaryBrush"),
        ("AppPrimaryCaptionTextStyle", "TextBlock", "CaptionTextBlockStyle", "TextFillColorPrimaryBrush"),
        ("AppSecondaryIconStyle", "FontIcon", null, "TextFillColorSecondaryBrush")
    ];

    private static readonly Regex StaticResourceReference = new(@"^\{StaticResource (\w+)\}$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex SystemColorReference = new(@"^\{ThemeResource SystemColor\w+Color\}$",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex KeyDefinition = new(@"x:Key=""([^""]+)""",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex HyperlinkButtonStyle = new(
        @"new\s+Style\s*\(\s*typeof\s*\(\s*HyperlinkButton\s*\)\s*\)",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static string AppXaml => SourceContract.ReadSource("src", "BethesdaMultitool", "App.xaml");

    private static string AwtThemeXaml => SourceContract.ReadSource(
        "shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI", "Styles", "AwtTheme.xaml");

    private static string ProjectRoot => Path.Combine(SourceContract.RepoRoot, "src", "BethesdaMultitool");

    /// <summary>
    ///     Item 1: every pair meets its threshold, the state fill composited for PointerOver and Pressed, at the
    ///     measured backdrops and at our bound. 84 dark pairs (3 backdrops x (4 link roles x 6 surfaces + 4 selection
    ///     surfaces)) and 56 light ones (2 backdrops).
    /// </summary>
    [Fact]
    public void Every_pair_meets_its_threshold_in_every_state()
    {
        var app = ThemeDictionaries(AppXaml);
        var awt = ThemeDictionaries(AwtThemeXaml);

        Assert.Equal(84, AppColorContrast.Pairs(ContrastTheme.Dark, AwtCard(awt, ContrastTheme.Dark)).Length);
        Assert.Equal(56, AppColorContrast.Pairs(ContrastTheme.Light, AwtCard(awt, ContrastTheme.Light)).Length);
        var failures = PairFailures(app, awt);
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    /// <summary>
    ///     Item 1's near misses, the colors the design rejected: dark pressed #60CDFF (4.08 on the Details header with
    ///     its fill at our bound), light pressed #005FB8 (4.05 on the selected row with its fill), dark selection
    ///     indicator #2A4A88, the owner's accent shade (1.02). The message names role, state, theme, base, surface,
    ///     both colors and the ratio.
    /// </summary>
    [Fact]
    public void Pairs_fail_on_the_colors_the_design_rejected()
    {
        var awt = ThemeDictionaries(AwtThemeXaml);

        var darkPressed = PairFailures(ThemeDictionaries(Replaced(AppXaml,
            "<Color x:Key=\"AppLinkPressedColor\">#FF8AE0FF</Color>",
            "<Color x:Key=\"AppLinkPressedColor\">#FF60CDFF</Color>")), awt);
        Assert.Contains(darkPressed, failure => failure.StartsWith("AppLinkPressedBrush (Pressed, Dark) on Details "
            + "header + Pressed fill over our bound", StringComparison.Ordinal) && failure.Contains(
            "#60CDFF on #565656 = 4.08, needs 4.5", StringComparison.Ordinal));

        var lightPressed = PairFailures(ThemeDictionaries(Replaced(AppXaml,
            "<Color x:Key=\"AppLinkPressedColor\">#FF00529E</Color>",
            "<Color x:Key=\"AppLinkPressedColor\">#FF005FB8</Color>")), awt);
        Assert.Contains(lightPressed, failure => failure.StartsWith("AppLinkPressedBrush (Pressed, Light)",
            StringComparison.Ordinal) && failure.Contains("#005FB8 on #CFCFCF = 4.05", StringComparison.Ordinal));

        var darkSelection = PairFailures(ThemeDictionaries(Replaced(AppXaml,
            "<Color x:Key=\"AppSelectionIndicatorColor\">#FF60CDFF</Color>",
            "<Color x:Key=\"AppSelectionIndicatorColor\">#FF2A4A88</Color>")), awt);
        Assert.Contains(darkSelection, failure => failure.StartsWith("AppSelectionIndicatorBrush (Rest, Dark)",
            StringComparison.Ordinal) && failure.Contains("#2A4A88 on #4D4D4D = 1.02, needs 3.0",
            StringComparison.Ordinal));
        Assert.DoesNotContain(darkSelection, failure => failure.Contains(", Light)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The stacks are composed, not literals (design S2): the AwtTheme card over each backdrop, WinUI's fills and
    ///     PropertyRowBanding's two opacities give the design's surfaces (measure/rev2-states.txt): pane, card,
    ///     selected row, Details body, Details header, band, section header.
    /// </summary>
    [Fact]
    public void Stacks_compose_the_designs_surfaces_from_AwtTheme_and_the_banding()
    {
        var awt = ThemeDictionaries(AwtThemeXaml);

        Assert.Equal(0.05, PropertyRowBanding.RowBandOpacity);
        Assert.Equal(0.12, PropertyRowBanding.SectionHeaderOpacity);
        Assert.Equal(DarkMeasuredStack, StackColors(awt, ContrastTheme.Dark, "#262626"));
        Assert.Equal(DarkBoundStack, StackColors(awt, ContrastTheme.Dark, "#545454"));
        Assert.Equal(LightBoundStack, StackColors(awt, ContrastTheme.Light, "#D0D0D0"));
    }

    /// <summary>
    ///     Item 2: every App*Color of Dark and Light is a role's color and every role has a pair. Near miss: an
    ///     AppLinkVisitedColor added without a role.
    /// </summary>
    [Fact]
    public void Every_app_color_has_a_role_and_every_role_a_pair()
    {
        Assert.Empty(RoleFailures(ThemeDictionaries(AppXaml)));

        var visited = RoleFailures(ThemeDictionaries(Replaced(AppXaml,
            "<Color x:Key=\"AppLinkColor\">#FF99EBFF</Color>",
            "<Color x:Key=\"AppLinkColor\">#FF99EBFF</Color>\n"
            + "<Color x:Key=\"AppLinkVisitedColor\">#FF99EBFF</Color>")));
        Assert.Equal("AppLinkVisitedColor in Dark has no role", Assert.Single(visited));
    }

    /// <summary>
    ///     Item 3: Dark and Light hold the same keys, each once; HighContrast holds every key of theirs but the
    ///     App*Color values (read only inside App.xaml, item 6), the WinUI redirects and the keys WinUI defines in its
    ///     own HighContrast dictionary (item 4). Near misses:
    ///     AppLinkPressedBrush missing from Light; CardBackgroundAltBrush missing from HighContrast.
    /// </summary>
    [Fact]
    public void Dark_light_and_high_contrast_hold_the_same_keys()
    {
        Assert.Empty(KeyParityFailures(ThemeDictionaries(AppXaml)));

        var noLightPressed = ThemeDictionaries(AppXaml);
        Assert.Equal(1, noLightPressed["Light"].RemoveAll(entry => entry.Key == "AppLinkPressedBrush"));
        Assert.Contains("AppLinkPressedBrush in Dark, not in Light", KeyParityFailures(noLightPressed));

        var noHighContrastCard = ThemeDictionaries(AppXaml);
        Assert.Equal(1, noHighContrastCard["HighContrast"].RemoveAll(entry => entry.Key == "CardBackgroundAltBrush"));
        Assert.Contains("CardBackgroundAltBrush not in HighContrast", KeyParityFailures(noHighContrastCard));
    }

    /// <summary>
    ///     Item 4: HighContrast holds only SolidColorBrushes of {ThemeResource SystemColor...Color}, no Opacity, and
    ///     none of the WinUI keys: neither a redirect nor a key WinUI defines in its own HighContrast dictionary
    ///     (WinUI's own high-contrast mapping stays). Near misses: HyperlinkForeground added to HighContrast;
    ///     AccentButtonForegroundPressed added there (it made a pressed accent button's text HighlightText on
    ///     ButtonFace); a literal #FF0000FF there.
    /// </summary>
    [Fact]
    public void High_contrast_holds_system_colors_only()
    {
        Assert.Empty(HighContrastFailures(ThemeDictionaries(AppXaml)));

        var redirected = ThemeDictionaries(AppXaml);
        redirected["HighContrast"].Add(new Entry("HyperlinkForeground", "StaticResource", null, "AppLinkBrush", false));
        Assert.Contains("HyperlinkForeground in HighContrast is a WinUI key", HighContrastFailures(redirected));

        var accent = ThemeDictionaries(AppXaml);
        accent["HighContrast"].Add(new Entry("AccentButtonForegroundPressed", "SolidColorBrush",
            "{ThemeResource SystemColorHighlightTextColor}", null, false));
        Assert.Equal("AccentButtonForegroundPressed in HighContrast is a WinUI key",
            Assert.Single(HighContrastFailures(accent)));

        var literal = ThemeDictionaries(Replaced(AppXaml,
            "<SolidColorBrush x:Key=\"AppLinkDisabledBrush\"\n                           Color=\"{ThemeResource "
            + "SystemColorGrayTextColor}\" />",
            "<SolidColorBrush x:Key=\"AppLinkDisabledBrush\" Color=\"#FF0000FF\" />"));
        Assert.Contains("AppLinkDisabledBrush in HighContrast is not a system color: #FF0000FF",
            HighContrastFailures(literal));
    }

    /// <summary>
    ///     Item 5: Dark and Light redirect each WinUI key to its app brush. Near miss: HyperlinkForegroundPressed
    ///     missing from Dark.
    /// </summary>
    [Fact]
    public void Dark_and_light_redirect_every_winui_key()
    {
        Assert.Equal(14, AppColorContrast.WinUiKeys.Length);
        Assert.Empty(RedirectFailures(ThemeDictionaries(AppXaml)));

        var missing = ThemeDictionaries(AppXaml);
        Assert.Equal(1, missing["Dark"].RemoveAll(entry => entry.Key == "HyperlinkForegroundPressed"));
        Assert.Equal("HyperlinkForegroundPressed is not redirected in Dark", Assert.Single(RedirectFailures(missing)));
    }

    /// <summary>
    ///     Item 6: App.xaml's root holds AppLinkButtonStyle (BasedOn DefaultHyperlinkButtonStyle, Foreground
    ///     {ThemeResource AppLinkBrush}) and the implicit HyperlinkButton style BasedOn it. Near miss: the implicit
    ///     style removed.
    /// </summary>
    [Fact]
    public void App_xaml_holds_the_link_style_and_the_implicit_style()
    {
        Assert.Empty(StyleFailures(AppXaml));

        var noImplicit = Replaced(AppXaml,
            "<Style TargetType=\"HyperlinkButton\"\n             BasedOn=\"{StaticResource AppLinkButtonStyle}\" />",
            "");
        Assert.Equal("the implicit HyperlinkButton style is defined 0 times",
            Assert.Single(StyleFailures(noImplicit)));
    }

    /// <summary>
    ///     The dependency dialog's status colors (fix pass S1): App.xaml's root holds the four status styles, each a
    ///     {ThemeResource} setter of WinUI's InfoBar brush, so the icon and the panel follow their element's theme;
    ///     DependencyDialogHelper.cs names no SystemFillColor key where it reads Application.Current.Resources (that
    ///     gives the application's theme of the moment). Near misses: a status style removed; the first staging's
    ///     code, which read the brushes themselves.
    /// </summary>
    [Fact]
    public void Status_colors_follow_the_elements_theme_through_styles()
    {
        Assert.Empty(StatusStyleFailures(AppXaml));
        Assert.Empty(StatusBrushReadFailures(SourceContract.ReadAppSource("DependencyDialogHelper.cs")));

        var noPanel = Replaced(AppXaml, "<Style x:Key=\"AppCautionPanelStyle\"",
            "<Style x:Key=\"AppCautionPanelGone\"");
        Assert.Equal("AppCautionPanelStyle is not a Border style with Background {ThemeResource "
            + "SystemFillColorCautionBackgroundBrush}", Assert.Single(StatusStyleFailures(noPanel)));

        const string firstStaging = "Foreground = ThemeBrush(isMissing ? \"SystemFillColorCautionBrush\" : "
            + "\"SystemFillColorSuccessBrush\")\n"
            + "private static Brush ThemeBrush(string key) => (Brush)Application.Current.Resources[key];\n";
        Assert.Equal(2, StatusBrushReadFailures(firstStaging).Count);
    }

    /// <summary>
    ///     Text drawn in code in a text color (LIGHT-THEME-FIX): App.xaml's root holds the five text styles, each a
    ///     {ThemeResource} setter of WinUI's text brush, so a text follows its own element's theme as the status
    ///     styles do. The brush the code read before was the application's theme, the system's: WinUI's Dark
    ///     secondary over the light pane #F6F6F6 is 1.06 (the look of November 21 measured 1.03 to 1.26 in the
    ///     window), its Light secondary there 6.00. Near miss: a style removed.
    /// </summary>
    [Fact]
    public void Text_drawn_in_code_follows_its_elements_theme_through_styles()
    {
        Assert.Empty(TextStyleFailures(AppXaml));
        var pane = WcagContrast.ParseXamlColor("#F6F6F6");
        Assert.Equal(1.06, WcagContrast.Ratio(WcagContrast.Over(
            AppColorContrast.TextFillColorSecondary(ContrastTheme.Dark), pane), pane), 2);
        Assert.Equal(6.00, WcagContrast.Ratio(WcagContrast.Over(
            AppColorContrast.TextFillColorSecondary(ContrastTheme.Light), pane), pane), 2);

        var noIcon = Replaced(AppXaml, "<Style x:Key=\"AppSecondaryIconStyle\"",
            "<Style x:Key=\"AppSecondaryIconGone\"");
        Assert.Equal("AppSecondaryIconStyle is not a FontIcon style with Foreground {ThemeResource "
            + "TextFillColorSecondaryBrush}", Assert.Single(TextStyleFailures(noIcon)));
    }

    /// <summary>
    ///     Item 6: no file under App/ defines a WinUI key of the list or an App* key (they live in App.xaml only), and
    ///     no file under App/ names an App*Color (theme-local values, absent from HighContrast). Near misses: a
    ///     HyperlinkButtonForeground brush added to TabStyles.xaml; a code file reading AppLinkColor.
    /// </summary>
    [Fact]
    public void No_app_file_defines_the_keys_or_reads_an_app_color()
    {
        var files = AppFiles();
        var appColors = AppColorKeys(ThemeDictionaries(AppXaml));
        Assert.Equal(5, appColors.Count);
        Assert.Empty(KeyDefinitionFailures(files));
        Assert.Empty(AppColorReadFailures(files, appColors));

        var tabStyles = ("App/Styles/TabStyles.xaml",
            "<ResourceDictionary><SolidColorBrush x:Key=\"HyperlinkButtonForeground\" Color=\"#FF75BEFF\" />"
            + "</ResourceDictionary>");
        Assert.Equal("App/Styles/TabStyles.xaml defines HyperlinkButtonForeground",
            Assert.Single(KeyDefinitionFailures([tabStyles])));
        var reader = ("App/Tabs/Reader.cs", "var color = (Color)Application.Current.Resources[\"AppLinkColor\"];");
        Assert.Equal("App/Tabs/Reader.cs names AppLinkColor", Assert.Single(AppColorReadFailures([reader], appColors)));
    }

    /// <summary>
    ///     Item 6, a source pin (code that cannot run headless: CLAUDE.md's last resort): InlineLinkStyle is BasedOn
    ///     AppLinkButtonStyle, and no code under App/ builds a HyperlinkButton style without a BasedOn in the same
    ///     initializer. Near miss: SingleFileTab.Display.cs's style built without BasedOn.
    /// </summary>
    [Fact]
    public void Code_built_link_styles_are_based_on_the_app_link_style()
    {
        var display = SourceContract.ReadAppSource("SingleFileTab.Display.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "BasedOn = (Style)Application.Current.Resources[\"AppLinkButtonStyle\"]",
            SourceContract.Extract(display, "private static Style BuildInlineLinkStyle()", "#region Coverage Tab"));
        Assert.Empty(StyleInitializerFailures(AppFiles()));

        var unbased = Replaced(display,
            "new Style(typeof(HyperlinkButton))\n        {\n            BasedOn = "
            + "(Style)Application.Current.Resources[\"AppLinkButtonStyle\"]\n        };",
            "new Style(typeof(HyperlinkButton));");
        Assert.Equal("App/Tabs/SingleFile/SingleFileTab.Display.cs builds a HyperlinkButton style without BasedOn",
            Assert.Single(StyleInitializerFailures([("App/Tabs/SingleFile/SingleFileTab.Display.cs", unbased)])));
    }

    /// <summary>
    ///     Item 7, the pin (design S1): the constants were read from Microsoft.WindowsAppSDK.WinUI 2.3.6, the version
    ///     BMT's lock file resolves for the Windows target. Near miss: a lock refresh to another WinUI version. (The
    ///     1.8.260204000 entries of the same file belong to another dependency path and are not the one read.)
    /// </summary>
    [Fact]
    public void The_winui_version_the_constants_come_from_is_the_restored_one()
    {
        Assert.Null(PinFailure(SourceContract.ReadSource("src", "BethesdaMultitool", "packages.lock.json")));

        const string refreshed = "{\"version\": 1, \"dependencies\": {\"net10.0-windows10.0.19041\": "
            + "{\"Microsoft.WindowsAppSDK.WinUI\": {\"type\": \"Transitive\", \"resolved\": \"2.4.0\"}}}}";
        var failure = PinFailure(refreshed);
        Assert.NotNull(failure);
        Assert.Contains("2.4.0", failure, StringComparison.Ordinal);
        Assert.Contains("19006, 23029, 24911 to 24952, 27546, 36904", failure, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Item 8: the source scan of App.xaml and App/ finds nothing outside contrast-allow.txt, and every row of the
    ///     list still matches (a row that no longer matches fails, so the list only shrinks).
    /// </summary>
    [Fact]
    public void The_source_scan_finds_nothing_outside_its_allow_list()
    {
        var hits = ContrastSourceScanner.ScannedFiles(ProjectRoot)
            .SelectMany(path => ContrastSourceScanner.Scan(
                Path.GetRelativePath(ProjectRoot, path).Replace('\\', '/'), SourceContract.ReadSourceFile(path)))
            .ToList();
        var allow = SourceContract.ReadSource("tests", "BethesdaMultitool.Tests", "App", "Accessibility",
            "contrast-allow.txt");

        var failures = AllowListFailures(hits, allow);
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    /// <summary>
    ///     The allow list's own rule: a row allows exactly its count of hits (file, rule, token), so a hit outside
    ///     it fails, one more of an allowed token fails (fix pass N1), and a row matching fewer hits than its count
    ///     fails (the list only shrinks).
    /// </summary>
    [Fact]
    public void The_allow_list_fails_on_a_new_hit_one_more_hit_and_a_stale_row()
    {
        const string allow = "# comment\nApp/A.cs|R3|Colors.Gray|1|a stroke\n";
        var gray = new ContrastSourceScanner.Hit("App/A.cs", "R3", "Colors.Gray", 4);
        var secondGray = new ContrastSourceScanner.Hit("App/A.cs", "R3", "Colors.Gray", 12);
        var orange = new ContrastSourceScanner.Hit("App/A.cs", "R3", "Colors.Orange", 9);

        Assert.Empty(AllowListFailures([gray], allow));
        Assert.Equal("App/A.cs:9 R3 Colors.Orange is not in contrast-allow.txt",
            Assert.Single(AllowListFailures([gray, orange], allow)));
        Assert.Equal("contrast-allow.txt row App/A.cs|R3|Colors.Gray allows 1 hit(s), the scan finds 2",
            Assert.Single(AllowListFailures([gray, secondGray], allow)));
        Assert.Equal("contrast-allow.txt row App/A.cs|R3|Colors.Gray allows 1 hit(s), the scan finds 0",
            Assert.Single(AllowListFailures([], allow)));
    }

    private sealed record Entry(string Key, string Element, string? Color, string? ResourceKey, bool HasOpacity);

    private static Dictionary<string, List<Entry>> ThemeDictionaries(string xaml)
    {
        var result = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
        foreach (var dictionary in XDocument.Parse(xaml)
                     .Descendants(Presentation + "ResourceDictionary.ThemeDictionaries")
                     .Elements(Presentation + "ResourceDictionary"))
        {
            result[(string?)dictionary.Attribute(Xaml + "Key") ?? ""] = [.. dictionary.Elements().Select(ToEntry)];
        }

        return result;
    }

    private static Entry ToEntry(XElement element)
    {
        var name = element.Name.LocalName;
        var color = name == "Color" ? element.Value.Trim() : (string?)element.Attribute("Color");
        return new Entry((string?)element.Attribute(Xaml + "Key") ?? "", name, color,
            (string?)element.Attribute("ResourceKey"), element.Attribute("Opacity") is not null);
    }

    private static string Replaced(string text, string old, string replacement)
    {
        Assert.Equal(1, SourceContract.CountOccurrences(text, old));
        return text.Replace(old, replacement, StringComparison.Ordinal);
    }

    /// <summary>The App*Color a brush of the theme takes ({StaticResource X}), or null.</summary>
    private static string? ColorKeyOf(List<Entry> dictionary, string brushKey)
    {
        var brush = dictionary.Find(entry => entry.Key == brushKey && entry.Element == "SolidColorBrush");
        var reference = brush?.Color is { } value ? StaticResourceReference.Match(value) : Match.Empty;
        return reference.Success ? reference.Groups[1].Value : null;
    }

    /// <summary>A brush's color: a literal, or the Color element it references in the same dictionary.</summary>
    private static ArgbColor? ResolveColor(List<Entry> dictionary, string brushKey)
    {
        var colorKey = ColorKeyOf(dictionary, brushKey);
        var text = colorKey is null
            ? dictionary.Find(entry => entry.Key == brushKey && entry.Element == "SolidColorBrush")?.Color
            : dictionary.Find(entry => entry.Key == colorKey && entry.Element == "Color")?.Color;
        return WcagContrast.TryParseXamlColor(text, out var color) ? color : null;
    }

    private static ArgbColor AwtCard(Dictionary<string, List<Entry>> awt, ContrastTheme theme) =>
        ResolveColor(awt[theme.ToString()], "CardBackgroundBrush")
        ?? throw new InvalidOperationException($"AwtTheme.xaml has no CardBackgroundBrush color in {theme}.");

    private static string[] StackColors(Dictionary<string, List<Entry>> awt, ContrastTheme theme, string baseColor) =>
    [
        .. AppColorContrast.Stack(theme, AwtCard(awt, theme), WcagContrast.ParseXamlColor(baseColor))
            .Select(surface => surface.Color.ToString())
    ];

    private static List<string> AppColorKeys(Dictionary<string, List<Entry>> app) =>
    [
        .. StatedThemes.SelectMany(theme => app[theme.ToString()])
            .Where(entry => entry.Element == "Color" && entry.Key.StartsWith("App", StringComparison.Ordinal))
            .Select(entry => entry.Key).Distinct(StringComparer.Ordinal)
    ];

    private static List<string> PairFailures(Dictionary<string, List<Entry>> app, Dictionary<string, List<Entry>> awt)
    {
        var failures = new List<string>();
        foreach (var theme in StatedThemes)
        {
            var dictionary = app[theme.ToString()];
            foreach (var pair in AppColorContrast.Pairs(theme, AwtCard(awt, theme)))
            {
                if (ResolveColor(dictionary, pair.Role.BrushKey) is not { } color)
                {
                    failures.Add($"{pair.Role.BrushKey} has no color in {theme}");
                    continue;
                }

                var result = AppColorContrast.Evaluate(pair, color);
                if (!result.Passes)
                {
                    failures.Add(result.ToString());
                }
            }
        }

        return [.. failures.Distinct(StringComparer.Ordinal)];
    }

    private static List<string> RoleFailures(Dictionary<string, List<Entry>> app)
    {
        var failures = new List<string>();
        var gray = WcagContrast.ParseXamlColor("#80808080");
        foreach (var theme in StatedThemes)
        {
            var dictionary = app[theme.ToString()];
            var roleColors = new HashSet<string>(StringComparer.Ordinal);
            foreach (var role in AppColorContrast.Roles)
            {
                if (ColorKeyOf(dictionary, role.BrushKey) is { } colorKey)
                {
                    roleColors.Add(colorKey);
                }
                else
                {
                    failures.Add($"{role.BrushKey} in {theme} takes no App*Color");
                }

                if (!AppColorContrast.Pairs(theme, gray).Any(pair => pair.Role == role))
                {
                    failures.Add($"{role.BrushKey} has no pair in {theme}");
                }
            }

            failures.AddRange(dictionary
                .Where(entry => entry.Element == "Color" && entry.Key.StartsWith("App", StringComparison.Ordinal))
                .Where(entry => !roleColors.Contains(entry.Key))
                .Select(entry => $"{entry.Key} in {theme} has no role"));
        }

        return failures;
    }

    private static List<string> KeyParityFailures(Dictionary<string, List<Entry>> app)
    {
        var failures = new List<string>();
        foreach (var (theme, entries) in app)
        {
            failures.AddRange(entries.GroupBy(entry => entry.Key, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => $"{group.Key} is defined twice in {theme}"));
        }

        var dark = app["Dark"].Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var light = app["Light"].Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var highContrast = app["HighContrast"].Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        failures.AddRange(dark.Except(light).Select(key => $"{key} in Dark, not in Light"));
        failures.AddRange(light.Except(dark).Select(key => $"{key} in Light, not in Dark"));
        failures.AddRange(app["Dark"]
            .Where(entry => entry.Element != "Color" && !IsWinUiKey(entry.Key))
            .Where(entry => !highContrast.Contains(entry.Key))
            .Select(entry => $"{entry.Key} not in HighContrast"));
        failures.AddRange(highContrast.Except(dark).Select(key => $"{key} in HighContrast only"));
        return failures;
    }

    /// <summary>A WinUI key App.xaml's Dark and Light take: a redirect, or one WinUI's HighContrast defines.</summary>
    private static bool IsWinUiKey(string key) =>
        WinUiKeyNames.Contains(key) || WinUiHighContrastKeyNames.Contains(key);

    private static List<string> HighContrastFailures(Dictionary<string, List<Entry>> app)
    {
        var failures = new List<string>();
        foreach (var entry in app["HighContrast"])
        {
            if (IsWinUiKey(entry.Key))
            {
                failures.Add($"{entry.Key} in HighContrast is a WinUI key");
            }
            else if (entry.Element != "SolidColorBrush")
            {
                failures.Add($"{entry.Key} in HighContrast is a {entry.Element}");
            }
            else if (entry.HasOpacity)
            {
                failures.Add($"{entry.Key} in HighContrast has an Opacity");
            }
            else if (entry.Color is null || !SystemColorReference.IsMatch(entry.Color))
            {
                failures.Add($"{entry.Key} in HighContrast is not a system color: {entry.Color}");
            }
        }

        return failures;
    }

    private static List<string> RedirectFailures(Dictionary<string, List<Entry>> app)
    {
        var failures = new List<string>();
        foreach (var theme in StatedThemes)
        {
            foreach (var redirect in AppColorContrast.WinUiKeys)
            {
                var entry = app[theme.ToString()].Find(candidate => candidate.Key == redirect.WinUiKey);
                if (entry is null)
                {
                    failures.Add($"{redirect.WinUiKey} is not redirected in {theme}");
                }
                else if (entry.Element != "StaticResource" || entry.ResourceKey != redirect.AppBrushKey)
                {
                    failures.Add($"{redirect.WinUiKey} in {theme} is not a StaticResource of {redirect.AppBrushKey}");
                }
            }
        }

        return failures;
    }

    private static List<string> StatusStyleFailures(string xaml)
    {
        var styles = XDocument.Parse(xaml).Root?.Element(Presentation + "Application.Resources")
            ?.Element(Presentation + "ResourceDictionary")?.Elements(Presentation + "Style").ToList() ?? [];
        return
        [
            .. StatusStyles.Where(status => !styles.Exists(style =>
                    (string?)style.Attribute(Xaml + "Key") == status.Key
                    && (string?)style.Attribute("TargetType") == status.TargetType
                    && style.Elements(Presentation + "Setter").Any(setter =>
                        (string?)setter.Attribute("Property") == status.Property
                        && (string?)setter.Attribute("Value") == "{ThemeResource " + status.Brush + "}")))
                .Select(status => $"{status.Key} is not a {status.TargetType} style with {status.Property} "
                    + $"{{ThemeResource {status.Brush}}}")
        ];
    }

    private static List<string> TextStyleFailures(string xaml)
    {
        var styles = XDocument.Parse(xaml).Root?.Element(Presentation + "Application.Resources")
            ?.Element(Presentation + "ResourceDictionary")?.Elements(Presentation + "Style").ToList() ?? [];
        var failures = new List<string>();
        foreach (var (key, targetType, basedOn, brush) in TextStyles)
        {
            var basedOnValue = basedOn is null ? null : "{StaticResource " + basedOn + "}";
            var found = styles.Exists(style => (string?)style.Attribute(Xaml + "Key") == key
                && (string?)style.Attribute("TargetType") == targetType
                && (string?)style.Attribute("BasedOn") == basedOnValue
                && style.Elements(Presentation + "Setter").Any(setter =>
                    (string?)setter.Attribute("Property") == "Foreground"
                    && (string?)setter.Attribute("Value") == "{ThemeResource " + brush + "}"));
            if (!found)
            {
                var ramp = basedOn is null ? "" : " BasedOn " + basedOn;
                failures.Add($"{key} is not a {targetType} style{ramp} with Foreground {{ThemeResource {brush}}}");
            }
        }

        return failures;
    }

    /// <summary>Every SystemFillColor key a file names when it also reads Application.Current.Resources.</summary>
    private static List<string> StatusBrushReadFailures(string source)
    {
        if (!source.Contains("Application.Current.Resources", StringComparison.Ordinal))
        {
            return [];
        }

        return
        [
            .. Regex.Matches(source, @"""(SystemFillColor\w*)""")
                .Select(match => $"DependencyDialogHelper.cs reads {match.Groups[1].Value} from the application")
        ];
    }

    private static List<string> StyleFailures(string xaml)
    {
        var failures = new List<string>();
        var root = XDocument.Parse(xaml).Root?.Element(Presentation + "Application.Resources")
            ?.Element(Presentation + "ResourceDictionary");
        var styles = root?.Elements(Presentation + "Style").ToList() ?? [];
        var keyed = styles.FindAll(style => (string?)style.Attribute(Xaml + "Key") == "AppLinkButtonStyle");
        var implicitStyles = styles.FindAll(style => style.Attribute(Xaml + "Key") is null
            && (string?)style.Attribute("TargetType") == "HyperlinkButton");
        if (keyed.Count != 1)
        {
            failures.Add($"AppLinkButtonStyle is defined {keyed.Count} times");
        }
        else if ((string?)keyed[0].Attribute("TargetType") != "HyperlinkButton"
                 || (string?)keyed[0].Attribute("BasedOn") != "{StaticResource DefaultHyperlinkButtonStyle}"
                 || !keyed[0].Elements(Presentation + "Setter").Any(setter =>
                     (string?)setter.Attribute("Property") == "Foreground"
                     && (string?)setter.Attribute("Value") == "{ThemeResource AppLinkBrush}"))
        {
            failures.Add("AppLinkButtonStyle is not a HyperlinkButton style BasedOn DefaultHyperlinkButtonStyle "
                + "with Foreground {ThemeResource AppLinkBrush}");
        }

        if (implicitStyles.Count != 1)
        {
            failures.Add($"the implicit HyperlinkButton style is defined {implicitStyles.Count} times");
        }
        else if ((string?)implicitStyles[0].Attribute("BasedOn") != "{StaticResource AppLinkButtonStyle}")
        {
            failures.Add("the implicit HyperlinkButton style is not BasedOn AppLinkButtonStyle");
        }

        return failures;
    }

    /// <summary>Every .xaml and .cs under App/ (obj and bin excluded), with its path relative to the project.</summary>
    private static List<(string Path, string Text)> AppFiles() =>
    [
        .. ContrastSourceScanner.ScannedFiles(ProjectRoot)
            .Select(path => Path.GetRelativePath(ProjectRoot, path).Replace('\\', '/'))
            .Where(path => path.StartsWith("App/", StringComparison.Ordinal))
            .Select(path => (path, SourceContract.ReadSourceFile(Path.Combine(ProjectRoot, path))))
    ];

    private static List<string> KeyDefinitionFailures(IEnumerable<(string Path, string Text)> files) =>
    [
        .. files.Where(file => file.Path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            .SelectMany(file => KeyDefinition.Matches(file.Text)
                .Select(match => match.Groups[1].Value)
                .Where(key => WinUiKeyNames.Contains(key) || Regex.IsMatch(key, "^App[A-Z]"))
                .Select(key => $"{file.Path} defines {key}"))
    ];

    private static List<string> AppColorReadFailures(IEnumerable<(string Path, string Text)> files,
        List<string> appColors) =>
    [
        .. files.SelectMany(file => appColors
            .Where(key => Regex.IsMatch(file.Text, $@"\b{key}\b"))
            .Select(key => $"{file.Path} names {key}"))
    ];

    private static List<string> StyleInitializerFailures(IEnumerable<(string Path, string Text)> files)
    {
        var failures = new List<string>();
        foreach (var (path, text) in files.Where(file => file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (Match match in HyperlinkButtonStyle.Matches(text))
            {
                var rest = text[(match.Index + match.Length)..].TrimStart();
                var close = rest.IndexOf('}', StringComparison.Ordinal);
                var initializer = rest.StartsWith('{') && close > 0 ? rest[..close] : "";
                if (!initializer.Contains("BasedOn", StringComparison.Ordinal))
                {
                    failures.Add($"{path} builds a HyperlinkButton style without BasedOn");
                }
            }
        }

        return failures;
    }

    private static string? PinFailure(string lockText)
    {
        using var document = JsonDocument.Parse(lockText);
        var resolved = document.RootElement.GetProperty("dependencies").GetProperty("net10.0-windows10.0.19041")
            .GetProperty("Microsoft.WindowsAppSDK.WinUI").GetProperty("resolved").GetString();
        return resolved == AppColorContrast.WinUiPackageVersion
            ? null
            : $"packages.lock.json resolves Microsoft.WindowsAppSDK.WinUI {resolved}, AppColorContrast was read from "
              + $"{AppColorContrast.WinUiPackageVersion}: read generic.xaml again, lines 478 to 481, 1122 to 1124, "
              + "2053 to 2055, 1987 to 1988, 2017 to 2018, 6087 to 6090, 6732 to 6734, 7575 to 7596, 7662 to 7664, "
              + "19006, 23029, 24911 to 24952, 27546, 36904, then set WinUiPackageVersion";
    }

    private static List<string> AllowListFailures(IReadOnlyList<ContrastSourceScanner.Hit> hits, string allowText)
    {
        var rows = allowText.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('|'))
            .ToList();
        var failures = hits
            .Where(hit => !rows.Exists(row => row.Length >= 3 && row[0] == hit.File && row[1] == hit.Rule
                && row[2] == hit.Token))
            .Select(hit => $"{hit} is not in contrast-allow.txt")
            .ToList();
        foreach (var row in rows)
        {
            var allowed = row.Length >= 4 && int.TryParse(row[3], CultureInfo.InvariantCulture, out var count)
                ? count
                : -1;
            var found = row.Length >= 3
                ? hits.Count(hit => hit.File == row[0] && hit.Rule == row[1] && hit.Token == row[2])
                : 0;
            if (found != allowed)
            {
                failures.Add($"contrast-allow.txt row {string.Join('|', row.Take(3))} allows "
                    + $"{allowed} hit(s), the scan finds {found}");
            }
        }

        return failures;
    }
}
