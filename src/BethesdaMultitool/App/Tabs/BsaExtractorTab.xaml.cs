#if WINDOWS_GUI
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Slfx77.Multitool.WinUI.Workflows;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Workspaces;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Presentation;
using FormatRegistry = BethesdaMultitool.Core.Formats.FormatRegistry;

namespace BethesdaMultitool;

/// <summary>
///     BSA Extractor tab for extracting files from Bethesda archives.
/// </summary>
public sealed partial class BsaExtractorTab : UserControl, IDisposable
{

    private readonly ObservableCollection<BsaFileEntry> _allFiles = [];
    private readonly SortedTableView _filesView;

    private ArchiveHandle? _reader;

    /// <summary>The open archive's file name: the Papyrus view names where a script was read from.</summary>
    private string _archiveName = "";
    private CancellationTokenSource? _cts;
    private IWindowWorkflowServices? _window;
    private Func<bool>? _isClosing;

    // Monotonic token for LoadBsaAsync: overlapping loads (double-click, re-pick while a big
    // archive parses) each capture a generation; only the newest may install its reader.
    private int _loadGeneration;

    private string _currentSortColumn = "Path";
    private bool _sortAscending = true;
    private bool _disposed;
    private ToolWorkspace _page = null!;
    private FrameworkElement _detectedField = null!;
    private TextBlock _detectedText = null!;
    private TextBlock _platformText = null!;
    private PanelSection _archiveFacts = null!;
    private PanelSection _fileDetails = null!;
    private string _filterStatus = string.Empty;
    private bool _updatingChecks;

    /// <summary>Creates the archive controls and one shared table projection over the original archive rows.</summary>
    public BsaExtractorTab()
    {
        InitializeComponent();
        ComposePage(MainWindow.Instance!.Localization);
        _filesView = new SortedTableView(
            _allFiles,
            callback => DispatcherQueue.TryEnqueue(() => callback()),
            () => FilesListView.SelectedItem);
        _filesView.SetSort(nameof(BsaFileEntry.FullPath), true, false);
        _filesView.ProjectionChanged += FilesView_ProjectionChanged;
        FilesListView.ItemsSource = _filesView;

        UpdateEmptyState();
    }

