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
        // The portable suite cannot instantiate WinUI. Check only the UI ownership boundary here;
        // option admission above and the existing source binding/pose tests execute real behavior.
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var selection = SourceContract.ReadAppSource("SingleFileTab.NpcHavok.cs");
        var workflow = SourceContract.ReadAppSource("NpcBrowserWorkflowService.cs");
        var load = SourceContract.Extract(browser, "private async Task LoadNpcIntoViewerAsync(NpcListItem npc)",
            "private async void NpcRenderOption_Changed(");
        SourceContract.AssertOrder(load, "await CancelNpcViewerLoadAndDrainAsync();", "var options = BuildNpcPreviewOptions();",
            "BuildViewerSceneAsync(", "IsCurrentNpcViewerLoad(", "NpcSceneViewer.SetScene(scene);");
        SourceContract.AssertOrder(load, "nativeState == BethesdaSceneViewerRenderState.Faulted && options.HasHavokSelection",
            "RestoreNpcAfterHavokFailure(previousScene", "return;", "await InitializeWebViewAsync();");
        SourceContract.AssertOrder(selection, "var result = await dialog.ShowAsync();",
            "generation != _npcViewerLoadGeneration", "ReferenceEquals(service, _npcBrowserService)",
            "var load = LoadNpcIntoViewerAsync(npc);", "_npcViewerLoadTask = load;", "await load;");
        SourceContract.AssertOrder(workflow, "if (options.HasHavokSelection)", "!options.CanBindHavok(scene.Game, npc.IsCreature)",
            "service.AttachExplicitHavokAnimation(scene", "return scene;");
        Assert.Contains("Equals(options, BuildNpcPreviewOptions())", browser, StringComparison.Ordinal);
        Assert.Contains("_npcViewerLoadTask, tileRetirement", browser, StringComparison.Ordinal);
        Assert.Contains("ClearNpcHavokSelection();", browser, StringComparison.Ordinal);
    }
}
