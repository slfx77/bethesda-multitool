using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Runs "Export as GLB (cell terrain)" from its panel: names the selected cell, asks for the file through a save
///     picker (which confirms replacing an existing file) and writes it with <see cref="CellTerrainGlbExport" />, the
///     same export as the command line's <c>world cell --export-glb</c>, on a worker thread. The panel's Live preview
///     belongs to <see cref="WorldExportPaneController" />.
/// </summary>
/// <remarks>Construct, show and dispose on the UI thread.</remarks>
internal sealed class CellTerrainGlbExportDriver : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private CellRecord? _cell;
    private bool _busy;
    private bool _disposed;

    /// <summary>Builds the panel and wires its Export button.</summary>
    public CellTerrainGlbExportDriver()
    {
        Panel = new CellTerrainGlbExportPanel();
        Panel.ExportRunButton.Click += OnExportClick;
    }

    /// <summary>The type's panel, shown on the Export section's level 2.</summary>
    public CellTerrainGlbExportPanel Panel { get; }

    /// <summary>Shows the cell the export writes; another cell clears the last export's status.</summary>
    /// <param name="cell">The selected exterior cell, or null.</param>
    public void Show(CellRecord? cell)
    {
        if (_disposed)
        {
            return;
        }

        if (!ReferenceEquals(cell, _cell))
        {
            _cell = cell;
            RuntimeLocalization.SetRaw(Panel.StatusText, TextBlock.TextProperty, string.Empty);
        }

        if (cell is not null && CellTerrainGlbExport.TryGetTerrain(cell, out var terrain))
        {
            RuntimeLocalization.SetText(Panel.CellText, "CellTerrainGlb_Cell", terrain.GridX, terrain.GridY,
                cell.EditorId ?? cell.FullName ?? $"0x{cell.FormId:X8}");
        }
        else
        {
            RuntimeLocalization.SetRaw(Panel.CellText, TextBlock.TextProperty, string.Empty);
        }

        UpdateExportEnabled();
    }

    /// <summary>Cancels a running export and detaches the panel once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Panel.ExportRunButton.Click -= OnExportClick;
        _cancellation.Cancel();
    }

    /// <summary>Asks for the file, then writes the cell's terrain there and states the outcome.</summary>
    /// <param name="sender">The Export button.</param>
    /// <param name="args">The click.</param>
    private async void OnExportClick(object sender, RoutedEventArgs args)
    {
        if (_busy || _disposed || _cell is not { } cell || !CellTerrainGlbExport.TryGetTerrain(cell, out var terrain))
        {
            return;
        }

        _busy = true;
        UpdateExportEnabled();
        var token = _cancellation.Token;
        try
        {
            // The picker asks before replacing an existing file; the write then replaces it only with a complete one.
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName =
                    Path.GetFileNameWithoutExtension(CellTerrainGlbExport.SuggestedFileName(cell, terrain))
            };
            picker.FileTypeChoices.Add(Strings.Get("CellTerrainGlb_FileType"), [".glb"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null || _disposed)
            {
                return;
            }

            var path = file.Path;
            RuntimeLocalization.SetText(Panel.StatusText, "CellTerrainGlb_Working");
            await Task.Run(() => CellTerrainGlbExport.WriteAsync(terrain, path, token), token);
            if (!_disposed)
            {
                RuntimeLocalization.SetText(Panel.StatusText, "CellTerrainGlb_Wrote", Path.GetFileName(path));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The document closed: nothing replaced the target, and there is no panel left to report to.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The cell terrain GLB export failed: {0}", failure.Message);
            if (!_disposed)
            {
                RuntimeLocalization.SetText(Panel.StatusText, "CellTerrainGlb_Failed", failure.Message);
            }
        }
        finally
        {
            _busy = false;
            if (!_disposed)
            {
                UpdateExportEnabled();
            }
        }
    }

    /// <summary>Export works for a cell with a loaded terrain mesh while no export runs.</summary>
    private void UpdateExportEnabled()
    {
        Panel.ExportRunButton.IsEnabled = !_busy && CellTerrainGlbExport.TryGetTerrain(_cell, out _);
    }
}
