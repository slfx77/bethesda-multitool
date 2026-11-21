using System.Globalization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The WCAG 2.2 criterion a role answers to: 1.4.3 text (4.5), large text (3), 1.4.11 non-text (3); and the code
///     block's edge, held at its stated floor (<see cref="AppColorContrast.SurfaceEdgeFloor" />).
/// </summary>
internal enum ContrastKind
{
    Text,
    LargeText,
    NonText,
    Exempt,
    SurfaceEdge
}

/// <summary>A link's state: the HyperlinkButton template fills its content under the pointer and pressed.</summary>
internal enum ContrastState
{
    Rest,
    PointerOver,
    Pressed
}

/// <summary>The two app themes whose colors are stated (High Contrast takes the system's colors).</summary>
internal enum ContrastTheme
{
    Dark,
    Light
}

/// <summary>One app color role: the brush App.xaml defines per theme, its criterion and its state.</summary>
internal sealed record ContrastRole(string BrushKey, ContrastKind Kind, ContrastState State);

/// <summary>A backdrop a stack is composed on: a measured one or our bound, named with where it comes from.</summary>
internal sealed record ContrastBase(string Name, ArgbColor Color, string Source);

/// <summary>A surface of one stack, and whether a link stands on it (the section header band holds no link).</summary>
internal sealed record ContrastSurface(string Name, ArgbColor Color, bool HoldsLinks);

/// <summary>A role on one surface of one stack, the state fill composited (the color under the role's text).</summary>
internal sealed record ContrastPair(
    ContrastRole Role, ContrastTheme Theme, ContrastBase Base, string SurfaceName, ArgbColor Background)
{
    /// <summary>
    ///     What a translucent foreground is drawn over when that is not <see cref="Background" />: a stroke drawn over
    ///     its parent, compared with the surface inside it (the code block's edge, R2-1). Null: the background.
    /// </summary>
    public ArgbColor? Under { get; init; }
}

/// <summary>A pair's ratio for one foreground color and whether it meets the role's threshold.</summary>
internal sealed record ContrastResult(ContrastPair Pair, ArgbColor Foreground, double Ratio, bool Passes)
{
    /// <summary>The role, state, theme, base, surface, both colors and the ratio.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Pair.Role.BrushKey} ({Pair.Role.State}, {Pair.Theme}) on {Pair.SurfaceName} over {Pair.Base.Name}: " +
        $"{Foreground} on {Pair.Background} = {Ratio:F2}, needs {AppColorContrast.Threshold(Pair.Role.Kind):F1}");
}

/// <summary>A WinUI resource key the app's theme dictionaries redirect to an app brush, and who reads it.</summary>
internal sealed record WinUiRedirect(string WinUiKey, string AppBrushKey, string ReadBy);

/// <summary>
///     The app's link and selection colors and the surfaces they stand on (GUI-CONTRAST package 1): the roles, the
///     WinUI keys redirected to them, the measured backdrops with our bound, the surface stacks composed from them,
///     and the pairs that AppColorContrastTests holds at WCAG AA. The WinUI values are those of
///     Microsoft.WindowsAppSDK.WinUI <see cref="WinUiPackageVersion" /> (generic.xaml lines in the comments).
/// </summary>
internal static class AppColorContrast
{
    /// <summary>The Microsoft.WindowsAppSDK.WinUI version whose generic.xaml the constants were read from.</summary>
    internal const string WinUiPackageVersion = "2.3.6";

    /// <summary>Every app color role. Each brush is a SolidColorBrush over an App*Color of the same theme.</summary>
    internal static readonly ContrastRole[] Roles =
    [
        new("AppLinkBrush", ContrastKind.Text, ContrastState.Rest),
        new("AppLinkPointerOverBrush", ContrastKind.Text, ContrastState.PointerOver),
        new("AppLinkPressedBrush", ContrastKind.Text, ContrastState.Pressed),
        new("AppLinkDisabledBrush", ContrastKind.Exempt, ContrastState.Rest),
        new("AppSelectionIndicatorBrush", ContrastKind.NonText, ContrastState.Rest)
    ];

