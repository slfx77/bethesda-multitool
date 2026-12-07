using System.Collections.ObjectModel;
using System.Threading.Channels;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Plugin;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Pipeline;
using BethesdaMultitool.Core.Formats.Esm.Plugin.Writers;
using BethesdaMultitool.Core.Formats.Esm.Reporting;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Slfx77.Multitool.Core.Workflows;
using Slfx77.Multitool.WinUI.Workflows;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     GUI tab that runs the DMP→ESM conversion pipeline. Layout: file inputs on the left,
///     virtualized progress event log on the right. Settings (plugin metadata, validation
///     options, compression) live in a slide-out drawer.
/// </summary>
public sealed partial class DmpToEsmConverterTab : UserControl, IDisposable
{
    private const int LogBatchTickMs = 50;
    private const int LogMaxBatchSize = 250;

    private readonly List<ConversionEventEntry> _allEvents = [];
    private readonly ObservableCollection<DialogueCsvEntry> _dialogueCsvs = [];
    private readonly DispatcherTimer _logDrainTimer;
    private readonly ObservableCollection<SecondaryFolderEntry> _secondaries = [];
    private Channel<ConversionEventEntry>? _channel;
    private CancellationTokenSource? _cts;
    private IWindowWorkflowServices? _windowServices;
    private Func<bool>? _isClosing;
    private bool _disposed;
    private SeverityFilter _filter = SeverityFilter.All;
    private bool _isPcDataValid;
    private AssetPackingResult? _lastAssetPackingResult;
    private PluginBuildResult? _lastResult;

    public DmpToEsmConverterTab()
    {
        InitializeComponent();
        ToolOptionsPanel.Initialize(ToolOptionsColumn, ToolOptionsSplitter, MainWindow.Instance!.Localization,
            "Recovery_OptionsTitle", "Recovery.DmpToEsmConverterTab.Options", collapseToRight: true);
        _logDrainTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(LogBatchTickMs)
        };
        _logDrainTimer.Tick += LogDrainTimer_Tick;

        SecondariesListView.ItemsSource = _secondaries;
        SecondariesListView.ContainerContentChanging += SecondariesListView_ContainerContentChanging;
        _secondaries.CollectionChanged += (_, _) => UpdateSecondariesEmptyHint();
        UpdateSecondariesEmptyHint();

