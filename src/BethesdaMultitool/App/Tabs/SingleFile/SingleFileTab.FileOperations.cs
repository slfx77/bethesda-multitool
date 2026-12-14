using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.RuntimeBuffer;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     File operations: Save*, Export*, Load*, file handling, report generation
/// </summary>
public sealed partial class SingleFileTab
{
    #region Report Generation

    private bool _reportsReady;
    private int _reportGeneration;

    private async Task GenerateReportsAsync(CancellationToken cancellationToken)
    {
        if (_reportsReady || _session.FilePath is not { } sourcePath) return;
        var generation = ++_reportGeneration;
        var workflowStatus = CaptureStatus();
        ReportsProgressBar.Visibility = Visibility.Visible;
        ReportsProgressBar.IsIndeterminate = true;
        ReportsPlaceholder.Text = Strings.Get("Reports_Preparing");

        try
        {
            var paths = new List<string> { _mountedPlugin?.Identity ?? sourcePath };
            paths.AddRange(_session.LoadOrder.Entries.Select(entry => entry.MountedSource?.Identity ?? entry.FilePath));
            if (_session.LoadOrder.SubtitleCsvPath is { } subtitles) paths.Add(subtitles);
            var includeRuntimeStrings = _session.StringPool != null || _session.StringOwnership != null ||
                (_session.Accessor != null && _session.CoverageResult != null && _session.AnalysisResult?.MinidumpInfo != null);
            var key = TemporaryReportCache.SourceKey(paths, $"{_session.FileType}/{includeRuntimeStrings}");
            var entries = await TemporaryReportCache.Current.GetAsync(key, async directory =>
            {
                void Starting(string name)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (generation != _reportGeneration || _reportsReady || cancellationToken.IsCancellationRequested) return;
                        ReportsPlaceholder.Text = Strings.GetFormat("Reports_Generating", name);
                        workflowStatus?.SetStatus(ReportsPlaceholder.Text);
                    });
                }
                void Store(string name, string content)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    File.WriteAllText(Path.Combine(directory, name), content);
                }

