#if WINDOWS_GUI
using System.Collections.ObjectModel;
using System.ComponentModel;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Repack;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Workflows;
using Slfx77.Multitool.WinUI.Workflows;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Repacker tab for converting Xbox 360 Fallout: New Vegas to PC format.
/// </summary>
public sealed partial class RepackerTab : UserControl, IDisposable
{

    private readonly ObservableCollection<RepackCategory> _categories = [];
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcherQueue;
    private CancellationTokenSource? _cts;
    private IWindowWorkflowServices? _windowServices;
    private Func<bool>? _isClosing;
    private bool _disposed;
    private string? _outputPath;

    private string? _sourcePath;
    private bool _sourceValid;
    private string? _lastValidatedSourcePath;

    public RepackerTab()
    {
        InitializeComponent();
        ToolOptionsPanel.Initialize(ToolOptionsColumn, ToolOptionsSplitter, MainWindow.Instance!.Localization,
            "Recovery_OptionsTitle", "Recovery.RepackerTab.Options", collapseToRight: true);
        // WinUI returns a null DispatcherQueue from this control once its window's XAML is torn down, while a conversion
        // keeps reporting progress; queued updates use the queue captured here instead.
        _dispatcherQueue = DispatcherQueue;

        // Initialize categories
        _categories.Add(new RepackCategory
        {
            Name = "Video Files",
            Description = "Copy BIK video files (no conversion needed)",
            Phase = RepackPhase.Video
        });

        _categories.Add(new RepackCategory
        {
            Name = "Music Files",
            Description = "Convert XMA audio to MP3 (192kbps, 48kHz)",
            Phase = RepackPhase.Music
        });

        _categories.Add(new RepackCategory
        {
            Name = "BSA Archives",
            Description = "Extract, convert contents, and repackage BSA files",
            Phase = RepackPhase.Bsa
        });

        _categories.Add(new RepackCategory
        {
            Name = "Interface Menus",
            Description = "Unpack final_master_xml.dat into the loose Data\\menus tree (required to boot)",
            Phase = RepackPhase.Menus
        });

        _categories.Add(new RepackCategory
        {
            Name = "ESM Master Files",
            Description = "Convert big-endian ESM files to PC little-endian",
            Phase = RepackPhase.Esm
        });

        _categories.Add(new RepackCategory
        {
            Name = "ESP Plugin Files",
            Description = "Convert big-endian ESP files to PC little-endian",
            Phase = RepackPhase.Esp
        });

        _categories.Add(new RepackCategory
        {
            Name = "INI Configuration",
            Description = "Generate hybrid Fallout_default.ini with PC-compatible settings",
            Phase = RepackPhase.Ini
        });

        // Subscribe to property changes to update stats when checkboxes change
        foreach (var category in _categories)
        {
            category.PropertyChanged += Category_PropertyChanged;
        }

        CategoriesListView.ItemsSource = _categories;
        UpdateEmptyState();
    }

