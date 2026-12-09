using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Localization;
using Windows.UI.ViewManagement;

namespace BethesdaMultitool;

/// <summary>
///     The preview pane's message table and script listing. Oblivion mobile scripts use the listing from Records. A <c>.MSG</c> message file
///     (<see cref="AssetPreviewSurface.Messages" />) is a table of its entries, its label, speech file and text in file
///     order (<see cref="FalloutMessagePreviewSource" />), with a "Filter lines" box that keeps the rows whose label,
///     speech file or text holds what is typed, and a count of the rows shown; the box is emptied for each file shown.
///     A <c>.INT</c> script (<see cref="AssetPreviewSurface.ScriptListing" />) is its statement listing, written with
///     the game of the install the source is or lies in (<see cref="FalloutScriptPreviewSource" />); a Fallout script
///     with no install around it is not listed, and the placeholder says that the file does not say its game. In a
///     source opened without a classic profile, a file of another kind under either name (no entry reads, or no
///     script's shape) shows the no-preview line. Both are read off the window's thread, the install looked up there
///     too, through one latest-only job under the source's lease, and a result for a node no longer previewed is dropped.
/// </summary>
public sealed partial class AssetBrowserTab
{
    private static readonly AccessibilitySettings FalloutListingAccessibility = new();
    private readonly LatestOnlyJob _falloutTextLoad = new();
    private IReadOnlyList<FalloutMessageLine> _falloutMessageLines = [];
    private IReadOnlyList<FalloutListingHighlight> _falloutListingHighlights = [];

    /// <summary>
    ///     Shows a Fallout message file's table or a Fallout script's listing for its surface, after retiring both; any
    ///     other surface leaves them retired.
    /// </summary>
    /// <param name="node">The previewed node.</param>
    /// <param name="surface">Its routed surface.</param>
    private void ShowFalloutText(AssetNode node, AssetPreviewSurface surface)
    {
        HideFalloutText();
        if (surface == AssetPreviewSurface.Messages)
        {
            ShowFalloutMessages(node);
        }
        else if (surface == AssetPreviewSurface.ScriptListing)
        {
            if (_session is { Profile.Game: BethesdaGame.OblivionMobile } session)
            {
                ShowOblivionMobileScript(session, node);
            }
            else
            {
                ShowFalloutScriptListing(node);
            }
        }
    }

    /// <summary>Cancels a pending read and collapses the table and the listing.</summary>
    private void HideFalloutText()
    {
        _falloutTextLoad.Cancel();
        _falloutMessageLines = [];
        FalloutMessagesList.ItemsSource = null;
        FalloutMessagesPanel.Visibility = Visibility.Collapsed;
        _falloutListingHighlights = [];
        FalloutScriptListingText.TextHighlighters.Clear();
        FalloutScriptListingText.Text = string.Empty;
        FalloutScriptListingScroll.Visibility = Visibility.Collapsed;
    }

    /// <summary>Shows the same contextual byte-code listing as the selected Oblivion mobile script record.</summary>
    private void ShowOblivionMobileScript(AssetBrowseSession session, AssetNode node)
    {
        var strings = FalloutTextStrings();
        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_Decoding", node.Name);
        _ = RunPreviewAsync(_falloutTextLoad,
            token => OblivionMobileRecordSource.TryReadScriptListing(session.FileSystem, node.VirtualPath, token),
            listing =>
            {
                if (_disposed || !ReferenceEquals(_previewNode, node) || !ReferenceEquals(_session, session))
                {
                    return;
                }

                if (listing is null)
                {
                    SetPreviewStatus(string.Empty);
                    ShowNoPreview(node);
                    return;
                }

                FalloutScriptListingText.Text = FalloutRecordDetailBuilder.Cut(listing, FalloutRecordDetailBuilder.ListingLines, strings);
                FalloutScriptListingScroll.Visibility = Visibility.Visible;
                SetPreviewStatus(string.Empty);
            });
    }

