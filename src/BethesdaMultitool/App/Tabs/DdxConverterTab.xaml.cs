using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Orchestration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Concurrency;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Tab for batch converting Xbox 360 DDX texture files to DDS format.
///     Uses DDXConv by kran27 for conversion.
/// </summary>
public sealed partial class DdxConverterTab : UserControl, IDisposable
{
    private readonly List<DdxFileEntry> _allDdxFiles = [];
    private readonly ConvertibleFileSorter<DdxFileEntry> _sorter = new();
    private readonly LatestOnlyJob _scanJob = new(maximumConcurrency: 1);
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcherQueue;
    private CancellationTokenSource? _cts;
    private List<DdxFileEntry> _ddxFiles = [];
    private bool _dependencyCheckDone;
    private bool _disposed;
    private Func<bool>? _isClosing;
    private long _sourceGeneration;
    private int _activeScans;

    public DdxConverterTab()
    {
        InitializeComponent();
        ToolOptionsPanel.Initialize(ToolOptionsColumn, ToolOptionsSplitter, MainWindow.Instance!.Localization,
            "Recovery_OptionsTitle", "Recovery.DdxConverterTab.Options", collapseToRight: true);
        // WinUI returns a null DispatcherQueue from this control once its window's XAML is torn down, while scan workers
        // and queued callbacks keep running; they use the queue captured here instead.
        _dispatcherQueue = DispatcherQueue;
        SetupTextBoxContextMenus();
        Loaded += DdxConverterTab_Loaded;
    }

    /// <summary>Borrows the owning window's closing state, which stops scan and conversion presentation.</summary>
    /// <param name="isClosing">The window's closing predicate, evaluated on the UI thread.</param>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="InvalidOperationException">A window has already configured this tab.</exception>
    internal void ConfigureWindow(Func<bool> isClosing)
    {
        ArgumentNullException.ThrowIfNull(isClosing);
        if (_isClosing is not null)
        {
            throw new InvalidOperationException("The DDX converter already belongs to a window.");
        }
        _isClosing = isClosing;
    }

    /// <summary>Gets whether this tab may still write its controls and the window status.</summary>
    private bool CanUpdateWindow => !_disposed && !(_isClosing?.Invoke() ?? false);

    /// <summary>
    ///     Helper to route status text to the global status bar.
    /// </summary>
#pragma warning disable CA1822, S2325
    private StatusTextHelper StatusTextBlock => new();
#pragma warning restore CA1822, S2325

    /// <summary>Starts shared scan retirement and requests conversion cancellation; the job disposes its own token.</summary>
    /// <remarks>This synchronous entry point does not drain conversion jobs or pending native pickers.</remarks>
    public void Dispose()
    {
        ToolOptionsPanel.Dispose();
        if (_disposed) return;
        _disposed = true;
        _scanJob.Dispose();
        _cts?.Cancel();
    }

    private async void DdxConverterTab_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= DdxConverterTab_Loaded;

