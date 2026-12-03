using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Coverage;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Extraction;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Recovery;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Analysis methods: RunAnalysis*, ProcessPhase*, analysis orchestration
/// </summary>
public sealed partial class SingleFileTab
{
    // Monotonic floor for AnalysisProgressBar: the multi-phase load (scan â†’ BA2 localization â†’ typed
    // parse â†’ coverage) and DMP's Ã—0.8 scaling report through DIFFERENT sinks whose per-phase
    // percentages restart low, which made the bar visibly jump backwards. All writers go through
    // SetAnalysisProgress so the bar only ever advances until the next operation resets it.
    private double _analysisProgressFloor;

    // A classic install is analyzed and semantically loaded in ONE step -- there is no record
    // stream to scan separately, so ClassicGameAnalyzer synthesizes the collection directly. The
    // loaded result is stashed here for the parse phase that follows the shared plumbing.
    private UnifiedAnalysisResult? _pendingClassicResult;
    private Dictionary<int, DecodedFormData>? _pendingDecodedForms;

    // Temporary fields to pass save data from AnalyzeSaveFileAsync to the session
    private SaveFile? _pendingSaveData;

    private void SetAnalysisProgress(double value)
    {
        _analysisProgressFloor = Math.Max(_analysisProgressFloor, value);
        AnalysisProgressBar.Value = _analysisProgressFloor;
    }

    private void ResetAnalysisProgress()
    {
        _analysisProgressFloor = 0;
        AnalysisProgressBar.Value = 0;
    }

    #region Dependency Checking

