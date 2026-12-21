using Windows.Storage.Pickers;
using BethesdaMultitool.CLI;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Tab for batch converting Xbox 360 NIF files to PC format.
/// </summary>
public sealed partial class NifConverterTab : NifFileConverterBase
{
    private readonly NifConverterViewModel _nifViewer = new();
    private bool _dependencyCheckDone;
    private GridLength _batchOptionsWidth = new(280);

    // NIF Viewer state
    private NifBrowserService? _nifBrowserService;
    private CancellationTokenSource? _nifViewerAnimationLoadCts;
    private int _nifViewerAnimationLoadGeneration;
    private bool _nifViewerAnimationLoadInProgress;
    private IReadOnlyList<NifViewerAnimationCatalogItem> _nifViewerAnimationItems = [];
    private Task? _nifViewerAnimationLoadTask;
    private bool _nifViewerDisposed;
    private CancellationTokenSource? _nifViewerLoadCts;
    private int _nifViewerLoadGeneration;
    private Task? _nifViewerLoadTask;
    private TaskCompletionSource<BethesdaSceneViewerRenderState>? _nifViewerNativeOutcome;
    private int _nifViewerNativeOutcomeGeneration;
    private BethesdaViewerScene? _nifViewerNativeOutcomeScene;
    private bool _nifViewerNativeReady;
    private BethesdaViewerScene? _nifViewerScene;
    private CancellationTokenSource? _nifViewerSourceLoadCts;
    private int _nifViewerSourceLoadingGeneration;
    private Task? _nifViewerWebViewInitializationTask;
    private bool _nifViewerWebViewInitialized;

    public NifConverterTab()
    {
        InitializeComponent();
        RuntimeLocalization.Set(NifViewerGeometryWarning, InfoBar.TitleProperty, "NifViewer_IncompleteModelTitle");
        ReorderTabsForModelWorkflow();
        SetupTextBoxContextMenus();
        NifSceneViewer.EmptySceneMessage = Strings.Get("Viewer_SelectNif");
        NifSceneViewer.RenderStateChanged += NifSceneViewer_RenderStateChanged;
        NifSceneViewer.AnimationBrowseRequested += NifSceneViewer_AnimationBrowseRequested;
        NifSceneViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
        Loaded += NifConverterTab_Loaded;
    }

    // Wire abstract properties to XAML-declared elements
    protected override ListView FilesListView => NifFilesListView;
    protected override ProgressBar ConversionProgressBar => NifConversionProgressBar;
    protected override Button ConvertButtonElement => NifConvertButton;
    protected override Button CancelButtonElement => NifCancelButton;
    protected override TextBox InputDirectoryTextBox => NifInputDirectoryTextBox;
    protected override TextBox OutputDirectoryTextBox => NifOutputDirectoryTextBox;
    protected override FontIcon FilePathSortIcon => NifFilePathSortIcon;
    protected override FontIcon SizeSortIcon => NifSizeSortIcon;
    protected override FontIcon FormatSortIcon => NifFormatSortIcon;
    protected override FontIcon StatusSortIcon => NifStatusSortIcon;

    private void ReorderTabsForModelWorkflow()
    {
        NifTabView.TabItems.Clear();
        NifTabView.TabItems.Add(NifViewerTab);
        NifTabView.TabItems.Add(NifBatchConvertTab);
        NifTabView.SelectedItem = NifViewerTab;
    }

    /// <summary>Refreshes compatibility-viewer labels without changing its model, camera, animation, or native host.</summary>
    internal void RefreshLocalization()
    {
        NifSceneViewer.EmptySceneMessage = Strings.Get("Viewer_SelectNif");
        _ = CompatibilityViewerLocalization.RefreshAsync(NifModelViewer, "Viewer_SelectNif");
    }

    private async void NifConverterTab_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= NifConverterTab_Loaded;

