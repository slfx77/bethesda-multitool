#if WINDOWS_GUI
using System.Collections.ObjectModel;
using System.ComponentModel;
using Slfx77.Multitool.WinUI.Workflows;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Papyrus;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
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
    private CancellationTokenSource? _cts;
    private IWindowWorkflowServices? _window;
    private Func<bool>? _isClosing;

    // Monotonic token for LoadBsaAsync: overlapping loads (double-click, re-pick while a big
    // archive parses) each capture a generation; only the newest may install its reader.
    private int _loadGeneration;

    private string _currentSortColumn = "Path";
    private bool _sortAscending = true;
    private bool _disposed;

    /// <summary>Creates the archive controls and one shared table projection over the original archive rows.</summary>
    public BsaExtractorTab()
    {
        InitializeComponent();
        _filesView = new SortedTableView(
            _allFiles,
            callback => DispatcherQueue.TryEnqueue(() => callback()),
            () => FilesListView.SelectedItem);
        _filesView.SetSort(nameof(BsaFileEntry.FullPath), true, false);
        _filesView.ProjectionChanged += FilesView_ProjectionChanged;
        FilesListView.ItemsSource = _filesView;

        UpdateEmptyState();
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

    /// <summary>Releases table and row subscriptions and the existing archive resources.</summary>
    /// <remarks>This synchronous cleanup does not drain archive loading or extraction jobs.</remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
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
        if (e.PropertyName == nameof(BsaFileEntry.IsSelected))
        {
            UpdateSelectionStats();
        }
    }

    private void UpdateEmptyState()
    {
        var hasArchive = _reader is not null;
        NoArchivePanel.Visibility = hasArchive ? Visibility.Collapsed : Visibility.Visible;
        ArchiveInfoCard.Visibility = hasArchive ? Visibility.Visible : Visibility.Collapsed;
        StatsCard.Visibility = hasArchive ? Visibility.Visible : Visibility.Collapsed;
        ExtractButton.IsEnabled = hasArchive && _cts is null && _filesView.Cast<BsaFileEntry>().Any(f => f.IsSelected);
    }

    /// <summary>Uses the existing native window to select and load a supported archive.</summary>
    /// <param name="sender">The archive selection button.</param>
    /// <param name="e">The original click event.</param>
    /// <remarks>Only native picker faults after pane or window shutdown are ignored; active-owner faults propagate.</remarks>
    private async void SelectBsaButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUsePickers)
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
        if (path is null || !CanUsePickers)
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

            if (generation != _loadGeneration)
            {
                // A newer load superseded this one while it parsed; discard quietly.
                reader.Dispose();
                return;
            }

            // Retire the previous reader only now that its replacement opened successfully, so a
            // failed pick keeps the current archive usable.
            _reader?.Dispose();
            _reader = reader;

            // Update UI with archive info (format-aware: BSA or BA2)
            ArchiveNameText.Text = Path.GetFileName(path);
            ArchivePlatformText.Text = _reader.PlatformLabel;
            ArchivePlatformText.Foreground = _reader.PlatformLabel == "Xbox 360"
                ? new SolidColorBrush(Colors.Yellow)
                : new SolidColorBrush(Colors.Green);
            ArchiveFileCountText.Text = _reader.TotalFiles.ToString("N0");

            if (_reader.Bsa is { } bsa)
            {
                ArchiveFolderCountText.Text = bsa.Header.FolderCount.ToString("N0");
                ArchiveCompressedText.Text = bsa.Header.DefaultCompressed ? "Yes" : "No";

                var contentTypes = new List<string>();
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Meshes)) contentTypes.Add("Meshes");
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Textures)) contentTypes.Add("Textures");
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Sounds)) contentTypes.Add("Sounds");
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Voices)) contentTypes.Add("Voices");
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Menus)) contentTypes.Add("Menus");
                if (bsa.Header.FileFlags.HasFlag(BsaFileFlags.Misc)) contentTypes.Add("Misc");
                ArchiveContentText.Text = contentTypes.Count > 0 ? string.Join(", ", contentTypes) : "Unknown";
            }
            else
            {
                // BA2: flat container with no folder tree or content flags.
                ArchiveFolderCountText.Text = _reader.GetFolderStats().Count.ToString("N0");
                ArchiveCompressedText.Text = _reader.Ba2!.Header.CompressionFormat.ToString();
                ArchiveContentText.Text = "—";
            }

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
            ExtensionFilterCombo.Items.Add(new ComboBoxItem { Content = "All types", Tag = "" });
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
                Title = "Error Loading Archive",
                Content = $"Failed to load archive:\n{ex.Message}",
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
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

        // Update filter status
        if (string.IsNullOrEmpty(extensionFilter) && string.IsNullOrEmpty(folderFilter))
        {
            FilterStatusText.Text = $"Showing all {_filesView.Count:N0} files";
        }
        else
        {
            FilterStatusText.Text = $"Showing {_filesView.Count:N0} of {_allFiles.Count:N0} files";
        }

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

        SelectedCountText.Text = $"{selectedCount:N0} selected";
        SelectedSizeText.Text = BsaExtractionEngine.FormatSize(selectedSize);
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
    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var file in _filesView.Cast<BsaFileEntry>())
        {
            file.IsSelected = true;
        }
    }

    /// <summary>Clears checks only on currently visible rows without changing hidden checks or preview focus.</summary>
    /// <param name="sender">The selection command button.</param>
    /// <param name="e">The native button invocation.</param>
    private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var file in _filesView.Cast<BsaFileEntry>())
        {
            file.IsSelected = false;
        }
    }

    private void FilesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewPapyrusButton.IsEnabled = FilesListView.SelectedItem is BsaFileEntry entry &&
                                     entry.Extension.Equals(".pex", StringComparison.OrdinalIgnoreCase);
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
            var pex = PexParser.Parse(_reader.Extract(entry.Record));
            var source = PexDecompiler.Decompile(pex);
            var assembly = PexDisassembler.Disassemble(pex);

            var tabs = new TabView
            {
                IsAddTabButtonVisible = false,
                MinWidth = 760,
                MinHeight = 520,
                TabWidthMode = TabViewWidthMode.SizeToContent
            };
            tabs.TabItems.Add(new TabViewItem
            {
                Header = "Source",
                IsClosable = false,
                Content = CreatePapyrusCodeView(source, "Decompiled Papyrus source")
            });
            tabs.TabItems.Add(new TabViewItem
            {
                Header = "VM listing",
                IsClosable = false,
                Content = CreatePapyrusCodeView(assembly, "Papyrus virtual machine listing")
            });

            var dialog = new ContentDialog
            {
                Title = $"Papyrus — {entry.FileName}",
                Content = tabs,
                CloseButtonText = "Close",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
        catch (Exception ex) when (ex is PexParseException or IOException or InvalidDataException)
        {
            var dialog = new ContentDialog
            {
                Title = "Unable to open Papyrus script",
                Content = ex.Message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
        finally
        {
            ViewPapyrusButton.IsEnabled = FilesListView.SelectedItem is BsaFileEntry selected &&
                                          selected.Extension.Equals(".pex", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static TextBox CreatePapyrusCodeView(string text, string automationName)
    {
        var view = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13
        };
        AutomationProperties.SetName(view, automationName);
        ScrollViewer.SetHorizontalScrollBarVisibility(view, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(view, ScrollBarVisibility.Auto);
        return view;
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
        if (_reader is null || !CanUsePickers)
        {
            return;
        }

        string? outputPath;
        try
        {
            outputPath = await WindowServices.PickFolderAsync();
        }
        catch (Exception) when (!CanUsePickers)
        {
            return;
        }
        if (outputPath is null || !CanUsePickers || _reader is null)
        {
            return;
        }

        var selectedEntries = _filesView.Cast<BsaFileEntry>().Where(f => f.IsSelected).ToList();
        var convertFiles = ConvertFilesCheckbox.IsChecked == true;

        // Enable conversions if requested. Conversion (DDX/XMA/NIF) is an Xbox 360 / BSA concern; for a
        // BA2 (already a PC format) there is no underlying BSA extractor, so the checkbox is a no-op.
        var ddxConversionAvailable = false;
        var xmaConversionAvailable = false;
        var nifConversionAvailable = false;
        var bsaExtractor = _reader.AsBsaExtractor;
        if (convertFiles && bsaExtractor != null)
        {
            ddxConversionAvailable = true; // DDXConv is compiled-in, always available
            xmaConversionAvailable = bsaExtractor.EnableXmaConversion(true);
            nifConversionAvailable = bsaExtractor.EnableNifConversion(true, FormatRegistry.ConverterResolver);

            var unavailable = BsaExtractionEngine.CheckConversionAvailability(xmaConversionAvailable);
            await ShowConversionWarningsAsync(unavailable);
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
        ExtractionProgress.Visibility = Visibility.Visible;
        ExtractionProgress.Value = 0;

        var options = new BsaExtractionEngine.ExtractionOptions
        {
            OutputDir = outputPath,
            ConvertFiles = convertFiles,
            DdxConversionAvailable = ddxConversionAvailable,
            XmaConversionAvailable = xmaConversionAvailable,
            NifConversionAvailable = nifConversionAvailable
        };

        var counters = new BsaExtractionEngine.ExtractionCounters();
        var callbacks = CreateProgressCallbacks();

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
            var message = BsaExtractionEngine.BuildSummaryMessage(counters);
            var dialog = new ContentDialog
            {
                Title = "Extraction Complete",
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();

            FilterStatusText.Text = $"Showing {_filesView.Count:N0} files";
        }
        catch (OperationCanceledException)
        {
            FilterStatusText.Text = "Extraction canceled";

            // Mark remaining as skipped
            foreach (var entry in selectedEntries.Where(e =>
                         e.Status == BsaExtractionStatus.Pending || e.Status == BsaExtractionStatus.Extracting))
            {
                entry.Status = BsaExtractionStatus.Skipped;
                entry.StatusMessage = "Canceled";
            }
        }
        catch (Exception ex)
        {
            var dialog = new ContentDialog
            {
                Title = "Extraction Error",
                Content = $"An error occurred during extraction:\n{ex.Message}",
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
        finally
        {
            _cts = null;
            ExtractButton.IsEnabled = true;
            CancelButton.Visibility = Visibility.Collapsed;
            ExtractionProgress.Visibility = Visibility.Collapsed;
        }
    }

    private BsaExtractionEngine.ProgressCallbacks CreateProgressCallbacks()
    {
        return new BsaExtractionEngine.ProgressCallbacks
        {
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
                        ExtractionProgress.Value = (double)current / total * 100;
                        FilterStatusText.Text = $"Extracting: {fileName} ({current}/{total})";
                    }
                    catch { /* ignore UI errors */ }
                });
            },
            OnStatusMessage = message =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try { FilterStatusText.Text = message; }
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

    private async Task ShowConversionWarningsAsync(List<string> unavailable)
    {
        if (unavailable.Count == 2)
        {
            var warningDialog = new ContentDialog
            {
                Title = "Limited Conversion Support",
                Content = "External conversion tools unavailable:\n" +
                          string.Join("\n", unavailable.Select(u => "- " + u)) + "\n\n" +
                          "NIF conversion (Xbox 360 to PC) is available.\n" +
                          "DDX and XMA files will be extracted without conversion.",
                CloseButtonText = "Continue",
                XamlRoot = XamlRoot
            };
            await warningDialog.ShowAsync();
        }
        else if (unavailable.Count > 0)
        {
            var warningDialog = new ContentDialog
            {
                Title = "Partial Conversion Support",
                Content = "Some external tools are unavailable:\n" +
                          string.Join("\n", unavailable.Select(u => "- " + u)) + "\n\n" +
                          "NIF conversion is always available.\n" +
                          "Other available conversions will be applied.",
                CloseButtonText = "Continue",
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