    /// <summary>
    ///     The WinUI keys App.xaml's Dark and Light dictionaries redirect (B.3 step 5 of the design), with who reads
    ///     each in generic.xaml: a template (resolved against the element) or the framework in code.
    /// </summary>
    internal static readonly WinUiRedirect[] WinUiKeys =
    [
        new("HyperlinkButtonForeground", "AppLinkBrush", "style setter of the button's Foreground, line 24914"),
        new("HyperlinkButtonForegroundPointerOver", "AppLinkPointerOverBrush", "template PointerOver, line 24941"),
        new("HyperlinkButtonForegroundPressed", "AppLinkPressedBrush", "template Pressed, line 24956"),
        new("HyperlinkButtonForegroundDisabled", "AppLinkDisabledBrush", "template Disabled, line 24971"),
        new("HyperlinkForeground", "AppLinkBrush", "the framework, in code (no template reference)"),
        new("HyperlinkForegroundPointerOver", "AppLinkPointerOverBrush", "the framework, in code"),
        new("HyperlinkForegroundPressed", "AppLinkPressedBrush", "the framework, in code"),
        new("TreeViewItemSelectionIndicatorForeground", "AppSelectionIndicatorBrush", "template, lines 19006, 19110"),
        new("TreeViewItemSelectionIndicatorForegroundPointerOver", "AppSelectionIndicatorBrush",
            "template, lines 18980, 19031"),
        new("TreeViewItemSelectionIndicatorForegroundPressed", "AppSelectionIndicatorBrush",
            "template, lines 18993, 19044"),
        new("ListViewItemSelectionIndicatorBrush", "AppSelectionIndicatorBrush", "template presenter, line 27546"),
        new("ListViewItemSelectionIndicatorPointerOverBrush", "AppSelectionIndicatorBrush",
            "template presenter, line 27546"),
        new("ListViewItemSelectionIndicatorPressedBrush", "AppSelectionIndicatorBrush",
            "template presenter, line 27546"),
        new("SelectorBarItemPillFill", "AppSelectionIndicatorBrush",
            "style setter of SelectorBarItemPill, line 36904 (applied by StaticResource in the template, 23029)")
    ];

    private static readonly ContrastBase[] DarkBases =
    [
        new("measured inactive window", WcagContrast.ParseXamlColor("#262626"),
            "gives the measured pane #232323 (pictures OB1, MW1)"),
        new("measured active window (Mica)", WcagContrast.ParseXamlColor("#101A1A"),
            "gives the measured Mica pane #181D1D (picture NV1)"),
        new("our bound: the lightest dark backdrop", WcagContrast.ParseXamlColor("#545454"),
            "ours, wider than Mica's tint over a white wallpaper (#4D4D4D); gives the pane #3A3A3A")
    ];

    private static readonly ContrastBase[] LightBases =
    [
        new("SolidBackgroundFillColorBase", WcagContrast.ParseXamlColor("#F3F3F3"),
            "WinUI's Mica fallback; gives the pane #F6F6F6"),
        new("our bound: the darkest light backdrop", WcagContrast.ParseXamlColor("#D0D0D0"),
            "ours (the open point of the design's section F); gives the pane #DCDCDC")
    ];

    /// <summary>
    ///     The code block's edge floor (R2-1, design R2 section 1, its pairs.py): WinUI's
    ///     ControlStrongStrokeColorDefault is the strongest stroke key and still no key reaches 3 to 1 on every pair.
    ///     Dark passes 3 everywhere; LIGHT FALLS SHORT OF 3 TO 1: the lowest pair is 2.94 (the stroke over the card
    ///     against the code surface, measured base). Accepted because the surface groups text and is no control a
    ///     person must find to operate; its label, indent and code face identify it too. No app color is added to
    ///     pass it; a key or color change that lowers it below this floor fails AppColorContrast's tests.
    /// </summary>
    internal const double SurfaceEdgeFloor = 2.90;

    /// <summary>
    ///     The code block's two roles, WinUI's own keys (no app color): its text, TextFillColorPrimary, and its edge,
    ///     ControlStrongStrokeColorDefault.
    /// </summary>
    internal static readonly ContrastRole[] CodeSurfaceRoles =
    [
        new("TextFillColorPrimaryBrush", ContrastKind.Text, ContrastState.Rest),
        new("ControlStrongStrokeColorDefaultBrush", ContrastKind.SurfaceEdge, ContrastState.Rest)
    ];