        if (!_dependencyCheckDone)
        {
            _dependencyCheckDone = true;
            await CheckDependenciesAsync();
        }
    }

    private async Task CheckDependenciesAsync()
    {
        await Task.Delay(100);
        var result = DependencyChecker.CheckNifConverterDependencies();
        if (!result.AllAvailable) await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);
    }

    #region Browse & Scan

    private async void BrowseInputButton_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder == null) return;

        InputDirectoryTextBox.Text = folder;
        OutputDirectoryTextBox.Text = Path.Combine(folder, "converted_pc");
    }

    /// <summary>Starts a replacement batch scan or invalidates its older publication when the input is cleared.</summary>
    /// <param name="sender">The batch input field.</param>
    /// <param name="e">The native text-change notification.</param>
    private async void InputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ScanOwnerDisposed) return;
        var path = InputDirectoryTextBox.Text;
        if (Directory.Exists(path))
        {
            OutputDirectoryTextBox.Text = Path.Combine(path, "converted_pc");
            try
            {
                await ScanForNifFilesAsync(path);
            }
            catch (Exception error) when (!CanUpdateWindow)
            {
                // Rethrown from this async void handler, a scan failure that outlived its window would end the process
                // with a stowed exception; no surface is left to show it.
                Logger.Instance.Warn("NIF directory scan of {0} ended after its window closed: {1}", path, error);
            }
        }
        else
        {
            ClearFileList();
        }
    }

    private void OutputDirectoryTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateButtonStates();
    }

    private async void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder != null)
        {
            OutputDirectoryTextBox.Text = folder;
            UpdateButtonStates();
        }
    }

    /// <summary>Uses the shared latest-only owner to prepare one bounded batch scan and publish its current rows.</summary>
    /// <param name="directory">The captured recursive input directory.</param>
    /// <returns>Completion after this request's preparation, conditional publication and token retirement.</returns>
    /// <remarks>
    /// This batch owner is independent of the NIF viewer's source, model and animation generations.
    /// Current directory I/O and access failures show their original message without installing rows;
    /// unexpected failures propagate. Once the owning window starts closing, nothing is presented, as after retirement.
    /// </remarks>
    private async Task ScanForNifFilesAsync(string directory)
    {
        if (!CanUpdateWindow) return;
        ClearFileList();
        StatusTextBlock.Text = "Scanning for NIF files...";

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

        await ScanJob.RunOnContextAsync<NifFileEntry[]?>(
            async token =>
            {
                var preparing = true;
                try
                {
                    return await ScanAndCreateNifEntriesAsync(
                        directory,
                        () => preparing && !token.IsCancellationRequested && CanUpdateWindow,
                        token);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (!token.IsCancellationRequested && CanUpdateWindow)
                    {
                        Logger.Instance.Warn("NIF directory scan failed for {0}: {1}", directory, error);
                        StatusTextBlock.Text = SourcePathDisplay.Shorten(error.Message, directory);
                    }

                    return null;
                }
                finally
                {
                    preparing = false;
                    if (!token.IsCancellationRequested && CanUpdateWindow && ConversionCts is null)
                    {
                        ConversionProgressBar.Visibility = Visibility.Collapsed;
                        ConversionProgressBar.IsIndeterminate = false;
                    }
                }
            },
            entries =>
            {
                if (entries is null || !CanUpdateWindow) return;
                OnScanComplete(entries);
                StatusTextBlock.Text =
                    $"Found {Files.Count} NIF files. {Files.Count(f => f.FormatDescription == "Xbox 360 (BE)")} require conversion.";
            },
            CancellationToken.None);
    }

    /// <summary>Delegates header interpretation to the existing NIF scanner and guards its queued presentation.</summary>
    /// <param name="directory">The captured recursive input directory.</param>
    /// <param name="canReport">Evaluated only on the presentation thread to reject obsolete or completed progress.</param>
    /// <param name="cancellationToken">The shared scan request's replacement and retirement lifetime.</param>
    /// <returns>The original entries with unchanged header interpretation and default Xbox 360 checks.</returns>
    private async Task<NifFileEntry[]> ScanAndCreateNifEntriesAsync(string directory,
        Func<bool> canReport,
        CancellationToken cancellationToken)
    {
        var progress = new Progress<NifScanProgress>(p =>
        {
            if (!canReport()) return;
            if (p.Total > 0 && Math.Abs(ConversionProgressBar.Maximum - p.Total) > 0.1)
            {
                ConversionProgressBar.IsIndeterminate = false;
                ConversionProgressBar.Maximum = p.Total;
                ConversionProgressBar.Value = 0;
                StatusTextBlock.Text = $"Scanning {p.Total} NIF files...";
            }

            ConversionProgressBar.Value = p.Current;
        });

        return await NifConverterWorkflowService.ScanNifEntriesAsync(
            directory,
            progress,
            cancellationToken);
    }

    #endregion

    #region Selection

    private void SelectAllButton_Click(object sender, RoutedEventArgs e) => SelectAll();
    private void SelectNoneButton_Click(object sender, RoutedEventArgs e) => SelectNone();

    #endregion

    #region Conversion

    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedFiles = Files.Where(f => f.IsSelected).ToList();
        if (selectedFiles.Count == 0)
        {
            await ShowDialogAsync("No Files Selected", "Please select at least one NIF file to convert.");
            return;
        }

        var options = new NifConversionOptions(
            InputDirectoryTextBox.Text,
            OutputDirectoryTextBox.Text,
            PreserveStructureCheckBox.IsChecked == true,
            OverwriteExistingCheckBox.IsChecked == true);
        var verbose = VerboseOutputCheckBox.IsChecked == true;

        if (verbose) Core.Diagnostics.Logger.Instance.Level = Core.Diagnostics.LogLevel.Debug;

        ConversionCts = new CancellationTokenSource();
        UpdateButtonStates();

        ConversionProgressBar.Visibility = Visibility.Visible;
        ConversionProgressBar.IsIndeterminate = false;
        ConversionProgressBar.Maximum = selectedFiles.Count;
        ConversionProgressBar.Value = 0;

        try
        {
            var progress = new Progress<NifConversionProgress>(p =>
            {
                if (!CanUpdateWindow) return;
                StatusTextBlock.Text = $"Converting {p.Current}/{p.Total}: {p.RelativePath}";
                ConversionProgressBar.Value = p.Current;
            });
            var summary = await NifConverterWorkflowService.ConvertFilesAsync(
                selectedFiles,
                options,
                progress,
                ConversionCts.Token);

            StatusTextBlock.Text =
                $"Conversion complete. Converted: {summary.Converted}, Skipped: {summary.Skipped}, Failed: {summary.Failed}";
        }
        catch (OperationCanceledException)
        {
            StatusTextBlock.Text = "Conversion canceled.";
        }
        finally
        {
            ConversionCts.Dispose();
            ConversionCts = null;
            if (CanUpdateWindow)
            {
                ConversionProgressBar.Visibility = Visibility.Collapsed;
                UpdateButtonStates();
            }
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        ConversionCts?.Cancel();
        StatusTextBlock.Text = "Canceling...";
    }

    #endregion

    #region Sorting

    private void SortByFilePath_Click(object sender, RoutedEventArgs e) => ApplySort(ConvertibleSortColumn.FilePath);
    private void SortBySize_Click(object sender, RoutedEventArgs e) => ApplySort(ConvertibleSortColumn.Size);
    private void SortByFormat_Click(object sender, RoutedEventArgs e) => ApplySort(ConvertibleSortColumn.Format);
    private void SortByStatus_Click(object sender, RoutedEventArgs e) => ApplySort(ConvertibleSortColumn.Status);

    #endregion

    #region NIF Viewer

    /// <summary>Opens the discovered animation list for the current model.</summary>
    private void NifSceneViewer_AnimationBrowseRequested(object? sender, EventArgs e)
    {
        if (_nifViewerDisposed) return;
        NifViewerDetailsTabs.SelectedItem = NifViewerAnimationTab;
        NifViewerAnimationSearch.Focus(FocusState.Programmatic);
    }

    private void NifTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var viewerSelected = ReferenceEquals(NifTabView.SelectedItem, NifViewerTab);
        var batchSelected = ReferenceEquals(NifTabView.SelectedItem, NifBatchConvertTab);
        var optionsVisible = ToolOptionsPanel.Visibility == Visibility.Visible;
        if (optionsVisible != batchSelected)
        {
            // Retain the user's resized options width while Viewer uses the whole row.
            if (optionsVisible) _batchOptionsWidth = ToolOptionsColumn.Width;
            ToolOptionsPanel.Visibility = batchSelected ? Visibility.Visible : Visibility.Collapsed;
            ToolOptionsColumn.MinWidth = batchSelected ? 220 : 0;
            ToolOptionsColumn.Width = batchSelected ? _batchOptionsWidth : new GridLength(0);
            ToolOptionsSplitterColumn.Width = new GridLength(batchSelected ? 8 : 0);
            ToolOptionsSplitter.Visibility = batchSelected ? Visibility.Visible : Visibility.Collapsed;
        }

        NifSceneViewer.SetPresentationActive(viewerSelected);
        if (!viewerSelected) return;

        NifSceneViewer.InvalidateViewport();
        // Do not start Chromium merely because the tab is visible. The first selected scene is
        // offered to D3D12 directly; WebView is initialized only if that native attempt cannot
        // reach Ready.
    }

    private async Task InitializeNifViewerWebViewAsync()
    {
        if (_nifViewerNativeReady || _nifViewerWebViewInitialized)
        {
            return;
        }

        if (_nifViewerWebViewInitializationTask is { } pending)
        {
            await pending;
            return;
        }

        var initialization = InitializeNifViewerWebViewCoreAsync();
        _nifViewerWebViewInitializationTask = initialization;
        try
        {
            await initialization;
        }
        finally
        {
            if (ReferenceEquals(_nifViewerWebViewInitializationTask, initialization))
            {
                _nifViewerWebViewInitializationTask = null;
            }
        }
    }

    private async Task InitializeNifViewerWebViewCoreAsync()
    {
        try
        {
            await NifModelViewer.EnsureCoreWebView2Async();

            // EnsureCoreWebView2Async cannot be cancelled. Native rendering may become Ready, or
            // this tab may be disposed, while Chromium is starting. Mark the initialized host as
            // owned before doing any more work so the Ready/dispose path can close it, then honor
            // either terminal state here instead of resurrecting a visible fallback.
            _nifViewerWebViewInitialized = true;
            if (_nifViewerNativeReady || _nifViewerDisposed)
            {
                CloseNifViewerCompatibilityHost();
                return;
            }

            var assetsDir = Path.Combine(AppContext.BaseDirectory, "App", "Assets");
            NifModelViewer.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "nif-viewer-assets",
                assetsDir,
                CoreWebView2HostResourceAccessKind.Allow);

            NifModelViewer.CoreWebView2.Navigate(
#pragma warning disable S1075
                "https://nif-viewer-assets/npc-viewer.html"
#pragma warning restore S1075
            );

            if (_nifViewerNativeReady || _nifViewerDisposed)
            {
                CloseNifViewerCompatibilityHost();
                return;
            }

            // Set initial status after page loads. The WebView2 page renders its own
            // localized empty-selection message via setStatus. Visibility remains owned by
            // the exact faulted-scene path; successful Chromium startup alone must not place a
            // transparent WebView over the native renderer.
            NifModelViewer.CoreWebView2.NavigationCompleted += async (_, _) =>
            {
                try
                {
                    await CompatibilityViewerLocalization.RefreshAsync(NifModelViewer, "Viewer_SelectNif");
                    await NifModelViewer.ExecuteScriptAsync("setLocalizedStatus('Viewer_SelectNif')");
                }
                catch
                {
                    // The exact faulted-scene load owns fallback presentation and will surface a
                    // XAML status if the compatibility page cannot execute scripts.
                }
            };
        }
        catch (Exception ex)
        {
            if (_nifViewerDisposed) return;

            CloseNifViewerCompatibilityHost();
            ShowNifViewerPlaceholder($"WebView2 init failed: {ex.Message}");
        }
    }

    private async void NifViewerBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder != null)
        {
            await LoadNifSourceAsync(folder, isArchive: false);
        }
    }

    private async void NifViewerBrowseArchive_Click(object sender, RoutedEventArgs e)
    {
        var filePicker = new FileOpenPicker();
        filePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        filePicker.FileTypeFilter.Add(".bsa");
        filePicker.FileTypeFilter.Add(".ba2");
        InitializeWithWindow.Initialize(filePicker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await filePicker.PickSingleFileAsync();
        if (file != null)
        {
            await LoadNifSourceAsync(file.Path, isArchive: true);
        }
    }

    private async void NifViewerBrowseTextureArchive_Click(object sender, RoutedEventArgs e)
    {
        var filePicker = new FileOpenPicker();
        filePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        filePicker.FileTypeFilter.Add(".bsa");
        filePicker.FileTypeFilter.Add(".ba2");
        InitializeWithWindow.Initialize(filePicker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await filePicker.PickSingleFileAsync();
        if (file == null) return;

        NifViewerTextureOverrideTextBox.Text = file.Path;
        if (!string.IsNullOrEmpty(_nifViewer.CurrentPath))
        {
            await LoadNifSourceAsync(_nifViewer.CurrentPath, _nifViewer.IsArchive);
        }
    }

    private async Task LoadNifSourceAsync(string path, bool isArchive)
    {
        var sourceGeneration = unchecked(++_nifViewerLoadGeneration);
        var previousSourceCancellation = _nifViewerSourceLoadCts;
        var sourceLoadCts = new CancellationTokenSource();
        _nifViewerSourceLoadCts = sourceLoadCts;
        var cancellationToken = sourceLoadCts.Token;
        _nifViewerSourceLoadingGeneration = sourceGeneration;
        _nifViewerScene = null;
        _nifViewer.ClearSource();
        NifSceneViewer.ClearScene();
        SetNifViewerGeometryWarning(null);
        NifViewerPathTextBox.Text = path;
        PopulateNifTree([]);
        NifViewerSearchBox.Text = string.Empty;
        NifViewerFileCount.Text = string.Empty;
        NifViewerTextureSourcesText.Text = "Texture sources: resolving...";
        SetNifViewerAnimationCatalog(
            null,
            "Select a NIF file to discover sibling animations");
        ToolTipService.SetToolTip(NifViewerTextureSourcesText, null);
        NifViewerExportGlbButton.IsEnabled = false;
        NifViewerRenderPngButton.IsEnabled = false;
        NifViewerCaptureNativePngButton.IsEnabled = false;
        SetNifViewerSourceLoadingState(
            isLoading: true,
            isArchive
                ? "Opening archive and related asset indexes..."
                : "Opening folder and related asset indexes...");

        try
        {
            // The prologue above must stay synchronous: it is the last point at which this call
            // owns the UI state without a replacement or a disposal being able to interleave. The
            // superseded load's token is still transitioned before any yield (CancelAsync only
            // defers running its callbacks), and it is cancelled BEFORE this call's own token
            // check so a call that is itself superseded while the callbacks drain cannot exit
            // early and leave an older load running.
            if (previousSourceCancellation is not null)
            {
                await previousSourceCancellation.CancelAsync();
            }

            // Visibility/property changes do not paint until control returns to the dispatcher.
            // Yield one turn before any synchronous cancellation drain or service disposal work.
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();

            // Show source progress before draining a superseded model load so a large source begins
            // with immediate feedback rather than an apparently frozen file list.
            await CancelNifViewerAnimationLoadAndDrainAsync();
            await CancelNifViewerLoadAndDrainAsync();
            if (cancellationToken.IsCancellationRequested ||
                sourceGeneration != _nifViewerLoadGeneration ||
                _nifViewerDisposed)
            {
                return;
            }

            var previousService = _nifBrowserService;
            _nifBrowserService = null;
            previousService?.Dispose();

            if (_nifViewerWebViewInitialized && !_nifViewerNativeReady)
            {
                try
                {
                    await NifModelViewer.ExecuteScriptAsync("clearModel()");
                }
                catch
                {
                    // A navigation still in progress will receive the next selected model instead.
                }
            }

            var overrideText = NifViewerTextureOverrideTextBox.Text;
            var progress = new Progress<NifViewerSourceLoadProgress>(sourceProgress =>
                UpdateNifViewerSourceProgress(sourceGeneration, sourceProgress));
            var result = await NifConverterWorkflowService.LoadSourceAsync(
                path,
                isArchive,
                overrideText,
                progress,
                cancellationToken);
            if (cancellationToken.IsCancellationRequested ||
                sourceGeneration != _nifViewerLoadGeneration ||
                _nifViewerDisposed)
            {
                result.Service.Dispose();
                return;
            }

            _nifBrowserService = result.Service;
            var state = _nifViewer.ApplySource(path, isArchive, result);

            NifViewerTextureSourcesText.Text = string.IsNullOrEmpty(state.TexturePathsDisplay)
                ? "Texture sources: none detected"
                : $"Texture sources: {state.TexturePathsDisplay}";
            ToolTipService.SetToolTip(NifViewerTextureSourcesText, state.TexturePathsDisplay);

            PopulateNifTree(state.Items);
            NifViewerFileCount.Text = state.FileCountText;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A replacement source or tab disposal owns subsequent UI state.
        }
        catch (Exception ex)
        {
            if (!_nifViewerDisposed && sourceGeneration == _nifViewerLoadGeneration)
            {
                NifViewerTextureSourcesText.Text = "Texture sources: unavailable";
                SetNifViewerAnimationCatalog(null, "Animation discovery unavailable.");
                NifViewerFileCount.Text = $"Error: {ShownMessage(ex.Message, path)}";
            }
        }
        finally
        {
            if (ReferenceEquals(_nifViewerSourceLoadCts, sourceLoadCts))
            {
                _nifViewerSourceLoadCts = null;
            }

            sourceLoadCts.Dispose();

            // A superseded source owns the panel and controls. Never let an older completion hide it.
            if (!_nifViewerDisposed && _nifViewerSourceLoadingGeneration == sourceGeneration)
            {
                _nifViewerSourceLoadingGeneration = 0;
                SetNifViewerSourceLoadingState(isLoading: false, status: null);
            }
        }
    }

    private void UpdateNifViewerSourceProgress(
        int sourceGeneration,
        NifViewerSourceLoadProgress progress)
    {
        // Progress<T> posts asynchronously to the UI dispatcher. This second gate also rejects
        // callbacks that were queued just before the operation's finally block completed.
        if (_nifViewerSourceLoadingGeneration != sourceGeneration ||
            _nifViewerLoadGeneration != sourceGeneration)
        {
            return;
        }

        switch (progress.Phase)
        {
            case NifViewerSourceLoadPhase.OpeningArchiveIndexes:
                SetNifViewerSourceProgressIndeterminate("Opening archive and related asset indexes...");
                break;
            case NifViewerSourceLoadPhase.OpeningDirectory:
                SetNifViewerSourceProgressIndeterminate("Opening folder and related asset indexes...");
                break;
            case NifViewerSourceLoadPhase.ScanningArchiveEntries:
            {
                var total = Math.Max(0, progress.TotalEntries ?? 0);
                NifViewerSourceProgressBar.IsIndeterminate = false;
                NifViewerSourceProgressBar.Maximum = Math.Max(1, total);
                NifViewerSourceProgressBar.Value = total == 0
                    ? 1
                    : Math.Clamp(progress.CurrentEntry, 0, total);
                NifViewerSourceProgressText.Text =
                    $"Scanning archive entries: {progress.CurrentEntry:N0} of {total:N0}; " +
                    $"{progress.NifFilesFound:N0} NIF files found.";
                break;
            }
            case NifViewerSourceLoadPhase.ScanningDirectory:
                SetNifViewerSourceProgressIndeterminate(
                    $"Scanning folder: {progress.NifFilesFound:N0} NIF files found...");
                break;
            case NifViewerSourceLoadPhase.BuildingTree:
                SetNifViewerSourceProgressIndeterminate(
                    $"Building mesh list for {progress.NifFilesFound:N0} NIF files...");
                break;
            case NifViewerSourceLoadPhase.DiscoveringRelatedArchives:
                SetNifViewerSourceProgressIndeterminate(
                    "Finishing related mesh, material, and texture discovery...");
                break;
        }
    }

    private void SetNifViewerSourceProgressIndeterminate(string status)
    {
        NifViewerSourceProgressBar.IsIndeterminate = true;
        NifViewerSourceProgressBar.Maximum = 1;
        NifViewerSourceProgressBar.Value = 0;
        NifViewerSourceProgressText.Text = status;
    }

    private void SetNifViewerSourceLoadingState(bool isLoading, string? status)
    {
        NifViewerSourceProgressPanel.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        if (isLoading && status is not null)
        {
            SetNifViewerSourceProgressIndeterminate(status);
        }
        else if (!isLoading)
        {
            NifViewerSourceProgressBar.IsIndeterminate = false;
            NifViewerSourceProgressBar.Value = 0;
        }

        NifViewerPathTextBox.IsEnabled = !isLoading;
        NifViewerSourceBrowseButton.IsEnabled = !isLoading;
        NifViewerTextureOverrideTextBox.IsEnabled = !isLoading;
        NifViewerTextureBrowseButton.IsEnabled = !isLoading;
        NifViewerSearchBox.IsEnabled = !isLoading;
        NifViewerTreeView.IsEnabled = !isLoading;
        NifViewerAnimationList.IsEnabled = !isLoading && !_nifViewerAnimationLoadInProgress;
        NifViewerAnimationSearch.IsEnabled = NifViewerAnimationList.IsEnabled;
        NifViewerLoadSelectedAnimationButton.IsEnabled =
            !isLoading &&
            !_nifViewerAnimationLoadInProgress &&
            NifViewerAnimationList.SelectedItem is NifViewerAnimationCatalogItem;
    }

    private void PopulateNifTree(List<NifTreeViewItem> items)
    {
        NifViewerTreeView.ItemsSource = items;
    }

    private void NifViewerSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_nifViewerSourceLoadingGeneration != 0) return;
        PopulateNifTree(_nifViewer.FilterTree(NifViewerSearchBox.Text));
    }

    private async void NifViewerTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (_nifViewerSourceLoadingGeneration != 0) return;
        if (args.InvokedItem is not NifTreeViewItem item || item.IsDirectory) return;

        var load = LoadNifIntoViewerAsync(item);
        _nifViewerLoadTask = load;
        await load;
    }

    private async Task LoadNifIntoViewerAsync(NifTreeViewItem item)
    {
        // Model cancellation must snapshot _nifViewerLoadTask before the first possible yield;
        // the invoking handler publishes this newly returned task immediately afterward.
        await CancelNifViewerLoadAndDrainAsync();
        await CancelNifViewerAnimationLoadAndDrainAsync();
        var service = _nifBrowserService;
        if (service == null) return;

        var loadCts = new CancellationTokenSource();
        _nifViewerLoadCts = loadCts;
        var cancellationToken = loadCts.Token;
        var generation = unchecked(++_nifViewerLoadGeneration);
        TaskCompletionSource<BethesdaSceneViewerRenderState>? nativeOutcome = null;

        // Each selection starts as a native attempt. A compatibility host retained from an
        // earlier fault stays hidden until this exact scene has also produced a native fault.
        ShowNifViewerNativeHost();
        _nifViewer.SelectNif(item);
        SetNifViewerGeometryWarning(null);
        SetNifViewerAnimationCatalog(null, "Discovering model-family animations...");
        NifModelLoadingRing.IsActive = true;
        NifModelLoadingRing.Visibility = Visibility.Visible;

        try
        {
            var result = await NifConverterWorkflowService.LoadModelAsync(
                service,
                item,
                includeCompatibilityGlb: false,
                cancellationToken: cancellationToken);
            if (cancellationToken.IsCancellationRequested ||
                generation != _nifViewerLoadGeneration ||
                !ReferenceEquals(service, _nifBrowserService) ||
                !string.Equals(_nifViewer.SelectedNifPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            SetNifViewerAnimationCatalog(result.Scene?.ModelFamilyAnimations);

            if (result.ErrorMessage != null)
            {
                _nifViewerScene = null;
                NifSceneViewer.ClearScene();
                // A failed or refused load (a skinned Oblivion Xbox 360 model) leaves nothing to export or render, as
                // the no-geometry branch below; an earlier model's buttons must not stay enabled for this one.
                NifViewerExportGlbButton.IsEnabled = false;
                NifViewerRenderPngButton.IsEnabled = false;
                NifViewerCaptureNativePngButton.IsEnabled = false;
                await SetNifViewerFallbackStatusAsync(result.ErrorMessage);
                return;
            }

            // Update info panel
            if (result.Info != null)
            {
                NifViewerInfoText.Text = NifConverterViewModel.FormatModelInfo(result.Info);
                // A Starfield plant drawn with its layers stands still: one more line says so (owner, November 13).
                if (result.Scene is { } infoScene &&
                    global::BethesdaMultitool.Core.Formats.Nif.Materials.StarfieldBlenderParameterMap.HasStillPlant(
                        infoScene.MeshParts.Select(static part => part.Submesh)))
                {
                    NifViewerInfoText.Text += "\n" + Strings.Get("Viewer_StarfieldNoWind");
                }

                NifViewerBlockTypesText.Text = NifConverterViewModel.FormatBlockTypes(result.Info);
            }

            SetNifViewerGeometryWarning(result.WarningMessage);

            if (result.Scene == null)
            {
                _nifViewerScene = null;
                NifSceneViewer.ClearScene();
                await SetNifViewerFallbackStatusAsync("No viewable geometry");
                NifViewerExportGlbButton.IsEnabled = false;
                NifViewerRenderPngButton.IsEnabled = false;
                NifViewerCaptureNativePngButton.IsEnabled = false;
                return;
            }

            if (!_nifViewerNativeReady)
            {
                nativeOutcome = new TaskCompletionSource<BethesdaSceneViewerRenderState>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _nifViewerNativeOutcome = nativeOutcome;
                _nifViewerNativeOutcomeScene = result.Scene;
                _nifViewerNativeOutcomeGeneration = generation;
            }

            _nifViewerScene = result.Scene;
            // Reassert the selected-tab state at publication time. TabView can rebuild its visual
            // subtree while an archive/folder scan is running, leaving the cached presentation flag
            // stale until the user toggles tabs even though the viewer is already visible.
            NifSceneViewer.SetPresentationActive(ReferenceEquals(NifTabView.SelectedItem, NifViewerTab));
            NifSceneViewer.SetScene(result.Scene);
            NifSceneViewer.FrameScene();
            NifSceneViewer.InvalidateViewport();

            // Yield the UI thread until this exact scene either survives its first Present or
            // faults. Starting Chromium here unconditionally would race ahead of CompositionTarget
            // and make every successful native load pay the WebView process/RAM cost.
            if (nativeOutcome is not null)
            {
                if (NifSceneViewer.RenderState == BethesdaSceneViewerRenderState.Faulted)
                {
                    nativeOutcome.TrySetResult(BethesdaSceneViewerRenderState.Faulted);
                }

                var nativeState = await nativeOutcome.Task.WaitAsync(cancellationToken);
                if (cancellationToken.IsCancellationRequested ||
                    generation != _nifViewerLoadGeneration ||
                    !ReferenceEquals(service, _nifBrowserService) ||
                    !ReferenceEquals(result.Scene, _nifViewerScene))
                {
                    return;
                }

                // Native is authoritative. Only an observed validation/setup/first-frame failure
                // initializes Chromium and serializes this exact already-built scene.
                if (nativeState == BethesdaSceneViewerRenderState.Faulted && !_nifViewerNativeReady)
                {
                    await InitializeNifViewerWebViewAsync();
                    if (cancellationToken.IsCancellationRequested ||
                        generation != _nifViewerLoadGeneration ||
                        !ReferenceEquals(service, _nifBrowserService) ||
                        !ReferenceEquals(result.Scene, _nifViewerScene))
                    {
                        return;
                    }

                    if (!_nifViewerNativeReady && _nifViewerWebViewInitialized)
                    {
                        ShowNifViewerCompatibilityHost();
                        try
                        {
                            await NifModelViewer.ExecuteScriptAsync("setLocalizedStatus('Viewer_LoadingCompatibility')");
                            var compatibilityGlb = await Task.Run(
                                () => service.ExportViewerSceneToGlb(result.Scene),
                                cancellationToken);
                            if (cancellationToken.IsCancellationRequested ||
                                generation != _nifViewerLoadGeneration ||
                                !ReferenceEquals(service, _nifBrowserService) ||
                                !ReferenceEquals(result.Scene, _nifViewerScene) ||
                                _nifViewerNativeReady)
                            {
                                return;
                            }

                            var base64 = Convert.ToBase64String(compatibilityGlb);
                            await NifModelViewer.ExecuteScriptAsync($"loadModel('{base64}')");
                        }
                        catch (Exception ex) when (_nifViewerNativeReady)
                        {
                            // Promotion closes the compatibility host. A racing script completion must not
                            // clear the already-valid native scene through the outer failure path.
                            Logger.Instance.Warn(
                                "NIF Viewer: compatibility load ended during native promotion: {0}",
                                ex.Message);
                        }
                    }
                }
            }

            NifViewerExportGlbButton.IsEnabled = true;
            NifViewerRenderPngButton.IsEnabled = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer source/selection owns the visible state.
        }
        catch (Exception ex)
        {
            if (generation == _nifViewerLoadGeneration && ReferenceEquals(service, _nifBrowserService))
            {
                SetNifViewerAnimationCatalog(null, "Animation discovery unavailable.");
                if (!_nifViewerNativeReady)
                {
                    _nifViewerScene = null;
                    NifSceneViewer.ClearScene();
                    await SetNifViewerFallbackStatusAsync(
                        $"Error: {ShownMessage(ex.Message, _nifViewer.CurrentPath)}");
                    NifViewerExportGlbButton.IsEnabled = false;
                    NifViewerRenderPngButton.IsEnabled = false;
                    NifViewerCaptureNativePngButton.IsEnabled = false;
                }
                else
                {
                    Logger.Instance.Warn("NIF Viewer: post-promotion UI update failed: {0}", ex.Message);
                }
            }
        }
        finally
        {
            if (ReferenceEquals(_nifViewerNativeOutcome, nativeOutcome))
            {
                _nifViewerNativeOutcome = null;
                _nifViewerNativeOutcomeScene = null;
            }

            if (ReferenceEquals(_nifViewerLoadCts, loadCts))
            {
                _nifViewerLoadCts = null;
                NifModelLoadingRing.IsActive = false;
                NifModelLoadingRing.Visibility = Visibility.Collapsed;
            }

            loadCts.Dispose();
        }
    }

    /// <summary>
    ///     A reader's message as Model Tools shows it: every local path in it named inside the opened folder or archive,
    ///     never by its drive path (<see cref="SourcePathDisplay" />; look 111's D6). A message that named one goes to
    ///     the log whole first.
    /// </summary>
    /// <param name="message">The message as the reader wrote it.</param>
    /// <param name="sourceRoot">The opened folder or archive, or null.</param>
    /// <returns>The message to show.</returns>
    private static string ShownMessage(string message, string? sourceRoot)
    {
        var shown = SourcePathDisplay.Shorten(message, sourceRoot);
        if (!string.Equals(shown, message, StringComparison.Ordinal))
        {
            Logger.Instance.Info("NIF Viewer: shown without its local paths: {0}", message);
        }

        return shown;
    }

    private async Task SetNifViewerFallbackStatusAsync(string message)
    {
        // Only a compatibility host already activated by an observed native fault may own this
        // status. Parse/no-geometry failures have no renderable scene and use the XAML placeholder.
        if (!_nifViewerNativeReady &&
            _nifViewerWebViewInitialized &&
            NifModelViewer.Visibility == Visibility.Visible)
        {
            try
            {
                await NifModelViewer.ExecuteScriptAsync($"setStatus('{EscapeJsString(message)}')");
                return;
            }
            catch when (!_nifViewerNativeReady)
            {
                // The compatibility page cannot present the message; the XAML owner takes over.
            }
            catch
            {
                // Native promotion closed the compatibility host while the script was in flight.
                return;
            }
        }

        ShowNifViewerPlaceholder(message);
    }

    private void ShowNifViewerNativeHost()
    {
        NifModelViewer.Visibility = Visibility.Collapsed;
        NifViewerPlaceholderText.Visibility = Visibility.Collapsed;
        NifSceneViewer.Visibility = Visibility.Visible;
    }

    private void ShowNifViewerCompatibilityHost()
    {
        NifSceneViewer.Visibility = Visibility.Collapsed;
        NifViewerPlaceholderText.Visibility = Visibility.Collapsed;
        NifModelViewer.Visibility = Visibility.Visible;
    }

    private void ShowNifViewerPlaceholder(string message)
    {
        NifSceneViewer.Visibility = Visibility.Collapsed;
        NifModelViewer.Visibility = Visibility.Collapsed;
        NifViewerPlaceholderText.Text = message;
        NifViewerPlaceholderText.Visibility = Visibility.Visible;
    }

    private async Task CancelNifViewerLoadAndDrainAsync()
    {
        // Snapshot the previous operation before the first await. The selection handler stores the
        // newly returned task as soon as CancelAsync yields; reading the field afterward would make
        // this operation await itself forever.
        var load = _nifViewerLoadTask;
        var cancellation = _nifViewerLoadCts;
        if (cancellation is not null && !cancellation.IsCancellationRequested)
        {
            await cancellation.CancelAsync();
        }

        if (load is null || load.IsCompleted) return;

        try
        {
            await load;
        }
        catch (OperationCanceledException)
        {
            // Expected when a newer source/selection supersedes the load.
        }
    }

    private void SetNifViewerAnimationCatalog(
        NifModelFamilyAnimationCatalog? catalog,
        string? status = null)
    {
        _nifViewerAnimationItems =
            NifConverterViewModel.BuildAnimationCatalogItems(catalog, _nifViewer.CurrentPath);
        NifViewerAnimationList.SelectedItem = null;
        NifViewerAnimationSearch.Text = string.Empty;
        FilterNifViewerAnimations();
        NifViewerAnimationSourcesText.Text = status ?? SourcePathDisplay.Shorten(
            NifConverterViewModel.FormatAnimationSources(catalog), _nifViewer.CurrentPath);
        NifViewerAnimationLoadStatusText.Text = status ?? (catalog switch
        {
            {
                    Status: NifModelFamilyAnimationResolutionStatus.Resolved,
                    Animations: { Count: > 0 }
                } =>
                "Select a KF, then load it into the native playback controls.",
            { Status: NifModelFamilyAnimationResolutionStatus.Resolved } =>
                "No KF candidates were found in this model family.",
            _ => "No loadable model-family animation catalog."
        });
        _nifViewerAnimationLoadInProgress = false;
        NifViewerAnimationLoadingRing.IsActive = false;
        NifViewerAnimationLoadingRing.Visibility = Visibility.Collapsed;
        NifViewerAnimationList.IsEnabled = true;
        NifViewerAnimationSearch.IsEnabled = true;
        NifViewerLoadSelectedAnimationButton.IsEnabled = false;
    }

    /// <summary>Filters the retained catalog without changing original indices or source identity.</summary>
    private void NifViewerAnimationSearch_TextChanged(object sender, TextChangedEventArgs args) =>
        FilterNifViewerAnimations();

    /// <summary>Keeps visible selections and clears a selection hidden by the current query.</summary>
    private void FilterNifViewerAnimations()
    {
        if (NifViewerAnimationList is null || NifViewerAnimationSearch is null) return;
        var selected = NifViewerAnimationList.SelectedItem as NifViewerAnimationCatalogItem;
        var query = NifViewerAnimationSearch.Text.Trim();
        var filtered = _nifViewerAnimationItems.Where(item =>
            item.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        NifViewerAnimationList.ItemsSource = filtered;
        NifViewerAnimationList.SelectedItem = selected is not null && filtered.Contains(selected) ? selected : null;
    }

    private void NifViewerAnimationList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        var selected = NifViewerAnimationList.SelectedItem as NifViewerAnimationCatalogItem;
        NifViewerLoadSelectedAnimationButton.IsEnabled =
            !_nifViewerAnimationLoadInProgress &&
            selected is not null &&
            _nifBrowserService is not null &&
            _nifViewerScene?.ModelFamilyAnimations is not null;
        if (selected is not null && !_nifViewerAnimationLoadInProgress)
        {
            NifViewerAnimationLoadStatusText.Text =
                $"{selected.RelativePath} — {selected.SizeDisplay}\n{selected.SourceDisplay}";
        }
    }

    private async void NifViewerLoadSelectedAnimation_Click(object sender, RoutedEventArgs e)
    {
        var load = LoadSelectedModelFamilyAnimationAsync();
        _nifViewerAnimationLoadTask = load;
        await load;
    }

    private async Task LoadSelectedModelFamilyAnimationAsync()
    {
        await CancelNifViewerAnimationLoadAndDrainAsync();
        var service = _nifBrowserService;
        var targetScene = _nifViewerScene;
        var selected = NifViewerAnimationList.SelectedItem as NifViewerAnimationCatalogItem;
        var catalog = targetScene?.ModelFamilyAnimations;
        if (_nifViewerDisposed ||
            service is null ||
            targetScene is null ||
            selected is null ||
            catalog is null ||
            selected.CatalogIndex < 0 ||
            selected.CatalogIndex >= catalog.Animations.Count)
        {
            return;
        }

        var asset = catalog.Animations[selected.CatalogIndex];
        if (!string.Equals(asset.VirtualPath, selected.VirtualPath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(asset.Source, selected.Source, StringComparison.OrdinalIgnoreCase) ||
            asset.Size != selected.Size)
        {
            NifViewerAnimationLoadStatusText.Text =
                "The selected catalog row is stale; reload the model before trying again.";
            return;
        }

        var loadCts = new CancellationTokenSource();
        _nifViewerAnimationLoadCts = loadCts;
        var cancellationToken = loadCts.Token;
        var animationGeneration = unchecked(++_nifViewerAnimationLoadGeneration);
        var modelGeneration = _nifViewerLoadGeneration;
        _nifViewerAnimationLoadInProgress = true;
        NifViewerAnimationList.IsEnabled = false;
        NifViewerAnimationSearch.IsEnabled = false;
        NifViewerLoadSelectedAnimationButton.IsEnabled = false;
        NifViewerAnimationLoadingRing.Visibility = Visibility.Visible;
        NifViewerAnimationLoadingRing.IsActive = true;
        NifViewerAnimationLoadStatusText.Text = $"Loading {asset.RelativePath}…";

        try
        {
            var binding = await NifConverterWorkflowService.LoadModelFamilyAnimationAsync(
                service,
                targetScene,
                asset,
                cancellationToken);
            if (!IsCurrentNifViewerAnimationLoad(
                    service,
                    targetScene,
                    modelGeneration,
                    animationGeneration,
                    cancellationToken))
            {
                return;
            }

            NifSceneViewer.ApplyKfBindingResult(targetScene, binding);
            NifViewerAnimationLoadStatusText.Text = binding.Summary;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer source, model, or KF selection owns the visible state.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and
                                       not StackOverflowException)
        {
            if (IsCurrentNifViewerAnimationLoad(
                    service,
                    targetScene,
                    modelGeneration,
                    animationGeneration,
                    cancellationToken))
            {
                NifViewerAnimationLoadStatusText.Text =
                    $"KF load failed: {SourcePathDisplay.Shorten(ex.Message, _nifViewer.CurrentPath)}";
                Logger.Instance.Warn("NIF Viewer catalog animation: {0}", ex.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(_nifViewerAnimationLoadCts, loadCts))
            {
                _nifViewerAnimationLoadCts = null;
            }

            if (!_nifViewerDisposed &&
                animationGeneration == _nifViewerAnimationLoadGeneration &&
                modelGeneration == _nifViewerLoadGeneration)
            {
                _nifViewerAnimationLoadInProgress = false;
                NifViewerAnimationLoadingRing.IsActive = false;
                NifViewerAnimationLoadingRing.Visibility = Visibility.Collapsed;
                NifViewerAnimationList.IsEnabled = true;
                NifViewerAnimationSearch.IsEnabled = true;
                NifViewerLoadSelectedAnimationButton.IsEnabled =
                    NifViewerAnimationList.SelectedItem is NifViewerAnimationCatalogItem;
            }

            loadCts.Dispose();
        }
    }

    private bool IsCurrentNifViewerAnimationLoad(
        NifBrowserService service,
        BethesdaViewerScene scene,
        int modelGeneration,
        int animationGeneration,
        CancellationToken cancellationToken)
    {
        return !_nifViewerDisposed &&
               !cancellationToken.IsCancellationRequested &&
               modelGeneration == _nifViewerLoadGeneration &&
               animationGeneration == _nifViewerAnimationLoadGeneration &&
               ReferenceEquals(service, _nifBrowserService) &&
               ReferenceEquals(scene, _nifViewerScene) &&
               ReferenceEquals(scene, NifSceneViewer.Scene);
    }

    private async Task CancelNifViewerAnimationLoadAndDrainAsync()
    {
        // Snapshot before the first await; the click handler publishes the newly returned task as
        // soon as CancelAsync yields, and reading the field later could make this operation await
        // itself.
        var load = _nifViewerAnimationLoadTask;
        var cancellation = _nifViewerAnimationLoadCts;
        if (cancellation is not null && !cancellation.IsCancellationRequested)
        {
            await cancellation.CancelAsync();
        }

        if (load is null || load.IsCompleted)
        {
            return;
        }

        try
        {
            await load;
        }
        catch (OperationCanceledException)
        {
            // Expected when a newer source/model/catalog selection supersedes the read.
        }
    }

    private void NifSceneViewer_RenderStateChanged(
        object? sender,
        BethesdaSceneViewerRenderStateChangedEventArgs e)
    {
        CompleteNifViewerNativeOutcome(e.State);
        NifViewerCaptureNativePngButton.IsEnabled =
            e.State == BethesdaSceneViewerRenderState.Ready && _nifViewerScene is not null;

        if (e.State == BethesdaSceneViewerRenderState.Faulted)
        {
            SetNifViewerGeometryWarning(_nifViewerNativeReady
                ? $"The native renderer could not display this scene. {e.Message}"
                : $"Native renderer unavailable; opening the compatibility preview. {e.Message}");
            return;
        }

        if (e.State != BethesdaSceneViewerRenderState.Ready || _nifViewerNativeReady) return;

        _nifViewerNativeReady = true;
        ShowNifViewerNativeHost();
        CloseNifViewerCompatibilityHost();
        if (_nifViewerScene is not null)
        {
            NifSceneViewer.SetScene(_nifViewerScene);
            NifSceneViewer.FrameScene();
            NifSceneViewer.InvalidateViewport();
        }
    }

    private void CompleteNifViewerNativeOutcome(BethesdaSceneViewerRenderState state)
    {
        if (state is not (BethesdaSceneViewerRenderState.Ready or BethesdaSceneViewerRenderState.Faulted) ||
            _nifViewerNativeOutcome is not { } outcome ||
            _nifViewerNativeOutcomeGeneration != _nifViewerLoadGeneration ||
            !ReferenceEquals(_nifViewerNativeOutcomeScene, _nifViewerScene))
        {
            return;
        }

        outcome.TrySetResult(state);
    }

    private void CloseNifViewerCompatibilityHost()
    {
        if (!_nifViewerWebViewInitialized) return;

        try
        {
            // Close releases the Chromium process, decoded GLB, and WebView compositor resources;
            // merely hiding the compatibility control would keep all of them resident.
            NifModelViewer.Close();
        }
        catch (Exception ex)
        {
            Logger.Instance.Warn("NIF Viewer: compatibility WebView close failed: {0}", ex.Message);
        }
        finally
        {
            _nifViewerWebViewInitialized = false;
            NifModelViewer.Visibility = Visibility.Collapsed;
        }
    }

    private async void NifViewerExportGlb_Click(object sender, RoutedEventArgs e)
    {
        if (_nifBrowserService == null || _nifViewer.SelectedNifPath == null) return;

        var picker = new FileSavePicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeChoices.Add("GLB File", [".glb"]);
        picker.SuggestedFileName = Path.ChangeExtension(
            Path.GetFileName(_nifViewer.SelectedNifPath), ".glb");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSaveFileAsync();
        if (file == null) return;

        NifViewerExportGlbButton.IsEnabled = false;
        try
        {
            var build = await NifConverterWorkflowService.BuildGlbAsync(
                _nifBrowserService,
                _nifViewer.SelectedNifPath);
            var warning = build?.ExternalGeometry.IncompleteWarningMessage ?? build?.ConversionWarning;
            SetNifViewerGeometryWarning(warning);
            if (build?.GlbBytes is { } glbBytes)
            {
                await File.WriteAllBytesAsync(file.Path, glbBytes);
                StatusTextBlock.Text = warning is null
                    ? $"Exported: {file.Name}"
                    : $"Exported incomplete model: {file.Name}";
            }
            else
            {
                StatusTextBlock.Text = build?.Refusal ?? "No geometry to export.";
            }
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Export failed: {ShownMessage(ex.Message, _nifViewer.CurrentPath)}";
        }
        finally
        {
            NifViewerExportGlbButton.IsEnabled = true;
        }
    }

    private async void NifViewerRenderPng_Click(object sender, RoutedEventArgs e)
    {
        if (_nifBrowserService == null || _nifViewer.SelectedNifPath == null) return;

        var picker = new FileSavePicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeChoices.Add("PNG Image", [".png"]);
        picker.SuggestedFileName = Path.ChangeExtension(
            Path.GetFileName(_nifViewer.SelectedNifPath), ".png");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSaveFileAsync();
        if (file == null) return;

        NifViewerRenderPngButton.IsEnabled = false;
        try
        {
            var spriteSize = NifConverterViewModel.ClampSpriteSize(NifViewerSizeNumberBox.Value);
            var camera = BuildNifViewerCameraConfig();
            var viewCount = await NifConverterWorkflowService.RenderPngViewsAsync(
                _nifBrowserService,
                _nifViewer.SelectedNifPath,
                file.Path,
                spriteSize,
                camera);

            StatusTextBlock.Text = NifConverterViewModel.FormatRenderStatus(viewCount, file.Name);
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Render failed: {ShownMessage(ex.Message, _nifViewer.CurrentPath)}";
        }
        finally
        {
            NifViewerRenderPngButton.IsEnabled = true;
        }
    }

    private async void NifViewerCaptureNativePng_Click(object sender, RoutedEventArgs e)
    {
        if (_nifViewerScene is null ||
            NifSceneViewer.RenderState != BethesdaSceneViewerRenderState.Ready)
        {
            return;
        }

        var outputPath = EnvironmentVariables.Get(EnvironmentVariables.Viewer.NativeCaptureOutput);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            var picker = new FileSavePicker();
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeChoices.Add("PNG Image", [".png"]);
            picker.SuggestedFileName = Path.ChangeExtension(
                Path.GetFileName(_nifViewer.SelectedNifPath), ".native.png");
            InitializeWithWindow.Initialize(picker,
                WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            outputPath = file.Path;
        }
        else
        {
            outputPath = Path.GetFullPath(outputPath);
            var outputDirectory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }
        }

        NifViewerCaptureNativePngButton.IsEnabled = false;
        try
        {
            var pngBytes = await NifSceneViewer.CapturePngAsync();
            await File.WriteAllBytesAsync(outputPath, pngBytes);
            StatusTextBlock.Text = $"Captured native viewport: {Path.GetFileName(outputPath)}";
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = $"Native capture failed: {ShownMessage(ex.Message, _nifViewer.CurrentPath)}";
        }
        finally
        {
            NifViewerCaptureNativePngButton.IsEnabled =
                _nifViewerScene is not null &&
                NifSceneViewer.RenderState == BethesdaSceneViewerRenderState.Ready;
        }
    }

    private void NifViewerElevationSlider_ValueChanged(object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (NifViewerElevationLabel != null)
        {
            NifViewerElevationLabel.Text = $"{(int)e.NewValue}";
        }
    }

    private CameraConfig BuildNifViewerCameraConfig()
    {
        var perspective = "front";
        if (NifViewerPerspectiveComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            perspective = tag;
        }

        var elevation = (float)NifViewerElevationSlider.Value;

        return NifConverterViewModel.BuildCameraConfig(perspective, elevation);
    }

    private static string EscapeJsString(string s)
    {
        return s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\n", "\\n").Replace("\r", "");
    }

    private void SetNifViewerGeometryWarning(string? message)
    {
        NifViewerGeometryWarning.Message = message ?? string.Empty;
        NifViewerGeometryWarning.IsOpen = !string.IsNullOrWhiteSpace(message);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_nifViewerDisposed)
        {
            _nifViewerDisposed = true;
            unchecked
            {
                _nifViewerLoadGeneration++;
                _nifViewerAnimationLoadGeneration++;
            }

            _nifViewerSourceLoadingGeneration = 0;
            _nifViewerSourceLoadCts?.Cancel();
            _nifViewerSourceLoadCts = null;
            _nifViewerLoadCts?.Cancel();
            _nifViewerLoadCts = null;
            _nifViewerAnimationLoadCts?.Cancel();
            _nifViewerAnimationLoadCts = null;
            NifSceneViewer.RenderStateChanged -= NifSceneViewer_RenderStateChanged;
            NifSceneViewer.AnimationBrowseRequested -= NifSceneViewer_AnimationBrowseRequested;
            NifSceneViewer.ClearScene();
            NifSceneViewer.Dispose();
            CloseNifViewerCompatibilityHost();

            var service = _nifBrowserService;
            _nifBrowserService = null;
            var pendingLoads = new[] { _nifViewerLoadTask, _nifViewerAnimationLoadTask }
                .Where(static task => task is { IsCompleted: false })
                .Cast<Task>()
                .ToArray();
            if (service is not null && pendingLoads.Length > 0)
            {
                _ = Task.WhenAll(pendingLoads).ContinueWith(
                    static (_, state) => ((NifBrowserService)state!).Dispose(),
                    service,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            else
            {
                service?.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    #endregion
}
