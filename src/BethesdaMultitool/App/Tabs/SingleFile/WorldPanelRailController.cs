using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Drives the Explore &gt; Maps right pane from its icon rail (owner design of December 2, 2026, target 1). The
///     rule is <see cref="WorldPanelRailState" />'s; this collaborator applies it to the borrowed layout: it shows the
///     chosen section's host and title, checks only the open section's toggle, and collapses the pane to the rail by
///     hiding the content and the splitter. The rail keeps its own column. The pane remembers its preferred width
///     and fits alongside the map as the window changes size.
/// </summary>
/// <remarks>Construct, change state and dispose on the elements' owning UI thread.</remarks>
internal sealed class WorldPanelRailController : IDisposable
{
    private readonly WorldPanelRailState _state = new();
    private readonly (WorldPanelSection Section, ToggleButton Toggle)[] _toggles;
    private readonly ColumnDefinition _column;
    private readonly UIElement _splitter;
    private readonly UIElement _content;
    private readonly ButtonBase _collapseButton;
    private readonly TextBlock _title;
    private readonly UIElement _settingsHost;
    private readonly UIElement _performanceHost;
    private readonly UIElement _inspectionHost;
    private readonly UIElement _exportHost;
    private readonly WorldPanelRail _rail;
    private readonly Grid _layout;
    private readonly ColumnDefinition _viewportColumn;
    private readonly Grid _documentLayout;
    private readonly double _preferredViewportMinimum;
    private readonly double _preferredPaneMinimum;
    private readonly double _preferredPaneMaximum;
    private GridLength _expandedWidth;
    private Visibility _expandedSplitterVisibility;
    private XamlRoot? _root;
    private bool _disposed;

    /// <summary>Connects the rail to the pane and shows the starting section (Settings, open).</summary>
    /// <param name="rail">The always-visible rail in its own column.</param>
    /// <param name="column">The content column closed while collapsed.</param>
    /// <param name="splitter">The splitter beside the content column, hidden while collapsed.</param>
    /// <param name="content">The pane's card, holding the header and the three section hosts.</param>
    /// <param name="collapseButton">The pane header's collapse arrow.</param>
    /// <param name="title">The pane header's heading, naming the open section.</param>
    /// <param name="settingsHost">The Settings section's host.</param>
    /// <param name="performanceHost">The Performance section.</param>
    /// <param name="inspectionHost">The Inspection section's host.</param>
    /// <param name="exportHost">The Export section's host.</param>
    /// <param name="layout">The map, splitter, pane and rail grid.</param>
    /// <param name="viewportColumn">The map viewport column.</param>
    /// <param name="documentLayout">The document container that supplies the map's surrounding padding.</param>
    /// <exception cref="ArgumentNullException">A layout element or command is null.</exception>
    public WorldPanelRailController(WorldPanelRail rail, ColumnDefinition column, UIElement splitter,
        UIElement content, ButtonBase collapseButton, TextBlock title, UIElement settingsHost,
        UIElement inspectionHost, UIElement exportHost, UIElement performanceHost,
        Grid layout, ColumnDefinition viewportColumn, Grid documentLayout)
    {
        ArgumentNullException.ThrowIfNull(rail);
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(splitter);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(collapseButton);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settingsHost);
        ArgumentNullException.ThrowIfNull(inspectionHost);
        ArgumentNullException.ThrowIfNull(exportHost);
        ArgumentNullException.ThrowIfNull(performanceHost);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(viewportColumn);
        ArgumentNullException.ThrowIfNull(documentLayout);
        _toggles =
        [
            (WorldPanelSection.Settings, rail.SettingsToggle),
            (WorldPanelSection.Performance, rail.PerformanceToggle),
            (WorldPanelSection.Inspection, rail.InspectionToggle),
            (WorldPanelSection.Export, rail.ExportToggle)
        ];
        _column = column;
        _splitter = splitter;
        _content = content;
        _collapseButton = collapseButton;
        _title = title;
        _settingsHost = settingsHost;
        _inspectionHost = inspectionHost;
        _exportHost = exportHost;
        _performanceHost = performanceHost;
        _rail = rail;
        _layout = layout;
        _viewportColumn = viewportColumn;
        _documentLayout = documentLayout;
        _preferredViewportMinimum = viewportColumn.MinWidth;
        _preferredPaneMinimum = column.MinWidth;
        _preferredPaneMaximum = column.MaxWidth;
        foreach (var (_, toggle) in _toggles)
        {
            toggle.Checked += OnToggleChanged;
            toggle.Unchecked += OnToggleChanged;
        }

