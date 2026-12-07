using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Layouts;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Draws the pages of the entry the Layouts tab shows (<see cref="LayoutsView" />): reads the entry's document
///     once, under a lease of Explore's browse source, draws one page at a time on a worker and keeps Previous page,
///     Next page and the page number in step (<see cref="LayoutPageCursor" />). The drawing sequence is the one the
///     Records view of a Daggerfall book had; the document comes from the entry's provider instead of the book reader.
/// </summary>
/// <param name="picture">The page picture.</param>
/// <param name="pageNumber">The "Page 1 of 17" line.</param>
/// <param name="status">The line shown in place of a page that cannot be shown.</param>
/// <param name="previous">The Previous page button.</param>
/// <param name="next">The Next page button.</param>
internal sealed class LayoutPageHost(ImagePreviewControl picture, TextBlock pageNumber, TextBlock status,
    Button previous, Button next)
{
    private BrowserSnapshot? _snapshot;
    private LayoutCatalog _catalog = LayoutCatalog.Empty;
    private ILayoutDocument? _document;
    private CancellationTokenSource? _request;
    private LayoutPageCursor _cursor;

    /// <summary>The entry shown, or null when none is.</summary>
    internal LayoutEntry? Entry { get; private set; }

    /// <summary>The page shown or being drawn, from zero.</summary>
    internal int Page => _cursor.Page;

    /// <summary>
    ///     Takes Explore's browse source, or none while it is being replaced. A document read from the previous source
    ///     is dropped and the request in flight cancelled; an entry still shown is drawn again from the new source.
    /// </summary>
    /// <param name="snapshot">The source, or null.</param>
    internal void SetSource(BrowserSnapshot? snapshot)
    {
        CancelRequest();
        _snapshot = snapshot;
        _document = null;
        if (Entry is not null && snapshot is not null)
        {
            _ = ShowPageAsync(_cursor.Page);
        }
        else
        {
            Blank();
        }
    }

    /// <summary>Shows no entry: the request in flight is cancelled and the page area emptied.</summary>
    internal void Clear()
    {
        CancelRequest();
        Entry = null;
        _catalog = LayoutCatalog.Empty;
        _document = null;
        _cursor = default;
        Blank();
    }

    /// <summary>Shows a page of an entry, reading the entry's document when it is not the one already read.</summary>
    /// <param name="catalog">The catalog that listed the entry.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="page">The page, from zero; a page the document does not have lands on its nearest page.</param>
    internal void Show(LayoutCatalog catalog, LayoutEntry entry, int page)
    {
        if (Entry != entry || !ReferenceEquals(_catalog, catalog))
        {
            _document = null;
        }

        _catalog = catalog;
        Entry = entry;
        _ = ShowPageAsync(page);
    }

    /// <summary>
    ///     Turns one page. The buttons stay enabled while a page draws, so the pressed one keeps keyboard focus; a
    ///     press while a page draws is ignored.
    /// </summary>
    /// <param name="step">-1 for Previous page, 1 for Next page.</param>
    internal void TurnPage(int step)
    {
        if (_request is null && _document is not null && _cursor.Step(step) is { } target)
        {
            _ = ShowPageAsync(target.Page);
        }
    }

    /// <summary>Cancels the request in flight synchronously, before the next one replaces it.</summary>
    private void CancelRequest()
    {
        _request?.Cancel();
        _request = null;
    }

    private void Blank()
    {
        picture.Clear();
        picture.SetLoading(false);
        picture.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(pageNumber, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(status, TextBlock.TextProperty, string.Empty);
        previous.IsEnabled = false;
        next.IsEnabled = false;
    }

    private async Task ShowPageAsync(int requested)
    {
        CancelRequest();
        _cursor = LayoutPageCursor.At(requested, _document?.PageCount ?? int.MaxValue);
        if (Entry is not { } entry || _snapshot is not { Source: BethesdaBrowseSource source } snapshot)
        {
            Blank();
            return;
        }

        var catalog = _catalog;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken);
        _request = request;
        var token = request.Token;
        bool Current() => ReferenceEquals(_request, request) && !token.IsCancellationRequested;
        picture.Clear();
        picture.Visibility = Visibility.Visible;
        picture.SetLoading(true);
        RuntimeLocalization.SetRaw(pageNumber, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(status, TextBlock.TextProperty, string.Empty);

        try
        {
            var document = _document;
            if (document is null)
            {
                await using (var lease = snapshot.AcquireLease())
                {
                    document = await Task.Run(() => catalog.Open(entry, source.Session.FileSystem, token), token);
                }

                if (!Current())
                {
                    return;
                }

                _document = document;
            }

            var cursor = LayoutPageCursor.At(requested, document.PageCount);
            _cursor = cursor;
            if (cursor.PageCount == 0)
            {
                picture.Visibility = Visibility.Collapsed;
                RuntimeLocalization.SetText(status, "Layouts_NoPages");
                Announce(status);
                return;
            }

            var pixels = await Task.Run(() => document.Draw(cursor.Page), token);
            if (!Current())
            {
                return;
            }

            picture.SetSource(AssetBitmapFactory.FromPremultipliedBgra(document.Width, document.Height, pixels));
            RuntimeLocalization.SetText(pageNumber, "Layouts_PageNumber", cursor.Number, cursor.PageCount);
            Announce(pageNumber);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer request, another entry or a source replacement took over: it publishes, this one does not.
        }
        catch (Exception error)
        {
            if (Current())
            {
                Logger.Instance.Warn("[Layouts] Cannot draw {0}, page {1}: {2}", entry.Title, requested + 1, error);
                picture.Visibility = Visibility.Collapsed;
                RuntimeLocalization.SetText(status, "Layouts_Unavailable");
                Announce(status);
            }
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                picture.SetLoading(false);
                var settled = !token.IsCancellationRequested && _document is not null;
                previous.IsEnabled = settled && _cursor.CanGoPrevious;
                next.IsEnabled = settled && _cursor.CanGoNext;
            }
        }
    }

    private static void Announce(TextBlock text)
    {
        var peer = FrameworkElementAutomationPeer.FromElement(text) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(text);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
