using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The contrast source scan's cases (GUI-CONTRAST design section C): what it must NOT flag (the accent button
///     style, the text-on-accent brush, an accent fill on a border, a comment naming an accent key, a transparent
///     color, a string holding "//") and what it must flag (an accent text key in a string, an accent fill as a
///     setter's foreground, today's literal link color in CreateFormIdLink, today's Colors.Orange in
///     DependencyDialogHelper, a removed underline, a tapped underlined text, a theme text key named in code).
///     Snippets are synthetic, the flagged ones copied from the code before GUI-CONTRAST package 1 and, for R6,
///     before LIGHT-THEME-FIX.
/// </summary>
public sealed class ContrastSourceScannerTests
{
    private static readonly int[] LiteralLinkLines = [3, 4];
    private static readonly string[] StatusIconTokens = ["Colors.Orange", "Colors.Green"];

    [Fact]
    public void Accent_button_style_and_text_on_accent_are_not_flagged()
    {
        const string xaml = "<StackPanel>\n  <HyperlinkButton Content=\"Open\" />\n"
            + "  <Button Style=\"{StaticResource AccentButtonStyle}\" Content=\"Go\" />\n"
            + "  <TextBlock Foreground=\"{ThemeResource TextOnAccentFillColorPrimaryBrush}\" />\n</StackPanel>";

        Assert.Empty(ContrastSourceScanner.Scan("App/Tabs/Some.xaml", xaml));
    }

    /// <summary>An accent fill on a border is a fill, not a foreground (LightingControlsPanel.xaml.cs:310).</summary>
    [Fact]
    public void Accent_fill_on_a_border_is_not_flagged()
    {
        const string code = "segment.BorderBrush = ThemeBrush(\"AccentFillColorDefaultBrush\");\n"
            + "var link = new HyperlinkButton();\n";

        Assert.Empty(ContrastSourceScanner.Scan("App/Controls/Panel.cs", code));
    }

    [Fact]
    public void Comments_and_a_transparent_color_are_not_flagged()
    {
        const string code = "// AccentTextFillColorPrimaryBrush was too dark here\n"
            + "/* SystemControlHyperlinkTextBrush\n   Colors.Orange */\n"
            + "var link = new Hyperlink();\n"
            + "var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);\n";
        const string xaml = "<Grid>\n<!-- <HyperlinkButton Foreground=\"#FF0000FF\" />\n"
            + "AccentTextFillColorPrimaryBrush -->\n</Grid>";

        Assert.Empty(ContrastSourceScanner.Scan("App/Tabs/Links.cs", code));
        Assert.Empty(ContrastSourceScanner.Scan("App/Tabs/Links.xaml", xaml));
    }

    /// <summary>
    ///     The comment strip skips strings: "ms-appx:///..." does not start a comment, so the accent key after it on
    ///     the same line IS flagged (near miss of a strip that eats the rest of the line).
    /// </summary>
    [Fact]
    public void A_string_with_two_slashes_does_not_hide_what_follows()
    {
        const string code = "var source = \"ms-appx:///Slfx77.Multitool.WinUI/Styles/AwtTheme.xaml\"; "
            + "var brush = ThemeBrush(\"AccentTextFillColorPrimaryBrush\");\n";

        var hit = Assert.Single(ContrastSourceScanner.Scan("App/Tabs/Theme.cs", code));
        Assert.Equal(new ContrastSourceScanner.Hit("App/Tabs/Theme.cs", "R1", "AccentTextFillColorPrimaryBrush", 1),
            hit);
    }

    /// <summary>Strings (verbatim, interpolated with strings inside, raw) and char literals stay whole.</summary>
    [Fact]
    public void The_comment_strip_keeps_every_literal()
    {
        const string code = "var a = \"x // y\";\nvar b = @\"p\"\"q // r\";\n"
            + "var c = $\"{(flag ? \"s\" : \"t\")} // u\";\n"
            + "var d = '\"'; var e = \"\\\" // v\";\nvar f = \"\"\"\n// w\n\"\"\";\n";

        Assert.Equal(code, ContrastSourceScanner.StripCSharpComments(code));
        Assert.Equal("var g = 1;  \n   \n  \nvar h = 2;",
            ContrastSourceScanner.StripCSharpComments("var g = 1;//\n/* \n*/\nvar h = 2;"));
    }

