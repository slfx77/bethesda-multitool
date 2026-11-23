using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Actors tab's Morrowind route (MW-ACTORS-VIEW). A source contract, the last resort: the wiring sits in
///     App/Tabs/SingleFile/SingleFileTab.NpcBrowser.cs, which the net10.0 test build does not compile (App/** is
///     removed from that target), and needs a window to run. Everything it calls is Core and tested for real
///     (MorrowindActorSourceTests, MorrowindActorSceneBuilderTests, MorrowindNotDrawnLineTests). Pinned: the route, not
///     formatting.
/// </summary>
public sealed class NpcMorrowindActorRouteSourceContractTests
{
    /// <summary>
    ///     A Morrowind plugin's parsed TES3 records build the service before the dump and TES4 routes. Near miss: the
    ///     route left unwired (Morrowind sent through the TES4 appearance scan, which misreads its subrecords).
    /// </summary>
    [Fact]
    public void TheActorsTabBuildsAMorrowindServiceFromTheTes3Records()
    {
        var populate = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private async Task PopulateNpcBrowserAsync(",
            "private async Task<NpcBrowserService?> PopulateFromDmpAsync(");

        SourceContract.AssertOrder(populate,
            "if (tes3Records is { IsTes3: true })",
            "NpcBrowserWorkflowService.CreateMorrowindAsync(",
            "PopulateFromDmpAsync(bsaPaths)",
            "NpcBrowserWorkflowService.CreateFromAnalyzedEsmAsync(");
        Assert.Contains("NpcBrowserService.TryCreateMorrowind(", SourceContract.ReadAppSource(
            "NpcBrowserWorkflowService.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A refused Morrowind actor says why in one sentence instead of the generic "No geometry" text, and a drawn
    ///     one shows its "not drawn" line on the viewer's status line. Near miss: the refusal falling through to the
    ///     generic text; the line computed but never shown.
    /// </summary>
    [Fact]
    public void TheViewerStatesARefusalAndTheNotDrawnLine()
    {
        var load = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private async Task LoadNpcIntoViewerAsync(NpcListItem npc, NpcHavokPreviewSelection.Request?",
            "private async void NpcRenderOption_Changed(");

        SourceContract.AssertOrder(load,
            "if (scene == null)",
            "service.MorrowindRefusal(npc.FormId)",
            "FormatMorrowindRefusal(morrowindRefusal)",
            "var label = npc.IsCreature",
            "FormatMorrowindNotDrawn(service.MorrowindNotDrawn(npc.FormId))",
            "actorIdleStatus = morrowindNotDrawn;",
            "NpcSceneViewer.SetAnimationStatus(scene, actorIdleStatus);");
    }

    /// <summary>
    ///     Every refusal and every "not drawn" kind has its resource, so the App's key built from the enum name always
    ///     resolves (a real check over the enums, not a text pin). Near miss: a new kind added without its phrase.
    /// </summary>
    [Fact]
    public void EveryRefusalAndNotDrawnKindHasItsPhrase()
    {
        var resources = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");

        Assert.Contains("name=\"NpcBrowser_MorrowindNotDrawn\"", resources, StringComparison.Ordinal);
        Assert.Contains("name=\"NpcBrowser_MorrowindUnavailable\"", resources, StringComparison.Ordinal);
        foreach (var refusal in Enum.GetValues<MorrowindActorRefusal>())
        {
            Assert.Contains($"name=\"{MorrowindNotDrawnLine.RefusalResourceKey(refusal)}\"", resources,
                StringComparison.Ordinal);
        }

        foreach (var kind in Enum.GetValues<MorrowindNotDrawnKind>())
        {
            Assert.Contains($"name=\"{MorrowindNotDrawnLine.ResourceKey(kind)}\"", resources,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Fix B8: every control that does nothing for a Morrowind source is off (the four humanoid switches, the
    ///     sprite render controls, the batches and their selection buttons, the player level and the inventory
    ///     preview), and the batch help line says why once. Fix B9: Export GLB of a refused actor shows its sentence.
    ///     Near miss: a control left enabled that does nothing; the generic "No geometry" text.
    /// </summary>
    [Fact]
    public void ControlsThatDoNothingForMorrowindAreOffAndSaidSo()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var interaction = SourceContract.Extract(host, "private void RefreshNpcInteractionState()",
            "private bool IsActorInCurrentFamily(");

        SourceContract.AssertOrder(interaction,
            "var morrowindSource = _npcBrowserService?.Game == Core.Games.BethesdaGame.Morrowind;",
            "var legacyRenderAvailable = !morrowindSource && !staticFalloutActor;",
            "_npcBrowser.FilteredList.Count > 0 && legacyRenderAvailable;",
            "NpcSelectAllButton.IsEnabled = npcBatchSelectionAvailable;",
            "NpcDeselectAllButton.IsEnabled = npcBatchSelectionAvailable;",
            "_npcSelectionState.CanToggleHumanoidOptions && !morrowindSource;",
            "NpcIdlePoseCheckBox.IsEnabled = humanoidOptionsAvailable && !staticFalloutActor;",
            "NpcListView.SelectedItem is NpcListItem && !morrowindSource;",
            "CanGenerateActorInventory() && !morrowindSource;",
            "HasActorInventoryPreviewIntent && !morrowindSource;",
            "_npcSelectionState.CanRenderPng && legacyRenderAvailable;",
            "SetNpcBatchButtonsEnabled(actorFileActionsAvailable && legacyRenderAvailable);");
        var presentation = SourceContract.Extract(host, "private void UpdateNpcActorKindPresentation(",
            "private void RefreshNpcList()");
        Assert.Contains("Strings.Get(\"NpcBrowser_MorrowindUnavailable\")", presentation, StringComparison.Ordinal);
        var export = SourceContract.Extract(host, "private async void NpcExportGlb_Click(",
            "private async void NpcRenderPng_Click(");
        SourceContract.AssertOrder(export, "service.MorrowindRefusal(npc.FormId)",
            "FormatMorrowindRefusal(morrowindRefusal)", "No geometry for this");
    }
}