    /// <summary>Reads a message file's lines off the window's thread and shows them, unfiltered.</summary>
    /// <param name="node">The message file.</param>
    private void ShowFalloutMessages(AssetNode node)
    {
        var session = _session;
        if (session is null)
        {
            ShowNoPreview(node);
            return;
        }

        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_Decoding", node.Name);
        _ = RunPreviewAsync(_falloutTextLoad,
            token => FalloutMessagePreviewSource.TryLoad(session, node, token),
            lines =>
            {
                if (_disposed || !ReferenceEquals(_previewNode, node) || !ReferenceEquals(_session, session))
                {
                    return;
                }

                if (lines is null)
                {
                    ShowNoPreview(node);
                    RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_FalloutTextUnread", node.Name,
                        FalloutMessagePreviewSource.MaximumBytes);
                    return;
                }

                if (!FalloutMessagePreviewSource.ShowsTable(session, lines))
                {
                    // A source without a profile, and no entry read: another kind of file under the name.
                    ShowNoPreview(node);
                    return;
                }

                _falloutMessageLines = lines;
                FalloutMessagesFilter.Text = string.Empty;
                ApplyFalloutMessagesFilter();
                FalloutMessagesPanel.Visibility = Visibility.Visible;
                SetPreviewStatus(string.Empty);
            });
    }

    /// <summary>
    ///     Writes a script's statement listing off the window's thread, the install's game looked up there too, and
    ///     shows it; a Fallout script with no install around it shows the sentence that the file does not say its game.
    /// </summary>
    /// <param name="node">The script.</param>
    private void ShowFalloutScriptListing(AssetNode node)
    {
        var session = _session;
        if (session is null)
        {
            ShowNoPreview(node);
            return;
        }

        var strings = FalloutTextStrings();
        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_Decoding", node.Name);
        _ = RunPreviewAsync(_falloutTextLoad,
            token => FalloutScriptPreviewSource.Prepare(session, node, strings, token),
            preview =>
            {
                if (_disposed || !ReferenceEquals(_previewNode, node) || !ReferenceEquals(_session, session))
                {
                    return;
                }

                switch (preview.Outcome)
                {
                    case FalloutScriptPreviewOutcome.Listing:
                        FalloutScriptListingText.Text = preview.Listing ?? string.Empty;
                        _falloutListingHighlights = preview.Highlights;
                        ApplyFalloutListingHighlights();
                        FalloutScriptListingScroll.Visibility = Visibility.Visible;
                        SetPreviewStatus(string.Empty);
                        break;
                    case FalloutScriptPreviewOutcome.NoGame:
                        // The file holds no magic and no version: a guessed game would name another game's functions.
                        AssetPreviewPlaceholder.Visibility = Visibility.Visible;
                        RuntimeLocalization.SetText(AssetPreviewPlaceholder, FalloutScriptPreviewSource.NoGameKey);
                        SetPreviewStatus(string.Empty);
                        break;
                    case FalloutScriptPreviewOutcome.NotAScript:
                        ShowNoPreview(node);
                        break;
                    default:
                        ShowNoPreview(node);
                        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_FalloutTextUnread", node.Name,
                            FalloutScriptFile.MaximumFileBytes);
                        break;
                }
            });
    }

    /// <summary>
    ///     Draws the listing's highlights anew: a branch's expression in App.xaml's AppLinkBrush, the link text role
    ///     AppColorContrastTests hold at WCAG AA in Dark, Light and High Contrast, and a diagnostic in WinUI's
    ///     secondary text color, the color of the tab's own status line (TabSubtitleStyle), where its read
    ///     diagnostics are written. A TextHighlighter is no element and takes no style, so its brushes are read here
    ///     for the listing's own theme, and the highlighters are built again on each theme change.
    /// </summary>
    private void ApplyFalloutListingHighlights()
    {
        var highlighters = FalloutScriptListingText.TextHighlighters;
        highlighters.Clear();
        if (_falloutListingHighlights.Count == 0)
        {
            return;
        }

        var branch = FalloutListingHighlighter(FalloutListingLinkBrush());
        var diagnostic = FalloutListingHighlighter(FalloutListingDiagnosticBrush());
        foreach (var span in _falloutListingHighlights)
        {
            var highlighter = span.Diagnostic ? diagnostic : branch;
            highlighter.Ranges.Add(new TextRange { StartIndex = span.Start, Length = span.Length });
        }

        highlighters.Add(branch);
        highlighters.Add(diagnostic);
    }

    /// <summary>A highlighter that colors its ranges' text and leaves the surface under them as it is.</summary>
    /// <param name="foreground">The text color.</param>
    /// <returns>The highlighter, with no ranges yet.</returns>
    private static TextHighlighter FalloutListingHighlighter(Brush? foreground) => new()
    {
        Foreground = foreground,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
    };

    /// <summary>The listing's theme changed (the app's setting or High Contrast): its highlights follow.</summary>
    /// <param name="sender">The listing.</param>
    /// <param name="args">Unused.</param>
    private void FalloutScriptListingText_ActualThemeChanged(FrameworkElement sender, object args) =>
        ApplyFalloutListingHighlights();

    /// <summary>
    ///     App.xaml's AppLinkBrush in the listing's theme: High Contrast's while it is on (system-wide, as BandBrushes
    ///     reads it), else the listing's own ActualTheme's, never the application's (the app's theme setting sets
    ///     RequestedTheme on the content root only). App.xaml's theme block is merged last, so it is searched first.
    /// </summary>
    /// <returns>The brush, or null when no merged theme dictionary holds it.</returns>
    private Brush? FalloutListingLinkBrush()
    {
        var theme = "HighContrast";
        if (!FalloutListingAccessibility.HighContrast)
        {
            theme = FalloutScriptListingText.ActualTheme == ElementTheme.Light ? "Light" : "Dark";
        }

        var merged = Application.Current.Resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].ThemeDictionaries.TryGetValue(theme, out var entry) &&
                entry is ResourceDictionary resources && resources.TryGetValue("AppLinkBrush", out var brush))
            {
                return brush as Brush;
            }
        }

        return null;
    }

    /// <summary>
    ///     WinUI's secondary text color in the listing's theme, as BandBrushes builds its band: the value
    ///     AppColorContrast states for the listing's ActualTheme, or under High Contrast the system's window text
    ///     color, which WinUI's High Contrast secondary text takes.
    /// </summary>
    /// <returns>The brush.</returns>
    private SolidColorBrush FalloutListingDiagnosticBrush()
    {
        if (FalloutListingAccessibility.HighContrast &&
            Application.Current.Resources.TryGetValue("SystemColorWindowTextColor", out var value) &&
            value is Windows.UI.Color system)
        {
            return new SolidColorBrush(system);
        }

        var color = AppColorContrast.TextFillColorSecondary(
            FalloutScriptListingText.ActualTheme == ElementTheme.Light ? ContrastTheme.Light : ContrastTheme.Dark);
        return new SolidColorBrush(new Windows.UI.Color { A = color.A, R = color.R, G = color.G, B = color.B });
    }

    /// <summary>Builds the speech cell for the current row whenever a virtualized message cell is reused.</summary>
    private void FalloutSpeech_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        var block = (TextBlock)sender;
        block.Inlines.Clear();
        if (args.NewValue is not FalloutMessageLine line)
        {
            return;
        }

        var label = new Run { Text = line.Speech };
        if (line.AudioVirtualPath is not { } path)
        {
            block.Inlines.Add(label);
            return;
        }

        var link = new Hyperlink();
        link.Inlines.Add(label);
        link.Click += (_, _) =>
        {
            if (!_disposed && !_sourceClosing && ReferenceEquals(block.DataContext, line) &&
                _falloutMessageLines.Any(current => ReferenceEquals(current, line)))
            {
                _ = RevealNodeAsync(path);
            }
        };
        block.Inlines.Add(link);
    }

    /// <summary>The "Filter lines" box changed: the table keeps the rows that hold its text.</summary>
    /// <param name="sender">The box.</param>
    /// <param name="args">The change.</param>
    private void FalloutMessagesFilter_TextChanged(object sender, TextChangedEventArgs args)
    {
        if (!_disposed && FalloutMessagesPanel.Visibility == Visibility.Visible)
        {
            ApplyFalloutMessagesFilter();
        }
    }

    /// <summary>Shows the rows the filter keeps and counts them: "Lines: 243", or "Lines: 23 of 243" while filtering.</summary>
    private void ApplyFalloutMessagesFilter()
    {
        var filter = FalloutMessagesFilter.Text;
        var shown = FalloutMessageLine.Filter(_falloutMessageLines, filter);
        FalloutMessagesList.ItemsSource = shown;
        if (string.IsNullOrWhiteSpace(filter))
        {
            RuntimeLocalization.SetText(FalloutMessagesCount, "AssetPreview_Messages_Count", shown.Count);
        }
        else
        {
            RuntimeLocalization.SetText(FalloutMessagesCount, "AssetPreview_Messages_CountFiltered", shown.Count,
                _falloutMessageLines.Count);
        }
    }

    /// <summary>The catalog of the listing's cut line: the window's display language, else the UI culture's.</summary>
    /// <returns>The catalog.</returns>
    private static IStringCatalog FalloutTextStrings() =>
        MainWindow.Instance?.DisplayLanguage ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
}
