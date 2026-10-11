using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Creature tiles on retail masters (plan slice A7, opt-in with <c>RUN_BUCKET_B=1</c>), through the Actors tab's own
///     service route (<see cref="AssetSourceDiscovery" /> with loose files mounted, then
///     <see cref="NpcBrowserService.TryCreateFromAnalyzedEsm" />) and the real CPU tile producer at the gallery's recipe.
///     <list type="bullet">
///         <item>
///             Oblivion's Daedroth (the fixture of OblivionDaedrothAnimationRetailTests: no KFFZ, a sibling idle.kf) and
///             New Vegas's Deathclaw are drawn: visible pixels and more than four distinct visible colors.
///         </item>
///         <item>
///             A stated creature composition draws the same pixels, and its statement carries the planner's idle-animation
///             probes, the lookups that leave no read receipt: the Deathclaw's skeleton directory has mtidle.kf but no
///             locomotion\mtidle.kf in any New Vegas archive, and the Daedroth's has idle.kf.
///         </item>
///     </list>
///     Fixture identities (FormID, EditorID, MODL, NIFZ, the absence of KFFZ, and the idle files present in the archives)
///     were measured on 2026-10-10 with read-only Python over the installed masters and every archive beside them.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ActorCreatureTileRetailTests
{
    /// <summary>A drawn creature tile shows at least this many distinct visible colors.</summary>
    private const int MinimumDistinctVisibleColors = 5;

    [Fact]
    public async Task Oblivion_Daedroth_TileIsDrawnAndItsIdleProbeIsStated()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Oblivion.esm"));

        await AssertCreatureTileAsync(master, 0x0002B19A, "CreatureDaedroth",
            [(@"meshes\creatures\daedroth\idle.kf", ActorTileDependencyOutcome.Present)]);
    }

    [Fact]
    public async Task FalloutNewVegas_Deathclaw_TileIsDrawnAndItsIdleProbesAreStated()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));

        await AssertCreatureTileAsync(master, 0x0001CF9A, "CrDeathClaw",
        [
            (@"meshes\creatures\deathclaw\locomotion\mtidle.kf", ActorTileDependencyOutcome.Missing),
            (@"meshes\creatures\deathclaw\mtidle.kf", ActorTileDependencyOutcome.Present)
        ]);
    }

    /// <summary>Draws the creature through the producer, then states its composition and checks the probes.</summary>
    private static async Task AssertCreatureTileAsync(string master, uint formId, string editorId,
        (string Path, ActorTileDependencyOutcome Outcome)[] probes)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);
        var discovery = AssetSourceDiscovery.Discover(master, includeLooseFiles: true,
            cancellationToken: cancellationToken);
        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, master, discovery,
            cancellationToken: cancellationToken);
        Assert.NotNull(service);
        var creature = Assert.Single(service.GetNpcList(), actor => actor.FormId == formId);
        Assert.True(creature.IsCreature);
        Assert.Equal(editorId, creature.EditorId);

        var tile = new NpcSpriteActorTileProducer(service, recipe).Render(creature, cancellationToken);
        Assert.Null(tile.ReasonKey);
        Assert.NotNull(tile.Image);
        AssertVisibleContent(tile.Image.Width, tile.Image.Height, tile.Image.Pixels.ToArray(), editorId);

        var stated = service.RenderCreatureSpriteWithDependencies(formId, recipe, cancellationToken);
        Assert.NotNull(stated.Sprite);
        Assert.NotNull(stated.Dependencies);
        RgbaImageAssert.Equal(tile.Image.Width, tile.Image.Height, tile.Image.Pixels.Span, stated.Sprite.Width,
            stated.Sprite.Height, stated.Sprite.Pixels, $"{editorId}: the plain tile against the stated composition");
        foreach (var (path, outcome) in probes)
        {
            Assert.Contains(stated.Dependencies.Items, item =>
                item.Kind == ActorTileDependencyKind.MeshPathProbe && item.Outcome == outcome &&
                string.Equals(item.RequestedPath, path, StringComparison.OrdinalIgnoreCase));
        }

        Assert.Contains(stated.Dependencies.Items, static item =>
            item.Kind == ActorTileDependencyKind.MeshRead && item.Outcome == ActorTileDependencyOutcome.Read &&
            item.RequestedPath.EndsWith("skeleton.nif", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Visible pixels exist and show more than four distinct colors: a textured, lit creature.</summary>
    private static void AssertVisibleContent(int width, int height, byte[] pixels, string label)
    {
        Assert.Equal(width * height * 4, pixels.Length);
        var visible = 0;
        var colors = new HashSet<int>();
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 0)
            {
                continue;
            }

            visible++;
            colors.Add(BitConverter.ToInt32(pixels, offset));
        }

        Assert.True(visible > 0, $"{label}: the creature tile has no visible pixel.");
        Assert.True(colors.Count >= MinimumDistinctVisibleColors,
            $"{label}: the creature tile shows {colors.Count} distinct visible colors, not more than four.");
    }
}