    /// <summary>
    ///     The text on a band of the content lists (R2-3): WinUI's primary and secondary text and the app's link, on a
    ///     band over the pane (the conversation, the Quest view), the card (Fields) and the Details body (Details in
    ///     the opened row), each also under the pointer-over fill. The links' other surfaces stay P1's; its "selected
    ///     row" link pairs are R2-2's to replace (the border selection leaves no selected fill), not this package's.
    /// </summary>
    internal static readonly ContrastRole[] BandTextRoles =
    [
        new("TextFillColorPrimaryBrush", ContrastKind.Text, ContrastState.Rest),
        new("TextFillColorSecondaryBrush", ContrastKind.Text, ContrastState.Rest),
        new("AppLinkBrush", ContrastKind.Text, ContrastState.Rest)
    ];

    /// <summary>
    ///     A reply's text (R2-4): the app's link color, set on the reply's TextBlock by App.xaml's AppReplyTextStyle,
    ///     on a plain Button whose Click goes on to the next step; the text keeps the rest color in every state of
    ///     its Button.
    /// </summary>
    internal static readonly ContrastRole ReplyTextRole = new("AppLinkBrush", ContrastKind.Text, ContrastState.Rest);

    /// <summary>
    ///     The selection indicator as it is drawn once App.xaml's redirects reach (GUI-CONTRAST-P1B): the browser
    ///     trees' template (its three app keys), every list's bar and the SelectorBar pill: App.xaml's
    ///     AppSelectionIndicatorBrush, the same color in every state of its row in Dark and Light, so one role at rest
    ///     stands for them all.
    /// </summary>
    internal static readonly ContrastRole SelectionRouteRole =
        new("AppSelectionIndicatorBrush", ContrastKind.NonText, ContrastState.Rest);

    /// <summary>
    ///     An inline Hyperlink once App.xaml's HyperlinkForeground redirect reaches (condition lines, the Quest
    ///     view): App.xaml's AppLinkBrush. A Hyperlink has no state fill, so its surfaces are the ones it stands on.
    /// </summary>
    internal static readonly ContrastRole InlineLinkRole = new("AppLinkBrush", ContrastKind.Text, ContrastState.Rest);

    /// <summary>
    ///     An inline Hyperlink in its three states: App.xaml's HyperlinkForeground, ...PointerOver and ...Pressed
    ///     redirects (AppLinkBrush, AppLinkPointerOverBrush, AppLinkPressedBrush), with no state fill under them.
    /// </summary>
    internal static readonly ContrastRole[] InlineLinkRoles =
    [
        InlineLinkRole,
        new("AppLinkPointerOverBrush", ContrastKind.Text, ContrastState.PointerOver),
        new("AppLinkPressedBrush", ContrastKind.Text, ContrastState.Pressed)
    ];

    /// <summary>
    ///     The surfaces build 39's look read in the dark theme (TRIAGE-b39.md, 29 dark-records): the Quest view's pane
    ///     under the inline Script link (#191C1E, the old #3259A3 on it 2.52) and the tree's selected row under its bar
    ///     (#262B2C, the old #2A4A88 on it 1.66). Measured, not composed: the near misses the fix answers.
    /// </summary>
    internal static readonly ContrastBase LookBuild39 = new("build 39's look", WcagContrast.ParseXamlColor("#191C1E"),
        "TestOutput/evidence-20261116/looks/TRIAGE-b39.md, 29 dark-records, pictures 01-records-rest, 02-quest-view");

    /// <summary>
    ///     4.5 for text, 3 for large text and non-text parts, the stated floor for the code block's edge, none for an
    ///     exempt (disabled) role.
    /// </summary>
    internal static double Threshold(ContrastKind kind) => kind switch
    {
        ContrastKind.Text => 4.5,
        ContrastKind.LargeText or ContrastKind.NonText => 3.0,
        ContrastKind.SurfaceEdge => SurfaceEdgeFloor,
        _ => 0.0
    };

    /// <summary>The backdrops a theme's stacks are composed on: the measured ones and our bound.</summary>
    internal static ContrastBase[] Bases(ContrastTheme theme) => theme == ContrastTheme.Dark ? DarkBases : LightBases;

