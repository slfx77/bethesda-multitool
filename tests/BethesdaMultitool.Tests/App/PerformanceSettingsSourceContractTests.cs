using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Performance card's wiring (design PERF-SECTION step P1). All eleven facts read source text, the repo's last
///     resort, because the code cannot run headless: the 3D view's subscription and reload live in WorldView3DControl,
///     an App file that is not compiled into the test framework and whose pipelines need a D3D12 device; the command-line
///     capture is WINDOWS_GUI code whose Initialize builds a D3D12 mesh cache. Everything that can run headless is tested
///     for real elsewhere: the values, keys and change event in ViewerDetailSettingsStoreTests, the resolution per game
///     and mode in ViewerDetailResolverTests, the rebake of one cache when the switch changes (the old art source
///     cleared, the property set, a new one published, both ways) in
///     Fallout4CombinedObjectPolicyTests.MergedModelsSwitch_RebakesOneCacheBothWays, and the window's decisions of
///     PERF-P3B S2 (the resolve without a wait, the one follow-up per load, the same-world snapshot and the guard of
///     the View rows) in WindowDetailViewTests. The seventh fact also reads the card's strings for real from the
///     English catalog (that part is no source contract; its markup and code pins are). The eighth (PERF-P3B S3, T42)
///     does the same for the preset group, whose choices and lines are tested headless in DetailCardTests. The ninth
///     (PERF-P3B S4, T45) does the same for the View rows, whose choices, cells and words are tested headless there too.
///     The tenth (PERF-P3B S5, T47) pins the window's keys and the panel's read-only line; the step they save is
///     tested headless in WindowDetailViewTests (T46). The eleventh (FO76-CLIPMAP-DRAW addendum C2) does the same
///     for the Ground detail row, whose word and status are tested headless in DetailCardTests and whose values in
///     GroundDetailTests.
/// </summary>
public sealed class PerformanceSettingsSourceContractTests
{
    /// <summary>T42: the preset group's catalog entries and their English text (design PERF-P3B 5.4 S3).</summary>
    private static readonly IReadOnlyDictionary<string, string> PresetGroupStrings =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Performance_PresetGroup.Text"] = "Preset",
            ["Performance_PresetFaithful.Content"] = "Faithful",
            ["Performance_PresetFaithfulLine.Text"] = "The game on its best settings.",
            ["Performance_PresetFaithful.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Values not read from the game are the app's choice.",
            ["Performance_PresetPerformance.Content"] = "Performance",
            ["Performance_PresetPerformanceLine.Text"] = "The game on its low settings.",
            ["Performance_PresetPerformance.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "The game's Low values, where the app draws them.",
            ["Performance_PresetQuality.Content"] = "Quality",
            ["Performance_PresetQualityLine.Text"] = "No stand-ins, to the game's best distance.",
            ["Performance_PresetQuality.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Every model in full. Can be slow.",
            ["Performance_PresetNameFaithful"] = "Faithful",
            ["Performance_PresetNamePerformance"] = "Performance",
            ["Performance_PresetNameQuality"] = "Quality",
            ["Performance_ChangedOne"] = "1 row changed from {0}.",
            ["Performance_ChangedMany"] = "{0} rows changed from {1}.",
            ["Performance_UsePresetValues.Content"] = "Use preset values",
            ["Performance_StatusViewLive"] = "The 3D view updates now.",
            ["Performance_StatusViewNoChange"] = "Nothing changes in this world."
        };

    /// <summary>T42: the preset group's runtime-localized prefixes in the card's markup.</summary>
    private static readonly string[] PresetGroupUids =
    [
        "Performance_PresetGroup",
        "Performance_PresetFaithful",
        "Performance_PresetFaithfulLine",
        "Performance_PresetPerformance",
        "Performance_PresetPerformanceLine",
        "Performance_PresetQuality",
        "Performance_PresetQualityLine",
        "Performance_UsePresetValues"
    ];

    /// <summary>T42: the preset group's automation identifiers (design PERF-P3B 5.4).</summary>
    private static readonly string[] PresetGroupAutomationIds =
    [
        "Settings.Performance.Preset.Faithful",
        "Settings.Performance.Preset.Performance",
        "Settings.Performance.Preset.Quality",
        "Settings.Performance.UsePresetValues"
    ];

    /// <summary>T45: the View rows' catalog entries and their English text (design PERF-P3B 5.4 S4; addendum of
    /// November 15, C and S4-1).</summary>
    private static readonly IReadOnlyDictionary<string, string> ViewRowStrings =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Performance_ViewGroup.Text"] = "View",
            ["Performance_NumbersFor"] = "Numbers for the open world.",
            ["Performance_NumbersNone"] = "Open a game to see its settings.",
            ["Performance_NumbersNoRows"] = "The View rows do not apply to this world.",
            ["Performance_DrawDistanceLabel.Text"] = "Draw distance",
            ["Performance_DrawDistance.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "Draw distance",
            ["Performance_DrawDistance.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "How far away models load.",
            ["Performance_DrawDistanceCells.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "Draw distance in cells",
            ["Performance_DrawDistanceCells.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Distance in cells.",
            ["Performance_LodDistanceLabel.Text"] = "LOD distance",
            ["Performance_LodDistance.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "LOD distance",
            ["Performance_LodDistance.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Where full models end.",
            ["Performance_LodDistanceCells.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "LOD distance in cells",
            ["Performance_LodDistanceCells.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Distance in cells.",
            ["Performance_ChoiceBest.Content"] = "Game best",
            ["Performance_ChoiceLow.Content"] = "Game low",
            ["Performance_ChoiceGame.Content"] = "Game",
            ["Performance_ChoiceCustom.Content"] = "Custom",
            ["Performance_ChoiceNever.Content"] = "Never",
            ["Performance_LabelNotDrawn"] = "Not drawn",
            ["Performance_LabelChanged"] = "Changed",
            ["Performance_LabelFullModels"] = "Full models",
            ["Performance_LabelOurs"] = "Our choice",
            ["Performance_LabelGameValue"] = "Game value",
            ["Performance_HelpNotDrawn"] = "{0}. The app does not draw this game's far models yet.",
            ["Performance_HelpChanged"] = "{0}, changed from the preset.",
            ["Performance_HelpFullModels"] = "{0}. The game draws stand-ins here; the app draws full models.",
            ["Performance_HelpOurs"] = "{0}, the app's choice.",
            ["Performance_HelpGameValue"] =
                "{0}. This is the game's value; its use is not read yet. The app draws full models to it.",
            ["Performance_HelpNever"] = "Never: full models to the draw distance.",
            ["Performance_ViewStops"] = "The view stops at {0} units ({1} cells)."
        };

    /// <summary>T45: the View rows' automation identifiers (design PERF-P3B 5.4).</summary>
    private static readonly string[] ViewRowAutomationIds =
    [
        "Settings.Performance.DrawDistance",
        "Settings.Performance.DrawDistanceCells",
        "Settings.Performance.LodDistance",
        "Settings.Performance.LodDistanceCells"
    ];

    /// <summary>
    ///     T45: the View group's markup in order: its heading, each row's label, list, items (in DetailCard.Choices
    ///     order) and number box, before the Detail group.
    /// </summary>
    private static readonly string[] ViewRowMarkupOrder =
    [
        "l10n:RuntimeLocalization.Uid=\"Performance_UsePresetValues\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ViewGroup\"",
        "AutomationProperties.HeadingLevel=\"Level3\"",
        "x:Name=\"NumbersLine\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_DrawDistanceLabel\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_DrawDistance\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceBest\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceLow\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceCustom\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_DrawDistanceCells\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_LodDistanceLabel\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_LodDistance\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceGame\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceCustom\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_ChoiceNever\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_LodDistanceCells\"",
        "x:Name=\"ViewLimitLine\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_DetailGroup\""
    ];

    /// <summary>T45: the View rows' lines in SetControlsEnabled (a number box only while its row is Custom).</summary>
    private static readonly string[] ViewRowControlLines =
    [
        "DrawDistanceChoice.IsEnabled = enabled;",
        "DrawDistanceCells.IsEnabled = enabled;",
        "LodDistanceChoice.IsEnabled = enabled;",
        "LodDistanceCells.IsEnabled = enabled;"
    ];

    /// <summary>
    ///     T47: what a key press never touches: a resolve of its own, the effective distance, the memory policy's world
    ///     reset, the exact mode, and the profilers' hooks (addendum of November 15, B and D1).
    /// </summary>
    private static readonly string[] PageRenderDistanceBans =
    [
        "ViewerDetailResolver.Resolve(",
        "EffectiveCells",
        "ResetForWorld",
        "_memoryDistanceAdaptationEnabled",
        "Profiler_"
    ];

    /// <summary>
    ///     The Ground detail row's catalog entries and their English text (FO76-CLIPMAP-DRAW addendum C2).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> GroundDetailStrings =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Performance_GroundDetailLabel.Text"] = "Ground detail",
            ["Performance_GroundDetailGame.Text"] = "Fallout 76",
            ["Performance_GroundDetail.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "Ground detail (Fallout 76)",
            ["Performance_GroundDetail.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "How far the ground is drawn in full. Past it, the game's coarser grids.",
            ["Performance_GroundChoiceGame.Content"] = "As the game",
            ["Performance_GroundChoice8.Content"] = "8 cells",
            ["Performance_GroundChoice16.Content"] = "16 cells",
            ["Performance_GroundChoice32.Content"] = "32 cells",
            ["Performance_GroundChoice64.Content"] = "64 cells, the most"
        };

    /// <summary>
    ///     The Ground detail row's markup in order: after the Merged models switch, its label, caption, list and the
    ///     five items in GroundDetail.Choices order, then its word, before the status line.
    /// </summary>
    private static readonly string[] GroundDetailMarkupOrder =
    [
        "AutomationProperties.AutomationId=\"Settings.Performance.MergedModels\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundDetailLabel\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundDetailGame\"",
        "x:Name=\"GroundDetailChoice\"",
        "SelectionChanged=\"GroundDetailChoice_SelectionChanged\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundDetail\"",
        "AutomationProperties.AutomationId=\"Settings.Performance.GroundDetail\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundChoiceGame\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundChoice8\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundChoice16\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundChoice32\"",
        "l10n:RuntimeLocalization.Uid=\"Performance_GroundChoice64\"",
        "x:Name=\"GroundDetailWord\"",
        "x:Name=\"StatusText\""
    ];

    /// <summary>T47: the settings panel's slider, its converter and its guard, gone from the window's files.</summary>
    private static readonly string[] DrawDistanceSliderLeftovers =
    [
        "DrawDistanceSlider.",
        "DrawDistanceSlider =>",
        "DrawDistanceSlider_ValueChanged",
        "DrawDistanceValueLabel",
        "_syncingDrawDistance",
        "DrawDistanceTooltip"
    ];

    /// <summary>
    ///     The view subscribes to the store's Changed event while data is bound and unsubscribes on every unbind (a new
    ///     load, a reset and its disposal all unbind); the handler runs on the saving thread, so it only queues the work
    ///     on the view's dispatcher; the work reloads Merged models through RefreshResidentAssets (design S5), never
    ///     RebuildAssetPipelines alone, and only where a Fallout 4 art source is published, and since PERF-P3B S2 the
    ///     View rows move full detail live in every game, with or without a device, when they differ from what the view
    ///     last applied (design PERF-P3B 4.6). Near misses: a subscription that outlives the view, a handler that
    ///     touches the pipelines from the thread pool, a reload that skips the scene selection and the cell grid, a
    ///     reload of every game's world on each change, P2's early return on the art source kept (a View row change in
    ///     any game but Fallout 4 would reach nothing), the View rows applied before the reload (the reload's
    ///     memory reset would follow the applied line), the View rows applied without the guard (a queued event
    ///     between a new data object and its first grid build would apply the new game's rows at the previous world's
    ///     cell size, review 22:37 (2)), and the guard around the Merged models reconciliation too (a reload owed to
    ///     the new world would wait for nothing).
    /// </summary>
    [Fact]
    public void TheWorldViewFollowsTheSettingsOnItsDispatcherAndReloadsThroughTheRefreshPath()
    {
        var assets = SourceContract.ReadAppSource("WorldView3DControl.Assets.cs");

        Assert.Contains("BindViewerDetail();",
            SourceContract.Extract(assets, "private void BindAssetSources(", "private void UnbindAssetSources("),
            StringComparison.Ordinal);
        Assert.Contains("UnbindViewerDetail();",
            SourceContract.Extract(assets, "private void UnbindAssetSources(", "private void BindViewerDetail("),
            StringComparison.Ordinal);
        Assert.Contains("store.Changed += OnViewerDetailChanged;",
            SourceContract.Extract(assets, "private void BindViewerDetail(", "private void UnbindViewerDetail("),
            StringComparison.Ordinal);
        Assert.Contains("store.Changed -= OnViewerDetailChanged;",
            SourceContract.Extract(assets, "private void UnbindViewerDetail(", "private void OnViewerDetailChanged("),
            StringComparison.Ordinal);
        Assert.Contains("store.Restored += OnViewerDetailChanged;",
            SourceContract.Extract(assets, "private void BindViewerDetail(", "private void UnbindViewerDetail("),
            StringComparison.Ordinal);
        Assert.Contains("store.Restored -= OnViewerDetailChanged;",
            SourceContract.Extract(assets, "private void UnbindViewerDetail(", "private void OnViewerDetailChanged("),
            StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(assets, "Changed += "));
        Assert.Equal(1, SourceContract.CountOccurrences(assets, "Changed -= "));

        var handler = SourceContract.Extract(assets, "private void OnViewerDetailChanged(",
            "private void ApplyViewerDetail(");
        SourceContract.AssertOrder(handler,
            "QueueApplyViewerDetail();",
            "_viewerDetailDispatcher?.TryEnqueue(ApplyViewerDetail);");
        Assert.DoesNotContain("RefreshResidentAssets();", handler, StringComparison.Ordinal);

        var apply = SourceContract.Extract(assets, "private void ApplyViewerDetail(", "private void RefreshResidentAssets(");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "_viewerDetailStore is null",
            "var resolved = ResolveViewerDetail(data.Game);",
            "_resolvedViewerDetail is { } built",
            "_combinedArtRenderCache is not null && resolved.MergedModels.Value != built.MergedModels.Value",
            "RefreshResidentAssets();",
            "else",
            "_resolvedViewerDetail = resolved with { MergedModels = built.MergedModels };",
            "WindowDetailView.AppliedToWorld(_viewAppliedData, _cellSize, data, data.CellWorldSize) && " +
            "_appliedView is { } applied && WindowDetailView.ViewRowsDiffer(applied, resolved)",
            "ApplyResolvedView(resolved);",
            "LogAppliedView();");
        Assert.Equal(1, SourceContract.CountOccurrences(apply, "AppliedToWorld("));
        Assert.Equal(1, SourceContract.CountOccurrences(apply, "ApplyResolvedView("));
        Assert.DoesNotContain("RebuildAssetPipelines", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("_combinedArtRenderCache is null", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveAsync", apply, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every reference pipeline build resolves the saved values (after the store's first load) and sets
    ///     UseCombinedObjects before it publishes the art source, so the cells the art source's change drops bake under
    ///     the new value; the view reports a live Fallout 4 world to the window for the card's status line and withdraws
    ///     it when the pipeline goes. Near misses: the setting applied after the publish (cells bake under the old value),
    ///     resolved with the defaults in the GUI, a first build that does not wait for the load, and a report that is
    ///     never withdrawn (the card would say "reload now" with no world open). Since PERF-P3B S2 revision 2 the build
    ///     also records the data object its resolve is for, and a wait that runs out registers the view's one follow-up
    ///     (no second continuation of its own, review 22:37 (1)).
    /// </summary>
    [Fact]
    public void ThePipelineSetsMergedModelsFromTheSavedValuesBeforeItPublishesTheArtSource()
    {
        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");

        var init = SourceContract.Extract(pipeline, "private void TryInitReferencePipeline(",
            "internal string? TryResolveFallbackMeshPath(");
        SourceContract.AssertOrder(init,
            "_resolvedViewerDetail = ResolveViewerDetail(data.Game);",
            "_resolvedViewerDetailData = data;",
            "data.RenderCache.UseCombinedObjects = _resolvedViewerDetail.MergedModels.Value;",
            "data.RenderCache.SetCombinedArt(_referenceMeshCache12.CombinedArt);",
            "_combinedArtRenderCache = data.RenderCache;",
            "MainWindow.Instance?.ReportLiveMergedModels(this, true);");

        var dispose = SourceContract.Extract(pipeline, "private void DisposeReferencePipeline(",
            "private ResolvedViewerDetail ResolveViewerDetail(");
        SourceContract.AssertOrder(dispose,
            "_combinedArtRenderCache?.SetCombinedArt(null);",
            "_combinedArtRenderCache = null;",
            "MainWindow.Instance?.ReportLiveMergedModels(this, false);");

        var resolve = pipeline[pipeline.IndexOf("private ResolvedViewerDetail ResolveViewerDetail(", StringComparison.Ordinal)..];
        // PERF-P3B S2 (design 4.6, 7.2): both resolves name the perspective view, the profilers' Defaults included.
        SourceContract.AssertOrderIgnoringWhitespace(resolve,
            "MainWindow.Instance?.ViewerDetail is not { } store",
            "DetailMode.Defaults",
            "DetailView.Perspective",
            "var ready = store.Ready;",
            "Core.Orchestration.NonPumpingWait.Wait(ready, ViewerDetailLoadWait)",
            "_ = _viewerDetailFollowUp.Register(ready, QueueApplyViewerDetail);",
            "ViewerDetailResolver.Resolve(store.Current, DetailMode.Saved, game, Core.EnvironmentVariables.Get, " +
            "DetailView.Perspective)");
        Assert.Equal(2, SourceContract.CountOccurrences(pipeline, "ViewerDetailResolver.Resolve("));
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "UseCombinedObjects ="));
    }

    /// <summary>
    ///     Every pipeline build writes the resolve line and, when its Fallout 4 references draw unlike render world's
    ///     default, the unlike-render-world line, both built by the Core helpers whose literal text
    ///     ViewerDetailPresetsTests pins headless (design PERF-PRESETS 4 and 7, step P2). Only the call site is a source
    ///     contract: TryInitReferencePipeline is App code that needs a D3D12 device. Near misses: P1's condition (a line
    ///     only for a value saved off, silent under the Quality preset, review S4), the old literal kept beside the
    ///     helper, and its "until P2's receipt" comment left behind.
    /// </summary>
    [Fact]
    public void ThePipelineLogsTheResolveLineAndTheUnlikeRenderWorldLineFromTheCoreHelpers()
    {
        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");

        var init = SourceContract.Extract(pipeline, "private void TryInitReferencePipeline(",
            "internal string? TryResolveFallbackMeshPath(");
        SourceContract.AssertOrder(init,
            "_resolvedViewerDetail = ResolveViewerDetail(data.Game);",
            "Log.Info(ViewerDetailPresets.FirstResolveLine(_resolvedViewerDetail));",
            "if (ViewerDetailPresets.UnlikeRenderWorldLine(_resolvedViewerDetail) is { } unlikeRenderWorld)",
            "Log.Info(unlikeRenderWorld);",
            "data.RenderCache.SetCombinedArt(_referenceMeshCache12.CombinedArt);");
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "FirstResolveLine("));
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "UnlikeRenderWorldLine("));
        Assert.DoesNotContain("Source: DetailSource.Saved, Value: false", pipeline, StringComparison.Ordinal);
        Assert.DoesNotContain("unlike render world.\"", pipeline, StringComparison.Ordinal);
        Assert.DoesNotContain("Until P2's receipt", pipeline, StringComparison.Ordinal);
    }

    /// <summary>
    ///     T40 (design PERF-P3B 4.6, 7.1): the 3D view applies the View rows on a new world (a new data object) and on
    ///     a new cell size, never on another grid build of the same world (an asset refresh would undo a profiler
    ///     pose), through the unsaved funnel, from its own record of what it applied; a reset forgets that record. Step
    ///     P4's order is kept: the cell-size block, then the memory reset, and the applied line is logged after the
    ///     reset, so it reports the distance the view draws (the funnel's clamp and any memory limit included). The
    ///     stress bookmark and the profiler poses keep their own distances and never read the rows. Revision 2 (review
    ///     22:37 (1)): the grid build never waits for the settings' first load: it takes the pipeline build's resolve
    ///     when that was made for this data object, else resolves without a wait, and every follow-up on the load is
    ///     registered through the view's one LoadFollowUp. A last resort, stated: WorldView3DControl is App code that
    ///     is not compiled into the test project and needs a D3D12 device; the decisions themselves (AppliedToWorld,
    ///     SameWorldSnapshot, ResolveWithoutWaiting, LoadFollowUp) are tested for real in WindowDetailViewTests, and
    ///     these pins prove only that the window calls them where it must. Near misses: the old cell-size test alone (a
    ///     first Fallout world keeps the field initializer's 16 cells and a same-size world keeps the last world's
    ///     distance), the pipeline's record read in place of a resolve for this world (stale, or another world's), the
    ///     waiting resolve in the grid build (a second wait of up to 5 s with a device, a new one without), a second
    ///     continuation on the load, a log before the reset (it would report a limit the reset then clears), a cap,
    ///     clamp or policy of S2's own, and a save.
    /// </summary>
    [Fact]
    public void TheViewAppliesTheViewRowsOnANewWorldOrCellSizeAndNeverSaves()
    {
        var cells = SourceContract.ReadAppSource("WorldView3DControl.Cells.cs");
        var grid = SourceContract.Extract(cells, "private void TryBuildCellGrid()", "private void LoadDistantTerrain(");
        SourceContract.AssertOrderIgnoringWhitespace(grid,
            "var viewApplied = false;",
            "if (!WindowDetailView.AppliedToWorld(_viewAppliedData, _cellSize, _data, _data.CellWorldSize))",
            "_cellSize = _data.CellWorldSize;",
            "_viewAppliedData = _data;",
            "ApplyResolvedView(ResolveViewerDetailWithoutWaiting(_data));",
            "viewApplied = true; }",
            "ResetLiveMemoryPressure();",
            "if (viewApplied)",
            "LogAppliedView();",
            "_unitScale = GameProfiles.HumanScaleFactor(_data.Game);");
        Assert.Equal(1, SourceContract.CountOccurrences(grid, "ApplyResolvedView("));
        Assert.Equal(1, SourceContract.CountOccurrences(grid, "ResetLiveMemoryPressure();"));
        Assert.Equal(1, SourceContract.CountOccurrences(grid, "LogAppliedView();"));
        Assert.DoesNotContain("SetRenderDistance(", grid, StringComparison.Ordinal);
        Assert.DoesNotContain("_resolvedViewerDetail", grid, StringComparison.Ordinal);
        // Review 22:37 (1): no wait in the grid build, with or without a device.
        Assert.DoesNotContain("ResolveViewerDetail(", grid, StringComparison.Ordinal);
        Assert.DoesNotContain("NonPumpingWait", grid, StringComparison.Ordinal);
        Assert.DoesNotContain(".Wait(", grid, StringComparison.Ordinal);
        Assert.DoesNotContain("GetResult()", grid, StringComparison.Ordinal);

        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");
        Assert.Contains("private object? _viewAppliedData;", pipeline, StringComparison.Ordinal);
        Assert.Contains("private ResolvedViewerDetail? _appliedView;", pipeline, StringComparison.Ordinal);
        Assert.Contains("private object? _resolvedViewerDetailData;", pipeline, StringComparison.Ordinal);
        Assert.Contains("private readonly WindowDetailView.LoadFollowUp _viewerDetailFollowUp = new();", pipeline,
            StringComparison.Ordinal);
        var noWait = SourceContract.Extract(pipeline, "private ResolvedViewerDetail ResolveViewerDetailWithoutWaiting(",
            "private void ApplyResolvedView(");
        SourceContract.AssertOrderIgnoringWhitespace(noWait,
            "if (WindowDetailView.SameWorldSnapshot(_resolvedViewerDetail, _resolvedViewerDetailData, data) is " +
            "{ } built)",
            "return built;",
            "var resolved = WindowDetailView.ResolveWithoutWaiting(MainWindow.Instance?.ViewerDetail, data.Game, " +
            "Core.EnvironmentVariables.Get, _viewerDetailFollowUp, QueueApplyViewerDetail, " +
            "out var followUpRegistered);",
            "if (followUpRegistered)",
            "Log.Info(",
            "return resolved;");
        Assert.DoesNotContain("NonPumpingWait", noWait, StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveViewerDetail(", noWait, StringComparison.Ordinal);
        Assert.DoesNotContain("Log.Warn", noWait, StringComparison.Ordinal);
        Assert.DoesNotContain(".Wait(", noWait, StringComparison.Ordinal);
        Assert.DoesNotContain("GetResult()", noWait, StringComparison.Ordinal);
        // One coalescing place for every follow-up on the load: the view's LoadFollowUp, never a continuation of its
        // own in any of the three files.
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "_viewerDetailFollowUp.Register("));
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "LoadFollowUp"));
        Assert.Equal(0, SourceContract.CountOccurrences(cells, "LoadFollowUp"));
        Assert.Equal(0, SourceContract.CountOccurrences(pipeline, "ContinueWith("));
        Assert.Equal(0, SourceContract.CountOccurrences(cells, "ContinueWith("));
        Assert.Equal(1, SourceContract.CountOccurrences(cells, "ResolveViewerDetailWithoutWaiting("));
        var apply = SourceContract.Extract(pipeline, "private void ApplyResolvedView(", "private void LogAppliedView(");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "_appliedView = resolved;",
            "if (DetailDistances.For(resolved, _cellSize) is not { } distances)",
            "SetRenderDistance(DefaultRenderDistanceCells * _cellSize);",
            "return;",
            "SetRenderDistance(distances.FullDetailUnits);");
        Assert.DoesNotContain("SaveAsync", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("Math", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("_fullDetailMemoryPolicy", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("Log.", apply, StringComparison.Ordinal);
        var log = pipeline[pipeline.IndexOf("private void LogAppliedView(", StringComparison.Ordinal)..];
        SourceContract.AssertContainsIgnoringWhitespace(
            "Log.Info(WindowDetailView.AppliedLine(applied, distances, _cellSize, _renderDistance));", log);
        Assert.DoesNotContain("SetRenderDistance(", log, StringComparison.Ordinal);
        Assert.Equal(0, SourceContract.CountOccurrences(pipeline, "SaveAsync"));

        var assets = SourceContract.ReadAppSource("WorldView3DControl.Assets.cs");
        var reset = SourceContract.Extract(assets, "internal void ResetData()", "private void RetireAssetPipelines()");
        Assert.Contains("_viewAppliedData = null;", reset, StringComparison.Ordinal);
        Assert.Contains("_appliedView = null;", reset, StringComparison.Ordinal);
        Assert.Contains("_resolvedViewerDetailData = null;", reset, StringComparison.Ordinal);
        Assert.Equal(0, SourceContract.CountOccurrences(assets, "ContinueWith("));
        Assert.Equal(0, SourceContract.CountOccurrences(assets, "LoadFollowUp"));
        Assert.Equal(0, SourceContract.CountOccurrences(assets + cells, ".Register("));
        // Each record is written in two places only, over the four files that hold the control's data path
        // (LoadData is in the .xaml.cs); the space after the = keeps a == comparison out of the count. The
        // snapshot's owner: the pipeline build sets it, the reset clears it. The applied data object: the grid build
        // and the reset. The applied resolve: ApplyResolvedView and the reset.
        var control = pipeline + assets + cells + SourceContract.ReadAppSource("WorldView3DControl.xaml.cs");
        Assert.Equal(2, SourceContract.CountOccurrences(control, "_resolvedViewerDetailData = "));
        Assert.Equal(2, SourceContract.CountOccurrences(control, "_viewAppliedData = "));
        Assert.Equal(2, SourceContract.CountOccurrences(control, "_appliedView = "));

        // The distance the applied line reports is P4's effective one: the funnel requests through the memory policy
        // and the field is the policy's effective cells (Toolbar.cs and MemoryPolicy.cs are read, not changed).
        var toolbar = SourceContract.ReadAppSource("WorldView3DControl.Toolbar.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(toolbar, "private void SetRenderDistance(float distance)",
                "private void SyncDrawDistanceSlider()"),
            "_fullDetailMemoryPolicy.Request(",
            "ApplyEffectiveRenderDistance();");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_renderDistance = _fullDetailMemoryPolicy.EffectiveCells * _cellSize;",
            SourceContract.ReadAppSource("WorldView3DControl.MemoryPolicy.cs"));

        // The stress bookmark and the profiler poses keep their own distances and never read the rows.
        Assert.Contains("SetRenderDistance(DefaultRenderDistanceCells * _cellSize)",
            SourceContract.ReadAppSource("WorldView3DControl.Camera.cs"), StringComparison.Ordinal);
        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        Assert.DoesNotContain("ApplyResolvedView", profiling, StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveViewerDetail", profiling, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The window capture writes the detail receipt from the view's own resolved values through DetailReceipt.Fields,
    ///     the function render world prints with (design PERF-PRESETS 4), beside the SpeedTree fields; it never resolves
    ///     again. The fields and their order are pinned headless in DetailReceiptTests; only the call site is a source
    ///     contract (App code that needs a D3D12 device). The receipt is written only while a reference pipeline exists:
    ///     the Pipeline sets _resolvedViewerDetail before it knows whether a pipeline will be built and never clears it.
    ///     Near misses: a capture that resolves the saved settings again (it could differ from what the frame drew), a
    ///     receipt keyed on _resolvedViewerDetail alone (a capture with no pipeline, or after a failed build, would record
    ///     values nothing drew with, review CL-2), and field names written by hand in the App file.
    /// </summary>
    [Fact]
    public void TheWindowCaptureWritesTheReceiptFromTheViewsResolvedValues()
    {
        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");

        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "if (_references is not null && _resolvedViewerDetail is { } detail)",
            "foreach (var (name, value) in DetailReceipt.Fields(detail, _renderDistance, " +
            "_referenceMeshCache12?.DecodedMeshCacheByteBudget, _ringBuffer12?.BytesPerFrame))",
            "foreach (var name in DetailReceipt.FieldNames)",
            "fields[\"speedTreeRuntimeLodEnabled\"] =");
        Assert.DoesNotContain("ViewerDetailResolver", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("\"detail.", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("\"memory.", capture, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The command-line capture sets Merged models from the values the command resolved once from --detail, before
    ///     the first bake, and never opens the app's settings store itself (review M5: a capture must not change with what
    ///     someone saved in the app unless --detail saved says so, and tests must never read the user's file); the command
    ///     resolves through ResolveDetail (tested headless in WorldTerrainNativeCaptureCommandTests), hands the same
    ///     instance to the capture and prints it as the receipt line. Near misses: a second resolution inside the capture
    ///     (the receipt could differ from the draw), the store read here, and the value set after GetPlacementList has
    ///     baked.
    /// </summary>
    [Fact]
    public void TheCommandLineCaptureDrawsTheValuesItsReceiptPrintsBeforeTheFirstBake()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldReferenceNativeCapture12.cs");

        SourceContract.AssertOrderIgnoringWhitespace(source,
            "_meshes = new ReferenceMeshCache12(",
            "context.Cache.UseCombinedObjects = context.Detail.MergedModels.Value;",
            "context.Cache.SetCombinedArt(_meshes.CombinedArt);",
            "context.Cache.GetPlacementList");
        Assert.DoesNotContain("ViewerDetailResolver", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ViewerDetailSettingsStore", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DetailMode.Saved", source, StringComparison.Ordinal);
        Assert.DoesNotContain("workflows.json", source, StringComparison.Ordinal);

        var command = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Commands", "Render", "WorldTerrainNativeCaptureCommand.cs");
        var runner = SourceContract.ReadAppSource("WorldTerrainNativeCaptureRunner.cs");
        var run = runner[runner.IndexOf("internal static async Task<int> RunAsync(", StringComparison.Ordinal)..];
        SourceContract.AssertOrderIgnoringWhitespace(run,
            "var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine);",
            "Detail = detail };",
            "atmosphere) with { Detail = detail };",
            "Console.WriteLine(DetailReceipt.Line(captured.Detail ?? detail, renderDistanceUnits: null, " +
            "decodedCacheBytes: null, uploadRingBytes: null));");
        Assert.Equal(1, SourceContract.CountOccurrences(command, "ViewerDetailResolver.Resolve("));
        Assert.Equal(0, SourceContract.CountOccurrences(runner, "ViewerDetailResolver.Resolve("));
        // T36 (design PERF-P3B 4.4, 7.1): the one resolve names the orthographic view. A last resort, stated: Unset and
        // Orthographic print the same by design, so no behavior test can tell them apart. Near miss: the four-argument
        // Resolve (DetailView.Unset), which WorldTerrainNativeCaptureCommandTests cannot see. Since FO76-GROUND-CLI
        // the view is ResolveDetail's parameter, Orthographic by default for today's callers, passed to the resolve.
        Assert.Contains("Action<string> warn, DetailView view = DetailView.Orthographic)", command,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaMultitool.Core.EnvironmentVariables.Get, view)", command, StringComparison.Ordinal);

        // The action hands the backend the PARSED mode and the app's file (review CL-3): a constant mode, or a
        // source over another file, passes every headless test.
        SourceContract.AssertOrderIgnoringWhitespace(command,
            "var detailMode = ParseDetailMode(parsed.GetValue(detail)!);",
            "if (WindowsNativeCapture.Backend is { } native)",
            "detailMode, new FileViewerDetailSettingsSource(), token);");
        Assert.Equal(1, SourceContract.CountOccurrences(command, "new FileViewerDetailSettingsSource("));
    }

    /// <summary>
    ///     Every key the card binds exists in the English catalog with its few-word text (read for real, not from source),
    ///     and the card's markup and code name exactly those keys; the switch's runtime-localized prefix carries an
    ///     accessible name (XamlAccessibilityRatchetTests accepts RuntimeLocalization.Uid as the name, so the catalog entry
    ///     is what actually names it). Near misses: a key typed differently in the markup and the catalog (a blank label
    ///     or a switch without a spoken name), and a description that contradicts the defaults (review M8).
    /// </summary>
    [Fact]
    public void TheCardsStringsExistAndItsMarkupAndCodeUseThem()
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Performance_Title"] = "Performance",
            ["Performance_Description"] = "Stand-ins trade detail for speed.",
            ["Performance_DetailGroup.Text"] = "Detail",
            ["Performance_MergedModelsLabel.Text"] = "Merged models",
            ["Performance_MergedModelsGame.Text"] = "Fallout 4",
            ["Performance_MergedModels.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"] =
                "Merged models (Fallout 4)",
            ["Performance_MergedModels.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"] =
                "Off: each object draws from its own model.",
            ["Performance_StatusLive"] = "Fallout 4 objects reload now.",
            ["Performance_StatusNextLoad"] = "Applies at the next Fallout 4 load.",
            ["Performance_StatusSaveFailed"] = "Not saved; see the log."
        };
        foreach (var (key, text) in expected)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var actual), key);
            Assert.Equal(text, actual);
        }

        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        foreach (var uid in new[]
                 {
                     "Performance_DetailGroup", "Performance_MergedModelsLabel", "Performance_MergedModelsGame",
                     "Performance_MergedModels"
                 })
        {
            Assert.Contains($"l10n:RuntimeLocalization.Uid=\"{uid}\"", markup, StringComparison.Ordinal);
        }

        Assert.Contains("Toggled=\"MergedModelsToggle_Toggled\"", markup, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.AutomationId=\"Settings.Performance.MergedModels\"", markup,
            StringComparison.Ordinal);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        foreach (var key in new[]
                 {
                     "\"Performance_StatusLive\"",
                     "\"Performance_StatusNextLoad\"", "\"Performance_StatusSaveFailed\""
                 })
        {
            Assert.Contains(key, code, StringComparison.Ordinal);
        }

        Assert.Contains("store.SaveAsync(store.Current with { MergedModels = MergedModelsToggle.IsOn })", code,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     T42 (design PERF-P3B 4.7, 5.4, 7.1; addendum of November 15, B1 and D1): every key of the preset group
    ///     exists in the English catalog with its text (read for real); the markup names its prefixes, automation
    ///     identifiers, heading and handlers; the code picks a preset and Use preset values through the store's one
    ///     selection call and words the status through DetailCard; the 3D view reports its world to the window as the
    ///     first statement of ApplyResolvedView (a world the rows do not apply to reports too) and withdraws it on
    ///     every unbind; the window keeps the last reporter. The card's decisions are tested headless in
    ///     DetailCardTests; these pins prove only the App wiring (XAML code-behind and WorldView3DControl are not
    ///     compiled into the test project). Near misses: a key typed differently in the markup and the catalog (a
    ///     radio with no spoken name), a pick saved through SaveAsync (the rows the store owns would stay), a status
    ///     from HasLiveMergedModels for a preset, the report after the branch for a world the rows do not apply to
    ///     (the card would say "Applies when a world opens." with a classic world open), the report from _data.Game
    ///     (nullable there), a report never withdrawn, and a withdrawal that clears another view's world.
    /// </summary>
    [Fact]
    public void ThePresetGroupsStringsExistAndTheCardAndTheViewUseThem()
    {
        foreach (var (key, text) in PresetGroupStrings)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var actual), key);
            Assert.Equal(text, actual);
        }

        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        foreach (var uid in PresetGroupUids)
        {
            Assert.Contains($"l10n:RuntimeLocalization.Uid=\"{uid}\"", markup, StringComparison.Ordinal);
        }

        foreach (var automationId in PresetGroupAutomationIds)
        {
            Assert.Contains($"AutomationProperties.AutomationId=\"{automationId}\"", markup, StringComparison.Ordinal);
        }

        SourceContract.AssertOrder(markup,
            "l10n:RuntimeLocalization.Uid=\"Performance_PresetGroup\"",
            "AutomationProperties.HeadingLevel=\"Level3\"",
            "l10n:RuntimeLocalization.Uid=\"Performance_PresetFaithful\"",
            "l10n:RuntimeLocalization.Uid=\"Performance_UsePresetValues\"",
            "l10n:RuntimeLocalization.Uid=\"Performance_DetailGroup\"");
        Assert.Equal(3, SourceContract.CountOccurrences(markup, "Checked=\"PresetRadio_Checked\""));
        Assert.Equal(3, SourceContract.CountOccurrences(markup, "GroupName=\"PerformancePreset\""));
        Assert.Contains("Click=\"UsePresetValuesButton_Click\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ChangedLine\"", markup, StringComparison.Ordinal);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var pick = SourceContract.Extract(code, "private void PresetRadio_Checked(",
            "private void UsePresetValuesButton_Click(");
        SourceContract.AssertOrderIgnoringWhitespace(pick,
            "if (_showing || _retired || _store is not { } store || PresetOf(sender) is not { } preset)",
            "var before = store.Current;",
            "if (before.Preset == preset)",
            "return;",
            "store.SelectPresetAsync(preset)");
        // Fix pass of November 15, B4: the saved preset's Checked (raised by Show) returns, changed rows or not.
        Assert.DoesNotContain("ChangedLineKey", pick, StringComparison.Ordinal);
        var use = SourceContract.Extract(code, "private void UsePresetValuesButton_Click(",
            "private void SaveSelection(");
        Assert.Contains("store.SelectPresetAsync(store.Current.Preset)", use, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(code, "SelectPresetAsync("));
        Assert.DoesNotContain("SaveAsync", pick + use, StringComparison.Ordinal);
        var selection = SourceContract.Extract(code, "private void SaveSelection(", "private DetailPreset? PresetOf(");
        SourceContract.AssertOrderIgnoringWhitespace(selection,
            "_lastSave = save;",
            "Show(after);",
            "ShowStatus(DetailCard.StatusKey(before, after, _world));",
            "_lastReport = ReportAsync(save);");
        Assert.DoesNotContain("HasLiveMergedModels", selection, StringComparison.Ordinal);
        var changedLine = SourceContract.Extract(code, "private void ShowChangedLine(",
            "private void MergedModelsToggle_Toggled(");
        SourceContract.AssertOrderIgnoringWhitespace(changedLine,
            "DetailCard.ChangedLineKey(settings) is not { } key",
            "Localization.Strings.Get(DetailCard.PresetNameKey(settings.Preset))",
            "RuntimeLocalization.SetText(ChangedLine, key, name);",
            "RuntimeLocalization.SetText(ChangedLine, key, count, name);");

        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");
        var apply = SourceContract.Extract(pipeline, "private void ApplyResolvedView(", "private void LogAppliedView(");
        SourceContract.AssertOrder(apply,
            "MainWindow.Instance?.ReportLiveWorld(this, new DetailWorld(resolved.Game, _cellSize, MaxRenderDistance));",
            "_appliedView = resolved;",
            "if (DetailDistances.For(resolved, _cellSize) is not { } distances)");
        Assert.Equal(1, SourceContract.CountOccurrences(pipeline, "ReportLiveWorld("));
        var assets = SourceContract.ReadAppSource("WorldView3DControl.Assets.cs");
        SourceContract.AssertOrder(
            SourceContract.Extract(assets, "private void UnbindViewerDetail(", "private void OnViewerDetailChanged("),
            "_viewerDetailDispatcher = null;",
            "MainWindow.Instance?.ReportLiveWorld(this, null);");
        Assert.Equal(1, SourceContract.CountOccurrences(assets, "ReportLiveWorld("));

        var window = SourceContract.ReadAppSource("MainWindow.xaml.cs");
        var report = SourceContract.Extract(window, "internal void ReportLiveWorld(object view, DetailWorld? world)",
            "public MainWindow()");
        SourceContract.AssertOrderIgnoringWhitespace(report,
            "if (world is not null)",
            "_liveWorldView = view;",
            "LiveWorld = world;",
            "else if (ReferenceEquals(_liveWorldView, view))",
            "LiveWorld = null;");
        Assert.Contains("internal DetailWorld? LiveWorld { get; private set; }", window, StringComparison.Ordinal);
    }

    /// <summary>
    ///     T45 (design PERF-P3B 4.8, 5.4, 7.1; addendum of November 15, B and B2): every key of the View rows exists
    ///     in the English catalog with its text (read for real); the markup holds the group between the preset group
    ///     and the Detail group, with each row's list items in DetailCard.Choices order, its number box limited to 4
    ///     to 200 cells, and its prefixes, automation identifiers and handlers; the code shows the rows from
    ///     DetailCard for the window's LiveWorld in every Show, shows them again on each Settings visit, saves a row
    ///     through the store's row change and words the status through DetailCard, clears a help text with no key,
    ///     and never reads the view's memory policy. The rows' decisions are tested headless in DetailCardTests; these
    ///     pins prove only the App wiring (XAML code-behind is not compiled into the test project). Near misses: list
    ///     items in another order than Choices (a pick of Game low would save Custom), a row saved through
    ///     SelectPresetAsync (the other rows would be reset), a status from HasLiveMergedModels, a refresh that does
    ///     not show the rows (a Page Up saved in the 3D view would stay hidden), a number box without its limits, a
    ///     row read from the view's effective distance (a memory limit would reach the card), and a key typed
    ///     differently in the markup and the catalog.
    /// </summary>
    [Fact]
    public void TheViewRowsStringsExistAndTheCardUsesThem()
    {
        foreach (var (key, text) in ViewRowStrings)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var actual), key);
            Assert.Equal(text, actual);
        }

        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        SourceContract.AssertOrder(markup, ViewRowMarkupOrder);
        foreach (var automationId in ViewRowAutomationIds)
        {
            Assert.Contains($"AutomationProperties.AutomationId=\"{automationId}\"", markup, StringComparison.Ordinal);
        }

