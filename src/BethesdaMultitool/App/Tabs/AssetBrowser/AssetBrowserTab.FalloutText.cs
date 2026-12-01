using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The preview pane's two Fallout text surfaces (F12-TEXT). A <c>.MSG</c> message file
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
    private readonly LatestOnlyJob _falloutTextLoad = new();
    private IReadOnlyList<FalloutMessageLine> _falloutMessageLines = [];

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
            ShowFalloutScriptListing(node);
        }
    }

    /// <summary>Cancels a pending read and collapses the table and the listing.</summary>
    private void HideFalloutText()
    {
        _falloutTextLoad.Cancel();
        _falloutMessageLines = [];
        FalloutMessagesList.ItemsSource = null;
        FalloutMessagesPanel.Visibility = Visibility.Collapsed;
        FalloutScriptListingText.Text = string.Empty;
        FalloutScriptListingText.Visibility = Visibility.Collapsed;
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
                        FalloutScriptListingText.Visibility = Visibility.Visible;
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
