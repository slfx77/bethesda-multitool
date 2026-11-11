// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The windowless world capture's share of Fallout 4 precombined geometry (FO4-PRECOMBINE rider R1, R-c and R-d).
/// </summary>
public sealed class WorldReferenceCaptureCombinedArtSourceContractTests
{
    /// <summary>
    ///     The capture publishes its mesh cache's art source to the render cache after the mesh cache exists and before
    ///     the first bake, for Fallout 4 only, and clears it before the mesh cache is released; it builds the actor scene
    ///     source only when the cache has an actor catalog. A source-contract test, the repo's last resort, on the stated
    ///     exception: WorldReferenceNativeCapture12 is WINDOWS_GUI code whose Initialize needs a D3D12 device to build the
    ///     mesh cache, and the defect is silent (a late publish leaves the capture with the per-reference array Initialize
    ///     already read, so it draws without the merged models while the 3D view draws them). What runs headless, the
    ///     bake under a published, missing or cleared source and the capture cache without a catalog, is tested for real
    ///     in Fallout4CombinedObjectPolicyTests (CaptureCache_*) and WorldActorRenderingTests. Near misses: the pre-rider
    ///     file (no SetCombinedArt, and ActorCatalog! dereferenced for every source), a publish after GetPlacementList, a
    ///     publish for every game, and a clear after the mesh cache's retirement.
    /// </summary>
    [Fact]
    public void Capture_PublishesTheArtSourceBeforeTheFirstBakeAndClearsItFirstOnDispose()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldReferenceNativeCapture12.cs");

        SourceContract.AssertOrderIgnoringWhitespace(source,
            "context.Cache.ActorCatalog is { } actorCatalog",
            "new WorldActorSceneSource(actorCatalog,",
            "_meshes = new ReferenceMeshCache12(",
            "if (context.Cache.Game == BethesdaGame.Fallout4)",
            "context.Cache.SetCombinedArt(_meshes.CombinedArt);",
            "_combinedArtRenderCache = context.Cache;",
            "context.Cache.GetPlacementList",
            "public void Dispose()",
            "_combinedArtRenderCache?.SetCombinedArt(null);",
            "_retirement.Add(_meshes,");
        Assert.Equal(2, SourceContract.CountOccurrences(source, "SetCombinedArt("));
        Assert.DoesNotContain("ActorCatalog!", source, StringComparison.Ordinal);
    }
}
