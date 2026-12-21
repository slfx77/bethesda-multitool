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
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.IO;
using Slfx77.Multitool.WinUI.Reports;
using SharedReportEntry = Slfx77.Multitool.Core.Presentation.Reports.ReportEntry;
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
    private ReportsView? _reportView;
    private BrowserSession? _reportSession;
    private Task _reportRetirement = Task.CompletedTask;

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
            await _reportRetirement;
            cancellationToken.ThrowIfCancellationRequested();
            if (generation != _reportGeneration) return;
            if (entries.Length > 0)
            {
                await ShowReportsAsync(entries, generation, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (generation != _reportGeneration) return;
            }
            _reportsReady = true;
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

    #region Report View And Lifetime

    /// <summary>Mounts the Shared BR2 report reader over the exact files in this immutable cache generation.</summary>
    private async Task ShowReportsAsync(FileInfo[] files, int generation, CancellationToken token)
    {
        // A population that failed after publishing its source must be retired before a retry replaces it.
        if (_reportSession is not null)
        {
            RetireReportGeneration();
            await _reportRetirement;
            if (generation != _reportGeneration || token.IsCancellationRequested) return;
        }
        var view = _reportView ??= new ReportsView(MainWindow.Instance!.Localization, ExportReportsAsync, useReader: true)
        {
            ExportFocusedWhenUnchecked = true
        };
        ReportsContent.Content = view;
        var source = new BrowserSession();
        await source.ReplaceAsync(new FolderAssetSource(files[0].DirectoryName!));
        if (generation != _reportGeneration || token.IsCancellationRequested)
        {
            await source.DisposeAsync();
            return;
        }
        _reportSession = source;
        var rows = files.Select(CreateReportEntry).ToArray();
        var initial = rows.FirstOrDefault(row => row.FileName.Equals("summary.txt", StringComparison.OrdinalIgnoreCase))
                      ?? rows[0];
        view.SetPresentationActive(_presentationActive && ReferenceEquals(SubTabView.SelectedItem, ReportsTab));
        await view.SetReportsAsync(source.Current, rows, initial);
    }

    private static SharedReportEntry CreateReportEntry(FileInfo file) => new(file.Name, file.Name,
        file.Extension.TrimStart('.').ToUpperInvariant(), (writer, token) => WriteCachedReport(file.FullName, writer, token))
    {
        SizeBytes = file.Length,
        OpenPreview = token => MappedFileByteSource.Open(file.FullName, token)
    };

    private static void WriteCachedReport(string path, TextWriter writer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var reader = File.OpenText(path);
        var buffer = new char[16 * 1024];
        int count;
        while ((count = reader.Read(buffer, 0, buffer.Length)) != 0)
        {
            token.ThrowIfCancellationRequested();
            writer.Write(buffer, 0, count);
        }
        token.ThrowIfCancellationRequested();
    }

    private void ResetReportsTab()
    {
        _reportGeneration++;
        _reportsReady = false;
        ReportsProgressBar.Visibility = Visibility.Collapsed;
        ReportsProgressBar.IsIndeterminate = false;
        ReportsPlaceholder.Text = Strings.Get("SingleFileTab_ReportsPlaceholder.Text");
        ReportsContent.Visibility = Visibility.Collapsed;
        ReportsPlaceholder.Visibility = Visibility.Visible;
        RetireReportGeneration();
    }

    private void RetireReportGeneration()
    {
        // Clearing immediately closes preview admission. The old immutable cache directory remains available to
        // any export already holding its snapshot lease, until its canceled operation and mapping retire.
        var cleared = _reportView?.SetReportsAsync(null, []) ?? Task.CompletedTask;
        var previous = _reportSession;
        _reportSession = null;
        _reportRetirement = Task.WhenAll(_reportRetirement, cleared,
            previous?.DisposeAsync().AsTask() ?? Task.CompletedTask);
    }

    private async Task RetireReportsForCloseAsync()
    {
        _reportGeneration++;
        await Task.WhenAll(_reportRetirement,
            _reportView?.DisposeAsync().AsTask() ?? Task.CompletedTask,
            _reportSession?.DisposeAsync().AsTask() ?? Task.CompletedTask);
        _reportView = null;
        _reportSession = null;
        ReportsContent.Content = null;
    }

    #endregion

    #region Report Export

    /// <summary>Exports the selected actual cache files byte-for-byte using the original native pickers.</summary>
    private async Task ExportReportsAsync(BrowserSnapshot snapshot, IReadOnlyList<SharedReportEntry> reports,
        CancellationToken token)
    {
        var workflowStatus = CaptureStatus();
        var cacheDirectory = new Uri(snapshot.Source.Id).LocalPath;
        try
        {
            if (reports.Count == 1)
            {
                var report = reports[0];
                var picker = new FileSavePicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
                picker.FileTypeChoices.Add(report.Type, [Path.GetExtension(report.FileName)]);
                picker.SuggestedFileName = report.FileName;
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
                var file = await picker.PickSaveFileAsync();
                if (file is null) return;
                token.ThrowIfCancellationRequested();
                await Task.Run(() => File.Copy(Path.Combine(cacheDirectory, report.FileName), file.Path, overwrite: true), token);
                workflowStatus?.SetStatus(Strings.GetFormat("Reports_Saved", file.Path));
                return;
            }

            var folderPicker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            folderPicker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(folderPicker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
            var folder = await folderPicker.PickSingleFolderAsync();
            if (folder is null) return;
            token.ThrowIfCancellationRequested();
            await Task.Run(() =>
            {
                foreach (var report in reports)
                {
                    token.ThrowIfCancellationRequested();
                    File.Copy(Path.Combine(cacheDirectory, report.FileName), Path.Combine(folder.Path, report.FileName), overwrite: true);
                }
            }, token);
            workflowStatus?.SetStatus(Strings.GetFormat("Reports_Exported", reports.Count, folder.Path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!token.IsCancellationRequested)
            {
                await ShowDialogAsync(Strings.Get("Reports_ExportFailedTitle"), error.Message, true);
            }
        }
    }

    #endregion
}
