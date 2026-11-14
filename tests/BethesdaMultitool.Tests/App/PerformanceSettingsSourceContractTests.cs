using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Performance card's wiring (design PERF-SECTION step P1). Three facts are source contracts, the repo's last
///     resort, because the code cannot run headless: the 3D view's subscription and reload live in WorldView3DControl,
///     an App file that is not compiled into the test framework and whose pipelines need a D3D12 device; the command-line
///     capture is WINDOWS_GUI code whose Initialize builds a D3D12 mesh cache. Everything that can run headless is tested
///     for real elsewhere: the values, keys and change event in ViewerDetailSettingsStoreTests, the resolution per game
///     and mode in ViewerDetailResolverTests, the rebake of one cache when the switch changes (the old art source
///     cleared, the property set, a new one published, both ways) in
///     Fallout4CombinedObjectPolicyTests.MergedModelsSwitch_RebakesOneCacheBothWays. The card's strings are read for real
///     from the English catalog.
/// </summary>
public sealed class PerformanceSettingsSourceContractTests
{
    /// <summary>
    ///     The view subscribes to the store's Changed event while data is bound and unsubscribes on every unbind (a new
    ///     load, a reset and its disposal all unbind); the handler runs on the saving thread, so it only queues the work
    ///     on the view's dispatcher; the work reloads through RefreshResidentAssets (design S5), never
    ///     RebuildAssetPipelines alone, and only where a Fallout 4 art source is published. Near misses: a subscription
    ///     that outlives the view, a handler that touches the pipelines from the thread pool, a reload that skips the
    ///     scene selection and the cell grid, and a reload of every game's world on each change.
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
        SourceContract.AssertOrder(apply,
            "_viewerDetailStore is null",
            "_combinedArtRenderCache is null",
            "var resolved = ResolveViewerDetail(data.Game);",
            "resolved.MergedModels.Value == applied.MergedModels.Value",
            "RefreshResidentAssets();");
        Assert.DoesNotContain("RebuildAssetPipelines", apply, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every reference pipeline build resolves the saved values (after the store's first load) and sets
    ///     UseCombinedObjects before it publishes the art source, so the cells the art source's change drops bake under
    ///     the new value; the view reports a live Fallout 4 world to the window for the card's status line and withdraws
    ///     it when the pipeline goes. Near misses: the setting applied after the publish (cells bake under the old value),
    ///     resolved with the defaults in the GUI, a first build that does not wait for the load, and a report that is
    ///     never withdrawn (the card would say "reload now" with no world open).
    /// </summary>
    [Fact]
    public void ThePipelineSetsMergedModelsFromTheSavedValuesBeforeItPublishesTheArtSource()
    {
        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");

        var init = SourceContract.Extract(pipeline, "private void TryInitReferencePipeline(",
            "internal string? TryResolveFallbackMeshPath(");
        SourceContract.AssertOrder(init,
            "_resolvedViewerDetail = ResolveViewerDetail(data.Game);",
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
        SourceContract.AssertOrder(resolve,
            "MainWindow.Instance?.ViewerDetail is not { } store",
            "DetailMode.Defaults",
            "var ready = store.Ready;",
            "Core.Orchestration.NonPumpingWait.Wait(ready, ViewerDetailLoadWait)",
            "ViewerDetailResolver.Resolve(store.Current, DetailMode.Saved, game, Core.EnvironmentVariables.Get)");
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
        var run = command[command.IndexOf("private static async Task<int> RunAsync(", StringComparison.Ordinal)..];
        SourceContract.AssertOrderIgnoringWhitespace(run,
            "var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine);",
            "Detail = detail };",
            "atmosphere) with { Detail = detail };",
            "Console.WriteLine(DetailReceipt.Line(captured.Detail ?? detail, renderDistanceUnits: null, " +
            "decodedCacheBytes: null, uploadRingBytes: null));");
        Assert.Equal(1, SourceContract.CountOccurrences(command, "ViewerDetailResolver.Resolve("));
        // T36 (design PERF-P3B 4.4, 7.1): the one resolve names the orthographic view. A last resort, stated: Unset and
        // Orthographic print the same by design, so no behavior test can tell them apart. Near miss: the four-argument
        // Resolve (DetailView.Unset), which WorldTerrainNativeCaptureCommandTests cannot see.
        Assert.Contains("BethesdaMultitool.Core.EnvironmentVariables.Get, DetailView.Orthographic)", command,
            StringComparison.Ordinal);

        // The action hands RunAsync the PARSED mode and the app's file (review CL-3): a constant mode, or a source over
        // another file, passes every headless test.
        SourceContract.AssertOrderIgnoringWhitespace(command,
            "var detailMode = ParseDetailMode(parsed.GetValue(detail)!);",
            "#if WINDOWS_GUI",
            "detailMode, new FileViewerDetailSettingsSource());",
            "private static async Task<int> RunAsync(");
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
                     "\"Performance_Title\"", "\"Performance_Description\"", "\"Performance_StatusLive\"",
                     "\"Performance_StatusNextLoad\"", "\"Performance_StatusSaveFailed\""
                 })
        {
            Assert.Contains(key, code, StringComparison.Ordinal);
        }

        Assert.Contains("store.SaveAsync(store.Current with { MergedModels = MergedModelsToggle.IsOn })", code,
            StringComparison.Ordinal);
    }
}