    private async Task CheckDependenciesAsync()
    {
        if (DependencyChecker.CarverDependenciesShown) return;
        await Task.Delay(100);
        var result = DependencyChecker.CheckCarverDependencies();
        if (!result.AllAvailable)
        {
            DependencyChecker.CarverDependenciesShown = true;
            await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);
        }
    }

    #endregion

    #region Extraction

    private async void ExtractButton_Click(object sender, RoutedEventArgs e)
    {
        var filePath = MinidumpPathTextBox.Text;
        var outputPath = OutputPathTextBox.Text;
        if (_analysisResult == null || string.IsNullOrEmpty(outputPath)) return;
        try
        {
            SetPipelinePhase(AnalysisPipelinePhase.Extracting);
            // Extraction updates row statuses even when Raw has not been opened yet.
            EnsureDeferredRawFileTable();
            var types = FileTypeMapping
                .GetSignatureIds(_fileTypeCheckboxes.Where(kvp => kvp.Value.IsChecked == true).Select(kvp => kvp.Key))
                .ToList();
            var opts = new ExtractionOptions
            {
                OutputPath = outputPath,
                ConvertDdx = ConvertDdxCheckBox.IsChecked == true,
                SaveAtlas = SaveAtlasCheckBox.IsChecked == true,
                Verbose = VerboseCheckBox.IsChecked == true,
                FileTypes = types,
                PcFriendly = true,
                GenerateEsmReports = true
            };
            ResetAnalysisProgress(); // extraction is its own operation â€” restart the monotonic floor
            var progress = new Progress<ExtractionProgress>(p => DispatcherQueue.TryEnqueue(() =>
            {
                AnalysisProgressBar.IsIndeterminate = false;
                SetAnalysisProgress(p.PercentComplete);
            }));
            var analysisData = _analysisResult;
            var summary = await Task.Run(() => MinidumpExtractor.Extract(filePath, opts, progress, analysisData));

            foreach (var entry in _allCarvedFiles.Where(x => summary.ExtractedOffsets.Contains(x.Offset)))
            {
                if (summary.FailedConversionOffsets.Contains(entry.Offset))
                {
                    entry.Status = ExtractionStatus.Failed;
                }
                else
                {
                    // A file the dump only partly contains is extracted, but not complete. Showing
                    // it as a plain success hid every gapped asset behind a green checkmark.
                    entry.Status = entry.IsAnalysisTruncated
                        ? ExtractionStatus.Partial
                        : ExtractionStatus.Extracted;
                }
            }

            foreach (var entry in _allCarvedFiles.Where(x => summary.ExtractedModuleOffsets.Contains(x.Offset)))
            {
                entry.Status = ExtractionStatus.Extracted;
            }

            var msg = $"Extraction complete!\n\nFiles extracted: {summary.TotalExtracted}\n";
            if (summary.ModulesExtracted > 0) msg += $"Modules extracted: {summary.ModulesExtracted}\n";
            if (summary.ScriptsExtracted > 0)
            {
                msg +=
                    $"Scripts extracted: {summary.ScriptsExtracted} ({summary.ScriptQuestsGrouped} quests grouped)\n";
            }

            if (summary.DdxConverted > 0 || summary.DdxFailed > 0)
            {
                msg += $"\nDDX conversion: {summary.DdxConverted} ok, {summary.DdxFailed} failed (PC-friendly)";
            }

            if (summary.EsmReportGenerated)
            {
                msg += "\nESM report: generated";
            }

            if (summary.HeightmapsExported > 0)
            {
                msg += $"\nHeightmaps: {summary.HeightmapsExported} exported";
            }

            if (summary.RuntimeTexturesExported > 0)
            {
                msg += $"\nRuntime textures: {summary.RuntimeTexturesExported} exported as DDS";
            }

            if (summary.RuntimeMeshesExported > 0)
            {
                msg += $"\nRuntime meshes: {summary.RuntimeMeshesExported} exported as OBJ";
            }

            await ShowDialogAsync("Extraction Complete", msg + $"\n\nOutput: {outputPath}");
        }
        catch (Exception ex)
        {
            await ShowDialogAsync("Extraction Failed", $"{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}",
                true);
        }
        finally
        {
            SetPipelinePhase(AnalysisPipelinePhase.Idle);
        }
    }

    #endregion

    #region Save File Browser

    private async Task PopulateSaveBrowserAsync()
    {
        var workflowStatus = CaptureStatus();
        if (_session.SaveData == null || _session.DecodedForms == null) return;

        // Prevent double-population
        if (DataBrowserContent.Visibility == Visibility.Visible) return;

        // The source this build belongs to: a replacement during the build retires it (NAV-AUTHORITY).
        var sourceGeneration = _navAuthority.SourceGeneration;
        ParseProgressBar.Visibility = Visibility.Visible;
        ParseProgressBar.IsIndeterminate = true;
        RuntimeLocalization.SetRaw(ParseStatusText, TextBlock.TextProperty, "Building save records tree...");
        workflowStatus?.SetStatus("Building save records tree...");

        try
        {
            var save = _session.SaveData;
            var decodedForms = _session.DecodedForms;
            var resolver = _session.EffectiveResolver;
            var subtitles = _session.EffectiveSubtitles;

            // Build tree on background thread (with optional enrichment from supplementary data)
            var tree = await Task.Run(() => SaveBrowserTreeBuilder.BuildTree(save, decodedForms, resolver, subtitles));
            if (sourceGeneration != _navAuthority.SourceGeneration)
            {
                return; // another source replaced this one during the build: publish nothing
            }

            _esmBrowserTree = tree;
            _placementIndex = null;
            _factionMembersIndex = null;
            _raceLookup = null;
            _usageIndex = null;
            _flatListBuilt = false;

            workflowStatus?.SetStatus("Loading tree view...");

            // Add nodes to tree (must be on UI thread)
            // Only show chevrons for nodes that actually have children
            EsmTreeView.RootNodes.Clear();
            foreach (var node in tree)
            {
                var hasChildren = node.Children.Count > 0 || node.HasUnrealizedChildren;
                var treeNode = new TreeViewNode { Content = node, HasUnrealizedChildren = hasChildren };
                EsmTreeView.RootNodes.Add(treeNode);
            }

            DataBrowserPlaceholder.Visibility = Visibility.Collapsed;
            DataBrowserContent.Visibility = Visibility.Visible;

            // Build FormID navigation index for save data. Inputs captured on the UI thread
            // (resolver above; the save tree has no placement/usage/race/faction indexes).
            var navRecords = _session.SemanticResult;
            var navGeneration = Volatile.Read(ref _navIndexGeneration);
            _formIdBuildTask = Task.Run(() =>
            {
                BuildFormIdNodeIndex(tree, navRecords, resolver,
                    placementIndex: null, usageIndex: null, raceLookup: null,
                    factionMembersIndex: null, navGeneration);
                DispatcherQueue.TryEnqueue(() => workflowStatus?.SetStatus(""));
            });
        }
        finally
        {
            // A replaced source's placeholder and status belong to the new source (ResetDataBrowser reset them).
            if (sourceGeneration == _navAuthority.SourceGeneration)
            {
                ParseProgressBar.Visibility = Visibility.Collapsed;
                ParseProgressBar.IsIndeterminate = false;
                RuntimeLocalization.SetRaw(ParseStatusText, TextBlock.TextProperty, "");
                workflowStatus?.SetStatus("");
            }
        }
    }

    #endregion

    #region Analysis Pipeline

    private sealed record FileAnalysisArtifacts(AnalysisResult Result, byte[]? EsmFileBuffer);

    private async Task<FileAnalysisArtifacts> RunFileAnalysisWithArtifactsAsync(
        string filePath, AnalysisFileType fileType, IProgress<AnalysisProgress> progress,
        CancellationToken cancellationToken)
    {
        switch (fileType)
        {
            case AnalysisFileType.EsmFile:
            {
                var verbose = VerboseCheckBox.IsChecked == true;
                var artifacts = _mountedPlugin is { } mounted
                    ? await EsmFileAnalyzer.AnalyzeMountedWithArtifactsAsync(mounted.Identity, mounted.OpenRead,
                        progress, verbose, cancellationToken)
                    : await EsmFileAnalyzer.AnalyzeWithArtifactsAsync(filePath, progress, verbose, cancellationToken);
                return new FileAnalysisArtifacts(artifacts.Result, artifacts.FileBuffer);
            }
            case AnalysisFileType.Minidump:
            {
                var result = await SemanticFileLoader.AnalyzeOnlyAsync(
                    filePath,
                    new SemanticFileLoadOptions
                    {
                        FileType = fileType,
                        AnalysisProgress = progress,
                        GapRecovery = DmpGapRecoveryOptions.DiscoverOnly
                    }, cancellationToken);
                return new FileAnalysisArtifacts(result, null);
            }
            case AnalysisFileType.SaveFile:
            {
                var result = await AnalyzeSaveFileAsync(filePath, progress, cancellationToken);
                return new FileAnalysisArtifacts(result, null);
            }
            case AnalysisFileType.ClassicGameData:
            {
                // No separate scan phase exists for an install: the classic analyzer produces the
                // finished record collection, so load it here and hand the parse phase the result.
                var unified = await SemanticFileLoader.LoadAsync(
                    filePath,
                    new SemanticFileLoadOptions { FileType = fileType }, cancellationToken);
                _pendingClassicResult = unified;
                return new FileAnalysisArtifacts(unified.RawResult, null);
            }
            default:
                throw new NotSupportedException($"Unknown file type: {filePath}");
        }
    }

    private async Task<UnifiedAnalysisResult> LoadSemanticResultAsync(
        IProgress<(int percent, string phase)> reconProgress,
        byte[]? esmFileBuffer,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_pendingClassicResult != null)
        {
            // The analysis phase already produced the finished collection; re-running the loader
            // here would re-read the whole install for no gain.
            var classic = _pendingClassicResult;
            _pendingClassicResult = null;
            return classic;
        }

        var filePath = _session.FilePath!;
        var fileType = _session.FileType;
        var analysis = _analysisResult!;
        var options = new SemanticFileLoadOptions { FileType = fileType, ParseProgress = reconProgress };
        var loaded = await Task.Run(() => fileType == AnalysisFileType.EsmFile && esmFileBuffer != null
            ? SemanticFileLoader.LoadFromAnalysisResult(filePath, analysis, fileType, options,
                new ByteArrayMemoryAccessor(esmFileBuffer), esmFileBuffer.LongLength, cancellationToken)
            : SemanticFileLoader.LoadFromAnalysisResult(filePath, analysis, fileType, options, cancellationToken),
            cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            // The result owns terrain and mapped files until the shared task publishes it.
            loaded.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return loaded;
    }

    private async Task<AnalysisResult> AnalyzeSaveFileAsync(string filePath, IProgress<AnalysisProgress> progress,
        CancellationToken cancellationToken)
    {
        var (save, decodedForms, result) = await SingleFileAnalysisHelper.AnalyzeSaveFileAsync(
            filePath, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _pendingSaveData = save;
        _pendingDecodedForms = decodedForms;
        return result;
    }

    private async Task RunSemanticParsePipelineAsync(
        byte[]? esmFileBuffer,
        EsmLoadProfile? profile,
        CancellationToken cancellationToken,
        bool refreshCarvedFiles)
    {
        var workflowStatus = CaptureStatus();
        SetPipelinePhase(AnalysisPipelinePhase.Parsing);
        workflowStatus?.SetStatusResource(_session.IsEsmFile
            ? "Status_ParsingEsmRecords"
            : "Status_ParsingRecords");

        var reconProgress = new Progress<(int percent, string phase)>(p =>
            DispatcherQueue.TryEnqueue(() =>
            {
                if (cancellationToken.IsCancellationRequested) return;
                SetAnalysisProgress(80 + p.percent * 0.15);
                workflowStatus?.SetStatus(p.phase is "Complete" or "Analysis Complete"
                    ? "Finalizing semantic data..."
                    : p.phase);
            }));

        var actorService = _npcBrowserService;
        var semanticLoadTask = _semanticLoadTask = profile == null
            ? LoadSemanticResultAsync(reconProgress, esmFileBuffer, cancellationToken)
            : profile.TimeAsync("Semantic parse", () =>
                LoadSemanticResultAsync(reconProgress, esmFileBuffer, cancellationToken));

        var loaded = await semanticLoadTask;
        if (cancellationToken.IsCancellationRequested || !ReferenceEquals(semanticLoadTask, _semanticLoadTask))
        {
            // If another waiter already adopted this result, its resources belong to the session.
            loaded.Dispose();
            if (ReferenceEquals(semanticLoadTask, _semanticLoadTask)) _semanticLoadTask = null;
            cancellationToken.ThrowIfCancellationRequested();
            return;
        }

        // A Records-tab waiter can finish first. Adopting twice would close its live terrain mapping.
        if (!ReferenceEquals(_session.SemanticResult, loaded.Records))
        {
            if (profile == null) _session.AdoptSemanticSession(loaded);
            else profile.Time("Session adoption", () => _session.AdoptSemanticSession(loaded));
        }

        if (_session.SemanticResult != null)
        {
            // Structural actor rows can publish before races are parsed. Refresh their bound text
            // only for the same opening; artwork and actor selection remain unchanged.
            if (!_npcViewerDisposed && ReferenceEquals(semanticLoadTask, _semanticLoadTask) &&
                ReferenceEquals(actorService, _npcBrowserService))
            {
                _actorGallery?.RefreshText();
            }

            // TESForm struct regions are added by the core pipeline (PostProcessMetadataAsync).
            // Terrain mesh regions depend on semantic parse enrichment, so add them here.
            if (profile == null)
            {
                SingleFileAnalysisHelper.AddRuntimeTerrainMeshRegions(_analysisResult!);
            }
            else
            {
                profile.Time("Runtime metadata", () =>
                    SingleFileAnalysisHelper.AddRuntimeTerrainMeshRegions(_analysisResult!));
            }

            if (refreshCarvedFiles)
            {
                RefreshRawFileTable(profile);
            }

            // Emit BSStringT read diagnostics (visible in VS Output window)
            var bsReport = BSStringDiagnostics.GetReport();
            System.Diagnostics.Debug.WriteLine("[BSStringT Diagnostics]\n" + bsReport);

            // Scan-intermediate release (RefrRecords/NameReferences) now happens inside
            // SemanticFileLoader for every ESM load path, not just this tab.
        }
    }

    private async Task RunCoverageAnalysisAsync()
    {
        var workflowStatus = CaptureStatus();
        try
        {
            SetPipelinePhase(AnalysisPipelinePhase.Coverage);
            workflowStatus?.SetStatusResource("Status_RunningCoverageAnalysis");
            SetAnalysisProgress(96);
            _session.CoverageResult = await Task.Run(() =>
                CoverageAnalyzer.Analyze(_session.AnalysisResult!, _session.Accessor!));

            if (_session.CoverageResult.Error == null)
            {
                await HexViewer.AddCoverageGapRegionsAsync(
                    _session.CoverageResult,
                    _session.AnalysisResult?.RecoverableGapCandidates);
            }
        }
        catch (Exception coverageEx)
        {
            workflowStatus?.SetStatusResource("Status_CoverageAnalysisFailed", coverageEx.Message);
        }
    }

    #endregion

    #region Semantic Parse

    /// <summary>
    ///     Safety guard: ensures semantic parse is complete before proceeding.
    ///     Under the unified flow, parsing completes eagerly during AnalyzeButton_Click,
    ///     so this should return immediately. Retained as a guard for edge cases.
    /// </summary>
    private async Task EnsureSemanticParseAsync()
    {
        var workflowStatus = CaptureStatus();
        if (_session.SemanticResult != null) return;
        if (_semanticLoadTask is not { } loadTask) return;

        try
        {
            var loaded = await loadTask;
            // A source replaced during the wait retired this task (ResetSubTabs): never adopt the old source's
            // records into the session the new source reopened.
            if (!ReferenceEquals(loadTask, _semanticLoadTask))
            {
                return;
            }

            if (_session.SemanticResult == null)
            {
                _session.AdoptSemanticSession(loaded);
            }

            if (_session.SemanticResult != null)
            {
                workflowStatus?.SetStatusResource("Status_ParsedRecords", _session.SemanticResult.TotalRecordsParsed);
            }
        }
        catch (OperationCanceledException) when (loadTask.IsCanceled)
        {
            // Closing or replacing a source ends every waiter on the same parse.
        }
        catch (Exception ex)
        {
            // A retired source's failure is not this document's to report (nothing is shown for a superseded wait).
            if (ReferenceEquals(loadTask, _semanticLoadTask))
            {
                await ShowDialogAsync(Strings.Dialog_ParseFailed_Title,
                    $"{ex.GetType().Name}: {ex.Message}", true);
            }
        }
    }

    /// <summary>
    ///     In-flight data-browser populate, for single-flighting. "View in Records" switches to the
    ///     Records tab (whose SelectionChanged auto-populate fires) and then calls
    ///     <see cref="PopulateDataBrowserAsync" /> itself because the tree is still null â€” without
    ///     this, the two concurrent builds doubled seconds of work AND raced last-writer-wins on
    ///     _esmBrowserTree/_formIdNodeIndex, so the FormID index could reference nodes from the
    ///     losing tree and the navigation silently no-op'd after the wait.
    /// </summary>
    private Task? _populateDataBrowserTask;

    private Task PopulateDataBrowserAsync()
    {
        Core.Diagnostics.Logger.Instance.Debug(
            "[Records] populate requested: inFlight={0} treeBuilt={1}",
            _populateDataBrowserTask is { IsCompleted: false }, _esmBrowserTree != null);

        if (_populateDataBrowserTask is { IsCompleted: false } inFlight) return inFlight;
        if (_esmBrowserTree != null) return Task.CompletedTask; // already built for this session state
        var task = PopulateDataBrowserCoreAsync();
        _populateDataBrowserTask = task;
        return task;
    }

    private async Task PopulateDataBrowserCoreAsync()
    {
        var workflowStatus = CaptureStatus();
        if (_session.SemanticResult == null) return;

        // The source this build belongs to: a replacement during the build retires it (NAV-AUTHORITY).
        var sourceGeneration = _navAuthority.SourceGeneration;
        ParseProgressBar.Visibility = Visibility.Visible;
        ParseProgressBar.IsIndeterminate = true;
        RuntimeLocalization.SetText(ParseStatusText, "Status_BuildingDataBrowserTree");
        workflowStatus?.SetStatusResource("Status_BuildingDataBrowserTree");

        string? populateError = null;

        try
        {
            var primaryResult = _session.SemanticResult;
            var selectedView = await GetSelectedLoadOrderViewAsync();
            if (sourceGeneration != _navAuthority.SourceGeneration)
            {
                return; // another source replaced this one: publish nothing
            }

            // Snapshot UI-thread-owned state HERE: LoadOrder.Entries is a UI-mutated
            // ObservableCollection and the resolver getter enumerates it, so neither may be touched
            // from the worker below.
            // Full path, not just the name: the mapper reads this file's MAST list to place its
            // masters on the slots its own raw FormIDs already name (Tes4LoadOrderFormIdMapper).
            var primaryFilePath = _session.IsEsmFile ? _session.FilePath : null;
            var primaryMasters = _session.AnalysisResult?.MountedPluginMasters;
            var loadOrderEntries = _session.LoadOrder.Entries.ToList();
            var resolver = _session.EffectiveResolver ?? _session.Resolver;
            var recoverableGaps = _session.AnalysisResult?.RecoverableGapCandidates;
            var browserSourcePath = _session.FilePath;
            var placementSources = new List<PlacementBrowserSource>();
            if (_session.AnalysisResult is { EsmRecords: not null } primaryAnalysis && _session.FilePath is { } sourcePath)
            {
                placementSources.Add(PlacementBrowserCatalog.FromSnapshot(sourcePath, _session.FileType,
                    primaryAnalysis, primaryResult, _session.Resolver ?? Core.Formats.Esm.Export.Support.FormIdResolver.Empty));
            }
            if (selectedView != null)
            {
                foreach (var entry in loadOrderEntries.Where(e => e.SelectionEvidence != null && e.Records != null &&
                    !Path.GetFullPath(e.FilePath).Equals(Path.GetFullPath(primaryFilePath!), StringComparison.OrdinalIgnoreCase)))
                {
                    placementSources.Add(PlacementBrowserCatalog.FromSnapshot(entry.FilePath, entry.FileType,
                        entry.MountedAnalysis ?? new AnalysisResult { FilePath = entry.FilePath, FileSize = new FileInfo(entry.FilePath).Length,
                            EsmRecords = entry.SelectionEvidence }, entry.Records!, entry.Resolver ?? Core.Formats.Esm.Export.Support.FormIdResolver.Empty));
                }
            }

            // Progress callback for status updates
            var progress = new Progress<string>(status =>
                DispatcherQueue.TryEnqueue(() =>
                {
                    // A replaced source's worker never writes into the new source's placeholder (NAV-AUTHORITY).
                    if (sourceGeneration != _navAuthority.SourceGeneration)
                    {
                        return;
                    }

                    RuntimeLocalization.SetText(ParseStatusText, status);
                    workflowStatus?.SetStatusResource(status);
                }));

            // Build the merged view + tree + lookup indexes on a background thread. The load-order
            // merge/rebase used to run on the UI thread before the Task.Run â€” seconds of hard freeze
            // with a DLC-sized load order, doubled by the pre-single-flight double populate.
            var (tree, placements, usageIndex, factionMembers, raceLookup, semanticResult) =
                await Task.Run(() =>
                {
                    // Merge load order records so DLC content appears in the browser. An ESM/ESP primary's
                    // MAST list anchors the slots, so entries land where its raw FormIDs already point.
                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: merge");
                    var loadOrderRecords = selectedView == null
                        ? LoadOrder.BuildMergedRecordsFrom(loadOrderEntries, primaryFilePath, primaryMasters) : null;
                    var merged = selectedView?.Records ?? (loadOrderRecords != null
                        ? loadOrderRecords.MergeWith(primaryResult)
                        : primaryResult);
                    if (selectedView == null && merged.IsTes3)
                    {
                        // Morrowind: the plugin file of each load stamp (the primary 0x00, entry i at i + 1), so a
                        // replaced INFO's view can name the plugin that replaced it.
                        Core.Formats.Tes3.Tes3PluginNames.Register(merged,
                        [
                            Path.GetFileName(browserSourcePath ?? ""),
                            .. loadOrderEntries.Select(entry => entry.DisplayName)
                        ]);
                    }

                    ((IProgress<string>)progress).Report("Status_BuildingCategoryTree");
                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: buildTree");
                    var builtTree = EsmBrowserTreeBuilder.BuildTree(merged, resolver);
                    EsmBrowserTreeBuilder.AppendPlacements(builtTree,
                        PlacementBrowserCatalog.Create(placementSources, selectedView), browserSourcePath);
                    EsmBrowserTreeBuilder.AppendRecoverableGapCategory(builtTree, recoverableGaps);

                    // Build reverse placement index for Count (base FormID â†’ world placements)
                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: placements");
                    var placementIndex = merged.BuildBaseToPlacementsMap();

                    // Build reverse usage index for GECK-style Use (scripts, lists, containers, packages)
                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: formUsage");
                    var formUsageIndex = FormUsageIndex.Build(merged);

                    // Build reverse faction index (faction FormID â†’ NPC/creature members)
                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: factions");
                    var factionIndex = merged.BuildFactionMembersIndex();

                    // Build race lookup for FaceGen slider computation in property panels
                    var races = merged.Races.Count > 0
                        ? (IReadOnlyDictionary<uint, RaceRecord>)merged.Races
                            .DistinctBy(r => r.FormId)
                            .ToDictionary(r => r.FormId)
                        : null;

                    ((IProgress<string>)progress).Report("Status_SortingRecords");
                    EsmBrowserTreeBuilder.SortRecordChildren(builtTree, EsmBrowserTreeBuilder.RecordSortMode.Name);

                    Core.Diagnostics.Logger.Instance.Debug("[Records] step: workerDone");
                    return (builtTree, placementIndex, formUsageIndex, factionIndex, races, merged);
                });

            if (sourceGeneration != _navAuthority.SourceGeneration)
            {
                return; // another source replaced this one during the build: publish nothing
            }

            Core.Diagnostics.Logger.Instance.Debug("[Records] worker returned; building tree view");
            _esmBrowserTree = tree;
            _placementIndex = placements;
            _usageIndex = usageIndex;
            _factionMembersIndex = factionMembers;
            _raceLookup = raceLookup;
            _flatListBuilt = false;

            workflowStatus?.SetStatusResource("Status_BuildingTreeView");

            // Add category nodes to tree with chevrons (must be on UI thread)
            EsmTreeView.RootNodes.Clear();
            foreach (var node in _esmBrowserTree)
            {
                // Always show chevron for categories (they always have children)
                var treeNode = new TreeViewNode { Content = node, HasUnrealizedChildren = true };
                EsmTreeView.RootNodes.Add(treeNode);
            }

            Core.Diagnostics.Logger.Instance.Debug("[Records] populate COMPLETE");
            DataBrowserPlaceholder.Visibility = Visibility.Collapsed;
            DataBrowserContent.Visibility = Visibility.Visible;
            workflowStatus?.SetStatusResource("Status_BuildingNavIndex");

            // Pre-build FormID navigation index in the background (avoids delay on first link click)
            // Tracked via _formIdBuildTask so NavigateToFormId can await it if needed.
            // All inputs are captured HERE on the UI thread: the resolver getter enumerates
            // LoadOrder.Entries (UI-thread-mutated), and re-reading instance fields mid-task
            // would race a reload swapping them. The generation token lets ResetNavigation
            // invalidate this build if a reload/load-order change orphans it.
            var navGeneration = Volatile.Read(ref _navIndexGeneration);
            _formIdBuildTask = Task.Run(() =>
            {
                BuildFormIdNodeIndex(
                    tree, semanticResult, resolver,
                    placements, usageIndex, raceLookup, factionMembers,
                    navGeneration);
                DispatcherQueue.TryEnqueue(() => workflowStatus?.SetStatus(""));
            });
        }
        catch (Exception ex)
        {
            // âš  This method was try/finally with NO catch, and the finally blanked both status
            // lines. A populate that threw therefore left the placeholder up and the status bar
            // empty â€” pixel-identical to "nothing was loaded". That is exactly how a real failure
            // here went unnoticed while 9,365 parsed records sat in memory the whole time.
            Core.Diagnostics.Logger.Instance.Error(
                "[Records] populate FAILED: {0}: {1}{2}{3}",
                ex.GetType().Name, ex.Message, Environment.NewLine, ex.StackTrace);
            populateError = $"Could not build the record browser: {ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            // A replaced source's placeholder belongs to the new source (ResetDataBrowser reset it).
            if (sourceGeneration == _navAuthority.SourceGeneration)
            {
                ParseProgressBar.Visibility = Visibility.Collapsed;
                ParseProgressBar.IsIndeterminate = false;
                RuntimeLocalization.SetRaw(ParseStatusText, TextBlock.TextProperty, populateError ?? "");
            }

            // The background nav-index build owns its captured status reporter past this method's end (it sets
            // "Building navigation indexâ€¦" above and clears it itself when done) â€” blanket-clearing
            // here erased that status instantly, leaving the long index wait with no feedback.
            if (sourceGeneration == _navAuthority.SourceGeneration && _formIdBuildTask is null or { IsCompleted: true })
            {
                workflowStatus?.SetStatus("");
            }
        }
    }

    #endregion

    #region Carved Files and Auto-Population

    /// <summary>The exact opening whose Raw rows have not yet been projected; no file or task is owned.</summary>
    private AnalysisResult? _deferredRawFileList;

    /// <summary>Defers hidden ESM row projection; dumps and explicitly demanded Raw rows remain eager.</summary>
    /// <param name="profile">Optional existing analysis-stage timing recorder.</param>
    /// <param name="force">True when Raw or extraction needs the current rows immediately.</param>
    private void RefreshRawFileTable(EsmLoadProfile? profile = null, bool force = false)
    {
        if (_analysisResult is null) return;
        if (!force && _session.IsEsmFile && !ReferenceEquals(SubTabView.SelectedItem, RawViewTab))
        {
            _deferredRawFileList = _analysisResult;
            profile?.AddStage("Raw rows and filters deferred", TimeSpan.Zero);
            return;
        }

        if (profile is null)
        {
            RefreshCarvedFilesList();
            BuildResultsFilterCheckboxes();
        }
        else
        {
            profile.Time("Carved file list", RefreshCarvedFilesList);
            profile.Time("Filter UI", BuildResultsFilterCheckboxes);
        }

        _deferredRawFileList = null;
    }

    /// <summary>Projects only the current opening's deferred table, synchronously on the UI thread.</summary>
    private void EnsureDeferredRawFileTable()
    {
        if (_deferredRawFileList is not { } pending) return;
        if (_retirement?.IsStopping == true || !ReferenceEquals(pending, _analysisResult) ||
            !ReferenceEquals(pending, _session.AnalysisResult))
        {
            _deferredRawFileList = null;
            return;
        }

        RefreshRawFileTable(force: true);
    }

    private void RefreshCarvedFilesList()
    {
        if (_analysisResult == null) return;

        _allCarvedFiles.Clear();
        _allCarvedFiles.AddRange(SingleFileAnalysisHelper.BuildCarvedFileList(
            _analysisResult, isEsmFile: _session.IsEsmFile));
        _carvedFiles.ReplaceAll(_allCarvedFiles);
    }

    private async Task AutoPopulateCurrentTabAsync(object? selectedTab)
    {
        if (_session.IsSaveFile)
        {
            if (ReferenceEquals(selectedTab, DataBrowserTab) && _session.SaveData != null)
            {
                await PopulateSaveBrowserAsync();
            }
            else if (_exploreHost && ReferenceEquals(selectedTab, WorldMapTab) && !_session.WorldMapPopulated)
            {
                _tasks.Post("populate-worldmap", PopulateWorldMapAsync);
            }

            return;
        }

        // A classic install takes the Actors tab over entirely, exactly as the selection handler
        // does. It has to be repeated here because ConfigureSubTabsForFileType runs while the
        // phase is still Scanning, so every SelectionChanged it raises early-returns â€” analyzing
        // with Actors already selected would otherwise leave the panel stale until the user
        // clicked away and back.
        if (ReferenceEquals(selectedTab, NpcBrowserTab) && TryShowClassicActors(_session.FileType))
        {
            return;
        }

        Core.Diagnostics.Logger.Instance.Debug(
            "[AutoPopulate] tab={0} browsable={1} semantic={2}",
            selectedTab switch
            {
                _ when ReferenceEquals(selectedTab, DataBrowserTab) => "Records",
                _ when ReferenceEquals(selectedTab, SummaryTab) => "Summary",
                _ when ReferenceEquals(selectedTab, DialogueViewerTab) => "Dialogue",
                _ when ReferenceEquals(selectedTab, NpcBrowserTab) => "Actors",
                null => "(null)",
                _ => "(other)"
            },
            _session.HasBrowsableRecords,
            _session.SemanticResult != null);

        if (!_session.HasBrowsableRecords) return;

        var selected = selectedTab;

        if (ReferenceEquals(selected, SummaryTab) && !_session.RecordBreakdownPopulated &&
            _session.SemanticResult != null)
        {
            PopulateRecordBreakdown();
        }
        else if (ReferenceEquals(selected, DataBrowserTab))
        {
            ParseButton_Click(this, new RoutedEventArgs());
        }
        else if (ReferenceEquals(selected, DialogueViewerTab))
        {
            _tasks.Post("populate-dialogue", PopulateDialogueViewerAsync);
        }
        else if (ReferenceEquals(selected, WorldMapTab) && _session.HasEsmRecords && !_session.WorldMapPopulated)
        {
            _tasks.Post("populate-worldmap", PopulateWorldMapAsync);
        }
        else if (ReferenceEquals(selected, NpcBrowserTab) && _session.HasEsmRecords)
        {
            _tasks.Post("populate-npcs", PopulateNpcBrowserAsync);
        }
        else if (ReferenceEquals(selected, ReportsTab) && _session.HasEsmRecords)
        {
            await _tasks.RunExclusiveAsync("generate-reports", GenerateReportsAsync);
        }
    }

    #endregion
}