    /// <summary>Adopts Shared's tool frame while retaining the archive's original row projection and extraction commands.</summary>
    private void ComposePage(LocalizationController localization)
    {
        PartsHolder.Children.Clear();
        var page = _page = new ToolWorkspace(localization, "ArchiveExtractor");
        page.AddField("Archive", catalog => catalog.GetString("ArchiveExtractor_ArchiveField"), ArchiveNameText, OpenArchiveButton);
        _detectedText = PanelRow.Note(string.Empty);
        _platformText = new TextBlock { Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] };
        var badge = new Border { Child = _platformText, Style = (Style)Application.Current.Resources["WorkspaceBadgeStyle"] };
        var detection = new Grid { ColumnSpacing = 8 };
        detection.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        detection.ColumnDefinitions.Add(new ColumnDefinition());
        detection.Children.Add(badge);
        Grid.SetColumn(_detectedText, 1);
        detection.Children.Add(_detectedText);
        _detectedField = page.AddField("Detected", catalog => catalog.GetString("ArchiveExtractor_DetectedField"), detection);
        page.AddField("Output", catalog => catalog.GetString("ArchiveExtractor_OutputField"), OutputDirectoryTextBox, BrowseOutputButton);
        page.Bar.Add(ExtensionFilterCombo);
        page.Bar.Add(FolderFilterBox, stretches: true);
        page.Bar.Add(SelectAllButton);
        page.Bar.Add(SelectNoneButton);
        page.Body = FileTableHost;
        _archiveFacts = PanelSection.Untitled();
        _fileDetails = new PanelSection(ArchiveStrings.GetString("ArchiveExtractor_FileDetails"));
        page.Options.Children.Add(_archiveFacts);
        page.Options.Children.Add(new PanelSection(ArchiveStrings.GetString("BsaExtractorTab_Extraction.Text"), ConvertFilesCheckbox));
        page.Options.Children.Add(_fileDetails);
        page.Actions.Children.Add(CancelButton);
        page.Actions.Children.Add(ExtractButton);
        Content = page;
    }

    /// <summary>Borrows the original window services before native picker requests can begin.</summary>
    /// <param name="window">The services belonging to this pane's existing native window.</param>
    /// <param name="isClosing">Reports whether that window is rejecting new work or late picker results.</param>
    /// <exception cref="ArgumentNullException">The services or closing predicate is null.</exception>
    /// <exception cref="ObjectDisposedException">This pane has begun disposal.</exception>
    /// <exception cref="InvalidOperationException">Another window service already owns this pane.</exception>
    /// <remarks>Repeated configuration with the same service is harmless. No borrowed owner is disposed here.</remarks>
    internal void ConfigureWindow(IWindowWorkflowServices window, Func<bool> isClosing)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(isClosing);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ReferenceEquals(_window, window))
        {
            return;
        }
        if (_window is not null)
        {
            throw new InvalidOperationException("The archive pane already belongs to another window service.");
        }
        _window = window;
        _isClosing = isClosing;
    }

    /// <summary>Gets the borrowed picker owner configured by this pane's original window.</summary>
    /// <exception cref="InvalidOperationException">A picker is requested before the window configures this pane.</exception>
    private IWindowWorkflowServices WindowServices => _window
        ?? throw new InvalidOperationException("The archive pane requires its owning window services.");

    /// <summary>Rejects native picker requests and their results when the pane or its window is closing.</summary>
    private bool CanUsePickers => !_disposed && !(_isClosing?.Invoke() ?? false);

    private static IStringCatalog ArchiveStrings => MainWindow.Instance?.DisplayLanguage.Catalog
        ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);

    /// <summary>Releases table and row subscriptions and the existing archive resources.</summary>
    /// <remarks>This synchronous cleanup does not drain archive loading or extraction jobs.</remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _page.Dispose();
        _filesView.ProjectionChanged -= FilesView_ProjectionChanged;
        _filesView.Dispose();
        ReleaseRowSubscriptions();
        _cts?.Dispose();
        _reader?.Dispose();
    }

    /// <summary>Releases the tab's export-selection notifications before rows are replaced or the tab is disposed.</summary>
    private void ReleaseRowSubscriptions()
    {
        foreach (var file in _allFiles)
        {
            file.PropertyChanged -= File_PropertyChanged;
        }
    }

    /// <summary>Refreshes visible export totals after a shared projection change without replacing job progress text.</summary>
    /// <param name="sender">The shared table projection publishing its completed change.</param>
    /// <param name="e">The completed projection notification.</param>
    private void FilesView_ProjectionChanged(object? sender, EventArgs e)
    {
        UpdateSelectionStats();
    }

    /// <summary>Refreshes visible export totals when a row's checkbox changes independently of preview focus.</summary>
    /// <param name="sender">The archive row publishing a property change.</param>
    /// <param name="e">The name of the changed row property.</param>
    private void File_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_updatingChecks && e.PropertyName == nameof(BsaFileEntry.IsSelected))
        {
            UpdateSelectionStats();
        }
    }

    private void UpdateEmptyState()
    {
        var hasArchive = _reader is not null;
        NoArchivePanel.Visibility = hasArchive ? Visibility.Collapsed : Visibility.Visible;
        _detectedField.Visibility = hasArchive ? Visibility.Visible : Visibility.Collapsed;
        _archiveFacts.Visibility = hasArchive ? Visibility.Visible : Visibility.Collapsed;
        _page.Bar.Visibility = hasArchive ? Visibility.Visible : Visibility.Collapsed;
        BrowseOutputButton.IsEnabled = hasArchive && _cts is null;
        UpdateFileDetails();
        ExtractButton.IsEnabled = hasArchive && _cts is null && _filesView.Cast<BsaFileEntry>().Any(f => f.IsSelected);
    }

    /// <summary>Uses the existing native window to select and load a supported archive.</summary>
    /// <param name="sender">The archive selection button.</param>
    /// <param name="e">The original click event.</param>
    /// <remarks>Only native picker faults after pane or window shutdown are ignored; active-owner faults propagate.</remarks>
    private async void SelectBsaButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUsePickers || _cts is not null)
        {
            return;
        }
        string? path;
        try
        {
            path = await WindowServices.PickFileAsync([".bsa", ".ba2"]);
        }
        catch (Exception) when (!CanUsePickers)
        {
            return;
        }
        if (path is null || !CanUsePickers || _cts is not null)
        {
            return;
        }

        await LoadBsaAsync(path);
    }

    private async Task LoadBsaAsync(string path)
    {
        var generation = ++_loadGeneration;
        try
        {
            // Open + list off the UI thread: both parse the full archive table, which used to
            // stall the UI on multi-GB archives. ListFiles() re-materializes per call, so the
            // one materialization must happen inside the background task too.
            var (reader, entries) = await Task.Run(() =>
            {
                var opened = ArchiveReader.Open(path);
                try
                {
                    return (opened, opened.ListFiles());
                }
                catch
                {
                    opened.Dispose();
                    throw;
                }
            });

            if (generation != _loadGeneration || !CanUsePickers || _cts is not null)
            {
                // A newer load superseded this one while it parsed; discard quietly.
                reader.Dispose();
                return;
            }

            // Retire the previous reader only now that its replacement opened successfully, so a
            // failed pick keeps the current archive usable.
            _reader?.Dispose();
            _reader = reader;
            _archiveName = Path.GetFileName(path);

            ArchiveNameText.Text = path;
            OutputDirectoryTextBox.Text = string.Empty;
            ShowArchiveFacts();

            // Load files
            ReleaseRowSubscriptions();
            _allFiles.Clear();
            FilesListView.SelectedItem = null;

            foreach (var entry in entries)
            {
                var fileEntry = new BsaFileEntry { Record = entry };
                fileEntry.PropertyChanged += File_PropertyChanged;
                _allFiles.Add(fileEntry);
            }

            // Populate extension filter
            var extensions = _allFiles
                .Select(f => f.Extension)
                .Where(ext => !string.IsNullOrEmpty(ext))
                .Distinct()
                .OrderBy(ext => ext)
                .ToList();

            ExtensionFilterCombo.Items.Clear();
            ExtensionFilterCombo.Items.Add(new ComboBoxItem
            {
                Content = ArchiveStrings.GetString("BsaExtractor_AllTypes"),
                Tag = ""
            });
            foreach (var ext in extensions)
            {
                var count = _allFiles.Count(f => f.Extension == ext);
                ExtensionFilterCombo.Items.Add(new ComboBoxItem { Content = $"{ext} ({count:N0})", Tag = ext });
            }

            ExtensionFilterCombo.SelectedIndex = 0;

            ApplyFilters();
            UpdateEmptyState();
        }
        catch (Exception ex)
        {
            var dialog = new ContentDialog
            {
                Title = ArchiveStrings.GetString("Dialog_ErrorLoadingBsa_Title"),
                Content = ArchiveStrings.Format("BsaExtractor_LoadFailed", ex.Message),
                CloseButtonText = ArchiveStrings.GetString("Button_OK.Content"),
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
    }

    private void ShowArchiveFacts()
    {
        if (_reader is not { } archive) return;
        var strings = ArchiveStrings;
        var folderCount = archive.Bsa is { } bsa ? bsa.Header.FolderCount.ToString("N0", strings.Culture)
            : archive.GetFolderStats().Count.ToString("N0", strings.Culture);
        var fileCount = archive.TotalFiles.ToString("N0", strings.Culture);
        _platformText.Text = archive.PlatformLabel;
        _detectedText.Text = strings.Format("ArchiveExtractor_DetectedSummary", folderCount, fileCount);
        var content = "—";
        var compression = archive.Ba2?.Header.CompressionFormat.ToString() ?? "—";
        if (archive.Bsa is { } legacy)
        {
            var types = new List<string>();
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Meshes)) types.Add("Meshes");
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Textures)) types.Add("Textures");
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Sounds)) types.Add("Sounds");
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Voices)) types.Add("Voices");
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Menus)) types.Add("Menus");
            if (legacy.Header.FileFlags.HasFlag(BsaFileFlags.Misc)) types.Add("Misc");
            content = types.Count > 0 ? string.Join(", ", types) : "Unknown";
            compression = legacy.Header.DefaultCompressed ? strings.GetString("BsaExtractor_CompressedYes") : strings.GetString("ArchiveExtractor_No");
        }
        _archiveFacts.Items.Clear();
        _archiveFacts.Items.Add(PanelRow.Facts((strings.GetString("ArchiveExtractor_Content"), content),
            (strings.GetString("Col_Compressed.Text"), compression)));
    }

    private async void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        if (_reader is null || _cts is not null || !CanUsePickers) return;
        var generation = _loadGeneration;
        var path = await PickOutputFolderAsync();
        if (path is not null && CanUsePickers && _cts is null && generation == _loadGeneration)
        {
            OutputDirectoryTextBox.Text = path;
        }
    }

    private async Task<string?> PickOutputFolderAsync()
    {
        try { return await WindowServices.PickFolderAsync(); }
        catch (Exception) when (!CanUsePickers) { return null; }
    }

    /// <summary>Applies the current archive predicates and shared GUI sort policy without rebuilding or cloning source rows.</summary>
    /// <param name="updateSort">Whether an explicit header change also updates the retained projection sort.</param>
    /// <remarks>Names use Shared's natural case-insensitive ordering; active status sorts update with row status changes.</remarks>
    private void ApplyFilters(bool updateSort = false)
    {
        // Generated control events can run before the constructor creates the projection.
        if (_filesView is null || _disposed)
        {
            return;
        }

        var extensionFilter = (ExtensionFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var folderFilter = FolderFilterBox.Text?.Trim() ?? "";
        _filesView.SetRowFilter(item => item is BsaFileEntry file &&
            (string.IsNullOrEmpty(extensionFilter) ||
             file.Extension.Equals(extensionFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(folderFilter) ||
             file.FolderPath.Contains(folderFilter, StringComparison.OrdinalIgnoreCase)));
        if (updateSort)
        {
            _filesView.SetSort(GetSortProperty(_currentSortColumn), _sortAscending);
        }

        _filterStatus = string.IsNullOrEmpty(extensionFilter) && string.IsNullOrEmpty(folderFilter)
            ? ArchiveStrings.Format("BsaExtractor_ShowingAll", _filesView.Count)
            : ArchiveStrings.Format("BsaExtractor_ShowingFiltered", _filesView.Count, _allFiles.Count);

        UpdateSelectionStats();
    }

    /// <summary>Maps existing archive header keys to their original source properties for the shared projection.</summary>
    /// <param name="column">The invariant header key retained by the archive controls.</param>
    /// <returns>The public source-property name, or an empty name to preserve source order for an unknown key.</returns>
    private static string GetSortProperty(string column)
    {
        return column switch
        {
            "Path" => nameof(BsaFileEntry.FullPath),
            "Folder" => nameof(BsaFileEntry.FolderPath),
            "Size" => nameof(BsaFileEntry.Size),
            "Compressed" => nameof(BsaFileEntry.IsCompressed),
            "Status" => nameof(BsaFileEntry.Status),
            _ => ""
        };
    }

    /// <summary>Shows totals for visible checked rows and keeps extraction disabled while its job is active.</summary>
    private void UpdateSelectionStats()
    {
        var selectedFiles = _filesView.Cast<BsaFileEntry>().Where(f => f.IsSelected).ToList();
        var selectedCount = selectedFiles.Count;
        var selectedSize = selectedFiles.Sum(f => f.Size);

        if (_reader is not null && _cts is null)
        {
            var count = ArchiveStrings.Format("BsaExtractor_SelectedCount", selectedCount);
            var size = BsaExtractionEngine.FormatSize(selectedSize, ArchiveStrings.Culture);
            _page.Status.Text = $"{_filterStatus} · {count} · {size}";
        }
        ExtractButton.IsEnabled = _cts is null && selectedCount > 0;
    }

    private void ExtensionFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyFilters();
    }

    private void FolderFilterBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ApplyFilters();
        }
    }

    /// <summary>Checks only currently visible rows while retaining hidden export checks and independent preview focus.</summary>
    /// <param name="sender">The selection command button.</param>
    /// <param name="e">The native button invocation.</param>
    private void SelectAllButton_Click(object sender, RoutedEventArgs e) => SetVisibleChecks(true);

    /// <summary>Clears checks only on currently visible rows without changing hidden checks or preview focus.</summary>
    /// <param name="sender">The selection command button.</param>
    /// <param name="e">The native button invocation.</param>
    private void SelectNoneButton_Click(object sender, RoutedEventArgs e) => SetVisibleChecks(false);

    private void SetVisibleChecks(bool isChecked)
    {
        _updatingChecks = true;
        try
        {
            foreach (var file in _filesView.Cast<BsaFileEntry>()) file.IsSelected = isChecked;
        }
        finally
        {
            _updatingChecks = false;
            UpdateSelectionStats();
        }
    }

    private void FilesListView_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateFileDetails();

    private void UpdateFileDetails()
    {
        if (_fileDetails is null) return;
        _fileDetails.Items.Clear();
        var entry = FilesListView.SelectedItem as BsaFileEntry;
        _fileDetails.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        ViewPapyrusButton.IsEnabled = entry?.Extension.Equals(".pex", StringComparison.OrdinalIgnoreCase) == true;
        if (entry is null) return;
        var strings = ArchiveStrings;
        _fileDetails.Items.Add(new TextBlock { Text = entry.FileName, TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        var folder = string.IsNullOrEmpty(entry.FolderPath) ? strings.GetString("ArchiveExtractor_Root") : entry.FolderPath;
        var offset = entry.Record.Offset >= 0 ? $"0x{entry.Record.Offset:X}" : "—";
        _fileDetails.Items.Add(PanelRow.Facts((strings.GetString("Col_Folder.Text"), folder),
            (strings.GetString("ArchiveExtractor_MemberOffset"), offset),
            (strings.GetString("Col_Size.Text"), entry.SizeDisplay),
            (strings.GetString("Col_Compressed.Text"), entry.IsCompressed ? strings.GetString("BsaExtractor_CompressedYes") : strings.GetString("ArchiveExtractor_No"))));
        if (ViewPapyrusButton.IsEnabled) _fileDetails.Items.Add(ViewPapyrusButton);
    }

    private async void ViewPapyrusButton_Click(object sender, RoutedEventArgs e)
    {
        if (_reader is null || FilesListView.SelectedItem is not BsaFileEntry entry ||
            !entry.Extension.Equals(".pex", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ViewPapyrusButton.IsEnabled = false;
        try
        {
            // The shared Papyrus view (PapyrusScriptDialog), as the records panel's script links open it.
            var strings = ArchiveStrings;
            PapyrusScriptView view;
            try
            {
                view = PapyrusScriptViewer.FromBytes(_reader.Extract(entry.Record), entry.FullPath, _archiveName,
                    null, strings);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                // An entry that fails to extract is stated in the same dialog.
                view = PapyrusScriptViewer.Unreadable(entry.FullPath, ex.Message, null, strings);
            }

            await PapyrusScriptDialog.ShowAsync(XamlRoot, ActualTheme, view, strings);
        }
        finally
        {
            ViewPapyrusButton.IsEnabled = FilesListView.SelectedItem is BsaFileEntry selected &&
                                          selected.Extension.Equals(".pex", StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SortByPath_Click(object sender, RoutedEventArgs e)
    {
        ToggleSort("Path", PathSortIcon);
    }

    private void SortByFolder_Click(object sender, RoutedEventArgs e)
    {
        ToggleSort("Folder", FolderSortIcon);
    }

    private void SortBySize_Click(object sender, RoutedEventArgs e)
    {
        ToggleSort("Size", SizeSortIcon);
    }

    private void SortByCompressed_Click(object sender, RoutedEventArgs e)
    {
        ToggleSort("Compressed", CompressedSortIcon);
    }

    private void SortByStatus_Click(object sender, RoutedEventArgs e)
    {
        ToggleSort("Status", StatusSortIcon);
    }

    /// <summary>Updates the original header glyph and delegates its source-property ordering to the shared projection.</summary>
    /// <param name="column">The invariant archive header key.</param>
    /// <param name="icon">The active header's direction indicator.</param>
    private void ToggleSort(string column, FontIcon icon)
    {
        if (_currentSortColumn == column)
        {
            _sortAscending = !_sortAscending;
        }
        else
        {
            _currentSortColumn = column;
            _sortAscending = true;
        }

        // Reset all icons
        PathSortIcon.Glyph = "";
        FolderSortIcon.Glyph = "";
        SizeSortIcon.Glyph = "";
        CompressedSortIcon.Glyph = "";
        StatusSortIcon.Glyph = "";

        // Set active icon
        icon.Glyph = _sortAscending ? "\uE70D" : "\uE70E";

        ApplyFilters(true);
    }

    /// <summary>Selects an output folder through the original window and runs the existing extraction workflow.</summary>
    /// <param name="sender">The extraction button.</param>
    /// <param name="e">The original click event.</param>
    /// <remarks>Late picker results or faults cannot start extraction after shutdown; processing retains its existing handling.</remarks>
    private async void ExtractButton_Click(object sender, RoutedEventArgs e)
    {
        if (_reader is null || _cts is not null || !CanUsePickers)
        {
            return;
        }

        var generation = _loadGeneration;
        string? outputPath = OutputDirectoryTextBox.Text;
        if (string.IsNullOrWhiteSpace(outputPath)) outputPath = await PickOutputFolderAsync();
        if (string.IsNullOrWhiteSpace(outputPath) || !CanUsePickers || _reader is null || _cts is not null || generation != _loadGeneration)
        {
            return;
        }
        OutputDirectoryTextBox.Text = outputPath;
        var selectedEntries = _filesView.Cast<BsaFileEntry>().Where(f => f.IsSelected).ToList();
        if (selectedEntries.Count == 0) return;
        var convertFiles = ConvertFilesCheckbox.IsChecked == true;

        // Enable conversions if requested. Conversion (DDX/XMA/NIF) is an Xbox 360 / BSA concern; for a
        // BA2 (already a PC format) there is no underlying BSA extractor, so the checkbox is a no-op.
        var ddxConversionAvailable = false;
        var xmaConversionAvailable = false;
        var nifConversionAvailable = false;
        var bsaExtractor = _reader.AsBsaExtractor;
        var strings = ArchiveStrings;
        if (convertFiles && bsaExtractor != null)
        {
            ddxConversionAvailable = true; // DDXConv is compiled-in, always available
            xmaConversionAvailable = bsaExtractor.EnableXmaConversion(true);
            nifConversionAvailable = bsaExtractor.EnableNifConversion(true, FormatRegistry.ConverterResolver);

            var unavailable = BsaExtractionEngine.CheckConversionAvailability(xmaConversionAvailable, strings);
            await ShowConversionWarningsAsync(unavailable, strings);
        }

        // Reset all statuses
        foreach (var entry in selectedEntries)
        {
            entry.Status = BsaExtractionStatus.Pending;
            entry.StatusMessage = null;
        }

        // Start extraction
        _cts = new CancellationTokenSource();
        ExtractButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        OpenArchiveButton.IsEnabled = false;
        BrowseOutputButton.IsEnabled = false;
        _page.Progress = 0;

        var options = new BsaExtractionEngine.ExtractionOptions
        {
            OutputDir = outputPath,
            ConvertFiles = convertFiles,
            DdxConversionAvailable = ddxConversionAvailable,
            XmaConversionAvailable = xmaConversionAvailable,
            NifConversionAvailable = nifConversionAvailable
        };

        var counters = new BsaExtractionEngine.ExtractionCounters();
        var callbacks = CreateProgressCallbacks(strings);

        try
        {
            // Run extraction (parallel file extraction + XMA/NIF conversion workers)
            var ddxEntries = await BsaExtractionEngine.RunExtractionAsync(
                selectedEntries, _reader, options, counters, callbacks, _cts.Token);

            // Batch DDX conversion (much faster than per-file subprocess spawning)
            if (convertFiles && ddxConversionAvailable)
            {
                await BsaExtractionEngine.RunDdxBatchConversionAsync(
                    outputPath, ddxEntries, counters, callbacks, _cts.Token);
            }

            // Summary
            var message = BsaExtractionEngine.BuildSummaryMessage(counters, strings);
            var dialog = new ContentDialog
            {
                Title = strings.GetString("Dialog_ExtractionComplete_Title"),
                Content = message,
                CloseButtonText = strings.GetString("Button_OK.Content"),
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();

            _filterStatus = strings.Format("BsaExtractor_ShowingCount", _filesView.Count);
        }
        catch (OperationCanceledException)
        {
            _filterStatus = strings.GetString("BsaExtractor_ExtractionCanceled");

            // Mark remaining as skipped
            foreach (var entry in selectedEntries.Where(e =>
                         e.Status == BsaExtractionStatus.Pending || e.Status == BsaExtractionStatus.Extracting))
            {
                entry.Status = BsaExtractionStatus.Skipped;
                entry.StatusMessage = strings.GetString("BsaExtractor_EntryCanceled");
            }
        }
        catch (Exception ex)
        {
            var dialog = new ContentDialog
            {
                Title = strings.GetString("Dialog_ExtractionError_Title"),
                Content = strings.Format("BsaExtractor_ExtractionFailed", ex.Message),
                CloseButtonText = strings.GetString("Button_OK.Content"),
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            CancelButton.Visibility = Visibility.Collapsed;
            _page.Progress = null;
            OpenArchiveButton.IsEnabled = CanUsePickers;
            BrowseOutputButton.IsEnabled = CanUsePickers;
            UpdateSelectionStats();
        }
    }

    private BsaExtractionEngine.ProgressCallbacks CreateProgressCallbacks(IStringCatalog strings)
    {
        return new BsaExtractionEngine.ProgressCallbacks
        {
            Strings = strings,
            OnStatusChanged = (entry, status) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try { entry.Status = status; }
                    catch { /* ignore UI errors */ }
                });
            },
            OnProgress = (current, total, fileName) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        _page.Progress = total > 0 ? (double)current / total : 0;
                        _page.Status.Text = strings.Format("BsaExtractor_Extracting", fileName, current, total);
                    }
                    catch { /* ignore UI errors */ }
                });
            },
            OnStatusMessage = message =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try { _page.Status.Text = message; }
                    catch { /* ignore UI errors */ }
                });
            },
            OnFileComplete = (entry, succeeded, statusMessage, pendingConversion) =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        if (!pendingConversion)
                        {
                            entry.Status = succeeded ? BsaExtractionStatus.Done : BsaExtractionStatus.Failed;
                            entry.StatusMessage = statusMessage;
                        }
                    }
                    catch { /* ignore UI errors */ }
                });
            }
        };
    }

    private async Task ShowConversionWarningsAsync(List<string> unavailable, IStringCatalog strings)
    {
        if (unavailable.Count == 2)
        {
            var warningDialog = new ContentDialog
            {
                Title = strings.GetString("Dialog_LimitedConversionSupport_Title"),
                Content = strings.Format("BsaExtractor_LimitedConversion",
                    string.Join("\n", unavailable.Select(u => "- " + u))),
                CloseButtonText = strings.GetString("BsaExtractor_Continue"),
                XamlRoot = XamlRoot
            };
            await warningDialog.ShowAsync();
        }
        else if (unavailable.Count > 0)
        {
            var warningDialog = new ContentDialog
            {
                Title = strings.GetString("Dialog_PartialConversionSupport_Title"),
                Content = strings.Format("BsaExtractor_PartialConversion",
                    string.Join("\n", unavailable.Select(u => "- " + u))),
                CloseButtonText = strings.GetString("BsaExtractor_Continue"),
                XamlRoot = XamlRoot
            };
            await warningDialog.ShowAsync();
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
    }
}

#endif
