using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>Shows a selected DBOK page beside the normal Records property grid, or above it in a narrow pane.</summary>
internal sealed partial class DaggerfallBookRecordControl : UserControl
{
    private readonly BrowserSnapshot _snapshot;
    private readonly BethesdaBrowseSource _source;
    private readonly string _name;
    private readonly FrameworkElement _fields;
    private readonly Grid _layout = new();
    private readonly StackPanel _bookPanel = new() { Spacing = 6 };
    private readonly ImagePreviewControl _picture = new() { Height = 272, FilteringEnabled = false };
    private readonly TextBlock _pageNumber = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _previous = new() { IsEnabled = false };
    private readonly Button _next = new() { IsEnabled = false };
    private DaggerfallBookPreviewSource? _document;
    private CancellationTokenSource? _request;
    private int _page;

    private DaggerfallBookRecordControl(BrowserSnapshot snapshot, BethesdaBrowseSource source, string name,
        FrameworkElement fields)
    {
        _snapshot = snapshot;
        _source = source;
        _name = name;
        _fields = fields;

        _picture.SetLocalization(MainWindow.Instance!.Localization);
        RuntimeLocalization.Set(_picture, AutomationProperties.NameProperty, "DaggerfallBook_PagePreview");
        RuntimeLocalization.Set(_previous, ContentControl.ContentProperty, "DaggerfallBook_Previous");
        RuntimeLocalization.Set(_next, ContentControl.ContentProperty, "DaggerfallBook_Next");
        AutomationProperties.SetAutomationId(_picture, "Records.Book.Preview");
        AutomationProperties.SetAutomationId(_previous, "Records.Book.Previous");
        AutomationProperties.SetAutomationId(_next, "Records.Book.Next");
        AutomationProperties.SetAutomationId(_pageNumber, "Records.Book.Page");
        AutomationProperties.SetLiveSetting(_pageNumber, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _previous.Click += (_, _) => TurnPage(-1);
        _next.Click += (_, _) => TurnPage(1);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_previous);
        buttons.Children.Add(_next);
        buttons.Children.Add(_pageNumber);
        _bookPanel.Children.Add(_picture);
        _bookPanel.Children.Add(buttons);
        _bookPanel.Children.Add(_status);

        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        _layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _layout.Children.Add(_bookPanel);
        Content = _layout;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ArrangeFields(0);
        SizeChanged += (_, e) => ArrangeFields(e.NewSize.Width);
        Loaded += (_, _) => { _ = ShowPageAsync(_page); };
        Unloaded += (_, _) =>
        {
            _request?.Cancel();
            _request = null;
            _document = null;
            _picture.Clear();
        };
    }

    /// <summary>Wraps the property grid SelectBrowserNode has just built. All its fields and navigation callbacks survive.</summary>
    internal static void Attach(StackPanel properties, BrowserSnapshot? snapshot, object? data)
    {
        if (snapshot is null || snapshot.Source is not BethesdaBrowseSource source ||
            source.Session.Profile is { Game: not BethesdaGame.Daggerfall } ||
            DaggerfallBookPreviewSource.NameOf(data) is not { } name ||
            properties.Children.Count != 1 || properties.Children[0] is not FrameworkElement fields)
            return;

        var control = new DaggerfallBookRecordControl(snapshot, source, name, fields);
        properties.Children.RemoveAt(0);
        control._layout.Children.Add(fields);
        properties.Children.Add(control);
    }

    /// <summary>Restores the text fields while an Explore source opening is being retired.</summary>
    internal static void Leave(StackPanel properties)
    {
        if (properties.Children.Count != 1 || properties.Children[0] is not DaggerfallBookRecordControl control)
            return;

        control._request?.Cancel();
        control._request = null;
        control._layout.Children.Remove(control._fields);
        properties.Children.Clear();
        properties.Children.Add(control._fields);
    }

    private void ArrangeFields(double width)
    {
        // Allow a 320-pixel book and a 320-pixel field column, with a gutter.
        bool beside = width >= 656;
        _layout.ColumnDefinitions[0].Width = beside ? new GridLength(320) : new GridLength(1, GridUnitType.Star);
        _layout.ColumnDefinitions[1].Width = beside ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        _layout.ColumnSpacing = beside ? 16 : 0;
        _layout.RowSpacing = beside ? 0 : 12;
        Grid.SetColumn(_fields, beside ? 1 : 0);
        Grid.SetRow(_fields, beside ? 0 : 1);
    }

    private static void Announce(TextBlock text)
    {
        var peer = FrameworkElementAutomationPeer.FromElement(text) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(text);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    ///     Turns one stored page. The buttons stay enabled while a page draws, so the pressed one keeps keyboard focus;
    ///     a press while a page draws is ignored.
    /// </summary>
    private void TurnPage(int step)
    {
        int page = _page + step;
        if (_request is null && _document is { } book && page >= 0 && page < book.PageCount)
            _ = ShowPageAsync(page);
    }

    /// <summary>Cancels the request in flight synchronously, before the next one replaces it.</summary>
    private void CancelRequest() => _request?.Cancel();

    private async Task ShowPageAsync(int page)
    {
        CancelRequest();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_snapshot.CancellationToken);
        _request = request;
        var token = request.Token;
        bool Current() => ReferenceEquals(_request, request) && !token.IsCancellationRequested;
        _page = page;
        _picture.Clear();
        _picture.Visibility = Visibility.Visible;
        _picture.SetLoading(true);
        RuntimeLocalization.SetRaw(_pageNumber, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, string.Empty);

        try
        {
            var book = _document;
            if (book is null)
            {
                await using (var lease = _snapshot.AcquireLease())
                {
                    book = await Task.Run(() => DaggerfallBookPreviewSource.Read(_source.Session.FileSystem, _name, token), token);
                }
                if (!Current()) return;
                _document = book;
            }
            if (!Current()) return;
            if (book.PageCount == 0)
            {
                _picture.Visibility = Visibility.Collapsed;
                RuntimeLocalization.SetText(_status, "DaggerfallBook_NoPages");
                Announce(_status);
                return;
            }
            _page = Math.Clamp(page, 0, book.PageCount - 1);
            int selected = _page;
            var pixels = await Task.Run(() => book.Draw(selected), token);
            if (!Current()) return;
            _picture.SetSource(AssetBitmapFactory.FromPremultipliedBgra(
                DaggerfallBookPageRenderer.Width, DaggerfallBookPageRenderer.Height, pixels));
            RuntimeLocalization.SetText(_pageNumber, "DaggerfallBook_PageNumber", selected + 1, book.PageCount);
            Announce(_pageNumber);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (Current())
            {
                Logger.Instance.Warn("[Records] Cannot draw {0}, page {1}: {2}", _name, page + 1, error);
                _picture.Visibility = Visibility.Collapsed;
                RuntimeLocalization.SetText(_status, "DaggerfallBook_Unavailable");
                Announce(_status);
            }
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                _picture.SetLoading(false);
                _previous.IsEnabled = !token.IsCancellationRequested && _document is not null && _page > 0;
                _next.IsEnabled = !token.IsCancellationRequested && _document is { } book && _page + 1 < book.PageCount;
            }
        }
    }
}