        Assert.Equal(2, SourceContract.CountOccurrences(markup, "SelectionChanged=\"DistanceChoice_SelectionChanged\""));
        Assert.Equal(2, SourceContract.CountOccurrences(markup, "ValueChanged=\"DistanceCells_ValueChanged\""));
        // Two View rows and, since the owner's note of December 7, the two Placed lighting rows (Light draw distance
        // steps by one cell like the View rows; Maximum placed lights by 16).
        Assert.Equal(4, SourceContract.CountOccurrences(markup, "<Slider "));
        Assert.Equal(2, SourceContract.CountOccurrences(markup, "Maximum=\"200\""));
        Assert.Equal(3, SourceContract.CountOccurrences(markup, "StepFrequency=\"1\""));
        Assert.Equal(4, SourceContract.CountOccurrences(markup, "SmallChange="));
        Assert.DoesNotContain("<NumberBox ", markup, StringComparison.Ordinal);
        // Six for the two View rows and five for the Ground detail row (FO76-CLIPMAP-DRAW addendum C2, F2).
        Assert.Equal(11, SourceContract.CountOccurrences(markup, "<ComboBoxItem "));
        Assert.DoesNotContain("Performance_CellLods", markup, StringComparison.Ordinal);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var show = SourceContract.Extract(code, "private void Show(ViewerDetailSettings settings)",
            "private void ShowRows(");
        SourceContract.AssertOrder(show, "_showing = true;", "ShowChangedLine(settings);", "ShowRows(settings);",
            "_showing = false;");
        var rows = SourceContract.Extract(code, "private void ShowRows(", "private static void ShowRow(");
        SourceContract.AssertOrderIgnoringWhitespace(rows,
            "var world = _world;",
            "RuntimeLocalization.SetText(NumbersLine, DetailCard.NumbersKey(world));",
            "DetailCard.DrawDistance(settings, world)",
            "DetailCard.LodDistance(settings, world)",
            "DetailCard.ViewLimitKey(drawDistance, lodDistance)",
            "world.MaxDrawnUnits.ToString(\"N0\", CultureInfo.CurrentCulture),",
            "FormatCells(MathF.Round(world.MaxDrawnUnits / world.CellSize, 1, MidpointRounding.AwayFromZero))");
        var row = SourceContract.Extract(code, "private static void ShowRow(", "private static string FormatCells(");
        SourceContract.AssertOrderIgnoringWhitespace(row,
            "DetailCard.Choices(row.Row)",
            "cells.Value = Math.Clamp(",
            "DetailCard.WordKey(row.Word)",
            "DetailCard.HelpKey(row.Row, row.Choice, row.Word, row.Cells)",
            "RuntimeLocalization.SetRaw(control, AutomationProperties.HelpTextProperty, null);",
            "RuntimeLocalization.Bind(control, AutomationProperties.HelpTextProperty,",
            "catalog => catalog.Format(key, number(catalog)));");
        Assert.Contains("cells.ToString(\"0.##\", CultureInfo.CurrentCulture)", code, StringComparison.Ordinal);

