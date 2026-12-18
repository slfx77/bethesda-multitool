using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO.MemoryMappedFiles;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Comparison;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Extraction;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Workflows;
using Slfx77.Multitool.WinUI.Workflows;
using Slfx77.Multitool.WinUI.Workspaces;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Batch processing tab for multiple dump files.
/// </summary>
public sealed partial class BatchModeTab : UserControl, IDisposable
{
    private readonly ObservableCollection<DumpFileEntry> _dumpFiles = [];
    private readonly Dictionary<string, CheckBox> _fileTypeCheckboxes = [];
    private readonly LoadOrder _loadOrder = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcherQueue;
    private readonly long _dependencyVisibilityRegistration;
    private CancellationTokenSource? _cts;
    private IWindowWorkflowServices? _windowServices;
    private Func<bool>? _isClosing;
    private bool _disposed;
    private long _jobRevision;
    private bool _dependencyCheckDone;
    private bool _dependencyCheckPending;
    private bool _sortAscending = true;
    private BatchSortColumn _sortColumn = BatchSortColumn.None;
    private ToolWorkspace _page = null!;

    public BatchModeTab()
    {
        InitializeComponent();
        ComposePage(MainWindow.Instance!.Localization);
        // Batch workers queue row and progress updates through the queue captured here: WinUI returns a null
        // DispatcherQueue from this control once its window's XAML is torn down.
        _dispatcherQueue = DispatcherQueue;
        DumpFilesListView.ItemsSource = _dumpFiles;
        InitializeFileTypeCheckboxes();
        SetupTextBoxContextMenus();
        ParallelCountBox.Maximum = Environment.ProcessorCount;
        Loaded += BatchModeTab_Loaded;
        _dependencyVisibilityRegistration = RegisterPropertyChangedCallback(
            VisibilityProperty, OnDependencyVisibilityChanged);
    }

    /// <summary>
    ///     Moves the parts into Shared's tool page (design BT2): the input and output paths at the top, the load order and
    ///     selection commands over the table, File Types, Conversion and Processing in the folding panel at the right, the
    ///     run's line, progress and commands in the footer.
    /// </summary>
    /// <param name="localization">The window's display language.</param>
    private void ComposePage(Slfx77.Multitool.WinUI.Localization.LocalizationController localization)
    {
        PartsHolder.Children.Clear();
        var catalog = localization.Language.Catalog;
        var page = _page = new ToolWorkspace(localization, "Recovery.BatchModeTab");
        page.AddField("Input", strings => strings.GetString("BatchModeTab_InputField"), InputDirectoryTextBox, BrowseInputButton);
        page.AddField("Output", strings => strings.GetString("BatchModeTab_OutputField"), OutputDirectoryTextBox,
            BrowseOutputButton);
        page.Bar.Add(LoadOrderButton);
        page.Bar.Add(LoadOrderStatusText);
        page.Bar.Add(SelectAllButton);
        page.Bar.Add(SelectNoneButton);
        page.Body = FileTableHost;
        foreach (var command in RunCommands.Children.ToArray())
        {
            RunCommands.Children.Remove(command);
            page.Actions.Children.Add(command);
        }
        page.Options.Children.Add(new PanelSection(catalog.GetString("BatchModeTab_FileTypes.Text"), FileTypeCheckboxPanel));
        page.Options.Children.Add(new PanelSection(catalog.GetString("BatchModeTab_Conversion.Text"), BatchConvertDdxCheckBox,
            BatchSaveAtlasCheckBox));
        page.Options.Children.Add(new PanelSection(catalog.GetString("BatchModeTab_Processing.Text"), ThreadsRow,
            SkipExistingCheckBox, BatchVerboseCheckBox, BatchGenerateReportsCheckBox, BatchCrossDumpCompareCheckBox));
        Content = page;
    }