    /// <summary>TextFillColorPrimary: #FFFFFF dark (generic.xaml 1966), #E4000000 light (7575).</summary>
    internal static ArgbColor TextFillColorPrimary(ContrastTheme theme) => Pick(theme, "#FFFFFFFF", "#E4000000");

    /// <summary>TextFillColorSecondary: #C5FFFFFF dark (generic.xaml 1967), #9E000000 light (7576).</summary>
    internal static ArgbColor TextFillColorSecondary(ContrastTheme theme) => Pick(theme, "#C5FFFFFF", "#9E000000");

    /// <summary>SubtleFillColorSecondary, the pointer-over fill: #0FFFFFFF dark (1987), #09000000 (7596).</summary>
    internal static ArgbColor SubtleFillColorSecondary(ContrastTheme theme) => Pick(theme, "#0FFFFFFF", "#09000000");

    /// <summary>SubtleFillColorTertiary, the pressed fill: #0AFFFFFF dark (1988), #06000000 light (7597).</summary>
    internal static ArgbColor SubtleFillColorTertiary(ContrastTheme theme) => Pick(theme, "#0AFFFFFF", "#06000000");

    /// <summary>CardBackgroundFillColorDefault: #0DFFFFFF dark (2017), #B3FFFFFF light (7626).</summary>
    internal static ArgbColor CardBackgroundFillColorDefault(ContrastTheme theme) =>
        Pick(theme, "#0DFFFFFF", "#B3FFFFFF");

    /// <summary>CardBackgroundFillColorSecondary: #08FFFFFF dark (2018), #80F6F6F6 light (7627).</summary>
    internal static ArgbColor CardBackgroundFillColorSecondary(ContrastTheme theme) =>
        Pick(theme, "#08FFFFFF", "#80F6F6F6");

    /// <summary>SolidBackgroundFillColorSecondary, the code surface: #1C1C1C dark (2029), #EEEEEE (7638).</summary>
    internal static ArgbColor SolidBackgroundFillColorSecondary(ContrastTheme theme) =>
        Pick(theme, "#FF1C1C1C", "#FFEEEEEE");

    /// <summary>ControlStrongStrokeColorDefault, the code edge: #8BFFFFFF dark (2009), #72000000 (7618).</summary>
    internal static ArgbColor ControlStrongStrokeColorDefault(ContrastTheme theme) =>
        Pick(theme, "#8BFFFFFF", "#72000000");

    /// <summary>ControlFillColorSecondary, a Button's pointer-over fill: #15FFFFFF (1977), #80F9F9F9 (7586).</summary>
    internal static ArgbColor ControlFillColorSecondary(ContrastTheme theme) => Pick(theme, "#15FFFFFF", "#80F9F9F9");

    /// <summary>ControlFillColorTertiary, a Button's pressed fill: #08FFFFFF dark (1978), #4DF9F9F9 (7587).</summary>
    internal static ArgbColor ControlFillColorTertiary(ContrastTheme theme) => Pick(theme, "#08FFFFFF", "#4DF9F9F9");