        var refresh = SourceContract.Extract(code, "private void Refresh()",
            "internal async ValueTask RetireAsync()");
        SourceContract.AssertOrderIgnoringWhitespace(refresh,
            "if (_store is not { } store || !store.Ready.IsCompletedSuccessfully) return;",
            "Show(store.Current);");
        var enable = SourceContract.Extract(code, "private void SetControlsEnabled(bool enabled)",
            "private void Show(ViewerDetailSettings settings)");
        foreach (var control in ViewRowControlLines)
        {
            Assert.Contains(control, enable, StringComparison.Ordinal);
        }

        var save = SourceContract.Extract(code, "private void SaveRow(", "private async Task ReportAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(save,
            "var before = store.Current;",
            "store.SaveAsync(store.Current with { DrawDistance = value })",
            "store.SaveAsync(store.Current with { LodDistance = value })",
            "_lastSave = save;",
            "Show(store.Current);",
            "ShowStatus(DetailCard.StatusKey(before, store.Current, _world));",
            "_lastReport = ReportAsync(save);");
        Assert.DoesNotContain("HasLiveMergedModels", save, StringComparison.Ordinal);
        var handlers = SourceContract.Extract(code, "private void DistanceChoice_SelectionChanged(",
            "private void SaveRow(");
        SourceContract.AssertOrderIgnoringWhitespace(handlers,
            "if (_showing || _retired || _store is not { } store || sender is not ComboBox list)",
            "DetailCard.ValueOf(choice, shown)",
            "if (_showing || _retired || sender is not Slider slider)",
            "DetailCard.ValueOf(DetailChoice.Custom, args.NewValue)",
            "ShowAmount(slider, amount, word, AmountText(new DetailRowAmount(value.Number, units)), null);",
            "if (_store is not { } store) return;");
        Assert.DoesNotContain("SaveAsync", handlers, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(code, "SelectPresetAsync("));
        // The card shows the saved requests: the view's memory policy never reaches it (addendum of November 15, B).
        Assert.DoesNotContain("EffectiveCells", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RequestedCells", code, StringComparison.Ordinal);
        Assert.DoesNotContain("_fullDetailMemoryPolicy", code, StringComparison.Ordinal);
        Assert.DoesNotContain("_renderDistance", code, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Ground detail row (FO76-CLIPMAP-DRAW addendum C2, F2): every key exists in the English catalog with its
    ///     text (read for real); the markup puts the row after the Merged models switch and before the status line,
    ///     with its five items in GroundDetail.Choices order, its prefixes, automation identifier and handler; the
    ///     code enables the list with the other controls, shows it from GroundDetail and DetailCard in every Show
    ///     under the showing guard, and saves a choice through the store's row change, shown and worded as a preset
    ///     selection is. The row's word and status are tested headless in DetailCardTests and its values in
    ///     GroundDetailTests; these pins prove only the App wiring. Near misses: items in another order than Choices
    ///     (a pick of 8 cells would save 16), the list left disabled, a row not shown by Show (the saved value would
    ///     not show on a Settings visit), a choice saved through SelectPresetAsync (the other rows would be reset), a
    ///     handler without the showing guard (Show would save what it shows), and a key typed differently in the
    ///     markup and the catalog.
    /// </summary>
    [Fact]
    public void TheGroundDetailRowsStringsExistAndTheCardUsesThem()
    {
        foreach (var (key, text) in GroundDetailStrings)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var actual), key);
            Assert.Equal(text, actual);
        }

        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        SourceContract.AssertOrder(markup, GroundDetailMarkupOrder);
        Assert.Equal(1,
            SourceContract.CountOccurrences(markup, "SelectionChanged=\"GroundDetailChoice_SelectionChanged\""));

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var enable = SourceContract.Extract(code, "private void SetControlsEnabled(bool enabled)",
            "private void Show(ViewerDetailSettings settings)");
        Assert.Contains("GroundDetailChoice.IsEnabled = enabled;", enable, StringComparison.Ordinal);
        var show = SourceContract.Extract(code, "private void Show(ViewerDetailSettings settings)",
            "private void ShowRows(");
        SourceContract.AssertOrder(show, "_showing = true;", "ShowRows(settings);", "ShowGroundDetail(settings);",
            "_showing = false;");
        var ground = SourceContract.Extract(code, "private void ShowGroundDetail(", "private void ShowChangedLine(");
        SourceContract.AssertOrderIgnoringWhitespace(ground,
            "GroundDetailChoice.SelectedIndex = GroundDetail.ChoiceIndex(settings.GroundDetail);",
            "DetailCard.GroundDetailWord(settings, _world)",
            "DetailCard.WordKey(word)",
            "RuntimeLocalization.SetText(GroundDetailWord, wordKey);");
        var handler = SourceContract.Extract(code, "private void GroundDetailChoice_SelectionChanged(",
            "private void DistanceChoice_SelectionChanged(");
        SourceContract.AssertOrderIgnoringWhitespace(handler,
            "if (_showing || _retired || _store is not { } store)",
            "GroundDetail.Choices[index]",
            "if (value == before.GroundDetail)",
            "store.SaveAsync(before with { GroundDetail = value })",
            "SaveSelection(save, before, store.Current);");
        Assert.DoesNotContain("SelectPresetAsync", handler, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(code, "SelectPresetAsync("));
    }

    /// <summary>
    ///     T47 (design PERF-P3B 4.9, 7.1, 7.2; addendum of November 15, S5-2 to S5-4 and D1): Page Up and Page Down
    ///     call PageRenderDistance, which keeps the unsaved press of before (on the drawn distance) without loaded
    ///     settings, without the rows applied to this world or without rows that apply, and otherwise saves the step of
    ///     the REQUESTED distance through the store's row change, logs it, moves full detail through ApplyResolvedView
    ///     and logs the applied line. The settings panel's slider is gone: SyncDrawDistanceSlider (the name kept for
    ///     its caller in MemoryPolicy.cs, which is not this change's) sets only the read-only line, from the effective
    ///     distance; the profiler poses and the stress bookmark never save. The step's arithmetic is tested headless
    ///     in WindowDetailViewTests (T46); these pins prove only the App wiring (App code is not compiled into the test
    ///     project). Near misses: a step from _renderDistance (a memory limit would be saved), a save before the
    ///     settings' first load (rows derived from the defaults written over the user's file), a save in a new world
    ///     before its first grid build (the previous world's cell size), no applied line after the press, a resolve
    ///     of its own, a reset of the memory policy, and the slider or its converter left in place. Fix pass of
    ///     November 15, B1: a newer Current the view has not applied yet is applied before the step, so a press never
    ///     saves distances stepped from an older request over newer rows.
    /// </summary>
    [Fact]
    public void TheKeysSaveTheRequestedStepAndThePanelShowsAReadOnlyLine()
    {
        var input = SourceContract.ReadAppSource("WorldView3DControl.Input.cs");
        SourceContract.AssertOrderIgnoringWhitespace(input,
            "else if (e.Key == VirtualKey.PageUp) PageRenderDistance(RenderDistanceStep);",
            "else if (e.Key == VirtualKey.PageDown) PageRenderDistance(1f / RenderDistanceStep);",
            "private void PageRenderDistance(float factor)");
        Assert.Equal(3, SourceContract.CountOccurrences(input, "PageRenderDistance("));
        Assert.Equal(1, SourceContract.CountOccurrences(input, "SetRenderDistance("));
        var press = SourceContract.Extract(input, "private void PageRenderDistance(float factor)",
            "private void ResetViewToSceneFraming()");
        SourceContract.AssertOrderIgnoringWhitespace(press,
            "_viewerDetailStore is not { } store",
            "!store.Ready.IsCompleted",
            "_data is not { } data",
            "!WindowDetailView.AppliedToWorld(_viewAppliedData, _cellSize, data, data.CellWorldSize)",
            "ResolveViewerDetail(data.Game) is not { } resolved",
            "DetailDistances.For(resolved, _cellSize) is not { } distances",
            "SetRenderDistance(_renderDistance * factor);",
            "return;",
            "if (_appliedView is { } applied && WindowDetailView.ViewRowsDiffer(applied, resolved))",
            "ApplyResolvedView(resolved);",
            "LogAppliedView();",
            "var current = store.Current;",
            "WindowDetailView.PageStep(current, distances, _fullDetailMemoryPolicy.RequestedCells * _cellSize, " +
            "_cellSize, MaxRenderDistance, factor)",
            "store.SaveAsync(next)",
            "Log.Info(WindowDetailView.PageLine(factor > 1f ? \"Page Up\" : \"Page Down\", current, next, distances, " +
            "_cellSize));",
            "ApplyResolvedView(ResolveViewerDetail(data.Game));",
            "LogAppliedView();");
        foreach (var banned in PageRenderDistanceBans)
        {
            Assert.DoesNotContain(banned, press, StringComparison.Ordinal);
        }

        // The drawn distance appears once, in the unsaved press; the step reads the request.
        Assert.Equal(1, SourceContract.CountOccurrences(press, "_renderDistance"));
        Assert.Equal(1, SourceContract.CountOccurrences(press, "SaveAsync("));
        // Twice: a newer Current the view has not applied yet, before the step (fix pass B1), and the saved step.
        Assert.Equal(2, SourceContract.CountOccurrences(press, "ApplyResolvedView("));
        Assert.Equal(1, SourceContract.CountOccurrences(press, "WindowDetailView.ViewRowsDiffer("));

        var toolbar = SourceContract.ReadAppSource("WorldView3DControl.Toolbar.cs");
        Assert.Contains("private TextBlock FullDetailValueLabel => SettingsPanel.FullDetailValueLabel;", toolbar,
            StringComparison.Ordinal);
        var sync = SourceContract.Extract(toolbar, "private void SyncDrawDistanceSlider()",
            "private void SetCameraMode(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "RuntimeLocalization.SetText(FullDetailValueLabel, \"WorldView3DSettingsPanel_FullDetailValue\", _renderDistance / _cellSize);", sync);
        Assert.DoesNotContain("RenderDistanceScale", sync, StringComparison.Ordinal);
        Assert.Contains("SyncDrawDistanceSlider();", SourceContract.ReadAppSource("WorldView3DControl.MemoryPolicy.cs"),
            StringComparison.Ordinal);
        var panel = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml");
        Assert.Contains("live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_FullDetailValueLabel\"", panel,
            StringComparison.Ordinal);
        Assert.Equal("Set in Settings, Performance. Page Up / Page Down.",
            EnglishResources.All["WorldView3DSettingsPanel_FullDetailValueLabel.ToolTipService.ToolTip"]);
        Assert.DoesNotContain("DrawDistanceSlider", panel, StringComparison.Ordinal);
        var window = toolbar + panel + SourceContract.ReadAppSource("WorldView3DControl.xaml.cs");
        foreach (var leftover in DrawDistanceSliderLeftovers)
        {
            Assert.DoesNotContain(leftover, window, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("SaveAsync", SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("SaveAsync", SourceContract.ReadAppSource("WorldView3DControl.Camera.cs"),
            StringComparison.Ordinal);
    }
}
