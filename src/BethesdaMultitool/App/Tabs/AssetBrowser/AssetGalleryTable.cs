using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Tables;

namespace BethesdaMultitool;

/// <summary>
///     Makes the gallery's List mode the Explorer-style Details table. It lays the header out for the column set the
///     attached source can fill (<see cref="AssetGalleryColumns.ForSource" />, with the Folder column while subfolders
///     are included, <see cref="AssetGalleryColumns.ForScope" />), mounts the Shared
///     <see cref="FileTableBehavior" /> over the gallery's own item view for column resizing, fit-to-contents and the
///     cell Copy the gallery adds to its item menu, places each realized row's cells to match, and owns the sort.
///     <para>
///         The header buttons and row cells are authored in <c>AssetBrowserTab.xaml</c>, one per
///         <see cref="AssetGalleryColumn" />, each tagged with <see cref="AssetGalleryColumns.Id" />. A column the source
///         cannot fill is collapsed and leaves the grid; Shared's table is remounted whenever the column set changes,
///         because it creates its resize handles once per mount.
///     </para>
///     <para>
///         Shared never gives a row its columns: it adopts only a row that already has as many columns as the header and
///         then copies widths. So every row is placed here, by <see cref="PlaceRow" />, at three moments: when its
///         template root loads (the tab's <c>DetailsRow_Loaded</c>, which reaches the rows of containers the gallery has
///         just created or re-templated), when its retained root is rebound (the item view's phase-zero notification),
///         and when the column set changes (<see cref="PlaceRealizedRows" />).
///     </para>
///     <para>
///         The sort is BMT's (<see cref="AssetGallerySort" />), not Shared's <c>SortProperty</c>: a Details sort keeps
///         unknown values (a picture the loader has not reached, an archive entry's date) last in BOTH directions, which
///         the Shared projection's null-first comparer cannot; it applies to the gallery source, so the Thumbnail view
///         shows the same order; and it persists beside the view mode in the same workflow store. The header buttons
///         therefore carry no <c>SortProperty</c>, and the Shared table never re-sorts or re-sources the item view.
///     </para>
/// </summary>
internal sealed class AssetGalleryTable : IAsyncDisposable
{
    private const string AscendingGlyph = "\uE70E";
    private const string DescendingGlyph = "\uE70D";

    private readonly Grid _header;
    private readonly Dictionary<AssetGalleryColumn, (Button Button, FontIcon Glyph)> _headers = [];
    private readonly ThumbnailGallery _gallery;
    private readonly Grid _host;
    private readonly ListViewBase _items;
    private readonly Dictionary<AssetGalleryColumn, GridLength> _widths = [];
    private long _choiceRevision;
    private IReadOnlyList<AssetGalleryColumn> _columns = [];
    private bool _disposed;
    private int[] _placement = [];
    private AssetGallerySort _preference = AssetGallerySort.None;
    private LatestValueWriter<AssetGallerySort>? _saves;
    private object _schema = new();

    /// <summary>Adopts the authored header, places the columns every file fills, and mounts the Shared table.</summary>
    /// <param name="host">The Grid that hosts the gallery; the Shared table mounts and unmounts with it.</param>
    /// <param name="header">The gallery's List header: one tagged sort button per Details column.</param>
    /// <param name="gallery">The gallery whose List mode becomes the table.</param>
    /// <exception cref="InvalidOperationException">The header does not hold exactly one tagged button per column.</exception>
    internal AssetGalleryTable(Grid host, Grid header, ThumbnailGallery gallery)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(gallery);
        _gallery = gallery;
        _host = host;
        _header = header;
        _items = gallery.ItemsView;
        foreach (var button in header.Children.OfType<Button>())
        {
            if (button.Tag is not string id || !AssetGalleryColumns.TryParseId(id, out var column))
            {
                continue;
            }

            var glyph = (button.Content as Panel)?.Children.OfType<FontIcon>().FirstOrDefault()
                        ?? throw new InvalidOperationException($"The {id} header has no sort glyph.");
            if (!_headers.TryAdd(column, (button, glyph)))
            {
                throw new InvalidOperationException($"The {id} column has two headers.");
            }

            button.Click += Header_Click;
        }

        if (_headers.Count != AssetGalleryColumns.All.Count)
        {
            throw new InvalidOperationException("Every Details column needs exactly one header button.");
        }