    /// <summary>Borrows the owning window's status and progress services without taking over batch jobs.</summary>
    /// <param name="services">The services retained by this tab's existing window.</param>
    /// <param name="isClosing">The owning window's shutdown guard, evaluated on the UI thread.</param>
    /// <exception cref="InvalidOperationException">Another window has already configured this tab.</exception>
    /// <exception cref="ObjectDisposedException">The tab has already been disposed.</exception>
    public void ConfigureWindow(IWindowWorkflowServices services, Func<bool> isClosing)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(isClosing);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_windowServices is not null)
        {
            if (!ReferenceEquals(_windowServices, services))
            {
                throw new InvalidOperationException("The batch processor already belongs to another window.");
            }
            return;
        }
        _windowServices = services;
        _isClosing = isClosing;
    }

    /// <summary>Gets whether this tab may still update the borrowed window's presentation.</summary>
    private bool CanUpdateWindow => !_disposed && !(_isClosing?.Invoke() ?? false);

    /// <summary>Rejects queued progress after its original extraction and comparison job has retired.</summary>
    /// <param name="job">The captured cancellation source identifying the admitted job, not its cancellation state.</param>
    /// <returns>True while the same job owns this live pane's presentation.</returns>
    private bool IsCurrentJob(CancellationTokenSource job) =>
        CanUpdateWindow && ReferenceEquals(_cts, job);

    /// <summary>Forwards status through the configured window; construction-time callbacks remain harmless.</summary>
    /// <param name="text">The original extraction, comparison or load-order status message.</param>
    /// <param name="services">The captured workflow services, or this pane's services for idle status.</param>
    private void SetStatus(string text, IWindowWorkflowServices? services = null)
    {
        if (!CanUpdateWindow) { return; }
        (services ?? _windowServices)?.SetStatus(text);
    }

    /// <summary>Retains final row results until another batch is admitted, while rejecting retired tab updates.</summary>
    /// <param name="entry">The original row, whose identity is retained through processing.</param>
    /// <param name="text">The phase, final result or original failure message.</param>
    /// <param name="jobRevision">The admitted batch revision; a newer batch rejects this queued update.</param>
    private void QueueEntryStatus(DumpFileEntry entry, string text, long jobRevision)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (CanUpdateWindow && jobRevision == _jobRevision) { entry.Status = text; }
        });
    }

    /// <summary>Retires this tab's presentation without disposing borrowed services or canceling admitted work.</summary>
    public void Dispose()
    {
        _page.Dispose();
        if (_disposed) { return; }
        _disposed = true;
        UnregisterPropertyChangedCallback(VisibilityProperty, _dependencyVisibilityRegistration);
        _cts?.Dispose();
        _loadOrder.Dispose();
    }

    private async void BatchModeTab_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= BatchModeTab_Loaded;
        await CheckDependenciesAsync();
    }

    /// <summary>Retries the deferred dependency check when navigation presents this retained page.</summary>
    /// <param name="sender">The retained batch page whose visibility changed.</param>
    /// <param name="property">The visibility property controlled by window navigation.</param>
    private void OnDependencyVisibilityChanged(DependencyObject sender, DependencyProperty property)
    {
        _ = CheckDependenciesAsync();
    }

    /// <summary>Allows a dependency warning only in this loaded, selected page's live window.</summary>
    private bool CanPresentDependencyWarning =>
        CanUpdateWindow && IsLoaded && Visibility == Visibility.Visible && XamlRoot is not null;

    /// <summary>Checks once after the selected page can render; hidden startup pages do not open a modal.</summary>
    /// <returns>Completion of the deferred check and any visible warning.</returns>
    private async Task CheckDependenciesAsync()
    {
        if (_dependencyCheckDone || _dependencyCheckPending || !CanPresentDependencyWarning ||
            DependencyChecker.CarverDependenciesShown) return;

        _dependencyCheckPending = true;
        try
        {
            // Loaded also fires for collapsed retained pages before the first window frame.
            // Navigation can change again during the delay, so it must still own presentation.
            await Task.Delay(100);
            if (!CanPresentDependencyWarning || DependencyChecker.CarverDependenciesShown) return;

            var result = new TabDependencyResult
            {
                TabName = Localization.Strings.Get("Nav_BatchMode.Content"),
                Dependencies = DependencyChecker.CheckCarverDependencies().Dependencies
            };
            _dependencyCheckDone = true;
            if (!result.AllAvailable)
            {
                DependencyChecker.CarverDependenciesShown = true;
                await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);
            }
        }
        catch (Exception exception)
        {
            Core.Diagnostics.Logger.Instance.Warn("[BatchMode.Dependencies] {0}", exception);
        }
        finally
        {
            _dependencyCheckPending = false;
        }
    }

    private void SetupTextBoxContextMenus()
    {
        TextBoxContextMenuHelper.AttachContextMenu(InputDirectoryTextBox);
        TextBoxContextMenuHelper.AttachContextMenu(OutputDirectoryTextBox);
    }

    private void InitializeFileTypeCheckboxes()
    {
        FileTypeCheckboxPanel.Children.Clear();
        _fileTypeCheckboxes.Clear();
        foreach (var fileType in FileTypeMapping.DisplayNames)
        {
            var cb = new CheckBox { Content = fileType, IsChecked = true, Margin = new Thickness(0, 0, 8, 0) };
            _fileTypeCheckboxes[fileType] = cb;
            FileTypeCheckboxPanel.Children.Add(cb);
        }
    }

    private void UpdateButtonStates()
    {
        if (!CanUpdateWindow) { return; }
        // A running batch keeps Extract off: a row's check box or a typed path must not offer a second run.
        ExtractButton.IsEnabled = _cts is null
                                  && !string.IsNullOrEmpty(OutputDirectoryTextBox.Text)
                                  && _dumpFiles.Any(f => f.IsSelected);
    }

    // XAML event handlers require instance methods - cannot be made static
    [SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "XAML event handler requires instance method")]
    [SuppressMessage("SonarQube", "S2325:Methods should be static",
        Justification = "XAML event handler requires instance method")]
    private void ParallelCountBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue)) sender.Value = 2;
    }

    private async Task ShowDialogAsync(string title, string message, bool isError = false)
    {
        if (isError)
            await ErrorDialogHelper.ShowErrorAsync(title, message, XamlRoot);
        else
            await ErrorDialogHelper.ShowInfoAsync(title, message, XamlRoot);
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
        if (string.IsNullOrEmpty(OutputDirectoryTextBox.Text))
            OutputDirectoryTextBox.Text = Path.Combine(folder.Path, "extracted");

        ScanForDumpFiles();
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

    private void ScanForDumpFiles()
    {
        _dumpFiles.Clear();
        var directory = InputDirectoryTextBox.Text;

        if (!Directory.Exists(directory))
        {
            SetStatus("");
            UpdateButtonStates();
            return;
        }

        foreach (var file in Directory.GetFiles(directory, "*.dmp", SearchOption.AllDirectories))
        {
            var info = new FileInfo(file);
            var entry = new DumpFileEntry
            {
                FilePath = file,
                FileName = info.Name,
                Size = info.Length,
                IsSelected = true
            };
            entry.PropertyChanged += (_, _) => UpdateButtonStates();
            _dumpFiles.Add(entry);
        }

        SetStatus($"Found {_dumpFiles.Count} dump file(s)");
        UpdateButtonStates();
    }

    private void InputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (Directory.Exists(InputDirectoryTextBox.Text))
        {
            if (string.IsNullOrEmpty(OutputDirectoryTextBox.Text))
                OutputDirectoryTextBox.Text = Path.Combine(InputDirectoryTextBox.Text, "extracted");
            ScanForDumpFiles();
        }
        else
        {
            _dumpFiles.Clear();
            SetStatus("");
            UpdateButtonStates();
        }
    }

    private void OutputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateButtonStates();
    }

    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var entry in _dumpFiles) entry.IsSelected = true;
    }

    private void SelectNoneButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var entry in _dumpFiles) entry.IsSelected = false;
    }

    /// <summary>Runs the existing batch and optional comparison with one independently retained display scope.</summary>
    private async void ExtractButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _windowServices is not { } services || _cts is not null) { return; }
        var selectedFiles = _dumpFiles.Where(f => f.IsSelected).ToList();
        if (selectedFiles.Count == 0) return;

        var job = new CancellationTokenSource();
        _cts = job;
        var jobRevision = ++_jobRevision;
        var token = job.Token;
        var semaphore = new SemaphoreSlim((int)ParallelCountBox.Value);
        WindowProgressScope? windowProgress = null;

        try
        {
            var scope = services.BeginProgressResource("Nav_BatchMode.Content");
            windowProgress = scope;
            SetUIExtracting(true);

            var selectedTypes = FileTypeMapping
                .GetSignatureIds(_fileTypeCheckboxes.Where(kvp => kvp.Value.IsChecked is true).Select(kvp => kvp.Key))
                .ToList();

            var options = new ExtractionOptions
            {
                OutputPath = OutputDirectoryTextBox.Text,
                ConvertDdx = BatchConvertDdxCheckBox.IsChecked is true,
                SaveAtlas = BatchSaveAtlasCheckBox.IsChecked is true,
                Verbose = BatchVerboseCheckBox.IsChecked is true,
                FileTypes = selectedTypes.Count > 0 ? selectedTypes : null,
                PcFriendly = true,
                GenerateEsmReports = BatchGenerateReportsCheckBox.IsChecked is true
            };

            // Pre-build merged load order records once for all entries
            var supplementaryRecords = _loadOrder.HasData ? _loadOrder.BuildMergedRecords() : null;

            var processed = 0;
            var total = selectedFiles.Count;
            var skipExisting = SkipExistingCheckBox.IsChecked is true;
            var extractionActive = true;

            var tasks = selectedFiles.Select(entry => ProcessEntryAsync(
                entry, options, skipExisting, semaphore,
                () => UpdateProgress(Interlocked.Increment(ref processed), total, job, scope,
                    () => extractionActive),
                supplementaryRecords, jobRevision, token));

            await Task.WhenAll(tasks);
            extractionActive = false;
            // Rows that were analyzing or extracting finish and report themselves; the batch then reports the
            // cancel instead of completion, and the comparison does not start.
            token.ThrowIfCancellationRequested();
            if (IsCurrentJob(job))
            {
                scope.Report(processed, total);
                BatchProgressBar.Value = processed * 100.0 / total;
                ProgressTextBlock.Text = $"Processing {processed}/{total}...";
            }

            // Cross-dump comparison report (if enabled)
            if (BatchCrossDumpCompareCheckBox.IsChecked is true)
            {
                if (IsCurrentJob(job))
                {
                    scope.SetIndeterminate(true);
                    scope.SetLabel("Generating cross-dump comparison...");
                    SetStatus("Generating cross-dump comparison...", services);
                }
                await GenerateCrossDumpComparisonAsync(selectedFiles, options.OutputPath, job, services, scope, token);
            }

            if (IsCurrentJob(job)) { SetStatus($"Completed processing {processed} file(s)", services); }
        }
        catch (OperationCanceledException)
        {
            if (IsCurrentJob(job)) { SetStatus("Processing canceled", services); }
        }
        catch (Exception ex)
        {
            if (IsCurrentJob(job))
            {
                await ShowDialogAsync("Batch Processing Failed", $"{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}",
                    true);
            }
        }
        finally
        {
            if (ReferenceEquals(_cts, job)) { _cts = null; }
            try
            {
                windowProgress?.Dispose();
            }
            catch (Exception ex)
            {
                // Isolate display retirement only; extraction and comparison failures retain their original handlers.
                try { services.ReportFailure("BatchMode.Progress", ex); }
                catch (Exception diagnosticFailure) { System.Diagnostics.Debug.WriteLine(diagnosticFailure); }
            }
            finally
            {
                job.Dispose();
                semaphore.Dispose();
                if (CanUpdateWindow) { SetUIExtracting(false); }
            }
        }
    }

    /// <summary>Preserves comparison destinations and ordering while forwarding only current job phase statuses.</summary>
    /// <param name="selectedFiles">The admitted selection, filtered and ordered by the existing comparison rules.</param>
    /// <param name="outputPath">The original batch destination containing the comparison subdirectory.</param>
    /// <param name="job">The batch that owns queued phase presentation.</param>
    /// <param name="services">The captured window status services.</param>
    /// <param name="scope">The same indeterminate display scope retained by extraction and comparison.</param>
    /// <param name="ct">The original batch cancellation token, passed to comparison and output writing.</param>
    /// <returns>Completion after the original comparison report has been written.</returns>
    private async Task GenerateCrossDumpComparisonAsync(
        List<DumpFileEntry> selectedFiles, string outputPath,
        CancellationTokenSource job, IWindowWorkflowServices services, WindowProgressScope scope, CancellationToken ct)
    {
        var sourceFiles = selectedFiles
            .Where(f =>
                f.FilePath.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) ||
                f.FilePath.EndsWith(".esm", StringComparison.OrdinalIgnoreCase))
            .Select(f => f.FilePath)
            .OrderBy(f => new FileInfo(f).LastWriteTimeUtc)
            .ToList();

        if (sourceFiles.Count < 2)
        {
            return;
        }

        var comparisonDir = Path.Combine(outputPath, "comparison");
        var comparison = await CrossDumpComparisonPipeline.BuildAsync(
            new CrossDumpComparisonRequest
            {
                SourceFiles = sourceFiles,
                OutputPath = comparisonDir,
                TypeFilter = null,
                OutputFormat = "html",
                Verbose = false
            },
            status => _dispatcherQueue.TryEnqueue(() =>
            {
                if (!IsCurrentJob(job)) { return; }
                scope.SetLabel(status);
                SetStatus(status, services);
            }),
            ct);

        await CrossDumpOutputWriter.WriteAsync(comparison.Index, comparisonDir, "html", ct);
    }

    /// <summary>Runs the original per-dump analysis and extraction under the admitted batch concurrency limit.</summary>
    /// <param name="entry">The original selected dump row.</param>
    /// <param name="options">The unchanged batch extraction and report settings.</param>
    /// <param name="skipExisting">Whether an existing per-dump output directory is skipped.</param>
    /// <param name="semaphore">The original shared limit on concurrent dump work.</param>
    /// <param name="onComplete">Advances extraction counts after this admitted entry retires.</param>
    /// <param name="supplementaryRecords">The existing load-order records used to enrich reports.</param>
    /// <param name="jobRevision">The captured batch revision guarding queued row updates.</param>
    /// <param name="token">Cancels waiting and task admission; existing worker cancellation behavior remains unchanged.</param>
    /// <returns>Completion after processing or reporting this entry's original failure.</returns>
    private async Task ProcessEntryAsync(
        DumpFileEntry entry, ExtractionOptions options, bool skipExisting,
        SemaphoreSlim semaphore, Action onComplete,
        RecordCollection? supplementaryRecords, long jobRevision, CancellationToken token)
    {
        try
        {
            await semaphore.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            // A dump still waiting for its turn when the batch is canceled never starts.
            QueueEntryStatus(entry, BatchDumpStatus.Canceled, jobRevision);
            throw;
        }

        try
        {
            // The extractor writes the dump's files to its own folder under the batch's output folder (as the CLI's
            // carve does); Skip existing looks for that folder.
            var outputSubdir = MinidumpExtractor.OutputFolderFor(options.OutputPath, entry.FilePath);
            if (skipExisting && Directory.Exists(outputSubdir))
            {
                QueueEntryStatus(entry, BatchDumpStatus.Skipped, jobRevision);
                return;
            }

            // First: run analysis if report generation is enabled
            AnalysisResult? analysisResult = null;
            if (options.GenerateEsmReports)
            {
                QueueEntryStatus(entry, BatchDumpStatus.Analyzing, jobRevision);
                analysisResult = await Task.Run(async () =>
                {
                    var analyzer = new MinidumpAnalyzer();
                    return await analyzer.AnalyzeAsync(
                        entry.FilePath, null, true, options.Verbose);
                }, token);
            }

            // Then: extract files (and generate reports if analysis was run)
            QueueEntryStatus(entry, BatchDumpStatus.Extracting, jobRevision);
            await Task.Run(
                async () => await MinidumpExtractor.Extract(
                    entry.FilePath,
                    options,
                    null,
                    analysisResult,
                    supplementaryRecords),
                token);

            QueueEntryStatus(entry, BatchDumpStatus.Complete, jobRevision);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Canceled between its analysis and its extraction: no error, the batch was canceled.
            QueueEntryStatus(entry, BatchDumpStatus.Canceled, jobRevision);
        }
        catch (Exception ex)
        {
            QueueEntryStatus(entry, BatchDumpStatus.Error(ex.Message), jobRevision);
        }
        finally
        {
            try
            {
                semaphore.Release();
            }
            catch (ObjectDisposedException)
            {
                // Semaphore disposed during cancellation - safe to ignore
            }

            onComplete();
        }
    }

    private void SetUIExtracting(bool extracting)
    {
        ExtractButton.IsEnabled = !extracting;
        CancelButton.IsEnabled = extracting;
        // The run's dumps, folders and options are fixed when it starts: while it runs nothing that would change
        // them takes input (a typed input folder used to rescan and empty the list under the running batch).
        foreach (var control in RunInputs())
        {
            control.IsEnabled = !extracting;
        }

        foreach (var entry in _dumpFiles)
        {
            entry.IsEditable = !extracting;
        }

        BatchProgressBar.Visibility = extracting ? Visibility.Visible : Visibility.Collapsed;
        ProgressTextBlock.Visibility = extracting ? Visibility.Visible : Visibility.Collapsed;
        if (extracting)
        {
            BatchProgressBar.Value = 0;
            ProgressTextBlock.Text = "Starting...";
        }
        else
        {
            ProgressTextBlock.Text = "";
            UpdateButtonStates();
        }
    }

    /// <summary>The controls a running batch locks: its folders, its selection, its options and its load order.</summary>
    private IEnumerable<Control> RunInputs() =>
    [
        InputDirectoryTextBox, BrowseInputButton, OutputDirectoryTextBox, BrowseOutputButton, SelectAllButton,
        SelectNoneButton, LoadOrderButton, BatchConvertDdxCheckBox, BatchSaveAtlasCheckBox, ParallelCountBox,
        SkipExistingCheckBox, BatchVerboseCheckBox, BatchGenerateReportsCheckBox, BatchCrossDumpCompareCheckBox,
        .. _fileTypeCheckboxes.Values
    ];

    /// <summary>Displays extraction counts only while that phase of the admitted job remains active.</summary>
    /// <param name="current">The completed extraction count.</param>
    /// <param name="total">The admitted number of selected dumps.</param>
    /// <param name="job">The original batch identity.</param>
    /// <param name="scope">The display scope shared with optional comparison.</param>
    /// <param name="isExtracting">Rejects queued count updates after comparison has started.</param>
    private void UpdateProgress(int current, int total, CancellationTokenSource job, WindowProgressScope scope,
        Func<bool> isExtracting)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!IsCurrentJob(job) || !isExtracting()) { return; }
            scope.SetIndeterminate(false);
            scope.SetLabel($"Processing {current}/{total}...");
            scope.Report(current, total);
            BatchProgressBar.Value = current * 100.0 / total;
            ProgressTextBlock.Text = $"Processing {current}/{total}...";
        });
    }

    /// <summary>Requests cancellation through the existing batch token while retaining its progress scope.</summary>
    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _cts is null) { return; }
        _cts?.Cancel();
        SetStatus("Canceling...");
    }

    #region Load Order

    /// <summary>Preserves load-order ownership and ordering while rejecting expired status callbacks.</summary>
    private async void LoadOrderButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _windowServices is not { } services) { return; }
        var workingEntries = LoadOrderDialogService.CreateWorkingEntries(_loadOrder.Entries);
        var dialogResult = await LoadOrderDialogService.ShowAsync(
            XamlRoot,
            workingEntries,
            new LoadOrderDialogOptions
            {
                Title = Strings.Get("LoadOrder_Title"),
                IntroText = Strings.Get("LoadOrder_BatchIntro")
            });
        if (!CanUpdateWindow) { return; }

        if (dialogResult.Action == LoadOrderDialogAction.Cancel)
        {
            return;
        }

        // Apply with every file removed clears the load order, as Clear All does (and as the Single File tab treats
        // the same answer); it used to keep the old load order.
        if (dialogResult.Action == LoadOrderDialogAction.ClearAll || dialogResult.Entries.Count == 0)
        {
            _loadOrder.Dispose();
            UpdateLoadOrderStatusText();
            // The status bar may still say the load order was loaded; removing it makes that false.
            SetStatus(string.Empty, services);
            return;
        }

        var loading = true;
        try
        {
            LoadOrderButton.IsEnabled = false;
            SetStatus(Strings.Get("LoadOrder_Loading"), services);

            await LoadOrderDialogService.ApplyAsync(
                _loadOrder,
                dialogResult.Entries,
                dialogResult.SubtitleCsvPath,
                status => _dispatcherQueue.TryEnqueue(() =>
                {
                    if (loading && CanUpdateWindow) { SetStatus(status, services); }
                }));

            if (CanUpdateWindow)
            {
                UpdateLoadOrderStatusText();
                SetStatus(Strings.Get("LoadOrder_Loaded"), services);
            }
        }
        catch (Exception ex)
        {
            if (CanUpdateWindow)
            {
                await ShowDialogAsync(Strings.Get("LoadOrder_FailedTitle"),
                    Strings.GetFormat("LoadOrder_FailedMessage", ex.GetType().Name, ex.Message), true);
            }
        }
        finally
        {
            loading = false;
            if (CanUpdateWindow) { LoadOrderButton.IsEnabled = true; }
        }
    }

    private void UpdateLoadOrderStatusText()
    {
        if (!_loadOrder.HasData)
        {
            LoadOrderStatusText.Text = "";
            return;
        }

        LoadOrderStatusText.Text = LoadOrderDialogService.FormatFileCount(_loadOrder.Entries.Count);
    }

    #endregion

    #region Sorting

    private void SortByFilename_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(BatchSortColumn.Filename);
    }

    private void SortBySize_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(BatchSortColumn.Size);
    }

    private void SortByStatus_Click(object sender, RoutedEventArgs e)
    {
        ApplySort(BatchSortColumn.Status);
    }

    private void ApplySort(BatchSortColumn column)
    {
        if (_sortColumn == column)
        {
            _sortAscending = !_sortAscending;
        }
        else
        {
            _sortColumn = column;
            _sortAscending = true;
        }

        UpdateSortIcons();

        var sorted = _sortColumn switch
        {
            BatchSortColumn.Filename => _sortAscending
                ? _dumpFiles.OrderBy(f => f.FileName)
                : _dumpFiles.OrderByDescending(f => f.FileName),
            BatchSortColumn.Size => _sortAscending
                ? _dumpFiles.OrderBy(f => f.Size)
                : _dumpFiles.OrderByDescending(f => f.Size),
            BatchSortColumn.Status => _sortAscending
                ? _dumpFiles.OrderBy(f => f.Status)
                : _dumpFiles.OrderByDescending(f => f.Status),
            _ => _dumpFiles.AsEnumerable()
        };

        var list = sorted.ToList();

        // Batch update - suspend UI binding during sort refresh
        DumpFilesListView.ItemsSource = null;
        _dumpFiles.Clear();
        foreach (var item in list) _dumpFiles.Add(item);
        DumpFilesListView.ItemsSource = _dumpFiles;
    }

    private void UpdateSortIcons()
    {
        var glyph = _sortAscending ? "\uE70D" : "\uE70E";
        FilenameSortIcon.Visibility =
            _sortColumn == BatchSortColumn.Filename ? Visibility.Visible : Visibility.Collapsed;
        FilenameSortIcon.Glyph = glyph;
        SizeSortIcon.Visibility = _sortColumn == BatchSortColumn.Size ? Visibility.Visible : Visibility.Collapsed;
        SizeSortIcon.Glyph = glyph;
        StatusSortIcon.Visibility = _sortColumn == BatchSortColumn.Status ? Visibility.Visible : Visibility.Collapsed;
        StatusSortIcon.Glyph = glyph;
    }

    #endregion
}