        DialogueCsvListView.ItemsSource = _dialogueCsvs;
        DialogueCsvListView.ContainerContentChanging += DialogueCsvListView_ContainerContentChanging;
        _dialogueCsvs.CollectionChanged += (_, _) => UpdateDialogueCsvEmptyHint();
        UpdateDialogueCsvEmptyHint();
    }

    private void UpdateSecondariesEmptyHint()
    {
        SecondariesEmptyHint.Visibility = _secondaries.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SecondariesListView_ContainerContentChanging(
        ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Phase != 0)
        {
            return;
        }

        var root = args.ItemContainer.ContentTemplateRoot as Grid;
        var removeBtn = root?.Children.OfType<Button>().FirstOrDefault();
        if (removeBtn == null)
        {
            return;
        }

        removeBtn.Click -= RemoveSecondaryClick;
        removeBtn.Click += RemoveSecondaryClick;
    }

    private void RemoveSecondaryClick(object sender, RoutedEventArgs _)
    {
        if (sender is Button btn && btn.Tag is SecondaryFolderEntry entry)
        {
            _secondaries.Remove(entry);
        }
    }

    private void UpdateDialogueCsvEmptyHint()
    {
        DialogueCsvEmptyHint.Visibility = _dialogueCsvs.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void DialogueCsvListView_ContainerContentChanging(
        ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Phase != 0)
        {
            return;
        }

        var root = args.ItemContainer.ContentTemplateRoot as Grid;
        var removeBtn = root?.Children.OfType<Button>().FirstOrDefault();
        if (removeBtn == null)
        {
            return;
        }

        removeBtn.Click -= RemoveDialogueCsvClick;
        removeBtn.Click += RemoveDialogueCsvClick;
    }

    private void RemoveDialogueCsvClick(object sender, RoutedEventArgs _)
    {
        if (sender is Button btn && btn.Tag is DialogueCsvEntry entry)
        {
            _dialogueCsvs.Remove(entry);
        }
    }


    /// <summary>Borrows the owning window's status and progress services without taking over conversion jobs.</summary>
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
                throw new InvalidOperationException("The DMP-to-ESM converter already belongs to another window.");
            }
            return;
        }
        _windowServices = services;
        _isClosing = isClosing;
    }

    /// <summary>Gets whether this tab may still update the borrowed window's presentation.</summary>
    private bool CanUpdateWindow => !_disposed && !(_isClosing?.Invoke() ?? false);

    /// <summary>Rejects queued phase updates after their original conversion and packing job has retired.</summary>
    /// <param name="job">The captured cancellation source identifying the admitted job, not its cancellation state.</param>
    /// <returns>True while the same job owns this live pane's presentation.</returns>
    private bool IsCurrentJob(CancellationTokenSource job) =>
        CanUpdateWindow && ReferenceEquals(_cts, job);

    /// <summary>Preserves the local phase caption and forwards status through the configured window.</summary>
    /// <param name="text">The original conversion or packing phase message.</param>
    /// <param name="services">The admitted job's captured services, or this pane's services for idle status.</param>
    private void SetPhaseStatus(string text, IWindowWorkflowServices? services = null)
    {
        if (!CanUpdateWindow) { return; }
        PhaseStatusTextBlock.Text = text;
        (services ?? _windowServices)?.SetStatus(text);
    }

    /// <summary>Retires this tab's presentation without disposing borrowed services or canceling admitted work.</summary>
    public void Dispose()
    {
        ToolOptionsPanel.Dispose();
        if (_disposed) { return; }
        _disposed = true;
        _cts?.Dispose();
        _logDrainTimer.Stop();
    }

    private async void BrowseDmpButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".dmp");
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            DmpPathTextBox.Text = file.Path;
        }
    }

    private async void BrowsePcDataButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            PcDataDirTextBox.Text = folder.Path;
        }
    }

    private async void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add("Plugin file", new List<string> { ".esm" });

        var defaultName = "DmpToEsmOutput";
        if (!string.IsNullOrEmpty(DmpPathTextBox.Text))
        {
            defaultName = Path.GetFileNameWithoutExtension(DmpPathTextBox.Text);
        }

        picker.SuggestedFileName = defaultName;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            OutputEsmTextBox.Text = file.Path;
        }
    }

    private void PackAssetsCheckBox_Toggled(object sender, RoutedEventArgs e)
    {
        // The folder list and output BSA path are always visible — the checkbox now
        // only controls whether the packer runs on Convert. Still suggest a default
        // BSA path the first time the user enables packing if one isn't set.
        if (OutputBsaTextBox is null || OutputEsmTextBox is null)
        {
            return; // Fires once during InitializeComponent before sibling controls exist.
        }

        if (PackAssetsCheckBox.IsChecked == true &&
            string.IsNullOrEmpty(OutputBsaTextBox.Text) &&
            !string.IsNullOrEmpty(OutputEsmTextBox.Text))
        {
            OutputBsaTextBox.Text = Path.ChangeExtension(OutputEsmTextBox.Text, ".bsa");
        }
    }

    private async void AddSecondaryFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder is null)
        {
            return;
        }

        var path = folder.Path;
        if (_secondaries.Any(entry =>
                string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            return; // Already in the list.
        }

        // Sniff the folder synchronously off the UI thread — Xbox360FolderDetector reads
        // at most one 4-byte ESM head + one BSA header, so it's cheap, but Directory.
        // EnumerateFiles on a network share could stall the UI just enough to notice.
        var isXbox360 = await Task.Run(() => Xbox360FolderDetector.DetectIsXbox360Format(path));

        _secondaries.Add(new SecondaryFolderEntry
        {
            Path = path,
            IsXbox360Format = isXbox360
        });
    }

    private async void AddDialogueCsvButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".csv");
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        // Multi-select so the user can add several CSV exports in one picker session,
        // mirroring how the CLI's --dialogue-audio-csv option accepts repeated values.
        var files = await picker.PickMultipleFilesAsync();
        if (files == null)
        {
            return;
        }

        foreach (var file in files)
        {
            var path = file.Path;
            if (_dialogueCsvs.Any(entry =>
                    string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue; // Already in the list.
            }

            _dialogueCsvs.Add(new DialogueCsvEntry { Path = path });
        }
    }

    private async void BrowseOutputBsaButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add("BSA archive", new List<string> { ".bsa" });

        var defaultName = "PrototypeAssets";
        if (!string.IsNullOrEmpty(OutputEsmTextBox.Text))
        {
            defaultName = Path.GetFileNameWithoutExtension(OutputEsmTextBox.Text);
        }

        picker.SuggestedFileName = defaultName;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            OutputBsaTextBox.Text = file.Path;
        }
    }

    /// <summary>
    ///     Snapshot the current secondary-folders ObservableCollection into the immutable
    ///     <see cref="SecondaryDataFolder" /> list that the engine consumes.
    /// </summary>
    private List<SecondaryDataFolder> SnapshotSecondaryFolders()
    {
        var result = new List<SecondaryDataFolder>(_secondaries.Count);
        foreach (var entry in _secondaries)
        {
            if (string.IsNullOrWhiteSpace(entry.Path))
            {
                continue;
            }

            result.Add(new SecondaryDataFolder
            {
                Path = entry.Path,
                IsXbox360Format = entry.IsXbox360Format
            });
        }

        return result;
    }

    /// <summary>
    ///     Snapshot the current dialogue-audio CSV paths into the plain string list that
    ///     <see cref="PluginBuildOptions.DialogueTextOverridesCsvPaths" /> and
    ///     <see cref="AssetPackingOptions.DialogueAudioCsvPaths" /> both consume.
    /// </summary>
    private List<string> SnapshotDialogueCsvs()
    {
        var result = new List<string>(_dialogueCsvs.Count);
        foreach (var entry in _dialogueCsvs)
        {
            if (string.IsNullOrWhiteSpace(entry.Path))
            {
                continue;
            }

            result.Add(entry.Path);
        }

        return result;
    }

    private void InputPathTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdatePcDataValidation();
        UpdateButtonStates();
    }

    private void UpdatePcDataValidation()
    {
        var dir = PcDataDirTextBox.Text;
        if (string.IsNullOrEmpty(dir))
        {
            _isPcDataValid = false;
            PcDataValidationText.Text = "";
            return;
        }

        var esmPath = Path.Combine(dir, "FalloutNV.esm");
        if (File.Exists(esmPath))
        {
            _isPcDataValid = true;
            PcDataValidationText.Text =
                $"FalloutNV.esm found ({new FileInfo(esmPath).Length / (1024.0 * 1024.0):F1} MB).";
        }
        else
        {
            _isPcDataValid = false;
            PcDataValidationText.Text = "FalloutNV.esm not found in this directory.";
        }
    }

    private void UpdateButtonStates()
    {
        if (!CanUpdateWindow) { return; }
        var hasDmp = !string.IsNullOrEmpty(DmpPathTextBox.Text) && File.Exists(DmpPathTextBox.Text);
        var hasOutput = !string.IsNullOrEmpty(OutputEsmTextBox.Text);
        var running = _cts is not null;

        ConvertButton.IsEnabled = hasDmp && hasOutput && _isPcDataValid && !running;
        CancelButton.IsEnabled = _cts is { IsCancellationRequested: false };
    }

    /// <summary>Runs conversion and optional packing under one indeterminate display scope.</summary>
    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _windowServices is not { } services || _cts is not null) { return; }
        var dmpPath = DmpPathTextBox.Text;
        var pcEsmPath = Path.Combine(PcDataDirTextBox.Text, "FalloutNV.esm");
        var outputPath = OutputEsmTextBox.Text;

        var pcEsmFileSize = new FileInfo(pcEsmPath).Length;

        // v22 asset-rename: when the user has configured secondary data folders for asset
        // packing, reuse them for the pre-encode rename pass so the output ESM carries
        // unified paths for assets that survived under different names. Baseline = the
        // PC Data folder containing FalloutNV.esm.
        var renameFolders = PackAssetsCheckBox.IsChecked == true
            ? SnapshotSecondaryFolders()
            : new List<SecondaryDataFolder>();
        var dialogueCsvPaths = SnapshotDialogueCsvs();
        var authorityLoad = CellWorldspaceAuthorityJson.Load(null);

        var options = new PluginBuildOptions
        {
            MasterFileName = "FalloutNV.esm",
            MasterFileSize = pcEsmFileSize,
            Author = string.IsNullOrEmpty(PluginAuthorTextBox.Text) ? null : PluginAuthorTextBox.Text,
            Description = string.IsNullOrEmpty(PluginDescriptionTextBox.Text) ? null : PluginDescriptionTextBox.Text,
            CompressRecords = CompressRecordsCheckBox.IsChecked == true,
            ValidateOutput = ValidateOutputCheckBox.IsChecked == true,
            VerboseDecisions = VerboseDecisionsCheckBox.IsChecked == true,
            RecoverGaps = RecoverGapsCheckBox.IsChecked == true,
            AssetRenameBaselineFolder = renameFolders.Count > 0 ? PcDataDirTextBox.Text : null,
            AssetRenameSecondaryFolders = renameFolders,
            AssetRenameOverrideVanilla = OverrideVanillaCheckBox.IsChecked == true,
            EnableRefrBaseEditorIdRemap = RefrEditorIdRemapCheckBox.IsChecked == true,
            ReplaceCellTemporariesOnOverride = ReplaceCellTemporariesCheckBox.IsChecked == true,
            CellWorldspaceAuthority = authorityLoad.CellToWorldspace,
            CellMetadataAuthority = authorityLoad.Cells,
            CellReferenceParentAuthority = authorityLoad.RefToCell,
            CellReferenceParentWindows = authorityLoad.RefWindows,
            CellWorldspaceAuthorityWorldspaceNames = authorityLoad.WorldspaceNames,
            DialogueTextOverridesCsvPaths = dialogueCsvPaths
        };

        // Set up a buffered channel for progress events.
        var channel = Channel.CreateUnbounded<ConversionEventEntry>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        _channel = channel;

        _allEvents.Clear();
        EventsListView.ItemsSource = null;
        UpdateLogFooter();
        ResultSummaryBorder.Visibility = Visibility.Collapsed;
        _lastResult = null;
        _lastAssetPackingResult = null;

        var jobCancellation = new CancellationTokenSource();
        _cts = jobCancellation;
        WindowProgressScope? windowProgress = null;
        UpdateButtonStates();
        ConversionProgressBar.Visibility = Visibility.Visible;
        _logDrainTimer.Start();

        var inputs = new DmpToEsmInputs
        {
            DmpPath = dmpPath,
            PcEsmPath = pcEsmPath,
            OutputEsmPath = outputPath,
            Options = options
        };
        var job = new DmpToEsmConversionJob(
            inputs,
            PackAssetsCheckBox.IsChecked == true,
            BuildAssetPackingOptions(outputPath));

        try
        {
            var scope = services.BeginProgressResource("Nav_DmpToEsmConverter.Content", indeterminate: true);
            windowProgress = scope;
            var sink = new ChannelProgressSink(channel.Writer, DispatcherQueue,
                phaseUpdate: phase =>
                {
                    if (!IsCurrentJob(jobCancellation)) { return; }
                    scope.SetLabel(phase);
                    SetPhaseStatus(phase, services);
                });
            var service = new DmpToEsmConversionJobService();
            var result = await service.RunAsync(job, sink, jobCancellation.Token);
            if (!IsCurrentJob(jobCancellation)) { return; }
            _lastResult = result.ConversionResult;
            _lastAssetPackingResult = result.AssetPackingResult;
            SetResultStatus(result, services);
        }
        catch (OperationCanceledException)
        {
            if (IsCurrentJob(jobCancellation)) { SetPhaseStatus("Canceled.", services); }
        }
        catch (Exception ex)
        {
            if (IsCurrentJob(jobCancellation)) { SetPhaseStatus($"Failed: {ex.Message}", services); }
        }
        finally
        {
            channel.Writer.Complete();
            // Drain any remaining events synchronously after the engine finishes.
            if (IsCurrentJob(jobCancellation)) { DrainChannel(); }
            // A XAML timer: once the window is closing its ticks are already ignored, and it is not touched again.
            if (CanUpdateWindow) { _logDrainTimer.Stop(); }
            if (ReferenceEquals(_cts, jobCancellation)) { _cts = null; }
            try
            {
                windowProgress?.Dispose();
            }
            catch (Exception ex)
            {
                // Isolate display retirement only; conversion and packing failures retain their original handlers.
                try { services.ReportFailure("DmpToEsm.Progress", ex); }
                catch (Exception diagnosticFailure) { System.Diagnostics.Debug.WriteLine(diagnosticFailure); }
            }
            finally
            {
                jobCancellation.Dispose();
                if (CanUpdateWindow)
                {
                    ConversionProgressBar.Visibility = Visibility.Collapsed;
                    UpdateButtonStates();
                    UpdateResultSummary();
                }
            }
        }
    }

    /// <summary>Publishes the actual whole-job outcome after conversion and optional asset packing finish.</summary>
    /// <param name="result">The retained conversion and optional packing results from this job.</param>
    /// <param name="services">The same window services captured when the job was admitted.</param>
    private void SetResultStatus(DmpToEsmConversionJobResult result,
        IWindowWorkflowServices services)
    {
        if (!result.ConversionResult.Success)
        {
            SetPhaseStatus(result.ConversionResult.IsCanceled ? "Canceled." : $"Failed: {result.ConversionResult.ErrorMessage}", services);
            return;
        }
        if (result.AssetPackingResult is { Success: false } packing)
        {
            SetPhaseStatus(packing.IsCanceled ? "Canceled." : $"Failed: {packing.ErrorMessage}", services);
            return;
        }
        SetPhaseStatus("Complete.", services);
    }

    /// <summary>Requests cancellation through the existing job token while retaining its progress scope.</summary>
    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _cts is not { } job) { return; }
        CancelButton.IsEnabled = false;
        SetPhaseStatus("Canceling...");
        job.Cancel();
    }

    private void ConvertAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ConvertButton.IsEnabled)
        {
            ConvertButton_Click(this, new RoutedEventArgs());
            args.Handled = true;
        }
    }

    private void CancelAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (CancelButton.IsEnabled)
        {
            CancelButton_Click(this, new RoutedEventArgs());
            args.Handled = true;
        }
    }

    private void FilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _filter = FilterComboBox.SelectedIndex switch
        {
            1 => SeverityFilter.DecisionsAndAbove,
            2 => SeverityFilter.WarningsAndAbove,
            3 => SeverityFilter.ErrorsOnly,
            _ => SeverityFilter.All
        };
        RefreshFilteredView();
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        var filtered = ApplyFilter(_allEvents);
        var text = string.Join(Environment.NewLine,
            filtered.Select(en =>
                $"{en.TimeDisplay} {en.SeverityLabel,-4} [{en.Phase,-20}] {en.FormTypeDisplay,-6} {en.FormIdDisplay,-10} {en.Message}"));
        var dataPackage = new Windows.ApplicationModel.DataTransfer.DataPackage();
        dataPackage.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
    }

    private void ClearLogButton_Click(object sender, RoutedEventArgs e)
    {
        _allEvents.Clear();
        EventsListView.ItemsSource = null;
        UpdateLogFooter();
    }

    private void LogDrainTimer_Tick(object? sender, object e)
    {
        DrainChannel();
    }

    private void DrainChannel()
    {
        if (!CanUpdateWindow || _channel is null)
        {
            return;
        }

        var changed = false;
        var maxThisTick = LogMaxBatchSize;
        while (maxThisTick-- > 0 && _channel.Reader.TryRead(out var entry))
        {
            _allEvents.Add(entry);
            changed = true;
        }

        if (changed)
        {
            RefreshFilteredView();
            UpdateLogFooter();
        }
    }

    private void RefreshFilteredView()
    {
        // SelectionChanged can fire while XAML is still constructing later controls.
        if (EventsListView is null)
        {
            return;
        }

        var filtered = ApplyFilter(_allEvents);
        EventsListView.ItemsSource = filtered;
    }

    private List<ConversionEventEntry> ApplyFilter(IReadOnlyList<ConversionEventEntry> events)
    {
        return _filter switch
        {
            SeverityFilter.DecisionsAndAbove =>
                events.Where(en => en.Severity >= ConversionEventSeverity.Decision).ToList(),
            SeverityFilter.WarningsAndAbove =>
                events.Where(en => en.Severity >= ConversionEventSeverity.Warning).ToList(),
            SeverityFilter.ErrorsOnly =>
                events.Where(en => en.Severity == ConversionEventSeverity.Error).ToList(),
            _ => events.ToList()
        };
    }

    private void UpdateLogFooter()
    {
        var total = _allEvents.Count;
        var errors = _allEvents.Count(en => en.Severity == ConversionEventSeverity.Error);
        var warnings = _allEvents.Count(en => en.Severity == ConversionEventSeverity.Warning);
        LogFooterTextBlock.Text =
            $"{total:N0} event(s) — {errors} error(s), {warnings} warning(s)";
    }

    private void UpdateResultSummary()
    {
        if (_lastResult == null)
        {
            return;
        }

        var s = _lastResult.Stats;
        var outcome = "Conversion succeeded.";
        if (_lastResult.IsCanceled)
        {
            outcome = "Conversion canceled.";
        }
        else if (!_lastResult.Success)
        {
            outcome = $"Conversion failed: {_lastResult.ErrorMessage}";
        }
        var summary =
            $"{outcome} " +
            $"\nRecords considered: {s.RecordsConsidered:N0}; emitted: {s.RecordsEmitted:N0}; skipped: {s.RecordsSkipped:N0}; failed: {s.RecordsFailed:N0}." +
            $"\nElapsed: {s.Elapsed.TotalSeconds:F2}s. Output bytes: {s.OutputBytes:N0}.";

        if (!string.IsNullOrEmpty(_lastResult.ValidationReport))
        {
            summary += "\n\nValidation:\n" + _lastResult.ValidationReport;
        }

        if (_lastAssetPackingResult is not null)
        {
            var ps = _lastAssetPackingResult.Stats;
            if (_lastAssetPackingResult.Success)
            {
                summary +=
                    $"\n\nAsset packing: " +
                    $"already-in-baseline={ps.AlreadyInBaseline:N0}, " +
                    $"resolved-exact={ps.ResolvedExact:N0}, " +
                    $"resolved-fuzzy={ps.ResolvedFuzzy:N0}, " +
                    $"converted-360={ps.Converted360:N0}, " +
                    $"missing={ps.Missing:N0}." +
                    $"\nPacked {ps.PackedAssetCount:N0} asset(s) into " +
                    (_lastAssetPackingResult.OutputPaths.Count == 0
                        ? "(no BSA written — nothing to pack)"
                        : string.Join(", ", _lastAssetPackingResult.OutputPaths));
            }
            else if (_lastAssetPackingResult.IsCanceled)
            {
                summary += "\n\nAsset packing canceled.";
            }
            else
            {
                summary += $"\n\nAsset packing failed: {_lastAssetPackingResult.ErrorMessage}";
            }
        }

        ResultSummaryTextBlock.Text = summary;
        ResultSummaryBorder.Visibility = Visibility.Visible;
    }

    private AssetPackingOptions? BuildAssetPackingOptions(string outputEsmPath)
    {
        var secondaries = SnapshotSecondaryFolders();
        return new AssetPackingOptions
        {
            ConvertedEsmPath = outputEsmPath,
            DmpPath = string.IsNullOrEmpty(DmpPathTextBox.Text) ? null : DmpPathTextBox.Text,
            BaselineDataFolder = PcDataDirTextBox.Text,
            SecondaryDataFolders = secondaries,
            OutputBsaPath = OutputBsaTextBox.Text,
            VerbosePerAsset = VerboseDecisionsCheckBox.IsChecked == true,
            WriteAuditFile = WriteMissingListCheckBox.IsChecked == true,
            IncludeUnboundDialogueAudio = IncludeUnboundAudioCheckBox.IsChecked == true,
            OverrideVanillaBaseline = OverrideVanillaCheckBox.IsChecked == true,
            DialogueAudioCsvPaths = SnapshotDialogueCsvs()
        };
    }

    private enum SeverityFilter
    {
        All,
        DecisionsAndAbove,
        WarningsAndAbove,
        ErrorsOnly
    }

    /// <summary>
    ///     Bridge between the engine's <see cref="IConversionProgressSink" /> contract and the
    ///     UI's buffered channel. Events flow from the engine thread into the channel without
    ///     touching the UI dispatcher; the UI drains them on a timer tick.
    /// </summary>
    private sealed class ChannelProgressSink : IConversionProgressSink
    {
        private readonly DispatcherQueue _dispatcher;
        private readonly Action<string> _phaseUpdate;
        private readonly ChannelWriter<ConversionEventEntry> _writer;

        public ChannelProgressSink(ChannelWriter<ConversionEventEntry> writer,
            DispatcherQueue dispatcher,
            Action<string> phaseUpdate)
        {
            _writer = writer;
            _dispatcher = dispatcher;
            _phaseUpdate = phaseUpdate;
        }

        public void OnPhaseStart(string phase, int? totalItems)
        {
            _dispatcher.TryEnqueue(() => _phaseUpdate(phase));
        }

        public void OnEvent(ConversionProgressEvent evt)
        {
            _writer.TryWrite(ConversionEventEntry.FromDomain(evt));
        }

        public void OnPhaseEnd(string phase, ConversionPipelineStats partialStats)
        {
            // Phase-end events are reflected in the running stats; no need for UI state.
        }

        public void OnComplete(ConversionPipelineStats stats)
        {
            // The pipeline calls this on success, cancellation and failure. The owning job
            // publishes its terminal status only after conversion and optional packing retire.
        }
    }
}