        ShowColumns(AssetGalleryColumns.Always);
        _items.ContainerContentChanging += Items_ContainerContentChanging;
        gallery.ViewModeChanged += Gallery_ViewModeChanged;
        ApplyRowStyle();
        FileTableBehavior.SetHeader(host, header);
        FileTableBehavior.SetItemsView(host, _items);
        FileTableBehavior.SetIsEnabled(host, true);
    }

    /// <summary>Raised after the sort changes, by a header activation or by the restored preference; reorder the gallery.</summary>
    internal event EventHandler? SortChanged;

    /// <summary>Raised when the sort preference cannot be written; the chosen sort stays in effect.</summary>
    internal event EventHandler<Exception>? SettingsFailed;

    /// <summary>The sort in effect: the user's preference, or none while its column is not shown.</summary>
    internal AssetGallerySort Sort => _preference.EffectiveFor(_columns);

    /// <summary>Detaches the header and rows, unmounts the Shared table, then waits for the last preference write.</summary>
    /// <returns>Completion of the pending write; a write failure was already reported and does not fault this.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            foreach (var (button, _) in _headers.Values)
            {
                button.Click -= Header_Click;
            }

            _gallery.ViewModeChanged -= Gallery_ViewModeChanged;
            _items.ContainerContentChanging -= Items_ContainerContentChanging;
            FileTableBehavior.SetIsEnabled(_host, false);
            SortChanged = null;
            SettingsFailed = null;
        }

        if (_saves is { } saves)
        {
            await saves.Tail;
        }
    }

    /// <summary>Gives the rows Shared's table look again after the gallery applied its card containers.</summary>
    /// <param name="sender">The gallery.</param>
    /// <param name="args">Unused.</param>
    private void Gallery_ViewModeChanged(object? sender, EventArgs args) => ApplyRowStyle();

    /// <summary>Uses Shared's table rows (no gaps, one highlight across the row) while the gallery shows Details.</summary>
    private void ApplyRowStyle()
    {
        if (_gallery.ViewMode == BrowserViewMode.List)
        {
            _items.ItemContainerStyle = (Style)Application.Current.Resources["WorkspaceRowContainerStyle"];
        }
    }

    /// <summary>
    ///     Shows a column set, normally <see cref="AssetGalleryColumns.ForScope" /> of the attached source. An equal
    ///     set changes nothing, so column widths the user dragged survive navigation; a new set remembers the widths of
    ///     the columns it keeps, re-places the realized rows and remounts the Shared table.
    /// </summary>
    /// <param name="columns">The columns to show, in display order.</param>
    internal void ShowColumns(IReadOnlyList<AssetGalleryColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        columns = AssetGalleryColumns.OrderForDetails(columns);
        if (_disposed || columns.SequenceEqual(_columns))
        {
            return;
        }

        var placement = AssetGalleryColumns.Place(columns);
        for (var index = 0; index < _columns.Count && index < _header.ColumnDefinitions.Count; index++)
        {
            _widths[_columns[index]] = _header.ColumnDefinitions[index].Width;
        }

        // Shared's table adds its resize handles and width observers once per mount: unmount before the grid changes.
        var mounted = FileTableBehavior.GetIsEnabled(_host);
        if (mounted)
        {
            FileTableBehavior.SetIsEnabled(_host, false);
        }

        _header.ColumnDefinitions.Clear();
        foreach (var column in columns)
        {
            _header.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = column != AssetGalleryColumn.Name && _widths.TryGetValue(column, out var width)
                    ? width
                    : DefaultWidth(column),
                MinWidth = MinimumWidth(column)
            });
        }

        foreach (var (column, (button, _)) in _headers)
        {
            var slot = placement[(int)column];
            button.Visibility = slot < 0 ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(button, Math.Max(0, slot));
        }

        _columns = columns;
        _placement = placement;
        _schema = new object();
        PlaceRealizedRows();
        if (mounted)
        {
            FileTableBehavior.SetIsEnabled(_host, true);
        }

        UpdateIndicators();
    }

    /// <summary>Orders listed nodes by the sort in effect; no sort keeps the given order.</summary>
    /// <param name="nodes">The visible nodes in listing order.</param>
    /// <param name="values">A node's row values: its made tile's, else what a new tile reports.</param>
    /// <returns>A new array in display order.</returns>
    internal AssetNode[] Order(IReadOnlyList<AssetNode> nodes, Func<AssetNode, AssetGalleryRowValues> values) =>
        Sort.Order(nodes, values);

    /// <summary>
    ///     Restores the persisted sort off the UI thread. A header activation made while reading wins and is written
    ///     instead; read failures propagate to the caller, which reports them as a view-setting failure.
    /// </summary>
    /// <param name="store">The workflow store the gallery's view mode is persisted in.</param>
    /// <returns>Completion of the read and of applying it.</returns>
    internal async Task RestoreSortAsync(WorkflowSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (_disposed)
        {
            return;
        }

        _saves = new LatestValueWriter<AssetGallerySort>(preference => WriteAsync(store, preference), SaveFailed);
        var revision = _choiceRevision;
        var saved = await Task.Run(() => AssetGallerySort.Parse(store.Load()));
        _saves.SetStored(saved);
        if (_disposed)
        {
            return;
        }

        if (revision != _choiceRevision)
        {
            QueueSave();
            return;
        }

        if (saved.Equals(_preference))
        {
            return;
        }

        _preference = saved;
        UpdateIndicators();
        SortChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The width a column starts at: the name takes the remaining space, every other column a fixed width.</summary>
    /// <param name="column">A defined column.</param>
    private static GridLength DefaultWidth(AssetGalleryColumn column) => column switch
    {
        AssetGalleryColumn.Name => new GridLength(1, GridUnitType.Star),
        AssetGalleryColumn.Folder => new GridLength(140),
        AssetGalleryColumn.Modified => new GridLength(150),
        AssetGalleryColumn.Type => new GridLength(88),
        AssetGalleryColumn.Format => new GridLength(150),
        AssetGalleryColumn.Size => new GridLength(76),
        AssetGalleryColumn.Dimensions => new GridLength(104),
        AssetGalleryColumn.Frames => new GridLength(68),
        AssetGalleryColumn.Duration => new GridLength(80),
        AssetGalleryColumn.Source => new GridLength(140),
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "Not a Details column.")
    };

    /// <summary>The narrowest a column can be dragged; set here so Shared's own minimum does not apply.</summary>
    /// <param name="column">A defined column.</param>
    private static double MinimumWidth(AssetGalleryColumn column) => column == AssetGalleryColumn.Name ? 190 : 48;

    /// <summary>Applies a header activation: the same column reverses, another column sorts ascending.</summary>
    /// <param name="sender">The activated header button.</param>
    /// <param name="args">The native activation.</param>
    private void Header_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || sender is not Button { Tag: string id } || !AssetGalleryColumns.TryParseId(id, out var column))
        {
            return;
        }

        SetSort(Sort.Toggle(column));
    }

    /// <summary>Offers the current source's columns and directions in either gallery view.</summary>
    internal void PopulateSortMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        var sort = Sort;
        foreach (var column in _columns)
        {
            var choice = new ToggleMenuFlyoutItem
            {
                Text = Strings.Get(AssetGalleryColumns.HeaderUid(column) + ".Text"),
                IsChecked = sort.Column == column
            };
            choice.Click += (_, _) => SetSort(new AssetGallerySort(column, sort.Ascending));
            menu.Items.Add(choice);
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        foreach (var ascending in new[] { true, false })
        {
            var direction = new ToggleMenuFlyoutItem
            {
                Text = Strings.Get(ascending ? "AssetGallery_Ascending" : "AssetGallery_Descending"),
                IsChecked = sort.Column is not null && sort.Ascending == ascending,
                IsEnabled = sort.Column is not null
            };
            direction.Click += (_, _) => SetSort(sort with { Ascending = ascending });
            menu.Items.Add(direction);
        }
    }

    private void SetSort(AssetGallerySort sort)
    {
        if (_preference == sort) return;
        _preference = sort;
        _choiceRevision++;
        UpdateIndicators();
        QueueSave();
        SortChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Places a rebound row's cells for the current column set before Shared synchronizes its widths.</summary>
    /// <param name="sender">The gallery's item view.</param>
    /// <param name="args">The container's binding notification; only the first phase of a live container is used.</param>
    /// <remarks>
    ///     This reaches only a container whose template root is already the row. For a container the gallery has just
    ///     created or re-templated (its List switch replaces the panel and the item template, and a reset re-realizes the
    ///     list), the root this notification exposes is not the row that is then shown; that row is placed when it loads.
    /// </remarks>
    private void Items_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (_disposed || args.InRecycleQueue || args.Phase != 0)
        {
            return;
        }

        if (args.ItemContainer?.ContentTemplateRoot is Grid row && FileTableBehavior.GetIsRow(row))
        {
            PlaceRow(row);
        }
    }

    /// <summary>Re-places every realized row after the column set changed.</summary>
    private void PlaceRealizedRows()
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(_items);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element is Grid grid && FileTableBehavior.GetIsRow(grid))
            {
                PlaceRow(grid);
                continue;
            }

            var count = VisualTreeHelper.GetChildrenCount(element);
            for (var index = 0; index < count; index++)
            {
                pending.Push(VisualTreeHelper.GetChild(element, index));
            }
        }
    }

    /// <summary>
    ///     Gives a row one grid column per shown column and moves each tagged cell into its column, collapsing the cells
    ///     of hidden columns. A row already placed for the current set is left alone; its Tag records the set. Nothing
    ///     happens once the table is disposed.
    /// </summary>
    /// <param name="row">A Details row: the template root, marked as a Shared table row.</param>
    /// <remarks>
    ///     Shared adopts only rows with as many columns as the header; in a gallery table it then copies every header
    ///     width into the row and gives the row a finite width. Its cell Copy reads the first text among the children
    ///     spanning the pointer's column. A collapsed cell parks in column 0 behind the name cell, which is the template's
    ///     first child, so it is never what Copy reads there.
    /// </remarks>
    internal void PlaceRow(Grid row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_disposed || ReferenceEquals(row.Tag, _schema))
        {
            return;
        }

        row.ColumnDefinitions.Clear();
        for (var index = 0; index < _columns.Count; index++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = RowWidth(index) });
        }

        foreach (var child in row.Children)
        {
            if (child is not FrameworkElement { Tag: string id } cell || !AssetGalleryColumns.TryParseId(id, out var column))
            {
                continue;
            }

            var slot = _placement[(int)column];
            cell.Visibility = slot < 0 ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(cell, Math.Max(0, slot));
        }

        row.Tag = _schema;
    }

    /// <summary>
    ///     A newly placed row's starting width for one column: the header's laid-out width, its declared width before the
    ///     header has been laid out, and fluid for the last column, which fills the row the gallery stretches to the
    ///     table's extent. Shared overwrites every width with the header's on its next synchronization.
    /// </summary>
    /// <param name="index">The zero-based shown column.</param>
    private GridLength RowWidth(int index)
    {
        if (index == _columns.Count - 1 || index >= _header.ColumnDefinitions.Count)
        {
            return new GridLength(1, GridUnitType.Star);
        }

        var header = _header.ColumnDefinitions[index];
        return header.ActualWidth > 0 ? new GridLength(header.ActualWidth) : header.Width;
    }

    /// <summary>Shows the direction glyph on the sorted column only and states each header's sort to assistive technology.</summary>
    private void UpdateIndicators()
    {
        var sort = Sort;
        var sortedKey = sort.Ascending ? "AssetDetails_SortedAscending" : "AssetDetails_SortedDescending";
        foreach (var (column, (button, glyph)) in _headers)
        {
            var active = sort.Column == column;
            glyph.Glyph = sort.Ascending ? AscendingGlyph : DescendingGlyph;
            glyph.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            RuntimeLocalization.Set(button, AutomationProperties.HelpTextProperty, active ? sortedKey : "AssetDetails_NotSorted");
        }
    }

    /// <summary>
    ///     Queues one serialized write of the preference unless it is the last one queued (or the stored one, once
    ///     read): a header activated twice while a write still runs writes the newer choice last.
    /// </summary>
    private void QueueSave() => _saves?.Queue(_preference);

    /// <summary>Writes one preference off the UI thread; a fault is reported by <see cref="SaveFailed" />.</summary>
    /// <param name="store">The workflow store.</param>
    /// <param name="preference">The preference captured when the write was queued.</param>
    /// <returns>Completion of the write: the store's Set result, which LatestValueWriter does not read.</returns>
    private static Task<bool> WriteAsync(WorkflowSettingsStore store, AssetGallerySort preference)
    {
        var setting = preference.ToSetting();
        return Task.Run(() => store.Set(setting.Key, setting.Value));
    }

    /// <summary>Reports a failed write: to the tab while it lives, to the log after disposal.</summary>
    /// <param name="failure">The write's failure.</param>
    private void SaveFailed(Exception failure)
    {
        if (_disposed)
        {
            Logger.Instance.Warn("[AssetBrowser] Gallery sort setting failed: {0}", failure.Message);
            return;
        }

        SettingsFailed?.Invoke(this, failure);
    }
}
