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
    private ActorInspector? _actorGeneratedInspector;
    private ActorInspection? _actorGeneratedInspection;
    private ActorInspection? _actorDisplayedInspection;
    private ActorInspector? _actorDisplayedInspector;
    private CancellationTokenSource? _actorDetailCts;
    private long _actorDetailGeneration;
    private uint? _actorDetailRequestedFormId;
    private ActorInspector? _actorDetailRequestedInspector;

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
            NpcSearchBox.Text, NpcShowEditorIdCheckBox.IsChecked == true));
        UpdateNpcActorKindPresentation(_npcBrowser.ActorKind);
        _session.NpcBrowserPopulated = true;
        // The Assets pane lists the same rows (plan slice A9); without an actor service they draw no tiles and no preview.
        PublishAssetActors(actors, null);
        NpcBrowserPlaceholder.Visibility = Visibility.Collapsed;
        NpcBrowserContent.Visibility = Visibility.Visible;
        NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
        RuntimeLocalization.Set(NpcBrowserStatusText, TextBlock.TextProperty, "ActorDetails_NoMeshes");
    }

    /// <summary>Refreshes source-bound rows and reuses the applied seed when an explicit level changes.</summary>
    private void UpdateActorDetails()
    {
        if (ActorStatisticsList is null || ActorInventoryList is null) return;
        var oldGeneration = _actorGeneratedInspection?.Generation;
        var level = NpcPreviewPlayerLevelNumberBox.Value;
        ushort? previewLevel = double.IsFinite(level) ? (ushort)Math.Clamp(level, 1, ushort.MaxValue) : null;
        var npc = NpcListView.SelectedItem as NpcListItem;
        if (npc is { IsCreature: false } && _actorInspector?.IsSchemaNpc(npc.FormId) == true)
        {
            ClearActorInventoryGeneration();
            if (oldGeneration is not null) ClearActorInventoryScene();
            UpdateSchemaActorDetails(npc);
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

    /// <summary>Decodes only the selected schema actor, tracked until the session can safely release its source.</summary>
    private void UpdateSchemaActorDetails(NpcListItem npc)
    {
        if (_npcViewerDisposed || _actorInspector is not { } inspector || _session.EffectiveRecords is not { } records) return;
        if (ReferenceEquals(_actorDisplayedInspector, inspector) && _actorDisplayedInspection?.FormId == npc.FormId)
        {
            ApplyActorDetailsText(_actorDisplayedInspection);
            return;
        }
        if (_actorDetailRequestedFormId == npc.FormId && ReferenceEquals(_actorDetailRequestedInspector, inspector) &&
            _actorDetailCts is { IsCancellationRequested: false }) return;
        CancelActorDetails();
        var generation = _actorDetailGeneration;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_tasks.Token);
        _actorDetailCts = cancellation;
        _actorDetailRequestedFormId = npc.FormId;
        _actorDetailRequestedInspector = inspector;
        _actorDisplayedInspection = null;
        _actorDisplayedInspector = null;
        ApplyActorDetailsText(null);
        RuntimeLocalization.SetText(ActorInventoryNotice, "ActorInventory_SchemaLoading");
        _tasks.Post("actor-details-" + generation, async _ =>
        {
            try
            {
                var detail = await Task.Run(() => inspector.Inspect(npc.FormId, false,
                    cancellationToken: cancellation.Token), cancellation.Token);
                if (!IsCurrent()) return;
                _actorDisplayedInspector = inspector;
                _actorDisplayedInspection = detail;
                ApplyActorDetailsText(detail);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception exception)
            {
                if (!IsCurrent()) return;
                Core.Diagnostics.Logger.Instance.Warn("Selected actor details could not be read: {0}", exception.Message);
                RuntimeLocalization.SetText(ActorInventoryNotice, "ActorInventory_SchemaReadFailed", exception.Message);
            }
            finally
            {
                if (ReferenceEquals(_actorDetailCts, cancellation))
                {
                    _actorDetailCts = null;
                    _actorDetailRequestedFormId = null;
                    _actorDetailRequestedInspector = null;
                }
                cancellation.Dispose();
            }

            bool IsCurrent() => !cancellation.IsCancellationRequested && !_npcViewerDisposed &&
                generation == _actorDetailGeneration && ReferenceEquals(inspector, _actorInspector) &&
                ReferenceEquals(records, _session.EffectiveRecords) &&
                NpcListView.SelectedItem is NpcListItem { IsCreature: false } selected && selected.FormId == npc.FormId;
        });
    }

    /// <summary>Invalidates publication immediately; the tracked worker disposes its token after source reads return.</summary>
    private void CancelActorDetails()
    {
        unchecked { _actorDetailGeneration++; }
        var cancellation = _actorDetailCts;
        _actorDetailCts = null;
        _actorDetailRequestedFormId = null;
        _actorDetailRequestedInspector = null;
        cancellation?.Cancel();
    }

    /// <summary>Formats a captured inspection without generating equipment or touching the scene.</summary>
    /// <param name="detail">The inspection already selected by the actor workflow.</param>
    private void ApplyActorDetailsText(ActorInspection? detail)
    {
        ActorStatisticsList.ItemsSource = ActorStatisticRows(detail);
        ActorInventoryList.ItemsSource = detail?.Inventory.Select(ToInventoryRow).ToList();
        ActorInventoryEmpty.Visibility = detail?.Inventory.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (detail?.InventoryNotice is { } notice)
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
            if (detail?.Generation is { } generation)
                RuntimeLocalization.SetText(ActorInventoryModeText, "ActorInventory_ModeGenerated", generation.Seed, generation.Level, generation.Items.Count);
            else RuntimeLocalization.SetText(ActorInventoryModeText,
                detail?.SchemaDetails is not null || detail?.TemplateSemantics == "SkyrimAuthoredOnly"
                    ? "ActorInventory_ModeSkyrimAuthored" : "ActorInventory_ModeAuthored");
        }
    }

    /// <summary>Refreshes only captured actor-row labels, leaving seed, selected actor and renderer state untouched.</summary>
    private void RefreshActorDetailsText()
    {
        if (_actorDisplayedInspection is null || ActorStatisticsList is null || ActorInventoryList is null) return;
        ActorStatisticsList.ItemsSource = ActorStatisticRows(_actorDisplayedInspection);
        ActorInventoryList.ItemsSource = _actorDisplayedInspection.Inventory.Select(ToInventoryRow).ToList();
    }

    private List<KeyValuePair<string, string>> ActorStatisticRows(ActorInspection? detail)
    {
        var rows = detail?.Statistics.Where(statistic => detail?.SchemaDetails is null || !statistic.Key.StartsWith("Schema.", StringComparison.Ordinal))
            .Select(statistic =>
            new KeyValuePair<string, string>(Strings.Get("ActorStat_" + statistic.Key),
                statistic.Reference is { } reference ? $"{statistic.Value} (0x{reference:X8})" : statistic.Value)).ToList() ?? [];
        if (detail?.SchemaDetails is { } model)
        {
            foreach (var section in model.Sections)
            foreach (var entry in section.Entries)
            {
                var label = Strings.GetFormat("ActorDetails_SchemaField", section.Title, entry.Label);
                if (entry.Kind == RecordDetailEntryKind.List)
                    rows.AddRange((entry.Items ?? []).Select(item => new KeyValuePair<string, string>(label,
                        ReferenceValue(item.Label + (item.Value.Length == 0 ? string.Empty : " " + item.Value), item.LinkedFormId))));
                else rows.Add(new KeyValuePair<string, string>(label, ReferenceValue(entry.Value ?? string.Empty, entry.LinkedFormId)));
            }
        }
        if (detail?.TemplateSemantics == "SkyrimAuthoredOnly")
        {
            rows.Add(new KeyValuePair<string, string>(Strings.Get("ActorDetails_DefiningPlugin"),
                detail.DefiningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
            rows.Add(new KeyValuePair<string, string>(Strings.Get("ActorDetails_WinningPlugin"),
                detail.WinningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        }
        if (_npcViewerScene is { } scene && NpcListView.SelectedItem is NpcListItem selected &&
            scene.AssetUses.Nodes.Any(n => (n.Component is "actor" or "creature") &&
                (n.Owner?.LoadOrderFormId ?? n.Owner?.FileLocalFormId) == selected.FormId))
            rows.AddRange(Core.Assets.AssetUseInspection.Rows(scene.AssetUses, scene.AssetReadReceipts)
                .Select(row => new KeyValuePair<string, string>(Strings.GetFormat("ActorAssets_Use", row.Key), row.Value)));
        return rows;

        static string ReferenceValue(string value, uint? reference) => reference is { } id ? $"{value} (0x{id:X8})" : value;
    }

    /// <summary>Allows synthetic equipment only for parsed plugin NPCs; DMP runtime equipment stays independent.</summary>
    /// <returns>Whether the current selected record supports a generated inventory preview.</returns>
    private bool CanGenerateActorInventory() => _actorInspector is not null &&
        _session.FileType == Core.Analysis.AnalysisFileType.EsmFile &&
        NpcListView?.SelectedItem is NpcListItem { IsCreature: false } selected && !_actorInspector.IsSchemaNpc(selected.FormId);

    /// <summary>Releases a retained generated result when the actor/source changes or authored mode is requested.</summary>
    private void ClearActorInventoryGeneration()
    {
        _actorGeneratedInspector = null;
        _actorGeneratedInspection = null;
    }

    /// <summary>Applies one explicit seed and reloads selected equipment from that exact concrete inventory.</summary>
    /// <param name="sender">The Generate Preview button.</param>
    /// <param name="args">The routed activation event.</param>
    private async void ActorInventoryGenerate_Click(object sender, RoutedEventArgs args)
    {
        if (!CanGenerateActorInventory() || NpcListView.SelectedItem is not NpcListItem npc) return;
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
        ClearActorInventoryGeneration();
        ClearActorInventoryScene();
        UpdateActorDetails();
        await ReloadNpcAfterRenderOptionChangeAsync();
        RefreshNpcInteractionState();
    }

    /// <summary>Removes equipment from the preceding inventory while its replacement is being composed.</summary>
    private void ClearActorInventoryScene()
    {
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

    /// <summary>Formats candidate and source metadata without implying that a random roll has occurred.</summary>
    private static ActorInventoryRow ToInventoryRow(ActorInventoryEntry entry)
    {
        var title = $"{new string(' ', entry.Depth * 2)}{entry.Name} (0x{entry.ItemFormId:X8})";
        var parts = new List<string>
        {
            Strings.Get("ActorInventory_" + entry.Status),
            Strings.GetFormat("ActorInventory_Count", entry.Count),
            Strings.GetFormat("ActorInventory_Source", $"0x{entry.SourceActor:X8}")
        };
        if (entry.RequiredLevel is { } level) parts.Add(Strings.GetFormat("ActorInventory_Level", level));
        if (entry.ChanceNone is { } chance) parts.Add(Strings.GetFormat("ActorInventory_Chance", chance));
        if (entry.ResolvedChanceNone is { } resolvedChance) parts.Add(Strings.GetFormat("ActorInventory_ResolvedChance", resolvedChance));
        if (entry.Flags is { } flags) parts.Add(Strings.GetFormat("ActorInventory_Flags", $"0x{flags:X2}"));
        if (entry.GlobalFormId is { } global) parts.Add(Strings.GetFormat("ActorInventory_Global", $"0x{global:X8}"));
        if (entry.OwnerFormId is { } owner) parts.Add(Strings.GetFormat("ActorInventory_Owner", $"0x{owner:X8}"));
        if (entry.ItemCondition is { } condition) parts.Add(Strings.GetFormat("ActorInventory_Condition", condition));
        if (entry.DeclaringRecordFormId is { } declaring)
        {
            parts.Add(Strings.GetFormat("ActorInventory_DeclaringRecord", $"0x{declaring:X8}",
                entry.DeclaringRecordPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        }
        if (entry.OwnershipRawValue is { } rawOwnership)
            parts.Add(Strings.GetFormat("ActorInventory_OwnershipRaw", $"0x{rawOwnership:X8}"));
        if (entry.OwnerFormId is null && entry.OwnershipRawOwnerFormId is { } rawOwner)
            parts.Add(Strings.GetFormat("ActorInventory_UnmappedOwner", $"0x{rawOwner:X8}"));
        if (entry.OwnershipGlobalFormId is { } ownershipGlobal)
            parts.Add(Strings.GetFormat("ActorInventory_OwnershipGlobal", $"0x{ownershipGlobal:X8}"));
        if (entry.OwnershipRequiredRank is { } rank) parts.Add(Strings.GetFormat("ActorInventory_OwnershipRank", rank));
        if (entry.DeclaredGlobalValue is { } globalValue)
            parts.Add(Strings.GetFormat("ActorInventory_DeclaredGlobal", globalValue,
                entry.GlobalWinningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        foreach (var issue in entry.InspectionIssues) parts.Add(Strings.Get("ActorInventory_" + issue));
        parts.Add(Strings.GetFormat("ActorInventory_SourcePlugin",
            entry.SourceActorPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        parts.Add(Strings.GetFormat("ActorInventory_ItemDefiningPlugin",
            entry.ItemDefiningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        parts.Add(Strings.GetFormat("ActorInventory_ItemWinningPlugin",
            entry.ItemWinningPlugin ?? Strings.Get("ActorInventory_UnknownProvenance")));
        return new ActorInventoryRow(entry.ItemFormId, title, string.Join(" | ", parts));
    }

    /// <summary>Opens the selected inventory reference in the existing record browser.</summary>
    private void ActorInventoryReference_Click(object sender, RoutedEventArgs args)
    {
        if (sender is HyperlinkButton { Tag: uint formId }) NavigateToFormId(formId);
    }
}
