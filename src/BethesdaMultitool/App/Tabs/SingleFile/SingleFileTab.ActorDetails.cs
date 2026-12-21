using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Displays authored statistics and inventory independently of the native actor renderer.</summary>
public sealed partial class SingleFileTab
{
    private ActorInspector? _actorInspector;
    private RecordCollection? _actorUseCountSource;
    private Task<Dictionary<uint, int>>? _actorUseCounts;
    private ActorInspector? _actorGeneratedInspector;
    private ActorInspection? _actorGeneratedInspection;
    private ActorInspection? _actorDisplayedInspection;
    private ActorInspector? _actorDisplayedInspector;
    private CancellationTokenSource? _actorDetailCts;
    private long _actorDetailGeneration;
    private SchemaActorDetailRequest? _actorDetailRequest;
    private SchemaActorDetailRequest? _actorDisplayedRequest;
    private SchemaActorDetailRequest? _actorSchemaPreviewIntent;

    private sealed record SchemaActorDetailRequest(uint FormId, ActorInspector Inspector,
        RecordCollection Records, ushort? Level, uint? Seed);

    private bool IsActorInventoryGenerationPending => _actorDetailRequest?.Seed is not null &&
        _actorDetailCts is { IsCancellationRequested: false };

    private bool HasActorInventoryPreviewIntent => _actorSchemaPreviewIntent is not null || _actorGeneratedInspection is not null;

    // A refused tool preview must not silently export or compose an authored outfit instead.
    private bool IsActorInventoryPreviewBlocked => IsActorInventoryGenerationPending ||
        (_actorSchemaPreviewIntent is not null && _actorGeneratedInspection?.Generation is null);

    /// <summary>Reuses the existing section captions and selects Display only on the first mount.</summary>
    private void ActorDetailsSelector_Loaded(object sender, RoutedEventArgs e)
    {
        RuntimeLocalization.Set(ActorDisplayPanelItem, SelectorBarItem.TextProperty, "ActorDetails_Display.Header");
        RuntimeLocalization.Set(ActorStatisticsPanelItem, SelectorBarItem.TextProperty, "ActorDetails_Statistics.Header");
        RuntimeLocalization.Set(ActorInventoryPanelItem, SelectorBarItem.TextProperty, "ActorDetails_Inventory.Header");
        ActorDetailsSelector.SelectedItem ??= ActorDisplayPanelItem;
    }

    /// <summary>Switches retained actor detail panels without recreating their controls or selection state.</summary>
    private void ActorDetailsSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var statistics = sender.SelectedItem == ActorStatisticsPanelItem;
        var inventory = sender.SelectedItem == ActorInventoryPanelItem;
        ActorDisplayPanel.Visibility = !statistics && !inventory ? Visibility.Visible : Visibility.Collapsed;
        ActorStatisticsPanel.Visibility = statistics ? Visibility.Visible : Visibility.Collapsed;
        ActorInventoryPanel.Visibility = inventory ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Binds an actor inspector to the exact selected view or standalone plugin parse supplying its records.</summary>
    /// <param name="records">The current session collection; mismatched snapshots receive no source claims.</param>
    /// <returns>An inspector with explicit evidence, preserving unknown provenance for captures.</returns>
    private ActorInspector CreateActorInspector(RecordCollection records)
    {
        ActorSourceIdentity identity;
        if (_session.FileType == AnalysisFileType.EsmFile && _session.LoadOrder.SelectedView is { } selected &&
            ReferenceEquals(records, selected.Records))
        {
            identity = ActorSourceIdentity.FromSelectedView(selected);
        }
        else
        {
            identity = new ActorSourceIdentity
            {
                IsPartialCapture = _session.FileType == AnalysisFileType.Minidump,
                // The GUI parse snapshot does not retain a standalone plugin's master list.
                ResolveDefiningPlugin = static _ => null
            };
            if (_session.FileType == AnalysisFileType.EsmFile && ReferenceEquals(records, _session.SemanticResult) &&
                _session.FilePath is { } sourcePath)
            {
                identity = (identity with { PrimaryFileName = Path.GetFileName(sourcePath) })
                    .WithPluginRecordSource(_session.AnalysisResult?.EsmRecords);
            }
        }
        return new ActorInspector(records, identity);
    }