    [Fact]
    public void An_accent_text_key_and_an_accent_fill_foreground_are_flagged()
    {
        const string code = "var arrow = new TextBlock\n{\n"
            + "    Foreground = ThemeBrush(\"AccentTextFillColorPrimaryBrush\")\n};\n"
            + "label.Foreground = ThemeBrush(\"AccentFillColorDefaultBrush\");\n";
        const string xaml = "<Style TargetType=\"TextBlock\">\n"
            + "  <Setter Property=\"Foreground\" Value=\"{StaticResource AccentFillColorDefaultBrush}\"/>\n</Style>\n"
            + "<TextBlock Foreground=\"{ThemeResource AccentFillColorSecondaryBrush}\" />";

        Assert.Equal(
            new[]
            {
                new ContrastSourceScanner.Hit("App/A.cs", "R1", "AccentTextFillColorPrimaryBrush", 3),
                new ContrastSourceScanner.Hit("App/A.cs", "R2", "AccentFillColorDefaultBrush", 5)
            },
            ContrastSourceScanner.Scan("App/A.cs", code));
        Assert.Equal(
            new[]
            {
                new ContrastSourceScanner.Hit("App/A.xaml", "R2", "AccentFillColorSecondaryBrush", 4),
                new ContrastSourceScanner.Hit("App/A.xaml", "R2", "AccentFillColorDefaultBrush", 2)
            },
            ContrastSourceScanner.Scan("App/A.xaml", xaml));
    }

    /// <summary>CreateFormIdLink before GUI-CONTRAST (SingleFileTab.Display.cs:37 to 40): FromArgb by a link.</summary>
    [Fact]
    public void Todays_literal_link_color_is_flagged()
    {
        const string code = "var linkColor = new Microsoft.UI.Xaml.Media.SolidColorBrush(\n"
            + "    ActualTheme == ElementTheme.Light\n"
            + "        ? Windows.UI.Color.FromArgb(0xFF, 0x00, 0x66, 0xCC) // Dark blue for light mode\n"
            + "        : Windows.UI.Color.FromArgb(0xFF, 0x75, 0xBE, 0xFF)); // Vivid sky blue for dark mode\n"
            + "var link = new HyperlinkButton { Content = textBlock };\n";

        var hits = ContrastSourceScanner.Scan("App/Tabs/SingleFile/SingleFileTab.Display.cs", code);

        Assert.Equal(2, hits.Count);
        Assert.All(hits, hit => Assert.Equal(("R3", "FromArgb("), (hit.Rule, hit.Token)));
        Assert.Equal(LiteralLinkLines, hits.Select(hit => hit.Line));
    }

    /// <summary>
    ///     DependencyDialogHelper before GUI-CONTRAST (lines 205 to 207 and 247): a named color in a file that builds
    ///     a link. Near miss: the same color in a file without a link is R3's to leave.
    /// </summary>
    [Fact]
    public void Todays_orange_status_icon_is_flagged_only_beside_a_link()
    {
        const string icon = "Foreground = isMissing\n    ? new SolidColorBrush(Colors.Orange)\n"
            + "    : new SolidColorBrush(Colors.Green)\n";
        const string link = "var downloadLink = new HyperlinkButton\n{\n    Padding = new Thickness(0)\n};\n";

        var hits = ContrastSourceScanner.Scan("App/Helpers/Dependencies/DependencyDialogHelper.cs", icon + link);

        Assert.Equal(StatusIconTokens, hits.Select(hit => hit.Token));
        Assert.All(hits, hit => Assert.Equal("R3", hit.Rule));
        Assert.Empty(ContrastSourceScanner.Scan("App/Helpers/Dependencies/StatusOnly.cs", icon));
    }

    [Fact]
    public void A_removed_underline_is_flagged()
    {
        Assert.Equal("R4", Assert.Single(ContrastSourceScanner.Scan("App/B.cs",
            "var link = new Hyperlink { UnderlineStyle = UnderlineStyle.None };")).Rule);
        Assert.Equal("R4", Assert.Single(ContrastSourceScanner.Scan("App/B.xaml",
            "<Hyperlink UnderlineStyle=\"None\">x</Hyperlink>")).Rule);
    }