    /// <summary>Borrows the owning window's status and progress services without acquiring its lifetime.</summary>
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
                throw new InvalidOperationException("The repacker already belongs to another window.");
            }
            return;
        }
        _windowServices = services;
        _isClosing = isClosing;
    }

    /// <summary>Gets whether this tab may still update the borrowed window's presentation.</summary>
    private bool CanUpdateWindow => !_disposed && !(_isClosing?.Invoke() ?? false);

    /// <summary>Rejects queued display updates after their original conversion has retired.</summary>
    /// <param name="job">The captured cancellation source identifying the admitted job, not its cancellation state.</param>
    /// <returns>True while the same job owns this live pane's presentation.</returns>
    private bool IsCurrentJob(CancellationTokenSource job) =>
        CanUpdateWindow && ReferenceEquals(_cts, job);

    /// <summary>Preserves the local caption and forwards status only through the configured window.</summary>
    /// <param name="text">The original phase message; an empty value clears the local and window captions.</param>
    /// <param name="services">The admitted job's captured services, or the configured pane services for idle status.</param>
    private void SetStatus(string text, IWindowWorkflowServices? services = null)
    {
        if (!CanUpdateWindow) { return; }
        StatusText.Text = text;
        (services ?? _windowServices)?.SetStatus(text);
    }

    /// <summary>Retires this tab's presentation without disposing borrowed services or canceling admitted work.</summary>
    public void Dispose()
    {
        ToolOptionsPanel.Dispose();
        if (_disposed) { return; }
        _disposed = true;
        _cts?.Dispose();
    }

    private void Category_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepackCategory.IsEnabled))
        {
            UpdateStats();
            UpdateConvertButtonState();
        }
    }

    private void UpdateEmptyState()
    {
        var hasSource = _sourceValid;
        NoSourcePanel.Visibility = hasSource ? Visibility.Collapsed : Visibility.Visible;
        SourceInfoCard.Visibility = hasSource ? Visibility.Visible : Visibility.Collapsed;
        StatsCard.Visibility = hasSource ? Visibility.Visible : Visibility.Collapsed;
        UpdateConvertButtonState();
        UpdateStats();
    }

    private void UpdateConvertButtonState()
    {
        ConvertButton.IsEnabled = _sourceValid &&
                                  !string.IsNullOrEmpty(_outputPath) &&
                                  _categories.Any(c => c.IsEnabled && c.FileCount > 0);
    }

    private void UpdateStats()
    {
        var enabledCount = _categories.Count(c => c.IsEnabled);
        var totalFiles = _categories.Where(c => c.IsEnabled).Sum(c => c.FileCount);

        SelectedCountText.Text = $"{enabledCount} categories selected";
        SelectedFilesText.Text = $"{totalFiles:N0} files";
    }

    private async void SelectSourceButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add("*");

        var hwnd = WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder is null)
        {
            return;
        }

        SourcePathTextBox.Text = folder.Path;
    }

    private async void SourcePathTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var currentPath = SourcePathTextBox.Text?.Trim();

        if (string.IsNullOrEmpty(currentPath) || !Directory.Exists(currentPath))
        {
            _sourcePath = null;
            _sourceValid = false;
            _lastValidatedSourcePath = null;
            ResetSourceState();
            UpdateEmptyState();
            return;
        }

        if (string.Equals(currentPath, _lastValidatedSourcePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _lastValidatedSourcePath = currentPath;
        await ValidateSourceFolderAsync(currentPath);
    }

    private void OutputPathTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var path = OutputPathTextBox.Text?.Trim();
        _outputPath = string.IsNullOrEmpty(path) ? null : path;
        UpdateConvertButtonState();
    }

    private void ResetSourceState()
    {
        foreach (var category in _categories)
        {
            category.FileCount = 0;
            category.SubItems.Clear();
        }

        TotalFilesText.Text = "0";
    }

    private async Task ValidateSourceFolderAsync(string path)
    {
        _sourcePath = path;

        var validation = RepackerService.ValidateSourceFolder(path);
        _sourceValid = validation.IsValid;

        if (validation.IsValid)
        {
            ValidationIcon.Glyph = "\uE73E"; // Checkmark
            ValidationIcon.Foreground = new SolidColorBrush(Colors.Green);
            ValidationText.Text = "Valid Xbox 360 installation";
            ValidationText.Foreground = new SolidColorBrush(Colors.Green);

            // Get source info
            var sourceInfo = RepackerService.GetSourceInfo(path);

            // Update category file counts
            var hasIni = File.Exists(Path.Combine(path, "Fallout.ini")) ? 1 : 0;
            foreach (var category in _categories)
            {
                category.FileCount = category.Phase switch
                {
                    RepackPhase.Video => sourceInfo.VideoFiles,
                    RepackPhase.Music => sourceInfo.MusicFiles,
                    RepackPhase.Bsa => sourceInfo.BsaFiles,
                    RepackPhase.Menus => sourceInfo.MenuFiles,
                    RepackPhase.Esm => sourceInfo.EsmFiles,
                    RepackPhase.Esp => sourceInfo.EspFiles,
                    RepackPhase.Ini => hasIni,
                    _ => 0
                };
            }

            TotalFilesText.Text = $"{sourceInfo.TotalFiles:N0}";
            SetStatus("Ready to convert");
            UpdateDependencyStatus();

            // Populate BSA file list
            PopulateBsaFiles(path);
        }
        else
        {
            ValidationIcon.Glyph = "\uE711"; // Error
            ValidationIcon.Foreground = new SolidColorBrush(Colors.OrangeRed);
            ValidationText.Text = validation.Message;
            ValidationText.Foreground = new SolidColorBrush(Colors.OrangeRed);

            // Reset file counts
            foreach (var category in _categories)
            {
                category.FileCount = 0;
            }
        }

        UpdateEmptyState();
    }

    private void UpdateDependencyStatus()
    {
        if (FfmpegLocator.IsAvailable)
        {
            FfmpegStatusText.Text = "Available";
            FfmpegStatusText.Foreground = new SolidColorBrush(Colors.Green);
        }
        else
        {
            FfmpegStatusText.Text = "Not found";
            FfmpegStatusText.Foreground = new SolidColorBrush(Colors.OrangeRed);
        }
    }

    private void PopulateBsaFiles(string sourcePath)
    {
        var bsaCategory = _categories.FirstOrDefault(c => c.Phase == RepackPhase.Bsa);
        if (bsaCategory is null)
        {
            return;
        }

        bsaCategory.SubItems.Clear();

        var dataPath = Path.Combine(sourcePath, "Data");
        if (!Directory.Exists(dataPath))
        {
            return;
        }

        var bsaFiles = Directory.GetFiles(dataPath, "*.bsa", SearchOption.TopDirectoryOnly)
            .OrderBy(f => Path.GetFileName(f))
            .ToArray();

        foreach (var bsaPath in bsaFiles)
        {
            bsaCategory.SubItems.Add(new RepackBsaEntry
            {
                FileName = Path.GetFileName(bsaPath),
                FullPath = bsaPath
            });
        }

        // Auto-expand if there are sub-items
        bsaCategory.IsExpanded = bsaCategory.SubItems.Count > 0;
    }

    private async void SelectOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add("*");

        var hwnd = WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder is null)
        {
            return;
        }

        OutputPathTextBox.Text = folder.Path;
    }

    private async void SelectPcMenuDonorButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add("*");

        var hwnd = WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow);
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder is null)
        {
            return;
        }

        PcMenuDonorTextBox.Text = folder.Path;
    }

    /// <summary>Runs the existing selected phases with one independently retained window progress scope.</summary>
    private async void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow || _windowServices is not { } services || _cts is not null ||
            string.IsNullOrEmpty(_sourcePath) || string.IsNullOrEmpty(_outputPath))
        {
            return;
        }

        // Reset category statuses
        foreach (var category in _categories)
        {
            category.Status = category.IsEnabled && category.FileCount > 0
                ? RepackCategoryStatus.Pending
                : RepackCategoryStatus.Skipped;
            category.StatusMessage = null;
        }

        // Build selected BSA files set (only if not all are selected)
        HashSet<string>? selectedBsaFiles = null;
        var bsaCategory = _categories.FirstOrDefault(c => c.Phase == RepackPhase.Bsa);
        if (bsaCategory is not null && bsaCategory.SubItems.Count > 0)
        {
            var allBsaSelected = bsaCategory.SubItems.All(b => b.IsSelected);
            if (!allBsaSelected)
            {
                selectedBsaFiles = bsaCategory.SubItems
                    .Where(b => b.IsSelected)
                    .Select(b => b.FileName)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
        }

        // Build options
        var options = new RepackerOptions
        {
            SourceFolder = _sourcePath,
            OutputFolder = _outputPath,
            ProcessVideo = _categories.First(c => c.Phase == RepackPhase.Video).IsEnabled,
            ProcessMusic = _categories.First(c => c.Phase == RepackPhase.Music).IsEnabled,
            ProcessBsa = _categories.First(c => c.Phase == RepackPhase.Bsa).IsEnabled,
            ProcessMenus = _categories.First(c => c.Phase == RepackPhase.Menus).IsEnabled,
            PcMenuDonorPath = string.IsNullOrWhiteSpace(PcMenuDonorTextBox.Text)
                ? null
                : PcMenuDonorTextBox.Text.Trim(),
            ProcessEsm = _categories.First(c => c.Phase == RepackPhase.Esm).IsEnabled,
            ProcessEsp = _categories.First(c => c.Phase == RepackPhase.Esp).IsEnabled,
            ProcessIni = _categories.First(c => c.Phase == RepackPhase.Ini).IsEnabled,
            SelectedBsaFiles = selectedBsaFiles,
            UpdateUserIni = UpdateUserIniCheckbox.IsChecked == true
        };

        // Setup UI for conversion
        var job = new CancellationTokenSource();
        _cts = job;
        WindowProgressScope? windowProgress = null;
        ConvertButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        ConversionProgress.Visibility = Visibility.Visible;
        ConversionProgress.Value = 0;
        ConversionProgress.IsIndeterminate = true;
        ProgressDetailText.Text = "Starting conversion...";

        try
        {
            var scope = services.BeginProgressResource("Nav_Repacker.Content", indeterminate: true);
            windowProgress = scope;
            var progress = new Progress<RepackerProgress>(update => OnProgressUpdate(update, job, services, scope));
            var result = await RepackerService.RepackAsync(options, progress, job.Token);
            if (!IsCurrentJob(job)) { return; }
            if (result.Canceled)
            {
                SetStatus("Conversion canceled", services);
                return;
            }

            // Show result
            var message = result.Success
                ? $"Conversion complete!\n\n" +
                  $"Video files: {result.VideoFilesProcessed}\n" +
                  $"Music files: {result.MusicFilesProcessed}\n" +
                  $"BSA files: {result.BsaFilesProcessed}\n" +
                  $"Menu files: {result.MenuFilesProcessed}\n" +
                  $"ESM files: {result.EsmFilesProcessed}\n" +
                  $"ESP files: {result.EspFilesProcessed}\n" +
                  $"INI files: {result.IniFilesProcessed}\n\n" +
                  $"Total: {result.TotalFilesProcessed} files processed"
                : $"Conversion failed: {result.Error}";

            var dialog = new ContentDialog
            {
                Title = result.Success ? "Conversion Complete" : "Conversion Failed",
                Content = message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
        }
        catch (OperationCanceledException)
        {
            if (IsCurrentJob(job)) { SetStatus("Conversion canceled", services); }
        }
        catch (Exception ex)
        {
            if (!IsCurrentJob(job)) { return; }
            var dialog = new ContentDialog
            {
                Title = "Conversion Error",
                Content = $"An error occurred:\n{ex.Message}",
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dialog.ShowAsync();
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
                // Isolate display retirement only; conversion failures retain the original handlers above.
                try { services.ReportFailure("Repacker.Progress", ex); }
                catch (Exception diagnosticFailure) { System.Diagnostics.Debug.WriteLine(diagnosticFailure); }
            }
            finally
            {
                job.Dispose();
                if (CanUpdateWindow)
                {
                    ConvertButton.IsEnabled = true;
                    CancelButton.IsEnabled = false;
                    ConversionProgress.Visibility = Visibility.Collapsed;
                    ConversionProgress.IsIndeterminate = false;
                    ProgressDetailText.Text = "";
                    UpdateConvertButtonState();
                }
            }
        }
    }

    /// <summary>Displays only the admitted job's current phase counts, details and category results.</summary>
    /// <param name="progress">The original phase counts, message and optional current item.</param>
    /// <param name="job">The job whose queued update must still own this pane.</param>
    /// <param name="services">The original window services captured when the job was admitted.</param>
    /// <param name="scope">The display scope retained through conversion and result presentation.</param>
    private void OnProgressUpdate(RepackerProgress progress, CancellationTokenSource job,
        IWindowWorkflowServices services, WindowProgressScope scope)
    {
        // Progress<T> already runs this on the UI thread: a job retired by window closure or replacement queues nothing.
        if (!IsCurrentJob(job)) { return; }
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!IsCurrentJob(job)) { return; }
            try
            {
                scope.SetLabel(progress.CurrentItem ?? progress.Message ?? string.Empty);
                scope.SetIndeterminate(progress.TotalItems <= 0);
                // Update progress bar
                if (progress.TotalItems > 0)
                {
                    scope.Report((double)progress.ItemsProcessed / progress.TotalItems);
                    ConversionProgress.IsIndeterminate = false;
                    ConversionProgress.Value = (double)progress.ItemsProcessed / progress.TotalItems * 100;
                }

                // Update detail text
                ProgressDetailText.Text = progress.CurrentItem ?? progress.Message;
                SetStatus(progress.Message ?? string.Empty, services);

                // Update category status
                var category = _categories.FirstOrDefault(c => c.Phase == progress.Phase);
                if (category is not null)
                {
                    if (progress.IsComplete)
                    {
                        category.Status = progress.Success
                            ? RepackCategoryStatus.Complete
                            : RepackCategoryStatus.Failed;
                        category.StatusMessage = progress.Success
                            ? $"{progress.ItemsProcessed} done"
                            : progress.Error;
                    }
                    else
                    {
                        category.Status = RepackCategoryStatus.Processing;
                        category.StatusMessage = progress.TotalItems > 0
                            ? $"{progress.ItemsProcessed}/{progress.TotalItems}"
                            : "Processing...";
                    }
                }
            }
            catch
            {
                // Ignore UI update errors
            }
        });
    }

    /// <summary>Requests cancellation through the original conversion token without retiring its display early.</summary>
    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanUpdateWindow) { return; }
        _cts?.Cancel();
    }
}

#endif
