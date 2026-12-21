using System.Globalization;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using BethesdaMultitool.Localization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Workspaces;
using Path = System.IO.Path;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>Displays optional Creation Kit diagrams separately from plugin-derived dialogue.</summary>
public sealed partial class DialogueViewsControl : UserControl, IDisposable
{
    private IReadOnlyList<DialogueViewDocument> _documents = [];
    private IReadOnlyList<WorkspaceEntry> _entries = [];
    private int _selectedIndex = -1;
    private readonly Canvas _canvas = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _open = new();
    private readonly Button _folder = new();
    private readonly CheckBox _tables = new() { IsChecked = true };
    private readonly CheckBox _colors = new() { IsChecked = true };
    private readonly Button _focus = new() { IsEnabled = false };
    private readonly StackPanel _nodeDetails = new() { Spacing = 8 };
    private readonly ScrollViewer _scroll;
    private readonly long _statusCallback;
    private DocumentWorkspace? _workspace;
    private ZoomBar? _zoom;
    private string? _selectedNodeId;
    private FrameworkElement? _selectedNodeElement;
    private int _generation;
    private int _listRevision;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213",
        Justification = "Each LoadPathAsync owns its cancellation source until the worker drains; Dispose cancels that owner.")]
    private CancellationTokenSource? _loading;
    private bool _disposed;

    /// <summary>Creates a sidecar picker and a zoomable diagram view that fills its containing tab.</summary>
    public DialogueViewsControl()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        RuntimeLocalization.Set(_open, ContentControl.ContentProperty, "DialogueViews_Open");
        RuntimeLocalization.Set(_folder, ContentControl.ContentProperty, "DialogueViews_Folder");
        RuntimeLocalization.Set(_tables, ContentControl.ContentProperty, "DialogueViews_XmlTables");
        RuntimeLocalization.Set(_colors, ContentControl.ContentProperty, "DialogueViews_OriginalColors");
        RuntimeLocalization.Set(_focus, ContentControl.ContentProperty, "DialogueViews_Focus");
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_Description");
        AutomationProperties.SetAutomationId(_open, "DialogueViews.Open");
        AutomationProperties.SetAutomationId(_folder, "DialogueViews.Folder");
        AutomationProperties.SetAutomationId(_tables, "DialogueViews.XmlTables");
        AutomationProperties.SetAutomationId(_colors, "DialogueViews.OriginalColors");
        AutomationProperties.SetAutomationId(_focus, "DialogueViews.Focus");
        RuntimeLocalization.Set(_open, AutomationProperties.NameProperty, "DialogueViews_Open");
        RuntimeLocalization.Set(_folder, AutomationProperties.NameProperty, "DialogueViews_Folder");
        RuntimeLocalization.Set(_tables, AutomationProperties.NameProperty, "DialogueViews_XmlTables");
        RuntimeLocalization.Set(_colors, AutomationProperties.NameProperty, "DialogueViews_OriginalColors");
        RuntimeLocalization.Set(_focus, AutomationProperties.NameProperty, "DialogueViews_Focus");
        _open.Click += Open_Click;
        _folder.Click += Folder_Click;
        _tables.Click += Restyle_Click;
        _colors.Click += Restyle_Click;
        _focus.Click += Focus_Click;
        _scroll = new ScrollViewer
        {
            Content = _canvas, ZoomMode = ZoomMode.Enabled, MinZoomFactor = 0.1f, MaxZoomFactor = 4,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Enabled,
            Visibility = Visibility.Collapsed
        };
        _scroll.ViewChanged += Scroll_ViewChanged;
        _statusCallback = _status.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
        {
            if (_workspace is not null) _workspace.Status = _status.Text;
        });
        Unloaded += OnUnloaded;
    }

    /// <summary>Mounts the Shared document browser with the existing authored canvas and source commands.</summary>
    internal void Initialize(LocalizationController localization,
        Func<CancellationToken, Task<PluginDialogueViewSource?>> loadPlugin)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_workspace is not null) throw new InvalidOperationException("Dialogue Views is already initialized.");
        _zoom = new ZoomBar(localization, "DialogueViews") { Zoom = double.NaN };
        _zoom.Requested += Zoom_Requested;
        _status.Style = (Style)Application.Current.Resources["ExploreMetadataStyle"];
        var details = new StackPanel { Spacing = 8, Children = { _status, _nodeDetails } };
        _workspace = new DocumentWorkspace(localization, new DocumentWorkspaceParts
        {
            ListTitleKey = "DialogueViews_Documents",
            DetailsTitleKey = "DialogueViews_Selection",
            Kinds = [new WorkspaceEntryKind("xml", "DialogueViews_Documents", "DialogueViews_Find", "DialogueViews_Count")],
            Stage = _scroll,
            StageFills = true,
            HeadCommands = [_zoom, _focus],
            Details = details,
            DetailsFolded = true,
            Sizes = new WorkspaceColumnSizes(List: 245, Main: 520, Panel: 298, ListMaximum: 245)
        }, "DialogueViews");
        AutomationProperties.SetAutomationId(_workspace.List, "DialogueViews.Documents");
        RuntimeLocalization.Set(_workspace.List, AutomationProperties.NameProperty, "DialogueViews_Documents");
        _workspace.List.SelectionChanged += Document_SelectionChanged;
        _workspace.List.SetEntries(_entries);
        if (CurrentDocument is not null)
        {
            _workspace.List.Selected = _entries[_selectedIndex];
            _workspace.ShowName(_entries[_selectedIndex].Title);
        }
        _workspace.Status = _status.Text;
        InitializePluginModes(localization, loadPlugin);
    }

    /// <summary>Requests navigation using an explicitly selected potential plugin FormID.</summary>
    public event EventHandler<uint>? ReferenceRequested;

    internal DialogueViewDocument? CurrentDocument => _selectedIndex >= 0 && _selectedIndex < _documents.Count
        ? _documents[_selectedIndex] : null;

    internal DialogueViewNavLocation? CaptureLocation() => !IsXmlMode ? CapturePluginLocation() :
        CurrentDocument is null ? null :
            new(_listRevision, _selectedIndex, _scroll.HorizontalOffset, _scroll.VerticalOffset, _scroll.ZoomFactor);

    internal bool CanRestore(DialogueViewNavLocation state) =>
        state.PluginEntryId is { } entry ? state.Revision == _pluginRevision && _pluginEntries.ContainsKey(entry) :
            state.Revision == _listRevision && state.Index >= 0 && state.Index < _documents.Count;

    internal void RestoreLocation(DialogueViewNavLocation state)
    {
        if (state.PluginEntryId is not null)
        {
            RestorePluginLocation(state);
            return;
        }
        _modes?.Select(XmlMode);
        OpenDocument(state.Index, fit: false);
        UpdateLayout();
        _scroll.ChangeView(state.X, state.Y, state.Zoom, true);
    }

    /// <summary>Clears sidecars and invalidates an unfinished load when the owning record source changes.</summary>
    public void Reset()
    {
        if (_disposed) return;
        _generation++;
        _listRevision++;
        _loading?.Cancel();
        SetDocuments([]);
        ResetPluginSource();
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_Description");
    }

    /// <summary>Loads a selected XML or ZIP sidecar without navigating native pickers from automation.</summary>
    private async void Open_Click(object sender, RoutedEventArgs args)
    {
        var generation = _generation;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".xml");
            picker.FileTypeFilter.Add(".zip");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
            if (await picker.PickSingleFileAsync() is { } file && generation == _generation)
            {
                await LoadPathAsync(file.Path);
            }
        }
        catch (Exception exception)
        {
            if (generation == _generation) { _status.Text = exception.Message; }
        }
    }

    /// <summary>Loads a selected sidecar folder while preserving the opened plugin.</summary>
    private async void Folder_Click(object sender, RoutedEventArgs args)
    {
        var generation = _generation;
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
            if (await picker.PickSingleFolderAsync() is { } folder && generation == _generation)
            {
                await LoadPathAsync(folder.Path);
            }
        }
        catch (Exception exception)
        {
            if (generation == _generation) { _status.Text = exception.Message; }
        }
    }

    /// <summary>Loads diagrams off the UI thread and discards results from an obsolete source.</summary>
    /// <param name="path">The XML, ZIP, or folder path.</param>
    /// <returns>Completion of loading and presentation.</returns>
    internal async Task LoadPathAsync(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var generation = ++_generation;
#pragma warning disable S6966 // Cancel synchronously before replacing the load owner; awaiting here would allow a newer load to publish its owner first.
        _loading?.Cancel();
#pragma warning restore S6966
        using var cancellation = new CancellationTokenSource();
        _loading = cancellation;
        _open.IsEnabled = _folder.IsEnabled = false;
        try
        {
            var documents = await Task.Run(() => DialogueViewReader.ReadPath(path, cancellation.Token), cancellation.Token);
            if (generation != _generation) { return; }
            _listRevision++;
            SetDocuments(documents);
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_Loaded", documents.Count);
            if (documents.Count > 0) { OpenDocument(0); }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Superseded/reset loads finish without publishing their obsolete result.
        }
        catch (Exception exception)
        {
            if (generation == _generation) { _status.Text = exception.Message; }
        }
        finally
        {
            if (ReferenceEquals(_loading, cancellation))
            {
                _loading = null;
                if (!_disposed) _open.IsEnabled = _folder.IsEnabled = true;
            }
        }
    }

    /// <summary>Shows an unresolved reference beside the diagram even without plugin dialogue.</summary>
    public void ShowUnresolvedReference(uint formId)
    {
        if (!IsXmlMode && _pluginWorkspace is not null)
            _pluginWorkspace.Status = PluginText("DialogueViews_PluginUnresolved", $"{formId:X8}");
        else
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_Unresolved", $"{formId:X8}");
    }

    private void SetDocuments(IReadOnlyList<DialogueViewDocument> documents)
    {
        _documents = documents;
        _selectedIndex = -1;
        var repeatedNames = documents.GroupBy(d => Path.GetFileName(d.Source), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _entries = documents.Select((document, index) =>
        {
            var name = Path.GetFileName(document.Source);
            return new WorkspaceEntry(index.ToString(CultureInfo.InvariantCulture),
                repeatedNames.Contains(name) ? document.Source : name, Kind: "xml");
        }).ToArray();
        if (_workspace is not null)
        {
            _workspace.List.Selected = null;
            _workspace.List.SetEntries(_entries);
        }
        _workspace?.ShowName(string.Empty);
        _canvas.Children.Clear();
        _scroll.Visibility = Visibility.Collapsed;
        if (_zoom is not null) _zoom.Zoom = double.NaN;
        ClearNodeDetails();
        UpdateMatchingCommands();
    }

    private void Document_SelectionChanged(object? sender, EventArgs args)
    {
        if (_workspace?.List.Selected is { } entry &&
            int.TryParse(entry.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            OpenDocument(index);
        }
    }

    private void OpenDocument(int index, bool fit = true)
    {
        if (index < 0 || index >= _documents.Count) return;
        _selectedIndex = index;
        if (_workspace is not null)
        {
            var entry = _entries[index];
            _workspace.List.Selected = entry;
            _workspace.ShowName(entry.Title);
        }
        ClearNodeDetails();
        RenderDocument(resetView: true);
        UpdateMatchingCommands();
        if (fit && _scroll.Visibility == Visibility.Visible)
        {
            _scroll.UpdateLayout();
            Zoom_Requested(null, MapZoom.Fit);
        }
    }

    private void Restyle_Click(object sender, RoutedEventArgs args) => RenderDocument(resetView: false);

    /// <summary>Shows the selected diagram with its authored positions and link routing.</summary>
    private void RenderDocument(bool resetView)
    {
        var oldX = _scroll.HorizontalOffset;
        var oldY = _scroll.VerticalOffset;
        var oldZoom = _scroll.ZoomFactor;
        _canvas.Children.Clear();
        _selectedNodeElement = null;
        var document = CurrentDocument;
        if (document is null) { return; }
        var originalColors = _colors.IsChecked == true;
        var showTables = _tables.IsChecked == true;
        var bounds = document.Nodes.Select((node, index) => node.Bounds ??
            new DialogueViewBounds(index % 3 * 320, index / 3 * 160, 300, 120)).ToArray();
        var routes = document.Links.Select(link => ParseRoute(link.Points)).ToArray();
        var xs = bounds.SelectMany(rectangle => new[] { rectangle.X, rectangle.X + rectangle.Width })
            .Concat(routes.SelectMany(route => route.Select(point => point.X))).ToArray();
        var ys = bounds.SelectMany(rectangle => new[] { rectangle.Y, rectangle.Y + rectangle.Height })
            .Concat(routes.SelectMany(route => route.Select(point => point.Y))).ToArray();
        var minX = xs.DefaultIfEmpty(0).Min();
        var minY = ys.DefaultIfEmpty(0).Min();
        var extentX = xs.DefaultIfEmpty(300).Max() - minX;
        var extentY = ys.DefaultIfEmpty(120).Max() - minY;
        if (!double.IsFinite(extentX) || !double.IsFinite(extentY))
        {
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_CoordinatesTooLarge");
            _scroll.Visibility = Visibility.Collapsed;
            if (_zoom is not null) _zoom.Zoom = double.NaN;
            ClearNodeDetails();
            return;
        }
        // A single scale preserves the authored geometry when the canvas needs a finite display extent.
        var scale = Math.Min(1, 100000 / Math.Max(1, Math.Max(extentX, extentY)));
        _canvas.Width = Math.Max(320, extentX * scale + 32);
        _canvas.Height = Math.Max(200, extentY * scale + 32);
        var knownIds = document.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var missingLinks = document.Links.Count(link => link.OriginId is null || link.DestinationId is null ||
            !knownIds.Contains(link.OriginId) || !knownIds.Contains(link.DestinationId));
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_DiagramSummary", document.Nodes.Count, document.Links.Count, missingLinks);
        if (showTables && document.Nodes.Any(node => node.Table is not null))
        {
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueViews_TableSummary", document.Nodes.Count, document.Links.Count, missingLinks);
        }
        var elements = new List<(UIElement Element, int Order)>();
        var linkIndex = 0;
        foreach (var link in document.Links)
        {
            var line = new Polyline
            {
                Stroke = originalColors && link.StrokeColorArgb is { } argb ? SourceBrush(argb) : new SolidColorBrush(Colors.Gray),
                StrokeThickness = link.StrokeWidth * scale ?? 2
            };
            AutomationProperties.SetAutomationId(line, "DialogueViews.Link." + link.Id);
            foreach (var point in routes[linkIndex++])
            {
                line.Points.Add(new Windows.Foundation.Point((point.X - minX) * scale + 16, (point.Y - minY) * scale + 16));
            }
            elements.Add((line, link.ZIndex ?? Canvas.GetZIndex(line)));
            if (!string.IsNullOrWhiteSpace(link.Text))
            {
                var label = new TextBlock { IsTextSelectionEnabled = true };
                SetLabelText(label, link.LabelText, link.Text);
                AutomationProperties.SetAutomationId(label, "DialogueViews.LinkLabel." + link.Id);
                var point = line.Points.Count > 0 ? line.Points[line.Points.Count / 2] : new Windows.Foundation.Point(16, 16);
                Canvas.SetLeft(label, point.X);
                Canvas.SetTop(label, point.Y);
                elements.Add((label, link.ZIndex ?? Canvas.GetZIndex(label)));
            }
        }
        var index = 0;
        foreach (var node in document.Nodes)
        {
            if (showTables && node.Table is { } table && table.SupportsNativeLayout(bounds[index]))
            {
                var tableView = CreateTableView(node, table, bounds[index], scale, document, originalColors);
                Canvas.SetLeft(tableView, (bounds[index].X - minX) * scale + 16);
                Canvas.SetTop(tableView, (bounds[index].Y - minY) * scale + 16);
                AttachNodeSelection(tableView, node, document);
                elements.Add((tableView, node.ZIndex ?? Canvas.GetZIndex(tableView)));
                index++;
                continue;
            }
            var panel = new StackPanel { Spacing = 4 };
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            SetLabelText(label, node.LabelText, node.Text);
            if (originalColors && node.ShapeTextColorArgb is { } textColor) { label.Foreground = SourceBrush(textColor); }
            panel.Children.Add(label);
            foreach (var formId in node.FormIds)
            {
                var reference = new HyperlinkButton { Content = $"{formId:X8}", Tag = formId, Padding = new Thickness(0) };
                reference.Click += Reference_Click;
                panel.Children.Add(reference);
            }
            var border = new Border
            {
                Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                Padding = new Thickness(8), BorderThickness = new Thickness(1),
                BorderBrush = originalColors && node.ShapeStrokeColorArgb is { } stroke ? SourceBrush(stroke) : new SolidColorBrush(Colors.Gray),
                Background = originalColors && node.ShapeFillColorArgb is { } fill ? SourceBrush(fill) : (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                Width = bounds[index].Width * scale, Height = bounds[index].Height * scale
            };
            AutomationProperties.SetAutomationId(border, "DialogueViews.Node." + node.Id);
            ToolTipService.SetToolTip(border, node.ToolTip);
            Canvas.SetLeft(border, (bounds[index].X - minX) * scale + 16);
            Canvas.SetTop(border, (bounds[index].Y - minY) * scale + 16);
            AttachNodeSelection(border, node, document);
            elements.Add((border, node.ZIndex ?? Canvas.GetZIndex(border)));
            index++;
        }
        // Stable insertion preserves authored order and equal-index ties without imposing
        // Canvas.ZIndex's narrower numeric range on the source document.
        foreach (var item in elements.OrderBy(item => item.Order))
        {
            _canvas.Children.Add(item.Element);
        }
        _scroll.Visibility = Visibility.Visible;
        _scroll.ChangeView(resetView ? 0 : oldX, resetView ? 0 : oldY, resetView ? 1 : oldZoom, true);
        if (_zoom is not null) _zoom.Zoom = resetView ? 1 : oldZoom;
    }

    private void AttachNodeSelection(FrameworkElement element, DialogueViewNode node, DialogueViewDocument document)
    {
        element.Tapped += (_, _) =>
        {
            if (ReferenceEquals(CurrentDocument, document)) SelectNode(element, node, reveal: true);
        };
        if (node.Id == _selectedNodeId) SelectNode(element, node, reveal: false);
    }

    private void SelectNode(FrameworkElement element, DialogueViewNode node, bool reveal)
    {
        _selectedNodeId = node.Id;
        _selectedNodeElement = element;
        _focus.IsEnabled = true;
        _nodeDetails.Children.Clear();
        _nodeDetails.Children.Add(new TextBlock { Text = node.Id, Style = (Style)Application.Current.Resources["ExploreMetadataStyle"] });
        if (!string.IsNullOrWhiteSpace(node.Text))
        {
            _nodeDetails.Children.Add(new TextBlock { Text = node.Text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }
        if (!string.IsNullOrWhiteSpace(node.ToolTip) && !StringComparer.Ordinal.Equals(node.Text, node.ToolTip))
        {
            _nodeDetails.Children.Add(new TextBlock { Text = node.ToolTip, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        }
        foreach (var id in node.FormIds)
        {
            var link = new HyperlinkButton { Content = $"{id:X8}", Tag = id };
            link.Click += Reference_Click;
            _nodeDetails.Children.Add(link);
        }
        if (reveal) _workspace?.ShowDetails();
    }

    private void ClearNodeDetails()
    {
        _selectedNodeId = null;
        _selectedNodeElement = null;
        _focus.IsEnabled = false;
        _nodeDetails.Children.Clear();
    }

    private void Zoom_Requested(object? sender, MapZoom zoom)
    {
        if (CurrentDocument is null || _scroll.Visibility != Visibility.Visible) return;
        var factor = zoom switch
        {
            MapZoom.In => _scroll.ZoomFactor * 1.25,
            MapZoom.Out => _scroll.ZoomFactor / 1.25,
            MapZoom.Fit => Math.Min(_scroll.ViewportWidth / _canvas.Width, _scroll.ViewportHeight / _canvas.Height),
            _ => 1
        };
        if (!double.IsFinite(factor) || factor <= 0) return;
        var target = (float)Math.Clamp(factor, _scroll.MinZoomFactor, _scroll.MaxZoomFactor);
        _scroll.ChangeView(null, null, target, disableAnimation: true);
    }

    private void Scroll_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (_zoom is not null && _scroll.Visibility == Visibility.Visible) _zoom.Zoom = _scroll.ZoomFactor;
    }

    private void Focus_Click(object sender, RoutedEventArgs args)
    {
        if (_selectedNodeElement is not { } element) return;
        var factor = _scroll.ZoomFactor;
        var x = (Canvas.GetLeft(element) + element.ActualWidth / 2) * factor - _scroll.ViewportWidth / 2;
        var y = (Canvas.GetTop(element) + element.ActualHeight / 2) * factor - _scroll.ViewportHeight / 2;
        _scroll.ChangeView(Math.Max(0, x), Math.Max(0, y), null, disableAnimation: true);
    }

    /// <summary>Reads finite route points without changing the source document's original route text.</summary>
    private static List<Windows.Foundation.Point> ParseRoute(IReadOnlyList<string> values)
    {
        var result = new List<Windows.Foundation.Point>();
        foreach (var value in values)
        {
            var parts = value.Split(',');
            if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) &&
                double.IsFinite(x) && double.IsFinite(y))
            {
                result.Add(new Windows.Foundation.Point(x, y));
            }
        }
        return result;
    }

    /// <summary>Raises an explicit record-navigation request; it never changes plugin data.</summary>
    private void Reference_Click(object sender, RoutedEventArgs args) => ReferenceRequested?.Invoke(this, (uint)((HyperlinkButton)sender).Tag);

    /// <summary>Invalidates pending load results when the view is detached.</summary>
    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _generation++;
        _loading?.Cancel();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _generation++;
            _loading?.Cancel();
            Unloaded -= OnUnloaded;
            _scroll.ViewChanged -= Scroll_ViewChanged;
            _status.UnregisterPropertyChangedCallback(TextBlock.TextProperty, _statusCallback);
            if (_zoom is not null) _zoom.Requested -= Zoom_Requested;
        }
        if (_workspace is { } workspace)
        {
            workspace.List.SelectionChanged -= Document_SelectionChanged;
            workspace.Dispose();
            _workspace = null;
        }
        DisposePluginModes();
        _documents = [];
        _entries = [];
        _selectedIndex = -1;
        _canvas.Children.Clear();
        ClearNodeDetails();
    }
}