    /// <summary>
    ///     R5: the World tab's Col4 cell before GUI-CONTRAST (SingleFileTab.WorldMap.cs:819 to 826), an underlined
    ///     TextBlock with a Tapped handler, and the initializer form. Near misses: a Tapped handler on an image; an
    ///     underline on another object beside it.
    /// </summary>
    [Fact]
    public void A_tapped_underlined_text_is_flagged_and_a_tapped_image_is_not()
    {
        const string assigned = "if (sub.Col4CellNavigationFormId is > 0)\n{\n"
            + "    col4Text.TextDecorations = TextDecorations.Underline;\n"
            + "    var capturedFormId = sub.Col4CellNavigationFormId.Value;\n"
            + "    col4Text.Tapped += (_, _) => NavigateToCellInWorldMap(capturedFormId);\n}\n";
        const string initialized = "var cell = new TextBlock\n{\n    Text = name,\n"
            + "    TextDecorations = TextDecorations.Underline\n};\ncell.Tapped += OnCellTapped;\n";
        const string image = "var label = new TextBlock();\nlabel.TextDecorations = TextDecorations.Underline;\n"
            + "preview.Tapped += OnPreviewTapped;\n";

        Assert.Equal(new ContrastSourceScanner.Hit("App/W.cs", "R5", "col4Text.Tapped", 5),
            Assert.Single(ContrastSourceScanner.Scan("App/W.cs", assigned)));
        Assert.Equal("cell.Tapped", Assert.Single(ContrastSourceScanner.Scan("App/W.cs", initialized)).Token);
        Assert.Empty(ContrastSourceScanner.Scan("App/W.cs", image));
        Assert.Empty(ContrastSourceScanner.Scan("App/W.xaml", "<Image Tapped=\"OnTapped\" />"));
    }

    /// <summary>
    ///     R6 (LIGHT-THEME-FIX): a theme text key named in C#, as the Quest view and the conversation's Details read it
    ///     before the fix (QuestSummaryView.xaml.cs:161, DialogueTreeRenderer.cs:54 and :572 as build 44 compiled
    ///     them): resolved against Application.Current.Resources it is the system's theme, the Dark #C5FFFFFF on a
    ///     pane set Light. Near misses: the same key in a XAML ThemeResource setter and in a comment, and the app's
    ///     style key named in code, the fix.
    /// </summary>
    [Fact]
    public void A_theme_text_key_named_in_code_is_flagged_and_a_theme_resource_setter_is_not()
    {
        const string code = "var label = Text(fact.Label, \"BodyTextBlockStyle\", \"TextFillColorSecondaryBrush\");\n"
            + "    Foreground = ThemeBrush(\"TextFillColorSecondaryBrush\"),\n"
            + "    Foreground = ThemeBrush(\"TextFillColorPrimaryBrush\"),\n";
        const string fixedCode = "// TextFillColorSecondaryBrush follows the element through the style\n"
            + "var label = Text(fact.Label, \"AppSecondaryBodyTextStyle\");\n";
        const string xaml = "<Style x:Key=\"AppSecondaryTextStyle\" TargetType=\"TextBlock\">\n"
            + "  <Setter Property=\"Foreground\" Value=\"{ThemeResource TextFillColorSecondaryBrush}\" />\n</Style>";

        Assert.Equal(
            new[]
            {
                new ContrastSourceScanner.Hit("App/Q.cs", "R6", "TextFillColorSecondaryBrush", 1),
                new ContrastSourceScanner.Hit("App/Q.cs", "R6", "TextFillColorSecondaryBrush", 2),
                new ContrastSourceScanner.Hit("App/Q.cs", "R6", "TextFillColorPrimaryBrush", 3)
            },
            ContrastSourceScanner.Scan("App/Q.cs", code));
        Assert.Empty(ContrastSourceScanner.Scan("App/Q.cs", fixedCode));
        Assert.Empty(ContrastSourceScanner.Scan("App/Styles/Q.xaml", xaml));
    }

    /// <summary>App.xaml is the app's color dictionary: its literal colors are the roles, exempt from R3.</summary>
    [Fact]
    public void App_xaml_is_exempt_from_the_literal_color_rule_by_name()
    {
        const string xaml = "<ResourceDictionary>\n"
            + "  <StaticResource x:Key=\"HyperlinkForeground\" ResourceKey=\"A\" />\n"
            + "  <SolidColorBrush x:Key=\"CardBackgroundAltBrush\" Color=\"#FF252526\" />\n</ResourceDictionary>";

        Assert.Empty(ContrastSourceScanner.Scan("App.xaml", xaml));
        Assert.Equal("Color=\"#", Assert.Single(ContrastSourceScanner.Scan("App/Styles/Other.xaml", xaml)).Token);
    }
}
