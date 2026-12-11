using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class NpcStartupActorSelectionSourceContractTests
{
    [Fact]
    public void Gui_arguments_capture_actor_selector_without_changing_default_selection()
    {
        var program = SourceContract.ReadSource("src", "BethesdaMultitool", "Program.cs");

        Assert.Contains("public static string? AutoOpenActor { get; internal set; }", program,
            StringComparison.Ordinal);
        Assert.Contains("AutoOpenActor = GetFlagValue(args, \"--actor\");", program,
            StringComparison.Ordinal);
        Assert.Contains("Null leaves the actor", program, StringComparison.Ordinal);

        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        SourceContract.AssertOrder(
            host,
            "!string.IsNullOrWhiteSpace(Program.AutoOpenActor)",
            "targetTab != AnalysisSubTab.Actors",
            "--actor requires --view actors");
    }

    [Fact]
    public void Actor_auto_open_joins_structural_population_before_exact_selection()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var autoOpen = SourceContract.Extract(
            host,
            "private async Task AutoOpenRequestedViewAsync(",
            "private async Task ReproLayerToggleAsync(");

        SourceContract.AssertOrder(
            autoOpen,
            "if (targetTab == AnalysisSubTab.Actors)",
            "_session.NpcBrowserPopulated",
            "AnalysisPipelinePhase.Parsing",
            "await _tasks.RunExclusiveAsync(\"populate-npcs\", PopulateNpcBrowserAsync)",
            "if (!_session.NpcBrowserPopulated || (_npcBrowserService is null && _actorInspector is null))",
            "TrySelectSubTab(AnalysisSubTab.Actors)",
            "if (string.IsNullOrEmpty(actorSelector))",
            "return;",
            "SelectAutoOpenActor(actorSelector, log)");
        Assert.Contains("opening Actors never picks an arbitrary row", autoOpen, StringComparison.Ordinal);
    }

    [Fact]
    public void Actor_auto_open_preserves_classic_population_before_the_esm_only_route()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var autoOpen = SourceContract.Extract(host,
            "private async Task AutoOpenRequestedViewAsync(", "private async Task ReproLayerToggleAsync(");

        SourceContract.AssertOrder(autoOpen,
            "if (actorsReadyOrAnalysisFinished && TryShowClassicActors(_session.FileType))",
            "TrySelectSubTab(AnalysisSubTab.Actors)",
            "if (!string.IsNullOrEmpty(actorSelector))",
            "outcome=unsupported",
            "return;",
            "if (!actorsReadyOrAnalysisFinished || !_session.HasEsmRecords)",
            "await _tasks.RunExclusiveAsync(\"populate-npcs\", PopulateNpcBrowserAsync)");
    }

    [Fact]
    public void Actor_startup_completion_observes_source_cancellation_before_selection()
    {
        var explore = SourceContract.ReadAppSource("SingleFileTab.Explore.cs");
        var load = SourceContract.Extract(explore,
            "internal async Task LoadExploreSourceAsync(", "internal async Task RestoreQuestPageAsync(");
        SourceContract.AssertOrder(load,
            "await AnalyzeCurrentSourceAsync(cancellationToken);",
            "cancellationToken.ThrowIfCancellationRequested();",
            "await AutoOpenRequestedViewAsync(view, cancellationToken);");

        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var autoOpen = SourceContract.Extract(host,
            "private async Task AutoOpenRequestedViewAsync(", "private async Task ReproLayerToggleAsync(");
        SourceContract.AssertOrder(autoOpen,
            "timeoutMs: 120_000, cancellationToken)",
            "cancellationToken.ThrowIfCancellationRequested();",
            "TryShowClassicActors(_session.FileType)",
            "await _tasks.RunExclusiveAsync(\"populate-npcs\", PopulateNpcBrowserAsync).WaitAsync(cancellationToken);",
            "cancellationToken.ThrowIfCancellationRequested();",
            "TrySelectSubTab(AnalysisSubTab.Actors)",
            "SelectAutoOpenActor(actorSelector, log)");
        SourceContract.AssertOrder(host,
            "var sourceToken = _tasks.Token;",
            "await AutoOpenRequestedViewAsync(requestedView, sourceToken);",
            "catch (OperationCanceledException) when (sourceToken.IsCancellationRequested)");

        var wait = SourceContract.Extract(host,
            "private static async Task<bool> WaitForAsync(", "private void SelectAutoWorldspace(");
        SourceContract.AssertOrder(wait,
            "cancellationToken.ThrowIfCancellationRequested();",
            "if (condition()) return true;",
            "await Task.Delay(100, cancellationToken);",
            "cancellationToken.ThrowIfCancellationRequested();",
            "return condition();");
    }

    [Fact]
    public void Known_non_skyrim_actors_retain_structural_population_before_semantic_parse()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var analyze = SourceContract.Extract(
            host,
            "private async void AnalyzeButton_Click(",
            "private async void OpenMinidumpButton_Click(");

        SourceContract.AssertOrder(
            analyze,
            "_session.Open(",
            "fileType == AnalysisFileType.EsmFile",
            "!ActorsTabSourcePolicy.WaitsForSemanticRecords(structuralScan.Game)",
            "ReferenceEquals(selectedTabForAutoPopulate, NpcBrowserTab)",
            "SetPipelinePhase(AnalysisPipelinePhase.Parsing)",
            "await _tasks.RunExclusiveAsync(\"populate-npcs\", PopulateNpcBrowserAsync)",
            "await RunSemanticParsePipelineAsync(");
        Assert.Contains("AdoptSemanticSession replaces the session accessor", analyze, StringComparison.Ordinal);
        Assert.Contains("lets --actor join the exact", analyze, StringComparison.Ordinal);
    }

    [Fact]
    public void Skyrim_and_unclassified_actors_require_semantic_sources_before_service_publication()
    {
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var populate = SourceContract.Extract(browser,
            "private async Task PopulateNpcBrowserAsync(", "private async Task<NpcBrowserService?> PopulateFromDmpAsync(");

        // Which games wait (Skyrim, Morrowind, Unknown) is ActorsTabSourcePolicy's, tested in Core by
        // ActorsTabSourcePolicyTests; this pins only that both App sites ask it.
        SourceContract.AssertOrder(populate,
            "ActorsTabSourcePolicy.WaitsForSemanticRecords(actorScan.Game)",
            "await EnsureSemanticParseAsync();",
            "if (_session.SemanticResult is null)",
            "return;",
            "selectedView = await GetSelectedLoadOrderViewAsync();",
            "if (_session.SemanticResult.Game == Core.Games.BethesdaGame.Skyrim && selectedView is null)",
            "RuntimeLocalization.SetText(NpcBrowserStatusText, \"NpcBrowser_SelectedSourceUnavailable\");",
            "return;",
            "NpcBrowserWorkflowService.CreateFromAnalyzedEsmAsync(",
            "selectedSources: selectedView)",
            "_session.NpcBrowserPopulated = true;");
        // The pin above is also a substring of the negated call: a lost (added) negation must still fail.
        Assert.DoesNotContain("!ActorsTabSourcePolicy.WaitsForSemanticRecords(actorScan.Game)", populate,
            StringComparison.Ordinal);
        Assert.Contains("selectedView is not null && _session.LoadOrder.Entries.Count > 0", populate,
            StringComparison.Ordinal);
        Assert.Contains("NpcBrowserWorkflowService.CreateFromSelectedViewAsync(", populate, StringComparison.Ordinal);

        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var analyze = SourceContract.Extract(host,
            "private async void AnalyzeButton_Click(", "private async void OpenMinidumpButton_Click(");
        SourceContract.AssertOrder(analyze,
            "await RunSemanticParsePipelineAsync(",
            "await ApplyPendingLoadOrderAsync(filePath, cancellationToken);",
            "await AutoPopulateCurrentTabAsync(selectedTabForAutoPopulate);");
    }

    /// <summary>
    ///     The browser of a classified game other than Skyrim (seen on Fallout 3 and New Vegas), opened on the Actors
    ///     view, is published from the structural index before the parse, with no inspector; the populate posted after
    ///     the parse returns early because the browser is published. That early return must bind the inspector to the
    ///     parsed records and refresh the selected actor, or the Inventory and Statistics lists stay empty. The rule
    ///     itself is tested in ActorInspectorBindingTests; this pins only the App wiring, which is compiled by no test
    ///     and cannot run headless.
    /// </summary>
    [Fact]
    public void Populated_browser_binds_the_inspector_to_parsed_records()
    {
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var earlyReturn = SourceContract.Extract(browser,
            "private async Task PopulateNpcBrowserAsync(", "var isDmp");
        SourceContract.AssertOrder(earlyReturn,
            "if (_session.NpcBrowserPopulated)",
            "BindActorInspectorToParsedRecords();",
            "return;");

        var details = SourceContract.ReadAppSource("SingleFileTab.ActorDetails.cs");
        var bind = SourceContract.Extract(details,
            "private void BindActorInspectorToParsedRecords()", "private void PopulateActorsWithoutMeshes()");
        SourceContract.AssertOrder(bind,
            "if (!ActorInspectorBinding.NeedsBinding(_actorInspector, _session.EffectiveRecords)) return;",
            "_actorInspector = CreateActorInspector(_session.EffectiveRecords!);",
            "UpdateActorDetails();",
            "RefreshNpcInteractionState();");
    }

    [Fact]
    public void Actor_auto_open_resolves_against_complete_list_and_logs_every_outcome()
    {
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var selection = SourceContract.Extract(
            browser,
            "private void SelectAutoOpenActor(",
            "#endregion");

        SourceContract.AssertOrder(
            selection,
            "NpcStartupActorSelector.Resolve(_npcBrowser.FullList, selector)",
            "if (!resolution.IsResolved)",
            "outcome={1}",
            "SelectActorInList(resolvedActor.FormId",
            "outcome=selected");
        var list = SourceContract.Extract(browser, "private NpcListItem? SelectActorInList(", "\n    }\n");
        SourceContract.AssertOrder(list, "_npcBrowser.FindVisible(formId)", "NpcListView.SelectedItem = actor;",
            "generation == _navAuthority.SourceGeneration", "NpcListView.ScrollIntoView(actor);");
        Assert.DoesNotContain("FilteredList[0]", selection, StringComparison.Ordinal);
        Assert.DoesNotContain("FullList[0]", selection, StringComparison.Ordinal);
    }

    [Fact]
    public void Npc_load_logs_list_publication_and_cpu_scene_assembly_boundaries()
    {
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var workflow = SourceContract.ReadAppSource("NpcBrowserWorkflowService.cs");

        Assert.Contains("NPC Browser list publication completed", browser, StringComparison.Ordinal);
        Assert.Contains("materialize={2:N2} ms filter={3:N2} ms uiBind={4:N2} ms", browser,
            StringComparison.Ordinal);
        Assert.Contains("NPC Browser actor-scene assembly started", workflow, StringComparison.Ordinal);
        Assert.Contains("NPC Browser actor-scene assembly completed", workflow, StringComparison.Ordinal);
        Assert.Contains("NPC Browser actor-scene assembly failed", workflow, StringComparison.Ordinal);
    }
}