    /// <summary>
    ///     Binds the inspector to records that arrived after the browser was published, then refreshes the selected
    ///     actor's statistics and inventory.
    /// </summary>
    private void BindActorInspectorToParsedRecords()
    {
        if (!ActorInspectorBinding.NeedsBinding(_actorInspector, _session.EffectiveRecords)) return;
        _actorInspector = CreateActorInspector(_session.EffectiveRecords!);
        _ = RefreshActorUseCountAsync(SelectedNpc);
        UpdateActorDetails();
        RefreshNpcInteractionState();
    }

    /// <summary>Counts authored actor placements once per parsed plugin selection.</summary>
    private async Task RefreshActorUseCountAsync(NpcListItem? actor)
    {
        NpcUseCount.Visibility = Visibility.Collapsed;
        var records = _session.FileType == AnalysisFileType.EsmFile &&
            (_session.LoadOrder.Entries.Count == 0 || _session.LoadOrder.SelectedView is not null)
            ? _session.EffectiveRecords : null;
        if (actor is null || records is not { IsTes3: false, Cells.Count: > 0 })
        {
            if (records is null)
            {
                _actorUseCountSource = null;
                _actorUseCounts = null;
            }
            return;
        }

        if (!ReferenceEquals(records, _actorUseCountSource) || _actorUseCounts is null)
        {
            _actorUseCountSource = records;
            _actorUseCounts = Task.Run(() => records.Cells.SelectMany(cell => cell.PlacedObjects)
                .Where(placed => placed.RecordType is "ACHR" or "ACRE")
                .CountBy(placed => placed.BaseFormId).ToDictionary());
        }

        var count = (await _actorUseCounts).GetValueOrDefault(actor.FormId);
        if (!_npcViewerDisposed && ReferenceEquals(records, _session.EffectiveRecords) && IsCurrentNpcSelection(actor))
        {
            RuntimeLocalization.SetText(NpcUseCount, "ActorDetails_UseCount", count);
            NpcUseCount.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Publishes parsed actor rows when the selected source has no usable mesh archives.</summary>
    private void PopulateActorsWithoutMeshes()
    {
        if (_session.EffectiveRecords is not { } records) return;
        _actorInspector ??= CreateActorInspector(records);
        if (records.Npcs.Count == 0 && records.Creatures.Count == 0 && _actorInspector.SchemaNpcs.Count == 0) return;
        var actors = records.Npcs.Select(npc => new NpcListItem(npc.FormId, npc.EditorId, npc.FullName,
                (npc.Stats?.Flags & 1) == 1, npc.Race))
            .Concat(records.Creatures.Select(creature => new NpcListItem(creature.FormId, creature.EditorId,
                creature.FullName, creature.ModelPath, creature.CreatureTypeName)))
            .Concat(_actorInspector.SchemaNpcs.Select(npc => new NpcListItem(npc.FormId, npc.EditorId, npc.FullName)))
            .DistinctBy(npc => npc.FormId).ToList();
        ApplyNpcListState(_npcBrowser.LoadList(actors, NpcNamedOnlyCheckBox.IsChecked == true,
            NpcActorsWorkspace.Toolbar.Query, NpcShowEditorIdCheckBox.IsChecked == true));
        UpdateNpcActorKindPresentation(_npcBrowser.ActorKind);
        _session.NpcBrowserPopulated = true;
        NpcBrowserPlaceholder.Visibility = Visibility.Collapsed;
        NpcBrowserContent.Visibility = Visibility.Visible;
        NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
        RuntimeLocalization.Set(NpcBrowserStatusText, TextBlock.TextProperty, _session.FileType == AnalysisFileType.Minidump
            ? "ActorDetails_DumpPreviewNeedsBuild" : "ActorDetails_NoMeshes");
    }

    /// <summary>Refreshes source-bound rows and reuses the applied seed when an explicit level changes.</summary>
    private void UpdateActorDetails()
    {
        if (ActorStatisticsList is null || ActorInventoryList is null) return;
        var oldGeneration = _actorGeneratedInspection?.Generation;
        var level = NpcPreviewPlayerLevelNumberBox.Value;
        ushort? previewLevel = double.IsFinite(level) ? (ushort)Math.Clamp(level, 1, ushort.MaxValue) : null;
        var npc = SelectedNpc;
        if (npc is { IsCreature: false } && _actorInspector?.IsSchemaNpc(npc.FormId) == true)
        {
            var exactLevel = ValidActorPreviewLevel(level);
            var intent = _actorSchemaPreviewIntent;
            var keepIntent = intent is not null && intent.FormId == npc.FormId &&
                ReferenceEquals(intent.Inspector, _actorInspector) && ReferenceEquals(intent.Records, _session.EffectiveRecords);
            if (keepIntent && exactLevel is null)
            {
                // Editing the level pauses this applied preview; it must not choose authored equipment.
                CancelActorDetails();
                _actorSchemaPreviewIntent = intent! with { Level = null };
                _actorGeneratedInspector = null;
                _actorGeneratedInspection = null;
                _actorDisplayedInspector = null;
                _actorDisplayedInspection = null;
                ClearActorInventoryScene();
                ApplyActorDetailsText(null);
                RuntimeLocalization.SetText(ActorInventoryNotice, "ActorInventory_LevelRequired");
                if (ActorInventoryModeText is not null)
                    RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeSkyrimPreviewLevelRequired");
                RefreshNpcInteractionState();
                return;
            }
            if (!keepIntent && HasActorInventoryPreviewIntent)
            {
                ClearActorInventoryGeneration();
                ClearActorInventoryScene();
            }
            UpdateSchemaActorDetails(npc, exactLevel, keepIntent ? intent!.Seed : null);
            return;
        }
        CancelActorDetails();
        if (!CanGenerateActorInventory() || previewLevel is null || !Math.Truncate(level).Equals(level) ||
            !ReferenceEquals(_actorGeneratedInspector, _actorInspector) ||
            _actorGeneratedInspection?.FormId != npc?.FormId)
        {
            ClearActorInventoryGeneration();
        }
        if (_actorGeneratedInspection?.Generation is { } previous && previous.Level != previewLevel)
        {
            _actorGeneratedInspection = _actorInspector!.Inspect(npc!.FormId, false, previewLevel, previous.Seed);
        }
        var detail = _actorGeneratedInspection;
        if (detail is null && npc is not null) detail = _actorInspector?.Inspect(npc.FormId, npc.IsCreature, previewLevel);
        if (!ReferenceEquals(oldGeneration, _actorGeneratedInspection?.Generation)) ClearActorInventoryScene();
        _actorDisplayedInspection = detail;
        _actorDisplayedInspector = _actorInspector;
        ApplyActorDetailsText(detail);
    }

    /// <summary>Reads or generates one captured schema request, tracked until source reads and publication finish.</summary>
    private void UpdateSchemaActorDetails(NpcListItem npc, ushort? level, uint? seed)
    {
        if (_npcViewerDisposed || _actorInspector is not { } inspector || _session.EffectiveRecords is not { } records) return;
        var request = new SchemaActorDetailRequest(npc.FormId, inspector, records, level, seed);
        if (SameSchemaRequest(_actorDisplayedRequest, request) && ReferenceEquals(_actorDisplayedInspector, inspector) &&
            _actorDisplayedInspection?.FormId == npc.FormId)
        {
            ApplyActorDetailsText(_actorDisplayedInspection);
            return;
        }
        if (SameSchemaRequest(_actorDetailRequest, request) &&
            _actorDetailCts is { IsCancellationRequested: false }) return;
        var clearScene = seed.HasValue || HasActorInventoryPreviewIntent;
        CancelActorDetails();
        _actorGeneratedInspector = null;
        _actorGeneratedInspection = null;
        _actorSchemaPreviewIntent = seed.HasValue ? request : null;
        var generation = _actorDetailGeneration;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_tasks.Token);
        _actorDetailCts = cancellation;
        _actorDetailRequest = request;
        _actorDisplayedInspection = null;
        _actorDisplayedInspector = null;
        if (clearScene) ClearActorInventoryScene();
        ApplyActorDetailsText(null);
        RuntimeLocalization.SetText(ActorInventoryNotice, seed.HasValue ? "ActorInventory_SkyrimPreviewLoading" : "ActorInventory_SchemaLoading");
        if (seed.HasValue && ActorInventoryModeText is not null)
            RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeSkyrimPreviewPending");
        RefreshNpcInteractionState();
        _tasks.Post("actor-details-" + generation, async _ =>
        {
            try
            {
                var detail = await Task.Run(() => inspector.Inspect(npc.FormId, false, level, seed,
                    cancellationToken: cancellation.Token), cancellation.Token);
                if (!IsCurrent()) return;
                // Publication and renderer options retain this same result; composition never draws again.
                _actorGeneratedInspector = detail?.Generation is not null ? inspector : null;
                _actorGeneratedInspection = detail?.Generation is not null ? detail : null;
                _actorDisplayedInspector = inspector;
                _actorDisplayedInspection = detail;
                _actorDisplayedRequest = request;
                _actorDetailCts = null;
                _actorDetailRequest = null;
                ApplyActorDetailsText(detail);
                RefreshNpcInteractionState();
                if (seed.HasValue && detail?.Generation is not null)
                    await ReloadNpcAfterRenderOptionChangeAsync();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception exception)
            {
                if (!IsCurrent()) return;
                Core.Diagnostics.Logger.Instance.Warn("Selected actor details could not be read: {0}", exception.Message);
                RuntimeLocalization.SetText(ActorInventoryNotice,
                    seed.HasValue ? "ActorInventory_GenerationFailed" : "ActorInventory_SchemaReadFailed", exception.Message);
                if (seed.HasValue && ActorInventoryModeText is not null)
                    RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeSkyrimPreviewUnavailable");
            }
            finally
            {
                if (ReferenceEquals(_actorDetailCts, cancellation))
                {
                    _actorDetailCts = null;
                    _actorDetailRequest = null;
                    if (!_npcViewerDisposed) RefreshNpcInteractionState();
                }
                cancellation.Dispose();
            }

            bool IsCurrent() => !cancellation.IsCancellationRequested && !_npcViewerDisposed &&
                generation == _actorDetailGeneration && ReferenceEquals(inspector, _actorInspector) &&
                ReferenceEquals(records, _session.EffectiveRecords) &&
                SelectedNpc is NpcListItem { IsCreature: false } selected && selected.FormId == npc.FormId;
        });
    }

    private static bool SameSchemaRequest(SchemaActorDetailRequest? left, SchemaActorDetailRequest right) =>
        left is not null && left.FormId == right.FormId && left.Level == right.Level && left.Seed == right.Seed &&
        ReferenceEquals(left.Inspector, right.Inspector) && ReferenceEquals(left.Records, right.Records);

    private static ushort? ValidActorPreviewLevel(double level) =>
        double.IsFinite(level) && level is >= 1 and <= ushort.MaxValue && Math.Truncate(level).Equals(level)
            ? (ushort)level : null;

    /// <summary>Invalidates publication immediately; the tracked worker disposes its token after source reads return.</summary>
    private void CancelActorDetails()
    {
        unchecked { _actorDetailGeneration++; }
        var cancellation = _actorDetailCts;
        _actorDetailCts = null;
        _actorDetailRequest = null;
        _actorDisplayedRequest = null;
        cancellation?.Cancel();
    }

    /// <summary>Formats a captured inspection without generating equipment or touching the scene.</summary>
    /// <param name="detail">The inspection already selected by the actor workflow.</param>
    private void ApplyActorDetailsText(ActorInspection? detail)
    {
        RefreshActorPortrait();
        ActorStatisticsList.ItemsSource = ActorStatisticRows(detail);
        var inventoryRows = ActorInventoryRows(detail);
        ActorInventoryList.ItemsSource = inventoryRows;
        ActorInventoryEmpty.Visibility = inventoryRows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (detail?.InventoryNotice is { } notice &&
            notice is not ("SkyrimAuthoredOnly" or "SkyrimDirectNpcTemplates" or "SkyrimPreviewPolicy"))
            RuntimeLocalization.SetText(ActorInventoryNotice, "ActorInventory_" + notice);
        else RuntimeLocalization.SetRaw(ActorInventoryNotice, TextBlock.TextProperty, string.Empty);
        if (detail?.Generation is { Notices.Count: > 0 } generated)
        {
            var notices = generated.Notices.ToArray();
            RuntimeLocalization.Bind(ActorInventoryNotice, TextBlock.TextProperty,
                strings => string.Join("; ", notices.Select(reason => strings.GetString("ActorInventory_" + reason))));
        }
        if (ActorInventoryModeText is not null)
        {
            if (detail?.Generation is { DefaultOutfitItems: { } outfit } skyrimGeneration)
                RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeSkyrimGenerated", skyrimGeneration.Seed,
                    skyrimGeneration.Level, skyrimGeneration.Items.Count, outfit.Count);
            else if (detail?.Generation is { } generation)
                RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeGenerated", generation.Seed, generation.Level, generation.Items.Count);
            else if (detail is not null && _actorSchemaPreviewIntent is not null)
                RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeSkyrimPreviewUnavailable");
            else RuntimeLocalization.SetText(ActorInventoryModeText,
                detail?.TemplateSemantics == "SkyrimDirectNpcTemplates" ? "ActorInventory_ModeSkyrimTemplates" :
                detail?.SchemaDetails is not null || detail?.TemplateSemantics == "SkyrimAuthoredOnly"
                    ? "ActorInventory_ModeSkyrimAuthored" : "ActorInventory_ModeAuthored");
        }
    }

