using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Concurrency;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Base class for converter tabs (NIF, DDX) that share file scanning, sorting,
///     selection, and progress patterns. Each subclass keeps its own XAML and
///     provides UI element references via abstract properties.
/// </summary>
public abstract class FileConverterTabBase<TEntry> : UserControl, IDisposable
    where TEntry : class, IConvertibleFileEntry
{
    private readonly List<TEntry> _allFiles = [];
    private readonly ConvertibleFileSorter<TEntry> _sorter = new();
    private readonly LatestOnlyJob _scanJob = new(maximumConcurrency: 1);
    private Func<bool>? _isClosing;

    protected List<TEntry> AllFiles => _allFiles;
    protected ConvertibleFileSorter<TEntry> Sorter => _sorter;
    protected CancellationTokenSource? ConversionCts { get; set; }
    protected List<TEntry> Files { get; set; } = [];

    /// <summary>The shared scan owner that bounds preparation and admits publication only from the newest request.</summary>
    protected LatestOnlyJob ScanJob => _scanJob;

    /// <summary>Whether scan retirement has begun and batch presentation must reject late callbacks.</summary>
    protected bool ScanOwnerDisposed { get; private set; }

    /// <summary>Gets whether scan and conversion callbacks may still write this tab's controls and status.</summary>
    /// <remarks>False once scan retirement begins or the owning window starts closing.</remarks>
    protected bool CanUpdateWindow => !ScanOwnerDisposed && !(_isClosing?.Invoke() ?? false);

    /// <summary>Borrows the owning window's closing state, which stops scan and conversion presentation.</summary>
    /// <param name="isClosing">The window's closing predicate, evaluated on the UI thread.</param>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="InvalidOperationException">A window has already configured this tab.</exception>
    internal void ConfigureWindow(Func<bool> isClosing)
    {
        ArgumentNullException.ThrowIfNull(isClosing);
        if (_isClosing is not null)
        {
            throw new InvalidOperationException("The converter tab already belongs to a window.");
        }
        _isClosing = isClosing;
    }

    // Abstract UI element accessors — each concrete tab returns its XAML-declared elements
    protected abstract ListView FilesListView { get; }
    protected abstract ProgressBar ConversionProgressBar { get; }
    protected abstract Button ConvertButtonElement { get; }
    protected abstract Button CancelButtonElement { get; }
    protected abstract TextBox InputDirectoryTextBox { get; }
    protected abstract TextBox OutputDirectoryTextBox { get; }
    protected abstract FontIcon FilePathSortIcon { get; }
    protected abstract FontIcon SizeSortIcon { get; }
    protected abstract FontIcon FormatSortIcon { get; }
    protected abstract FontIcon StatusSortIcon { get; }

#pragma warning disable CA1822, S2325
    protected StatusTextHelper StatusTextBlock => new();
#pragma warning restore CA1822, S2325


    /// <summary>Starts managed batch retirement through the derived tab and suppresses finalization.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Starts scan cancellation and retirement and releases the existing conversion cancellation resource.</summary>
    /// <param name="disposing">Whether managed workflow resources should be retired.</param>
    /// <remarks>The shared scan owner drains asynchronously; this does not drain conversion or viewer jobs.</remarks>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing && !ScanOwnerDisposed)
        {
            ScanOwnerDisposed = true;
            _scanJob.Dispose();
            ConversionCts?.Dispose();
        }
    }

    #region State Management

    protected void UpdateButtonStates()
    {
        var hasOutput = !string.IsNullOrEmpty(OutputDirectoryTextBox.Text);
        var hasSelected = Files.Any(f => f.IsSelected);
        ConvertButtonElement.IsEnabled =
            hasOutput && hasSelected && (ConversionCts == null || ConversionCts.IsCancellationRequested);
        CancelButtonElement.IsEnabled = ConversionCts != null && !ConversionCts.IsCancellationRequested;
    }

    protected void UpdateFileCount()
    {
        var total = Files.Count;
        var selected = Files.Count(f => f.IsSelected);
        StatusTextBlock.Text = $"{selected} of {total} files selected";
    }

    protected async Task ShowDialogAsync(string title, string message)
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

    #endregion

    #region Scanning

    protected void InitializeScanProgress(int fileCount)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ConversionProgressBar.IsIndeterminate = false;
            ConversionProgressBar.Maximum = fileCount;
            ConversionProgressBar.Value = 0;
            StatusTextBlock.Text = $"Scanning {fileCount} files...";
        });
    }

    /// <summary>Invalidates the previous scan and resets batch rows, selection totals and header state.</summary>
    /// <remarks>Clearing an input removes older publication rights while retaining independent conversion inputs.</remarks>
    protected void ClearFileList()
    {
        ScanJob.Cancel();
        Files = [];
        AllFiles.Clear();
        AllFiles.TrimExcess();
        FilesListView.ItemsSource = null;
        Sorter.Reset();
        UpdateSortIcons();
        UpdateFileCount();
        UpdateButtonStates();
        if (ConversionCts is null)
        {
            ConversionProgressBar.Visibility = Visibility.Collapsed;
            ConversionProgressBar.IsIndeterminate = false;
        }
    }

    protected void OnScanComplete(TEntry[] entries)
    {
        AllFiles.Clear();
        AllFiles.Capacity = entries.Length;
        AllFiles.AddRange(entries);
        Files = new List<TEntry>(AllFiles);
        FilesListView.ItemsSource = Files;
        UpdateFileCount();
        UpdateButtonStates();
    }

    #endregion

    #region Selection

    protected void SelectAll()
    {
        foreach (var file in Files)
        {
            file.IsSelected = true;
        }

        UpdateFileCount();
        UpdateButtonStates();
    }

    protected void SelectNone()
    {
        foreach (var file in Files)
        {
            file.IsSelected = false;
        }

        UpdateFileCount();
        UpdateButtonStates();
    }

    #endregion

    #region Sorting

    protected void ApplySort(ConvertibleSortColumn column)
    {
        Sorter.CycleSortState(column);
        UpdateSortIcons();
        RefreshSortedList();
    }

    protected void UpdateSortIcons()
    {
        FilePathSortIcon.Visibility = SizeSortIcon.Visibility =
            FormatSortIcon.Visibility = StatusSortIcon.Visibility = Visibility.Collapsed;

        var icon = Sorter.CurrentColumn switch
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
            icon.Glyph = Sorter.IsAscending ? "\uE70E" : "\uE70D";
        }
    }

    protected void RefreshSortedList()
    {
        var selectedItem = FilesListView.SelectedItem as TEntry;
        var sorted = Sorter.Sort(AllFiles);

        Files = sorted.ToList();
        FilesListView.ItemsSource = Files;

        if (selectedItem != null && Files.Contains(selectedItem))
        {
            FilesListView.SelectedItem = selectedItem;
            FilesListView.ScrollIntoView(selectedItem, ScrollIntoViewAlignment.Leading);
        }
    }

    #endregion

    #region Browse Helpers

    protected async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    protected void SetupTextBoxContextMenus()
    {
        TextBoxContextMenuHelper.AttachContextMenu(InputDirectoryTextBox);
        TextBoxContextMenuHelper.AttachContextMenu(OutputDirectoryTextBox);
    }

    #endregion
}

/// <summary>
///     Non-generic intermediate base for NifConverterTab.
///     Required because WinUI XAML codegen cannot use generic types as root elements.
/// </summary>
public abstract class NifFileConverterBase : FileConverterTabBase<NifFileEntry>
{
}

/// <summary>
///     Non-generic intermediate base for DdxConverterTab.
///     Required because WinUI XAML codegen cannot use generic types as root elements.
/// </summary>
public abstract class DdxFileConverterBase : FileConverterTabBase<DdxFileEntry>
{
}