        collapseButton.Click += OnCollapseClick;
        _layout.Loaded += OnLayoutLoaded;
        _layout.Unloaded += OnLayoutUnloaded;
        _layout.SizeChanged += OnLayoutSizeChanged;
        ShowSection();
    }

    /// <summary>Raised once after each change of the open section or of the collapsed state.</summary>
    public event EventHandler? Changed;

    /// <summary>The section the pane shows when open.</summary>
    public WorldPanelSection Section => _state.Section;

    /// <summary>Whether only the rail is on screen.</summary>
    public bool IsCollapsed => _state.IsCollapsed;

    /// <summary>Whether <paramref name="section" /> is on screen now: open and chosen, never while collapsed.</summary>
    /// <param name="section">The section to test.</param>
    /// <returns>True only while the pane is open on that section.</returns>
    public bool IsShowing(WorldPanelSection section) => _state.IsShowing(section);

    /// <summary>
    ///     Moves the pane to a section without opening or closing it (an inspected click, a reset). After disposal it
    ///     does nothing: a late viewer event during the document's retirement must not throw.
    /// </summary>
    /// <param name="section">The section to show.</param>
    public void Reveal(WorldPanelSection section)
    {
        if (!_disposed && _state.Reveal(section))
        {
            Present(_state.IsCollapsed);
        }
    }

    /// <summary>
    ///     An inspected click: moves the pane to Inspection as <see cref="Reveal" /> does, but leaves it on Export while an
    ///     export's Live preview runs (<see cref="WorldPanelRailState.RevealInspection" />). Does nothing after disposal.
    /// </summary>
    /// <param name="exportPreviewRunning">Whether an export's Live preview is on in the view now.</param>
    public void RevealInspection(bool exportPreviewRunning)
    {
        if (!_disposed && _state.RevealInspection(exportPreviewRunning))
        {
            Present(_state.IsCollapsed);
        }
    }

    /// <summary>Detaches the rail and the collapse arrow once without changing the borrowed layout.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var (_, toggle) in _toggles)
        {
            toggle.Checked -= OnToggleChanged;
            toggle.Unchecked -= OnToggleChanged;
        }

        _collapseButton.Click -= OnCollapseClick;
        _layout.Loaded -= OnLayoutLoaded;
        _layout.Unloaded -= OnLayoutUnloaded;
        _layout.SizeChanged -= OnLayoutSizeChanged;
        SetRoot(null);
        Changed = null;
    }

    /// <summary>
    ///     A rail icon was flipped (pointer, Space or Enter, or UI Automation's Toggle pattern, which need not raise
    ///     Click): the open section's icon collapses the pane; any other opens or switches to its section. A
    ///     value that already matches the state is the controller's own sync in <see cref="ShowSection" />, ignored
    ///     however the platform delivers it.
    /// </summary>
    /// <param name="sender">The flipped toggle.</param>
    /// <param name="args">The native state notification.</param>
    private void OnToggleChanged(object sender, RoutedEventArgs args)
    {
        if (_disposed || sender is not ToggleButton flipped)
        {
            return;
        }

        var section = SectionOf(flipped);
        if (flipped.IsChecked == (_state.Selected == section))
        {
            return;
        }

        var wasCollapsed = _state.IsCollapsed;
        _state.Activate(section);
        Present(wasCollapsed);
    }

    /// <summary>The pane header's collapse arrow: leaves the rail alone.</summary>
    /// <param name="sender">The collapse arrow.</param>
    /// <param name="args">The native activation notification.</param>
    private void OnCollapseClick(object sender, RoutedEventArgs args)
    {
        if (!_disposed && _state.Collapse())
        {
            Present(wasCollapsed: false);
        }
    }

    /// <summary>Applies one state change to the layout, the section and the toggles, then notifies once.</summary>
    /// <param name="wasCollapsed">The collapsed state before the change.</param>
    private void Present(bool wasCollapsed)
    {
        if (_state.IsCollapsed != wasCollapsed)
        {
            ApplyCollapsed(_state.IsCollapsed);
        }

        ShowSection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the content column to nothing, or restores the exact width the user last dragged it to.</summary>
    /// <param name="collapsed">The new collapsed state.</param>
    private void ApplyCollapsed(bool collapsed)
    {
        if (collapsed)
        {
            // Focus inside the pane (the collapse arrow included) would vanish with it: hand it to the rail.
            var focusInPane = IsWithin(FocusedElement(), _content);
            _expandedWidth = _column.Width;
            _expandedSplitterVisibility = _splitter.Visibility;
            _column.MinWidth = 0;
            _column.MaxWidth = 0;
            _column.Width = new GridLength(0);
            _splitter.Visibility = Visibility.Collapsed;
            _content.Visibility = Visibility.Collapsed;
            FitLayout();
            if (focusInPane)
            {
                ToggleFor(_state.Section).Focus(FocusState.Programmatic);
            }

            return;
        }

        FitLayout();
        _column.Width = _expandedWidth;
        _splitter.Visibility = _expandedSplitterVisibility;
        _content.Visibility = Visibility.Visible;
    }

    private void OnLayoutSizeChanged(object sender, SizeChangedEventArgs args) => FitLayout();

    private void OnLayoutLoaded(object sender, RoutedEventArgs args)
    {
        SetRoot(_layout.XamlRoot);
        FitLayout();
    }

    private void OnLayoutUnloaded(object sender, RoutedEventArgs args) => SetRoot(null);

    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => FitLayout();

    private void SetRoot(XamlRoot? root)
    {
        if (_root is not null)
        {
            _root.Changed -= OnRootChanged;
        }
        _root = root;
        if (_root is not null)
        {
            _root.Changed += OnRootChanged;
        }
    }

    private double VisibleWidth()
    {
        var measuredWidth = _layout.ActualWidth;
        var root = _root;
        if (root?.Content is not { } content)
        {
            return measuredWidth;
        }

        // A child can keep a wider measured size when a narrow workspace clips it.
        var rightInset = _documentLayout.Padding.Right;
        for (var parent = VisualTreeHelper.GetParent(_layout); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ExploreShell shell)
            {
                rightInset += shell.Margin.Right;
                break;
            }
        }

        var left = _layout.TransformToVisual(content).TransformPoint(default).X;
        return Math.Min(measuredWidth, root.Size.Width - left - rightInset);
    }

    private void FitLayout()
    {
        var available = VisibleWidth() - _rail.Width - _layout.ColumnDefinitions[1].Width.Value;
        if (available <= 0)
        {
            if (!_state.IsCollapsed)
            {
                _column.MaxWidth = _preferredPaneMaximum;
                _column.MinWidth = _preferredPaneMinimum;
            }
            return;
        }

        var viewportMinimum = _state.IsCollapsed ? available : available / 2;
        _viewportColumn.MinWidth = Math.Min(_preferredViewportMinimum, viewportMinimum);
        if (_state.IsCollapsed)
        {
            return;
        }

        // Clamp the measured pane width while keeping the user's preferred splitter position for wider layouts.
        var limit = Math.Min(_preferredPaneMaximum, available - _viewportColumn.MinWidth);
        _column.MinWidth = Math.Min(_preferredPaneMinimum, limit);
        _column.MaxWidth = limit;
    }

    /// <summary>Shows the chosen section's host and title and checks only the toggle of the section on screen.</summary>
    private void ShowSection()
    {
        var section = _state.Section;
        _settingsHost.Visibility = section == WorldPanelSection.Settings ? Visibility.Visible : Visibility.Collapsed;
        _performanceHost.Visibility = section == WorldPanelSection.Performance ? Visibility.Visible : Visibility.Collapsed;
        _inspectionHost.Visibility = section == WorldPanelSection.Inspection ? Visibility.Visible : Visibility.Collapsed;
        _exportHost.Visibility = section == WorldPanelSection.Export ? Visibility.Visible : Visibility.Collapsed;
        RuntimeLocalization.SetText(_title, TitleKey(section));
        foreach (var (toggleSection, toggle) in _toggles)
        {
            toggle.IsChecked = _state.Selected == toggleSection;
        }
    }

    /// <summary>The resource key of the pane header's heading for a section.</summary>
    /// <param name="section">The open section.</param>
    /// <returns>The Resources.resw key.</returns>
    private static string TitleKey(WorldPanelSection section) => section switch
    {
        WorldPanelSection.Settings => "WorldPanel_TitleSettings",
        WorldPanelSection.Performance => "Performance_Title",
        WorldPanelSection.Inspection => "WorldPanel_TitleInspection",
        _ => "WorldPanel_TitleExport"
    };

    /// <summary>The section of an invoked toggle.</summary>
    /// <param name="sender">One of the rail's toggles.</param>
    /// <returns>Its section.</returns>
    private WorldPanelSection SectionOf(object sender)
    {
        foreach (var (section, toggle) in _toggles)
        {
            if (ReferenceEquals(toggle, sender))
            {
                return section;
            }
        }

        throw new ArgumentException("The sender is not one of the rail's toggles.", nameof(sender));
    }

    /// <summary>The toggle of a section.</summary>
    /// <param name="section">The section.</param>
    /// <returns>Its rail toggle.</returns>
    private ToggleButton ToggleFor(WorldPanelSection section) => _toggles.First(entry => entry.Section == section).Toggle;

    /// <summary>Reads this pane's native focus without using another window's focused element.</summary>
    /// <returns>The focused element, or null before mounting.</returns>
    private DependencyObject? FocusedElement()
    {
        return _content.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
    }

    /// <summary>Tests native ancestry, the element itself included.</summary>
    /// <param name="element">The element whose ancestry is inspected.</param>
    /// <param name="ancestor">The region being tested.</param>
    /// <returns>True when the element is inside the region.</returns>
    private static bool IsWithin(DependencyObject? element, UIElement ancestor)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }
}