    /// <summary>Refreshes only captured actor-row labels, leaving seed, selected actor and renderer state untouched.</summary>
    private void RefreshActorDetailsText()
    {
        if (_actorDisplayedInspection is null || ActorStatisticsList is null || ActorInventoryList is null) return;
        ActorStatisticsList.ItemsSource = ActorStatisticRows(_actorDisplayedInspection);
        var inventoryRows = ActorInventoryRows(_actorDisplayedInspection);
        ActorInventoryList.ItemsSource = inventoryRows;
        ActorInventoryEmpty.Visibility = inventoryRows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private List<ActorStatisticRow> ActorStatisticRows(ActorInspection? detail)
    {
        var rows = detail?.Statistics.Where(statistic => detail?.SchemaDetails is null || !statistic.Key.StartsWith("Schema.", StringComparison.Ordinal))
            .Select(statistic =>
            new ActorStatisticRow(Strings.Get("ActorStat_" + statistic.Key),
                statistic.Reference is { } reference ? $"{statistic.Value} (0x{reference:X8})" : statistic.Value)).ToList() ?? [];
        if (detail?.SchemaDetails is { } model)
        {
            foreach (var section in model.Sections)
            foreach (var entry in section.Entries)
            {
                var label = Strings.GetFormat("ActorDetails_SchemaField", section.Title, entry.Label);
                if (entry.Kind == RecordDetailEntryKind.List)
                        rows.AddRange((entry.Items ?? []).Select(item => new ActorStatisticRow(label,
                        ReferenceValue(item.Label + (item.Value.Length == 0 ? string.Empty : " " + item.Value), item.LinkedFormId))));
                    else rows.Add(new ActorStatisticRow(label, ReferenceValue(entry.Value ?? string.Empty, entry.LinkedFormId)));
            }
        }
        if (detail?.TemplateSemantics is "SkyrimAuthoredOnly" or "SkyrimDirectNpcTemplates")
        {
            rows.Add(new ActorStatisticRow(Strings.Get("ActorDetails_DefiningPlugin"),
                detail.DefiningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
            rows.Add(new ActorStatisticRow(Strings.Get("ActorDetails_WinningPlugin"),
                detail.WinningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        }
        if (detail?.TemplateSemantics == "SkyrimDirectNpcTemplates")
        {
            foreach (var group in detail.TemplateGroups)
                rows.Add(new ActorStatisticRow(Strings.Get("ActorDetails_TemplateGroup_" + group.Group),
                    Strings.Get("ActorInventory_" + group.Status)));
            foreach (var statistic in detail.EffectiveStatistics)
                rows.Add(new ActorStatisticRow(Strings.Get("ActorStat_" + statistic.Key),
                    Strings.GetFormat("ActorDetails_TemplateValue", ReferenceValue(statistic.Value ?? Strings.Get("ActorInventory_UnknownProvenance"), statistic.Reference),
                        Strings.Get("ActorDetails_TemplateGroup_" + statistic.Group), Strings.Get("ActorInventory_" + statistic.Provenance),
                        statistic.SourceActor is { } source ? $"0x{source:X8}" : Strings.Get("ActorInventory_UnknownProvenance"),
                        statistic.SourcePlugin ?? Strings.Get("ActorInventory_UnknownProvenance"))));
        }
        if (detail?.Generation is { DefaultOutfitItems: not null } generated)
            rows.Add(new ActorStatisticRow(Strings.Get("ActorInventory_DefaultOutfit"),
                generated.DefaultOutfitFormId is { } outfit ? $"0x{outfit:X8}" : Strings.Get("ActorInventory_NoDefaultOutfit")));
        if (_npcViewerScene is { } scene && SelectedNpc is NpcListItem selected &&
            scene.AssetUses.Nodes.Any(n => (n.Component is "actor" or "creature") &&
                (n.Owner?.LoadOrderFormId ?? n.Owner?.FileLocalFormId) == selected.FormId))
            rows.AddRange(Core.Assets.AssetUseInspection.Rows(scene.AssetUses, scene.AssetReadReceipts)
                .Select(row => new ActorStatisticRow(Strings.GetFormat("ActorAssets_Use", row.Key), row.Value)));
        return rows;

        static string ReferenceValue(string value, uint? reference) => reference is { } id ? $"{value} (0x{id:X8})" : value;
    }

    /// <summary>Allows synthetic equipment only for parsed plugin NPCs; DMP runtime equipment stays independent.</summary>
    /// <returns>Whether the current selected record supports a generated inventory preview.</returns>
    private bool CanGenerateActorInventory() => _actorInspector is not null &&
        !IsActorInventoryGenerationPending &&
        _session.FileType == Core.Analysis.AnalysisFileType.EsmFile &&
        SelectedNpc is NpcListItem { IsCreature: false };

    /// <summary>Publish the inspector's existing result to portrait capture without invoking the generator.</summary>
    private void RefreshActorPortrait()
    {
        if (_actorGallery is null || _npcViewerDisposed)
        {
            return;
        }

        var actor = SelectedNpc;
        var options = actor is { IsCreature: false } ? BuildNpcRenderOptions() : null;
        _actorGallery.SetPortraitPreview(actor, options, IsActorInventoryPreviewBlocked);
    }

    /// <summary>Releases a retained generated result when the actor/source changes or authored mode is requested.</summary>
    private void ClearActorInventoryGeneration()
    {
        _actorGeneratedInspector = null;
        _actorGeneratedInspection = null;
        _actorSchemaPreviewIntent = null;
    }

    /// <summary>Applies one explicit seed and reloads selected equipment from that exact concrete inventory.</summary>
    /// <param name="sender">The Generate Preview button.</param>
    /// <param name="args">The routed activation event.</param>
    private async void ActorInventoryGenerate_Click(object sender, RoutedEventArgs args)
    {
        if (!CanGenerateActorInventory() || SelectedNpc is not NpcListItem npc) return;
        var rawLevel = NpcPreviewPlayerLevelNumberBox.Value;
        var rawSeed = ActorInventorySeedNumberBox.Value;
        if (!double.IsFinite(rawLevel) || rawLevel < 1 || rawLevel > ushort.MaxValue || !Math.Truncate(rawLevel).Equals(rawLevel))
        {
            RuntimeLocalization.Set(ActorInventoryNotice, TextBlock.TextProperty, "ActorInventory_LevelRequired");
            return;
        }
        if (!double.IsFinite(rawSeed) || rawSeed < 0 || rawSeed > uint.MaxValue || !Math.Truncate(rawSeed).Equals(rawSeed))
        {
            RuntimeLocalization.Set(ActorInventoryNotice, TextBlock.TextProperty, "ActorInventory_SeedRequired");
            return;
        }
        if (_actorInspector!.IsSchemaNpc(npc.FormId))
        {
            UpdateSchemaActorDetails(npc, (ushort)rawLevel, (uint)rawSeed);
            return;
        }
        try
        {
            var seed = (uint)rawSeed;
            var level = (ushort)rawLevel;
            if (!ReferenceEquals(_actorGeneratedInspector, _actorInspector) || _actorGeneratedInspection?.FormId != npc.FormId ||
                _actorGeneratedInspection?.Generation?.Seed != seed || _actorGeneratedInspection?.Generation?.Level != level)
            {
                _actorGeneratedInspection = _actorInspector!.Inspect(npc.FormId, false, level, seed);
                _actorGeneratedInspector = _actorInspector;
                ClearActorInventoryScene();
            }
            UpdateActorDetails();
            await ReloadNpcAfterRenderOptionChangeAsync();
        }
        catch (Exception exception)
        {
            RuntimeLocalization.Set(ActorInventoryNotice, TextBlock.TextProperty, "ActorInventory_GenerationFailed", exception.Message);
        }
        RefreshNpcInteractionState();
    }

    /// <summary>Returns to authored declarations and existing candidate-equipment behavior.</summary>
    /// <param name="sender">The Show Authored button.</param>
    /// <param name="args">The routed activation event.</param>
    private async void ActorInventoryAuthored_Click(object sender, RoutedEventArgs args)
    {
        CancelActorDetails();
        ClearActorInventoryGeneration();
        ClearActorInventoryScene();
        UpdateActorDetails();
        await ReloadNpcAfterRenderOptionChangeAsync();
        RefreshNpcInteractionState();
    }

    /// <summary>Removes equipment from the preceding inventory while its replacement is being composed.</summary>
    private void ClearActorInventoryScene()
    {
        CancelNpcRenderOptionDebounce();
        _npcViewerLoadCts?.Cancel();
        _npcViewerScene = null;
        NpcSceneViewer.ClearScene();
        RefreshActorDetailsText();
        if (_webViewInitialized) _ = ClearActorInventoryCompatibilityAsync();
    }

    /// <summary>Clears the optional browser preview and observes failures if the source/view has closed.</summary>
    private async Task ClearActorInventoryCompatibilityAsync()
    {
        try { await NpcModelViewer.ExecuteScriptAsync("clearModel()"); }
        catch (Exception exception)
        {
            Core.Diagnostics.Logger.Instance.Debug("Actor inventory compatibility view could not be cleared: {0}", exception.Message);
        }
    }

    /// <summary>Projects declarations or actual generated stacks without presenting calculation trace rows as items.</summary>
    /// <param name="detail">The captured inspection whose generation, if present, owns the successful output.</param>
    /// <returns>Localized rows in declaration order, or inventory followed by default-outfit output order.</returns>
    private static List<ActorInventoryRow> ActorInventoryRows(ActorInspection? detail)
    {
        if (detail is null) return [];
        if (detail.Generation is not { } generation) return detail.Inventory.Select(ToInventoryRow).ToList();

        // Names and winning plugins describe the selected item record. Repeated trace occurrences
        // share that identity; their declaration counts and success/failure statuses are not output.
        var references = new Dictionary<uint, ActorInventoryEntry>();
        foreach (var entry in detail.Inventory) references.TryAdd(entry.ItemFormId, entry);
        var rows = new List<ActorInventoryRow>();
        foreach (var item in generation.Items.Concat(generation.DefaultOutfitItems ?? []))
        {
            var reference = references.GetValueOrDefault(item.ItemFormId);
            rows.Add(new ActorInventoryRow(item.ItemFormId,
                reference?.Name ?? $"0x{item.ItemFormId:X8}",
                item.Count.ToString(System.Globalization.CultureInfo.CurrentCulture),
                InventoryPluginName(reference?.ItemWinningPlugin)));
        }
        return rows;
    }

    /// <summary>Formats compact authored columns without replacing unknown winners with declaration sources.</summary>
    private static ActorInventoryRow ToInventoryRow(ActorInventoryEntry entry) => new(
        entry.ItemFormId,
        $"{new string(' ', entry.Depth * 2)}{entry.Name}",
        entry.Count.ToString(System.Globalization.CultureInfo.CurrentCulture),
        InventoryPluginName(entry.ItemWinningPlugin));

    /// <summary>Displays the exact winning filename when known, without substituting a defining or declaring plugin.</summary>
    /// <param name="winningPlugin">The captured physical item's winning plugin, or null when unproved.</param>
    /// <returns>The winning filename or the localized unknown-provenance label.</returns>
    private static string InventoryPluginName(string? winningPlugin) => winningPlugin is not null
        ? Path.GetFileName(winningPlugin)
        : Strings.Get("ActorInventory_UnknownProvenance");

    /// <summary>Opens the selected inventory reference in the existing record browser.</summary>
    private void ActorInventoryReference_Click(object sender, RoutedEventArgs args)
    {
        if (sender is HyperlinkButton { Tag: uint formId }) NavigateToFormId(formId);
    }
}
