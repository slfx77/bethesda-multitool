using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins only what a headless test cannot reach in the creature tile route (plan slice A7): an NpcBrowserService needs
///     retail masters, so its gate use is read from the source, as NpcBrowserOperationGateTests reads RenderSprite's. Both
///     creature sprite entry points hold the service's operation gate, and the composition runs through the phase runner
///     whose cancellation contract ActorSpritePhasesTests tests for real; the stated route captures without dropping
///     parsed meshes, because creature composition caches none. ActorCreatureTileRetailTests draws real creatures.
/// </summary>
public sealed class NpcBrowserCreatureTileSourceContractTests
{
    /// <summary>The plain and the stated creature sprite enter the operation gate before anything else.</summary>
    [Fact]
    public void BothCreatureSpriteEntryPointsHoldTheOperationGate()
    {
        var source = ServiceSource();
        var plain = SourceContract.Extract(source,
            "internal SpriteResult? RenderCreatureSprite(",
            "internal ActorSpriteComposition RenderCreatureSpriteWithDependencies(");
        var stated = SourceContract.Extract(source,
            "internal ActorSpriteComposition RenderCreatureSpriteWithDependencies(",
            "private SpriteResult? RenderCreatureTileSprite(");

        SourceContract.AssertOrder(plain, "using var operation = _operationGate.Enter();",
            "RenderCreatureTileSprite(creatureFormId, recipe, cancellationToken)");
        SourceContract.AssertOrder(stated, "using var operation = _operationGate.Enter();",
            "ComposeStated(", "dropParsedMeshes: false");
    }

    /// <summary>The creature composition is the command line's plan, build and rasterize, run through the phase runner.</summary>
    [Fact]
    public void TheCreatureCompositionRunsThroughThePhaseRunner()
    {
        var composition = SourceContract.Extract(ServiceSource(),
            "private SpriteResult? RenderCreatureTileSprite(",
            "private void CaptureReferencedGeneratedTextures(");

        SourceContract.AssertOrder(composition,
            "ActorSpritePhases.Run(",
            "CreatureCompositionPlanner.CreatePlan(",
            "CreatureCompositionOptions.From(settings)",
            "NpcCompositionRenderAdapter.BuildCreature(plan, _meshArchives, _textureResolver)",
            "NifSpriteRenderer.Render(",
            "cancellationToken);");
    }

    private static string ServiceSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Npc", "NpcBrowserService.cs");
    }
}