        // Check dependencies on first load
        if (!_dependencyCheckDone)
        {
            _dependencyCheckDone = true;
            await CheckDependenciesAsync();
        }
    }

    private async Task CheckDependenciesAsync()
    {
        // Only show the dialog once per session
        if (DependencyChecker.DdxConverterDependenciesShown) return;

        // Small delay to ensure the UI is fully loaded
        await Task.Delay(100);

        var result = DependencyChecker.CheckDdxConverterDependencies();
        if (!result.AllAvailable)
        {
            DependencyChecker.DdxConverterDependenciesShown = true;
            await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);
        }
    }

    private void SetupTextBoxContextMenus()
    {
        TextBoxContextMenuHelper.AttachContextMenu(InputDirectoryTextBox);
        TextBoxContextMenuHelper.AttachContextMenu(OutputDirectoryTextBox);
    }

    private void UpdateButtonStates()
    {
        if (!CanUpdateWindow) { return; }
        var hasOutput = !string.IsNullOrEmpty(OutputDirectoryTextBox.Text);
        var hasSelected = _ddxFiles.Any(f => f.IsSelected);
        ConvertButton.IsEnabled = hasOutput && hasSelected && _cts is null;
        CancelButton.IsEnabled = _cts != null && !_cts.IsCancellationRequested;
    }

    private void UpdateFileCount()
    {
        var total = _ddxFiles.Count;
        var selected = _ddxFiles.Count(f => f.IsSelected);
        StatusTextBlock.Text = $"{selected} of {total} files selected";
    }

    private async Task ShowDialogAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            CloseButtonText = "OK",
            XamlRoot = XamlRoot
        };
        await dialog.ShowAsync();
    }

    private async void BrowseInputButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder == null) return;

        InputDirectoryTextBox.Text = folder.Path;
        OutputDirectoryTextBox.Text = Path.Combine(folder.Path, "converted_dds");
    }

    /// <summary>Starts a replacement scan for a valid directory or invalidates older publication when input is cleared.</summary>
    /// <param name="sender">The batch input field.</param>
    /// <param name="e">The native text-change notification.</param>
    private async void InputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_disposed) return;

        var path = InputDirectoryTextBox.Text;
        if (Directory.Exists(path))
        {
            OutputDirectoryTextBox.Text = Path.Combine(path, "converted_dds");
            try
            {
                await ScanForDdxFilesAsync(path);
            }
            catch (Exception error) when (!CanUpdateWindow)
            {
                // Rethrown from this async void handler, a scan failure that outlived its window would end the process
                // with a stowed exception; no surface is left to show it.
                Core.Diagnostics.Logger.Instance.Warn("DDX directory scan of {0} ended after its window closed: {1}",
                    path, error);
            }
        }
        else
        {
            ClearScannedFiles();
        }
    }

    private void OutputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateButtonStates();
    }

    private async void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            OutputDirectoryTextBox.Text = folder.Path;
            UpdateButtonStates();
        }
    }

    /// <summary>Invalidates the old scan and clears its rows, sort indicators and idle progress presentation.</summary>
    private void ClearScannedFiles()
    {
        _sourceGeneration++;
        _scanJob.Cancel();
        _ddxFiles = [];
        _allDdxFiles.Clear();
        _allDdxFiles.TrimExcess();
        DdxFilesListView.ItemsSource = null;
        _sorter.Reset();
        UpdateSortIcons();
        UpdateFileCount();
        UpdateButtonStates();
        CollapseProgressIfIdle();
    }

    /// <summary>Retires shared pane progress only after both scans and conversion have finished.</summary>
    private void CollapseProgressIfIdle()
    {
        if (!CanUpdateWindow || _cts is not null || _activeScans != 0) { return; }
        ConversionProgressBar.Visibility = Visibility.Collapsed;
        ConversionProgressBar.IsIndeterminate = false;
    }

    /// <summary>Uses the shared latest-only owner to prepare one bounded scan and publish only its current rows.</summary>
    /// <param name="directory">The captured recursive input directory.</param>
    /// <returns>Completion after this request's preparation, conditional publication and token retirement.</returns>
    /// <remarks>
    /// Shared handles replacement cancellation and obsolete failures. Current directory I/O and access failures
    /// show their original message without installing rows; unexpected failures propagate. Once the owning window
    /// starts closing, nothing is presented, as after retirement.
    /// </remarks>
    private async Task ScanForDdxFilesAsync(string directory)
    {
        if (!CanUpdateWindow) return;
        ClearScannedFiles();
        StatusTextBlock.Text = "Scanning for DDX files...";

        if (!Directory.Exists(directory))
        {
            StatusTextBlock.Text = "Directory does not exist.";
            UpdateFileCount();
            UpdateButtonStates();
            return;
        }

        ConversionProgressBar.Visibility = Visibility.Visible;
        ConversionProgressBar.IsIndeterminate = true;
        ConversionProgressBar.Value = 0;

        _activeScans++;
        try
        {
            await _scanJob.RunOnContextAsync<DdxFileEntry[]?>(
                async token =>
                {
                    var preparing = true;
                    try
                    {
                        return await ScanAndCreateDdxEntriesAsync(
                            directory,
                            () => preparing && !token.IsCancellationRequested && CanUpdateWindow,
                            token);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        if (!token.IsCancellationRequested && CanUpdateWindow)
                        {
                            Core.Diagnostics.Logger.Instance.Warn("DDX directory scan failed for {0}: {1}", directory, error);
                            StatusTextBlock.Text = error.Message;
                        }

                        return null;
                    }
                    finally
                    {
                        preparing = false;
                    }
                },
                entries =>
                {
                    if (entries is null || !CanUpdateWindow) return;
                    _allDdxFiles.Clear();
                    _allDdxFiles.Capacity = entries.Length;
                    _allDdxFiles.AddRange(entries);
                    _ddxFiles = new List<DdxFileEntry>(_allDdxFiles);
                    DdxFilesListView.ItemsSource = _ddxFiles;

                    UpdateFileCount();
                    UpdateButtonStates();

                    var xdoCount = _ddxFiles.Count(f => f.FormatDescription == DdxHeaderFormat.Xdo);
                    var xdrCount = _ddxFiles.Count(f => f.FormatDescription == DdxHeaderFormat.Xdr);
                    var pzoCount = _ddxFiles.Count(f => f.FormatDescription == DdxHeaderFormat.Pzo);
                    StatusTextBlock.Text = pzoCount == 0
                        ? $"Found {_ddxFiles.Count} DDX files. {xdoCount} 3XDO, {xdrCount} 3XDR."
                        : $"Found {_ddxFiles.Count} DDX files. {xdoCount} 3XDO, {xdrCount} 3XDR, {pzoCount} 3PZO.";
                },
                CancellationToken.None);
        }
        finally
        {
            _activeScans--;
            CollapseProgressIfIdle();
        }
    }

    /// <summary>Runs the existing recursive header scanner on a worker and queues request-qualified progress.</summary>
    /// <param name="directory">The captured recursive input directory.</param>
    /// <param name="canReport">Evaluated only on the presentation thread to reject obsolete or completed progress.</param>
    /// <param name="cancellationToken">The shared scan request's replacement and retirement lifetime.</param>
    /// <returns>The original file entries with unchanged header interpretation and default checks.</returns>
    private async Task<DdxFileEntry[]> ScanAndCreateDdxEntriesAsync(string directory,
        Func<bool> canReport,
        CancellationToken cancellationToken)
    {
        return await Task.Run(() =>
        {
            var ddxFiles = Directory.EnumerateFiles(directory, "*.ddx", SearchOption.AllDirectories).ToArray();

            if (ddxFiles.Length == 0) return [];

            cancellationToken.ThrowIfCancellationRequested();

            InitializeScanProgress(ddxFiles.Length, canReport);

            var entries = new DdxFileEntry[ddxFiles.Length];
            var processedCount = 0;

            // Use ParallelWork.For with synchronous I/O - much faster for small reads
            ParallelWork.For(
                "ddx-tab-scan",
                0,
                ddxFiles.Length,
                ConcurrencyPolicy.DoubleCores,
                index =>
                {
                    var filePath = ddxFiles[index];
                    var relativePath = Path.GetRelativePath(directory, filePath);
                    var (fileSize, formatDesc) = ReadDdxFileHeaderSync(filePath);

                    entries[index] = new DdxFileEntry
                    {
                        FullPath = filePath,
                        RelativePath = relativePath,
                        FileSize = fileSize,
                        FormatDescription = formatDesc,
                        IsSelected = formatDesc is DdxHeaderFormat.Xdo or DdxHeaderFormat.Xdr or DdxHeaderFormat.Pzo
                    };

                    // Update progress every 100 files
                    var current = Interlocked.Increment(ref processedCount);
                    if (current % 100 == 0 || current == ddxFiles.Length)
                        _dispatcherQueue.TryEnqueue(() =>
                        {
                            if (!canReport()) return;
                            if (current > ConversionProgressBar.Value) ConversionProgressBar.Value = current;
                        });
                },
                cancellationToken: cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            return entries;
        }, cancellationToken);
    }

    private static (long fileSize, string formatDesc) ReadDdxFileHeaderSync(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            var fileSize = fileInfo.Length;

            Span<byte> header = stackalloc byte[DdxHeaderFormat.RequiredHeaderBytes];
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                DdxHeaderFormat.RequiredHeaderBytes, FileOptions.SequentialScan);
            var bytesRead = fs.Read(header);

            var formatDesc = DdxHeaderFormat.Describe(header[..bytesRead]);
            return (fileSize, formatDesc);
        }
        catch
        {
            return (0, DdxHeaderFormat.Error);
        }
    }

    /// <summary>Queues the original determinate scan presentation while this request still owns progress.</summary>
    /// <param name="fileCount">The total number of recursively discovered DDX files.</param>
    /// <param name="canReport">Evaluated on the presentation thread before changing controls.</param>
    private void InitializeScanProgress(int fileCount, Func<bool> canReport)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!canReport()) return;
            ConversionProgressBar.IsIndeterminate = false;
            ConversionProgressBar.Maximum = fileCount;
            ConversionProgressBar.Value = 0;
            StatusTextBlock.Text = $"Scanning {fileCount} DDX files...";
        });
    }

    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var file in _ddxFiles) file.IsSelected = true;

        UpdateFileCount();
        UpdateButtonStates();
    }

    private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var file in _ddxFiles) file.IsSelected = false;

        UpdateFileCount();
        UpdateButtonStates();
    }

    /// <summary>Converts the captured checked selection and keeps its callbacks scoped to this job and source list.</summary>
    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _cts is not null) { return; }
        var sourceFiles = _ddxFiles;
        var sourceGeneration = _sourceGeneration;
        var selectedFiles = sourceFiles.Where(file => file.IsSelected).ToList();
        if (selectedFiles.Count == 0)
        {
            await ShowDialogAsync("No Files Selected", "Please select at least one DDX file to convert.");
            return;
        }

        var inputDir = InputDirectoryTextBox.Text;
        var outputDir = OutputDirectoryTextBox.Text;
        var preserveStructure = PreserveStructureCheckBox.IsChecked == true;
        var overwrite = OverwriteExistingCheckBox.IsChecked == true;
        var converter = new DdxConverter(VerboseOutputCheckBox.IsChecked == true);
        var jobCancellation = new CancellationTokenSource();
        _cts = jobCancellation;
        var entries = new Dictionary<string, List<DdxFileEntry>>(StringComparer.Ordinal);
        var capturedEntries = new List<(DdxFileEntry Entry, string Path)>();
        var capturedInputs = new List<string>();
        var completed = new Dictionary<string, string>(StringComparer.Ordinal);
        var reporting = true;

        // The worker owns completed until it returns; only the final UI continuation enumerates that dictionary.
        bool CanPresentJob() => CanUpdateWindow && ReferenceEquals(_cts, jobCancellation) &&
            _sourceGeneration == sourceGeneration;

        // Retain completion independently of dispatcher timing so a late callback cannot replace the terminal status.
        void OnFileCompleted(string inputPath, string status, string? error)
        {
            var text = status switch
            {
                "OK" => "Converted",
                "SKIP" => "Skipped (exists)",
                "UNSUPPORTED" => "Unsupported",
                _ => $"Failed: {error ?? "Unknown error"}"
            };
            completed[inputPath] = text;
            var completedCount = completed.Count;
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (!reporting || !CanPresentJob()) { return; }
                if (entries.TryGetValue(inputPath, out var matchingEntries))
                {
                    foreach (var entry in matchingEntries) { entry.Status = text; }
                }
                ConversionProgressBar.Value = completedCount;
                StatusTextBlock.Text = $"Converting... {completedCount}/{entries.Count}";
            });
        }

        // Reconcile every captured row after the worker has stopped writing completion records.
        void ApplyCompleted(string remainingStatus)
        {
            foreach (var file in selectedFiles) { file.Status = remainingStatus; }
            foreach (var (entry, path) in capturedEntries)
            {
                entry.Status = completed.TryGetValue(path, out var status) ? status : remainingStatus;
            }
            ConversionProgressBar.Value = completed.Count;
        }

        try
        {
            // Normalize under the job's exception/retirement boundary. Exact duplicates share one conversion;
            // case-distinct paths remain distinct, including on case-sensitive Windows directories.
            foreach (var entry in selectedFiles)
            {
                var path = Path.GetFullPath(entry.FullPath);
                if (!entries.TryGetValue(path, out var matchingEntries))
                {
                    matchingEntries = [];
                    entries.Add(path, matchingEntries);
                    capturedInputs.Add(path);
                }
                matchingEntries.Add(entry);
                capturedEntries.Add((entry, path));
            }
            UpdateButtonStates();
            ConversionProgressBar.Visibility = Visibility.Visible;
            ConversionProgressBar.IsIndeterminate = false;
            ConversionProgressBar.Maximum = entries.Count;
            ConversionProgressBar.Value = 0;
            foreach (var file in sourceFiles)
            {
                file.Status = file.IsSelected ? "Queued" : "Skipped (not selected)";
            }
            StatusTextBlock.Text = $"Converting {entries.Count} selected DDX files...";
            var result = await converter.ConvertSelectedFilesAsync(inputDir, outputDir,
                capturedInputs, preserveStructure, overwrite,
                OnFileCompleted, jobCancellation.Token);
            reporting = false;
            if (!CanPresentJob()) { return; }
            ApplyCompleted("Unknown");
            var skipped = result.TotalFiles - result.Converted - result.Failed - result.Unsupported;
            StatusTextBlock.Text = $"Conversion complete. Converted: {result.Converted}, Skipped: {skipped}, " +
                $"Failed: {result.Failed}, Unsupported: {result.Unsupported}";
        }
        catch (OperationCanceledException) when (jobCancellation.IsCancellationRequested)
        {
            reporting = false;
            if (CanPresentJob())
            {
                ApplyCompleted("Canceled");
                StatusTextBlock.Text = "Conversion canceled.";
            }
        }
        catch (Exception error)
        {
            reporting = false;
            if (CanPresentJob())
            {
                ApplyCompleted($"Failed: {error.Message}");
                StatusTextBlock.Text = $"Conversion failed: {error.Message}";
            }
        }
        finally
        {
            reporting = false;
            if (ReferenceEquals(_cts, jobCancellation)) { _cts = null; }
            jobCancellation.Dispose();
            if (CanUpdateWindow)
            {
                CollapseProgressIfIdle();
                UpdateButtonStates();
            }
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _cts is not { } job) { return; }
        CancelButton.IsEnabled = false;
        StatusTextBlock.Text = "Canceling...";
        job.Cancel();
    }

    #region Sorting

    private void SortByFilePath_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(ConvertibleSortColumn.FilePath);
    }

    private void SortBySize_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(ConvertibleSortColumn.Size);
    }

    private void SortByFormat_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(ConvertibleSortColumn.Format);
    }

    private void SortByStatus_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(ConvertibleSortColumn.Status);
    }

    private void ApplySort(ConvertibleSortColumn column)
    {
        _sorter.CycleSortState(column);
        UpdateSortIcons();
        RefreshSortedList();
    }

    private void UpdateSortIcons()
    {
        FilePathSortIcon.Visibility = SizeSortIcon.Visibility =
            FormatSortIcon.Visibility = StatusSortIcon.Visibility = Visibility.Collapsed;

        var icon = _sorter.CurrentColumn switch
        {
            ConvertibleSortColumn.FilePath => FilePathSortIcon,
            ConvertibleSortColumn.Size => SizeSortIcon,
            ConvertibleSortColumn.Format => FormatSortIcon,
            ConvertibleSortColumn.Status => StatusSortIcon,
            _ => null
        };

        if (icon != null)
        {
            icon.Visibility = Visibility.Visible;
            icon.Glyph = _sorter.IsAscending ? "\uE70E" : "\uE70D";
        }
    }

    private void RefreshSortedList()
    {
        var selectedItem = DdxFilesListView.SelectedItem as DdxFileEntry;
        var sorted = _sorter.Sort(_allDdxFiles);

        _ddxFiles = sorted.ToList();
        DdxFilesListView.ItemsSource = _ddxFiles;

        if (selectedItem != null && _ddxFiles.Contains(selectedItem))
        {
            DdxFilesListView.SelectedItem = selectedItem;
            DdxFilesListView.ScrollIntoView(selectedItem, ScrollIntoViewAlignment.Leading);
        }
    }

    #endregion
}
