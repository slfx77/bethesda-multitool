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
    ///     The command-line capture sets Merged models from the resolver with DetailMode.Defaults before the first bake and
    ///     never opens the app's settings store (review M5: a capture must not change with what someone saved in the app,
    ///     and tests must never read the user's file). Near misses: the store read here, DetailMode.Saved, and the value
    ///     set after GetPlacementList has baked.
    /// </summary>
    [Fact]
    public void TheCommandLineCaptureResolvesTheDefaultsBeforeTheFirstBake()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldReferenceNativeCapture12.cs");

        SourceContract.AssertOrderIgnoringWhitespace(source,
            "_meshes = new ReferenceMeshCache12(",
            "context.Cache.UseCombinedObjects = ViewerDetailResolver.Resolve(new ViewerDetailSettings(), " +
            "DetailMode.Defaults, context.Cache.Game, BethesdaMultitool.Core.EnvironmentVariables.Get).MergedModels.Value;",
            "context.Cache.SetCombinedArt(_meshes.CombinedArt);",
            "context.Cache.GetPlacementList");
        Assert.DoesNotContain("ViewerDetailSettingsStore", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DetailMode.Saved", source, StringComparison.Ordinal);
        Assert.DoesNotContain("workflows.json", source, StringComparison.Ordinal);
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