    /// <summary>The color of one of <see cref="CodeSurfaceRoles" /> in a theme (WinUI's generic.xaml).</summary>
    internal static ArgbColor CodeSurfaceForeground(ContrastRole role, ContrastTheme theme)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.Kind == ContrastKind.SurfaceEdge
            ? ControlStrongStrokeColorDefault(theme)
            : TextFillColorPrimary(theme);
    }

    /// <summary>
    ///     The code block's pairs (R2-1) over every backdrop of a theme: its text on the surface, and its edge, drawn
    ///     over the block's parent (Border's inner sizing: the fill stops inside the stroke), against that parent
    ///     outside and against the surface inside, for each parent the block sits on (the pane, the Fields card, the
    ///     Details body, a band). 27 dark pairs (3 backdrops x 9), 18 light ones (2 x 9).
    /// </summary>
    internal static ContrastPair[] CodeSurfacePairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        var surface = SolidBackgroundFillColorSecondary(theme);
        foreach (var baseColor in Bases(theme))
        {
            pairs.Add(new ContrastPair(CodeSurfaceRoles[0], theme, baseColor, "code surface", surface));
            foreach (var parent in Stack(theme, awtCard, baseColor.Color)
                         .Where(s => s.Name is "pane" or "card" or "Details body" or "band"))
            {
                pairs.Add(new ContrastPair(CodeSurfaceRoles[1], theme, baseColor,
                    "code edge over " + parent.Name + ", outside", parent.Color));
                var inside = new ContrastPair(CodeSurfaceRoles[1], theme, baseColor,
                    "code edge over " + parent.Name + ", inside", surface)
                {
                    Under = parent.Color
                };
                pairs.Add(inside);
            }
        }

        return [.. pairs];
    }

    /// <summary>
    ///     The color of a WinUI text role of <see cref="BandTextRoles" /> in a theme; null for the app's link, whose
    ///     color App.xaml states (the tests read it there).
    /// </summary>
    internal static ArgbColor? BandTextForeground(ContrastRole role, ContrastTheme theme)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.BrushKey switch
        {
            "TextFillColorPrimaryBrush" => TextFillColorPrimary(theme),
            "TextFillColorSecondaryBrush" => TextFillColorSecondary(theme),
            _ => null
        };
    }

    /// <summary>
    ///     The band pairs (R2-3) over every backdrop of a theme: each of <see cref="BandTextRoles" /> on the band (the
    ///     primary text color at <see cref="PropertyRowBanding.RowBandOpacity" />) over the pane, the card and the
    ///     Details body (a banded Details grid or When line in the opened row), and on each with the pointer-over
    ///     fill (SubtleFillColorSecondary) over it. 54 dark pairs (3 backdrops x 3 roles x 6 surfaces), 36 light.
    /// </summary>
    internal static ContrastPair[] BandTextPairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        var band = WcagContrast.WithOpacity(TextFillColorPrimary(theme), PropertyRowBanding.RowBandOpacity);
        foreach (var baseColor in Bases(theme))
        {
            foreach (var parent in Stack(theme, awtCard, baseColor.Color)
                         .Where(s => s.Name is "pane" or "card" or "Details body"))
            {
                var banded = WcagContrast.Over(band, parent.Color);
                var hovered = WcagContrast.Over(SubtleFillColorSecondary(theme), banded);
                foreach (var role in BandTextRoles)
                {
                    pairs.Add(new ContrastPair(role, theme, baseColor, "band over " + parent.Name, banded));
                    pairs.Add(new ContrastPair(role, theme, baseColor, "band + hover over " + parent.Name, hovered));
                }
            }
        }

        return [.. pairs];
    }

    /// <summary>
    ///     The reply pairs (R2-4) over every backdrop of a theme: <see cref="ReplyTextRole" /> on the pane and on the
    ///     opened row's selected fill over it (SubtleFillColorSecondary, until R2-2 removes it), each with and without
    ///     a band, under the Button's own fills: none at rest, ControlFillColorSecondary under the pointer and
    ///     ControlFillColorTertiary pressed (ButtonBackgroundPointerOver and ...Pressed, generic.xaml 356 to 357 and
    ///     5965 to 5966, which the Button template sets on its ContentPresenter over a local Background). 36 dark
    ///     pairs (3 backdrops x 2 parents x 2 x 3 states), 24 light.
    /// </summary>
    internal static ContrastPair[] ReplyTextPairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        var band = WcagContrast.WithOpacity(TextFillColorPrimary(theme), PropertyRowBanding.RowBandOpacity);
        foreach (var baseColor in Bases(theme))
        {
            foreach (var parent in Stack(theme, awtCard, baseColor.Color)
                         .Where(s => s.Name is "pane" or "selected row"))
            {
                AddReplyStates(pairs, theme, baseColor, parent.Name, parent.Color);
                AddReplyStates(pairs, theme, baseColor, "band over " + parent.Name,
                    WcagContrast.Over(band, parent.Color));
            }
        }

        return [.. pairs];
    }

    /// <summary>
    ///     The selection indicator's pairs once the redirects reach (GUI-CONTRAST-P1B), over every backdrop of a theme:
    ///     on the selected row of the tree and the list (TreeViewItemBackgroundSelected and
    ///     ListViewItemBackgroundSelected, SubtleFillColorSecondary over the pane, generic.xaml 1824 and 1768; light
    ///     7433 and 7377), on the selected row under the pointer (...SelectedPointerOver, SubtleFillColorTertiary,
    ///     1825 and 1769; light 7434 and 7378; ...SelectedPressed is the Secondary again), and on the pane and the
    ///     card a tree or a pill stands on (SelectorBarItemBackgroundSelected is Transparent, 2787 and 8399). 12 dark
    ///     pairs (3 backdrops x 4 surfaces), 8 light.
    /// </summary>
    internal static ContrastPair[] SelectionRoutePairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        foreach (var baseColor in Bases(theme))
        {
            var stack = Stack(theme, awtCard, baseColor.Color);
            var pane = stack.Single(s => s.Name == "pane").Color;
            pairs.Add(new ContrastPair(SelectionRouteRole, theme, baseColor, "tree or list selected row",
                WcagContrast.Over(SubtleFillColorSecondary(theme), pane)));
            pairs.Add(new ContrastPair(SelectionRouteRole, theme, baseColor, "tree or list selected row, pointer over",
                WcagContrast.Over(SubtleFillColorTertiary(theme), pane)));
            pairs.Add(new ContrastPair(SelectionRouteRole, theme, baseColor, "pane", pane));
            pairs.Add(new ContrastPair(SelectionRouteRole, theme, baseColor, "card",
                stack.Single(s => s.Name == "card").Color));
        }

        return [.. pairs];
    }

    /// <summary>
    ///     An inline link's pairs (GUI-CONTRAST-P1B), over every backdrop of a theme: the Quest view's facts and rows
    ///     on the pane and on a band over it; a condition line in an opened row (the selected row, a band over it)
    ///     and in Details (the Details body, a band over it). The band is the primary text at
    ///     <see cref="PropertyRowBanding.RowBandOpacity" /> (R2-3). Each of <see cref="InlineLinkRoles" />: 54 dark
    ///     pairs (3 backdrops x 6 surfaces x 3 states), 36 light.
    /// </summary>
    internal static ContrastPair[] InlineLinkPairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        var band = WcagContrast.WithOpacity(TextFillColorPrimary(theme), PropertyRowBanding.RowBandOpacity);
        foreach (var baseColor in Bases(theme))
        {
            foreach (var surface in Stack(theme, awtCard, baseColor.Color)
                         .Where(s => s.Name is "pane" or "selected row" or "Details body"))
            {
                foreach (var role in InlineLinkRoles)
                {
                    pairs.Add(new ContrastPair(role, theme, baseColor, surface.Name, surface.Color));
                    pairs.Add(new ContrastPair(role, theme, baseColor, "band over " + surface.Name,
                        WcagContrast.Over(band, surface.Color)));
                }
            }
        }

        return [.. pairs];
    }

    /// <summary>
    ///     The two pairs build 39's look read (<see cref="LookBuild39" />), dark: an inline link on the Quest view's
    ///     pane as read (#191C1E) and the tree's bar on its selected row as read (#262B2C).
    /// </summary>
    internal static ContrastPair[] MeasuredRoutePairs() =>
    [
        new(InlineLinkRole, ContrastTheme.Dark, LookBuild39, "Quest view pane as read", LookBuild39.Color),
        new(SelectionRouteRole, ContrastTheme.Dark, LookBuild39, "tree's selected row as read",
            WcagContrast.ParseXamlColor("#262B2C"))
    ];

    /// <summary>
    ///     The fill the HyperlinkButton template puts under its content in a state
    ///     (HyperlinkButtonBackgroundPointerOver and ...Pressed, generic.xaml 483 to 484 and 6092 to 6093; the
    ///     states at 24934 to 24952): none at rest.
    /// </summary>
    internal static ArgbColor? StateFill(ContrastTheme theme, ContrastState state) => state switch
    {
        ContrastState.PointerOver => SubtleFillColorSecondary(theme),
        ContrastState.Pressed => SubtleFillColorTertiary(theme),
        _ => null
    };

    /// <summary>
    ///     The surfaces composed from a backdrop: pane = the AwtTheme card (Shared's CardBackgroundBrush) over the
    ///     base; card = CardBackgroundFillColorDefault over the pane; selected or opened row = SubtleFillColorSecondary
    ///     over the pane; Details body = CardBackgroundFillColorSecondary over the row; Details header =
    ///     CardBackgroundFillColorDefault over the row; band and section header = the primary text color at
    ///     <see cref="PropertyRowBanding.RowBandOpacity" /> and <see cref="PropertyRowBanding.SectionHeaderOpacity" />
    ///     over the card.
    /// </summary>
    internal static ContrastSurface[] Stack(ContrastTheme theme, ArgbColor awtCard, ArgbColor baseColor)
    {
        var pane = WcagContrast.Over(awtCard, baseColor);
        var card = WcagContrast.Over(CardBackgroundFillColorDefault(theme), pane);
        var row = WcagContrast.Over(SubtleFillColorSecondary(theme), pane);
        var primary = TextFillColorPrimary(theme);
        return
        [
            new("pane", pane, true),
            new("card", card, true),
            new("selected row", row, true),
            new("Details body", WcagContrast.Over(CardBackgroundFillColorSecondary(theme), row), true),
            new("Details header", WcagContrast.Over(CardBackgroundFillColorDefault(theme), row), true),
            new("band", WcagContrast.Over(
                WcagContrast.WithOpacity(primary, PropertyRowBanding.RowBandOpacity), card), true),
            new("section header", WcagContrast.Over(
                WcagContrast.WithOpacity(primary, PropertyRowBanding.SectionHeaderOpacity), card), false)
        ];
    }

    /// <summary>
    ///     Every pair of a theme: each link role (the disabled one too, exempt) on every surface a link stands on of
    ///     every stack, its state fill composited; the selection indicator against the selected row and the pane, each
    ///     with and without the pressed fill. <paramref name="awtCard" /> is AwtTheme.xaml's CardBackgroundBrush.
    /// </summary>
    internal static ContrastPair[] Pairs(ContrastTheme theme, ArgbColor awtCard)
    {
        var pairs = new List<ContrastPair>();
        var pressed = SubtleFillColorTertiary(theme);
        foreach (var baseColor in Bases(theme))
        {
            var stack = Stack(theme, awtCard, baseColor.Color);
            foreach (var role in Roles)
            {
                if (role.Kind == ContrastKind.NonText)
                {
                    foreach (var surface in stack.Where(s => s.Name is "selected row" or "pane"))
                    {
                        pairs.Add(new ContrastPair(role, theme, baseColor, surface.Name, surface.Color));
                        pairs.Add(new ContrastPair(role, theme, baseColor, surface.Name + " + pressed fill",
                            WcagContrast.Over(pressed, surface.Color)));
                    }

                    continue;
                }

                var fill = StateFill(theme, role.State);
                foreach (var surface in stack.Where(s => s.HoldsLinks))
                {
                    var background = fill is { } f ? WcagContrast.Over(f, surface.Color) : surface.Color;
                    var name = fill is null ? surface.Name : surface.Name + " + " + role.State + " fill";
                    pairs.Add(new ContrastPair(role, theme, baseColor, name, background));
                }
            }
        }

        return [.. pairs];
    }

    /// <summary>
    ///     The ratio of <paramref name="foreground" /> on the pair's background (a translucent foreground composited
    ///     over it first, or over <see cref="ContrastPair.Under" /> when the pair names one) and whether it meets the
    ///     role's threshold (an exempt role always does).
    /// </summary>
    internal static ContrastResult Evaluate(ContrastPair pair, ArgbColor foreground)
    {
        ArgumentNullException.ThrowIfNull(pair);
        var drawn = foreground.IsOpaque ? foreground : WcagContrast.Over(foreground, pair.Under ?? pair.Background);
        var ratio = WcagContrast.Ratio(drawn, pair.Background);
        return new ContrastResult(pair, foreground, ratio, ratio >= Threshold(pair.Role.Kind));
    }

    private static void AddReplyStates(List<ContrastPair> pairs, ContrastTheme theme, ContrastBase baseColor,
        string name, ArgbColor under)
    {
        pairs.Add(new ContrastPair(ReplyTextRole, theme, baseColor, name, under));
        pairs.Add(new ContrastPair(ReplyTextRole, theme, baseColor, name + " + pointer-over fill",
            WcagContrast.Over(ControlFillColorSecondary(theme), under)));
        pairs.Add(new ContrastPair(ReplyTextRole, theme, baseColor, name + " + pressed fill",
            WcagContrast.Over(ControlFillColorTertiary(theme), under)));
    }

    private static ArgbColor Pick(ContrastTheme theme, string dark, string light) =>
        WcagContrast.ParseXamlColor(theme == ContrastTheme.Dark ? dark : light);
}