                if (_session.IsSaveFile && _session.SaveData is { } save)
                {
                    var resolver = _session.EffectiveResolver;
                    var forms = _session.DecodedForms;
                    await Task.Run(() => SaveReportGenerator.WriteReports(save, forms, resolver, Starting, Store), cancellationToken);
                    return;
                }
                await EnsureSemanticParseAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var records = _session.SemanticResult ?? throw new InvalidDataException("No records are available to report.");
                // Dialogue may cache a selected view of a standalone master. Its visit must
                // not change the set of Reports generated for this source.
                var selection = _session.LoadOrder.Entries.Count == 0 ? null : await GetSelectedLoadOrderViewAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var analysis = _session.AnalysisResult;
                var coverage = _session.CoverageResult;
                var stringPool = _session.StringPool;
                var ownership = _session.StringOwnership;
                await Task.Run(() =>
                {
                    if (selection != null)
                    {
                        LoadOrderReportWriter.WriteReports(new Core.Semantic.LoadOrder.LoadOrderReportView(selection),
                            typeof(SingleFileTab).Assembly.GetName().Version?.ToString() ?? "unknown", Starting, Store);
                        return;
                    }
                    if (analysis?.MinidumpInfo != null && coverage != null && _session.Accessor is { } reader && (stringPool == null || ownership == null))
                    {
                        var strings = RuntimeStringReportHelper.Extract(analysis, reader, coverage);
                        stringPool = strings?.StringPool;
                        ownership = strings?.OwnershipAnalysis;
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    var sources = new ReportDataSources(records, analysis?.FormIdMap, analysis?.EsmRecords?.AssetStrings,
                        analysis?.EsmRecords?.RuntimeEditorIds, stringPool, ownership,
                        IsMemoryDump: analysis?.MinidumpInfo != null);
                    GeckReportGenerator.WriteReports(sources, Starting, Store);
                }, cancellationToken);
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (generation != _reportGeneration) return;
            _reportEntries.Clear();
            foreach (var file in entries)
            {
                _reportEntries.Add(new ReportEntry
                {
                    FileName = file.Name, CachePath = file.FullName, SizeBytes = file.Length,
                    ReportType = file.Extension.TrimStart('.').ToUpperInvariant()
                });
            }
            _reportsReady = true;
            ExportAllReportsButton.IsEnabled = entries.Length > 0;
            ReportsContent.Visibility = entries.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReportsPlaceholder.Text = Strings.Get("Reports_Empty");
            ReportsPlaceholder.Visibility = entries.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            workflowStatus?.SetStatus(Strings.GetFormat("Reports_Available", entries.Length));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested || generation != _reportGeneration) return;
            ReportsPlaceholder.Text = Strings.GetFormat("Reports_GenerationFailed", ex.Message);
            await ShowDialogAsync(Strings.Get("Reports_GenerationFailedTitle"),
                Strings.GetFormat("Reports_GenerationFailedDetail", ex.GetType().Name, ex.Message), true);
        }
        finally
        {
            if (generation == _reportGeneration)
            {
                ReportsProgressBar.IsIndeterminate = false;
                ReportsProgressBar.Visibility = Visibility.Collapsed;
            }
        }
    }

    #endregion

    #region Report Tab Reset

    private void ResetReportsTab()
    {
        _reportGeneration++;
        _reportsReady = false;
        ReportsProgressBar.Visibility = Visibility.Collapsed;
        ReportsProgressBar.IsIndeterminate = false;
        ReportsPlaceholder.Text = Strings.Get("SingleFileTab_ReportsPlaceholder.Text");
        _reportEntries.Clear();
        ReportPreviewTextBox.Text = "";
        _reportIndexing?.Cancel();
        _reportSearching?.Cancel();
        _reportDocument = null;
        _reportPage = [];
        ReportViewerScrollBar.Maximum = 0;
        ReportViewerScrollBar.Value = 0;
        _reportSearchMatches = new("");
        _reportSearchIndex = 0;
        ReportSearchBox.Text = "";
        ReportSearchStatus.Text = "";
        ExportAllReportsButton.IsEnabled = false;
        ExportSelectedReportButton.IsEnabled = false;
        ReportsContent.Visibility = Visibility.Collapsed;
        ReportsPlaceholder.Visibility = Visibility.Visible;
    }

    #endregion

    #region Report Export

    private async void ExportAllReports_Click(object sender, RoutedEventArgs e)
    {
        var workflowStatus = CaptureStatus();
        var reports = _reportEntries.ToArray();
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder == null) return;

        try
        {
            await Task.Run(() =>
            {
                foreach (var report in reports)
                    File.Copy(report.CachePath, Path.Combine(folder.Path, report.FileName), overwrite: true);
            });
            workflowStatus?.SetStatus(Strings.GetFormat("Reports_Exported", reports.Length, folder.Path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await ShowDialogAsync(Strings.Get("Reports_ExportFailedTitle"), error.Message, true);
        }
    }

    private async void ExportSelectedReport_Click(object sender, RoutedEventArgs e)
    {
        var workflowStatus = CaptureStatus();
        if (ReportListView.SelectedItem is not ReportEntry report) return;

        var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeChoices.Add(report.ReportType, [Path.GetExtension(report.FileName)]);
        picker.SuggestedFileName = report.FileName;
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            try
            {
                await Task.Run(() => File.Copy(report.CachePath, file.Path, overwrite: true));
                workflowStatus?.SetStatus(Strings.GetFormat("Reports_Saved", file.Path));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await ShowDialogAsync(Strings.Get("Reports_ExportFailedTitle"), error.Message, true);
            }
        }
    }

    #endregion

    #region Report Viewer

    private async void ReportListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RunPaneOperationAsync(OpenSelectedReportAsync);
    }

    private async Task OpenSelectedReportAsync()
    {
        _reportIndexing?.Cancel();
        _reportSearching?.Cancel();
        _reportDocument = null;
        _reportSearchMatches = new("");
        _reportSearchIndex = 0;
        ReportSearchStatus.Text = "";
        RecalculateReportViewport();
        ExportSelectedReportButton.IsEnabled = ReportListView.SelectedItem != null;
        if (ReportListView.SelectedItem is not ReportEntry report) return;
        using var operation = new CancellationTokenSource();
        _reportIndexing = operation;
        try
        {
            var document = await Task.Run(() => ReportPreviewDocument.Open(report.CachePath, operation.Token));
            if (operation.IsCancellationRequested || !ReferenceEquals(ReportListView.SelectedItem, report)) return;
            _reportDocument = document;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!operation.IsCancellationRequested) ReportPreviewTextBox.Text = error.Message;
            return;
        }
        finally
        {
            if (ReferenceEquals(_reportIndexing, operation)) _reportIndexing = null;
        }

        // Configure scrollbar with current viewport size
        ReportViewerScrollBar.Value = 0;
        RecalculateReportViewport();

        // Deferred recalculation: SizeChanged may not have fired yet if the TextBox
        // hasn't rendered. Queue a layout pass to measure the actual height.
        DispatcherQueue.TryEnqueue(() =>
        {
            var textBoxHeight = ReportPreviewTextBox.ActualHeight;
            if (textBoxHeight > 0)
            {
                RecalculateReportViewport(textBoxHeight);
            }
        });
    }

    /// <summary>
    ///     Recalculates the report viewport line count and scrollbar parameters.
    ///     If <paramref name="textBoxHeight" /> is provided, updates the viewport count
    ///     from the actual rendered height; otherwise uses the current value.
    /// </summary>
    private void RecalculateReportViewport(double textBoxHeight = 0)
    {
        if (textBoxHeight > 0)
        {
            // Measure actual line height from font metrics (cached after first call)
            if (_measuredLineHeight <= 0)
            {
                var measure = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    FontSize = 11,
                    Text = "Xg"
                };
                measure.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                _measuredLineHeight = measure.DesiredSize.Height;
            }

            _reportViewportLineCount = Math.Max(10, (int)(textBoxHeight / _measuredLineHeight) - 1);
        }

        var maxTop = Math.Max(0, (_reportDocument?.LineCount ?? 0) - _reportViewportLineCount);
        ReportViewerScrollBar.Maximum = maxTop;
        ReportViewerScrollBar.ViewportSize = _reportViewportLineCount;
        ReportViewerScrollBar.LargeChange = Math.Max(1, _reportViewportLineCount - 2);

        if (ReportViewerScrollBar.Value > maxTop)
        {
            ReportViewerScrollBar.Value = maxTop;
        }

        UpdateReportViewport();
    }

    /// <summary>
    ///     Updates the TextBox with only the lines visible in the current viewport.
    /// </summary>
    private void UpdateReportViewport()
    {
        try
        {
            _reportPage = _reportDocument?.ReadPage((int)ReportViewerScrollBar.Value, _reportViewportLineCount) ?? [];
            ReportPreviewTextBox.Text = string.Join("\n", _reportPage);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _reportPage = [];
            ReportPreviewTextBox.Text = error.Message;
        }
    }

    private void ReportViewerScrollBar_ValueChanged(object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        UpdateReportViewport();
    }

    private void ReportPreviewTextBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Height <= 0) return;

        RecalculateReportViewport(e.NewSize.Height);
    }

    private void ReportPreviewTextBox_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var delta = e.GetCurrentPoint(ReportPreviewTextBox).Properties.MouseWheelDelta;
        if (delta == 0) return;

        var linesToScroll = delta > 0 ? -3 : 3;
        ReportViewerScrollBar.Value = Math.Clamp(
            ReportViewerScrollBar.Value + linesToScroll,
            0, ReportViewerScrollBar.Maximum);
        e.Handled = true;
    }

    #endregion

    #region Report Search

    private async void ReportSearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            await RunPaneOperationAsync(PerformReportSearchAsync);
            e.Handled = true;
        }
    }

    private async Task PerformReportSearchAsync()
    {
        _reportSearching?.Cancel();
        var query = ReportSearchBox.Text?.Trim() ?? "";
        _reportSearchMatches = new("");
        _reportSearchIndex = 0;
        ReportSearchStatus.Text = "";
        if (query.Length == 0 || _reportDocument is not { } document) return;
        using var operation = new CancellationTokenSource();
        _reportSearching = operation;
        try
        {
            var matches = await Task.Run(() => document.Search(query, operation.Token));
            if (operation.IsCancellationRequested || document != _reportDocument) return;
            _reportSearchMatches = matches;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!operation.IsCancellationRequested) ReportSearchStatus.Text = error.Message;
            return;
        }
        finally
        {
            if (ReferenceEquals(_reportSearching, operation)) _reportSearching = null;
        }

        if (_reportSearchMatches.Count == 0)
        {
            ReportSearchStatus.Text = Strings.Get("Reports_NoMatches");
            _reportSearchIndex = 0;
            return;
        }

        _reportSearchIndex = 0;
        NavigateToReportMatch();
    }

    private async void ReportSearchNext_Click(object sender, RoutedEventArgs e)
    {
        if (_reportSearchMatches.Count == 0 || !string.Equals(_reportSearchMatches.Query, ReportSearchBox.Text.Trim(),
            StringComparison.OrdinalIgnoreCase))
        {
            await RunPaneOperationAsync(PerformReportSearchAsync);
            return;
        }

        if (_reportSearchMatches.Count > 0)
        {
            _reportSearchIndex = (_reportSearchIndex + 1) % _reportSearchMatches.Count;
            NavigateToReportMatch();
        }
    }

    private async void ReportSearchPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_reportSearchMatches.Count == 0 || !string.Equals(_reportSearchMatches.Query, ReportSearchBox.Text.Trim(),
            StringComparison.OrdinalIgnoreCase))
        {
            await RunPaneOperationAsync(PerformReportSearchAsync);
            return;
        }

        if (_reportSearchMatches.Count > 0)
        {
            _reportSearchIndex = (_reportSearchIndex - 1 + _reportSearchMatches.Count) % _reportSearchMatches.Count;
            NavigateToReportMatch();
        }
    }

    private void NavigateToReportMatch()
    {
        if (_reportSearchMatches.Count == 0) return;

        var (matchLine, ordinal, lineMatches) = _reportSearchMatches.Locate(_reportSearchIndex);

        // Scroll viewport to show the match line (one-third from top for context)
        var targetTop = Math.Max(0, matchLine - _reportViewportLineCount / 3);
        targetTop = Math.Min(targetTop, (int)ReportViewerScrollBar.Maximum);
        ReportViewerScrollBar.Value = targetTop;

        // Calculate match position within the viewport text and select it
        var topLine = (int)ReportViewerScrollBar.Value;
        var lineInPage = matchLine - topLine;
        if (lineInPage >= 0 && lineInPage < _reportPage.Length)
        {
            var offset = _reportSearchMatches.FindColumn(_reportPage[lineInPage], ordinal, lineMatches);
            if (offset < 0) return;
            for (var i = 0; i < lineInPage; i++) offset += _reportPage[i].Length + 1;
            if (offset + _reportSearchMatches.Query.Length <= ReportPreviewTextBox.Text.Length)
                ReportPreviewTextBox.Select(offset, _reportSearchMatches.Query.Length);
        }

        ReportSearchStatus.Text = Strings.GetFormat("Reports_MatchPosition", _reportSearchIndex + 1, _reportSearchMatches.Count);
    }

    #endregion
}
