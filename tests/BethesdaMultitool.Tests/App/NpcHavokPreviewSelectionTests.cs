// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class NpcHavokPreviewSelectionTests
{
    [Theory]
    [InlineData(null, null, false, false, BethesdaGame.Skyrim, false, false, false)]
    [InlineData("idle.hkx", null, false, false, BethesdaGame.Skyrim, false, true, false)]
    [InlineData(null, "skeleton.hkx", false, false, BethesdaGame.Skyrim, false, true, false)]
    [InlineData(" ", "skeleton.hkx", false, false, BethesdaGame.Skyrim, false, true, false)]
    [InlineData("idle.hkx", "skeleton.hkx", true, false, BethesdaGame.Skyrim, false, true, false)]
    [InlineData("idle.hkx", "skeleton.hkx", false, true, BethesdaGame.Skyrim, false, true, false)]
    [InlineData("idle.hkx", "skeleton.hkx", false, false, BethesdaGame.FalloutNewVegas, false, true, false)]
    [InlineData("idle.hkx", "skeleton.hkx", false, false, BethesdaGame.Skyrim, true, true, false)]
    [InlineData("idle.hkx", "skeleton.hkx", false, false, BethesdaGame.Skyrim, false, true, true)]
    internal void ExplicitPairDoesNotIgnoreCompositionOrSourceKind(string? animation, string? skeleton,
        bool headOnly, bool bindPose, BethesdaGame game, bool isCreature, bool hasSelection, bool admitted)
    {
        var options = new NpcRenderOptions(headOnly, false, false, bindPose,
            HavokAnimationPath: animation, HavokSkeletonPath: skeleton);
        Assert.Equal(hasSelection, options.HasHavokSelection);
        Assert.Equal(admitted, options.CanBindHavok(game, isCreature));
    }

    [Fact]
    public void PreviewSelectionKeepsExactPathsAndDoesNotChangeExportOptions()
    {
        var export = new NpcRenderOptions(false, false, false, false, 24);
        var preview = export with
        {
            HavokAnimationPath = "meshes/actors/character/animations/female/mt_idle.hkx",
            HavokSkeletonPath = "meshes/actors/character/character assets female/skeleton_female.hkx"
        };
        Assert.False(export.HasHavokSelection);
        Assert.NotEqual(export, preview);
        Assert.NotEqual(preview, preview with { HavokAnimationPath = "meshes/other.hkx" });
        Assert.Equal(export, preview with { HavokAnimationPath = null, HavokSkeletonPath = null });
        Assert.Equal("meshes/actors/character/character assets female/skeleton_female.hkx", preview.HavokSkeletonPath);
        Assert.Equal(export.PreviewPlayerLevel, preview.PreviewPlayerLevel);
    }

    [Fact]
    public void SelectionUsesExistingSourceDrainAndNeverPublishesStaticFallbackForHavok()
    {
        // Core NpcHavokPreviewSelectionTests exercise delayed preparation, rejection and acknowledgement.
        // Keep only the WinUI/source-drain wiring boundary here.
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var selection = SourceContract.ReadAppSource("SingleFileTab.NpcHavok.cs");
        var workflow = SourceContract.ReadAppSource("NpcBrowserWorkflowService.cs");
        var load = SourceContract.Extract(browser, "private async Task LoadNpcIntoViewerAsync(NpcListItem npc)",
            "private async void NpcRenderOption_Changed(");
        SourceContract.AssertOrder(load, "_npcHavokSelection.BeginReload(", "await CancelNpcViewerLoadAndDrainAsync();",
            "_npcHavokSelection.IsCurrent(", "var options = BuildNpcPreviewOptions();",
            "BuildViewerSceneAsync(", "IsCurrentNpcViewerLoad(", "NpcSceneViewer.SetScene(scene);");
        SourceContract.AssertOrder(load, "nativeState == BethesdaSceneViewerRenderState.Faulted &&",
            "(options.HasHavokSelection || request.ChangesSelection)",
            "RestoreNpcAfterHavokFailure(previousScene", "return;", "await InitializeWebViewAsync();");
        SourceContract.AssertOrder(selection, "var result = await dialog.ShowAsync();",
            "generation != _npcViewerLoadGeneration", "ReferenceEquals(service, _npcBrowserService)",
            "!selected.CanBindHavok(scene.Game, npc.IsCreature)", "RestoreNpcAfterHavokFailure(scene",
            "return;", "_npcHavokSelection.BeginSelection(",
            "var load = LoadNpcIntoViewerAsync(npc, request);", "_npcViewerLoadTask = load;", "await load;");
        SourceContract.AssertOrder(workflow, "if (options.HasHavokSelection)", "!options.CanBindHavok(service.Game, npc.IsCreature)",
            "throw new NotSupportedException", "havokSelection = new(options.HavokAnimationPath!, options.HavokSkeletonPath!, 0f);",
            "service.BuildViewerScene(", "havokSelection,", "includeModelFamilyAnimations);",
            "if (havokSelection is not null && scene is null)",
            "throw new NotSupportedException", "return scene;");
        Assert.Contains("Equals(options with { HavokAnimationPath = null, HavokSkeletonPath = null }, BuildNpcRenderOptions())",
            browser, StringComparison.Ordinal);
        SourceContract.AssertOrder(load, "nativeState == BethesdaSceneViewerRenderState.Ready &&",
            "_npcHavokSelection.TryCommit(request, scene, nativeReady: true)");
        Assert.Contains("_npcViewerLoadTask, tileRetirement", browser, StringComparison.Ordinal);
        Assert.Contains("ClearNpcHavokSelection();", browser, StringComparison.Ordinal);
    }

    /// <summary>The optional catalog read joins actor retirement without making the dialog await its own later load.</summary>
    [Fact]
    public void AuthoredCatalogLookupUsesExistingRetirementAndRejectsStalePublication()
    {
        // WinUI owns this wiring; the portable resolver tests already cover authored references and source reads.
        var source = SourceContract.ReadAppSource("SingleFileTab.NpcHavok.cs");
        var clear = SourceContract.Extract(source, "private void ClearNpcHavokSelection()",
            "private async void NpcSceneViewer_HavokAnimationRequested(");
        var current = SourceContract.Extract(source, "bool IsCurrentSelection()",
            "async Task PopulateChoicesAsync()");
        var lookup = SourceContract.Extract(source, "async Task PopulateChoicesAsync()",
            "search.TextChanged +=");

        SourceContract.AssertOrder(clear, "_npcHavokProjectCts?.Cancel();", "_npcHavokDialog?.Hide();");
        SourceContract.AssertOrder(lookup, "var lookup = Task.Run(", "service.ResolveAuthoredHavokProject(",
            "_npcViewerLoadCts = cancellation;", "_npcViewerLoadTask = lookup;", "var result = await lookup;",
            "if (cancellation.IsCancellationRequested || !IsCurrentSelection())", "return;", "project = result.Project;");
        // Expected discovery failures settle the tracked task normally so another selection's drain stays usable.
        Assert.Contains("Error: error.Message", lookup, StringComparison.Ordinal);
        SourceContract.AssertOrder(lookup, "lookupTask is { IsCompleted: true }",
            "ReferenceEquals(_npcViewerLoadTask, lookupTask)", "_npcViewerLoadTask = null;");
        SourceContract.AssertOrder(lookup, "ReferenceEquals(_npcViewerLoadCts, cancellation)", "_npcViewerLoadCts = null;");
        Assert.DoesNotContain("_npcViewerLoadTask = populate", source, StringComparison.Ordinal);
        Assert.Contains("!_npcViewerDisposed", current, StringComparison.Ordinal);
        Assert.Contains("generation == _npcViewerLoadGeneration", current, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(service, _npcBrowserService)", current, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(scene, _npcViewerScene)", current, StringComparison.Ordinal);
        Assert.Contains("IsCurrentNpcSelection(npc)", current, StringComparison.Ordinal);
        Assert.Contains("Equals(options, BuildNpcRenderOptions())", current, StringComparison.Ordinal);
    }

    /// <summary>Filtering retains authored row identity and selected-path fallback without choosing a clip implicitly.</summary>
    [Fact]
    public void AuthoredBrowserUsesSelectedReferenceAndRigWhileKeepingManualPaths()
    {
        var source = SourceContract.ReadAppSource("SingleFileTab.NpcHavok.cs");
        var filter = SourceContract.Extract(source, "void FilterChoices()", "bool IsCurrentSelection()");
        var apply = SourceContract.Extract(source, "var result = await dialog.ShowAsync();", "catch (Exception exception)");

        Assert.Contains("list.SelectedItem as ActorAnimationChoice", filter, StringComparison.Ordinal);
        Assert.Contains("filtered.Contains(selected) ? selected : null", filter, StringComparison.Ordinal);
        Assert.DoesNotContain("project.Animations[list.SelectedIndex]", source, StringComparison.Ordinal);
        SourceContract.AssertOrder(apply, "cancellation.Cancel();", "await populate;",
            "generation != _npcViewerLoadGeneration", "ReferenceEquals(service, _npcBrowserService)",
            "ReferenceEquals(scene, _npcViewerScene)", "IsCurrentNpcSelection(npc)",
            "Equals(options, BuildNpcRenderOptions())", "var selected = options with",
            "(list.SelectedItem as ActorAnimationChoice)?.Reference.AssetPath", "project?.RigPath",
            "selected.CanBindHavok(scene.Game, npc.IsCreature)", "LoadNpcIntoViewerAsync(npc, request)");
        Assert.Contains("animation.Text.Trim()", apply, StringComparison.Ordinal);
        Assert.Contains("skeleton.Text.Trim()", apply, StringComparison.Ordinal);
        Assert.Contains("result != ContentDialogResult.Primary ? null", apply, StringComparison.Ordinal);
        Assert.Contains("manual.Expanding +=", source, StringComparison.Ordinal);
    }
}
