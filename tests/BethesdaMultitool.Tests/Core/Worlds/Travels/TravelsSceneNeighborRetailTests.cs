using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the maps a Stormhold or Dawnstar scene shows beyond its passages
///     (TRAVELS-3D D6) on the retail installs (both Stormhold JARs and its unpacked tree, the Dawnstar JAR and its
///     unpacked tree, each that is staged: the JARs as <c>RealAssetPaths.Travels</c> resolves them, the trees under
///     <c>Sample/Builds</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Retail places map 2 in slot (0, -1), returning south to the hub
///         (<c>TravelsWorldRetailTests</c>; <c>TravelsWorldSceneRetailTests</c>' remarks): map 2's origin is
///         (0, -35), so the step rule puts the hub beyond its south edge at (0 - (-8), -35 + 35) = (8, 0), world
///         (1152, 0, 0). Dawnstar's plain map 2 holds 1 closing face and 1 gate (Measured:
///         TestOutput/mobile-d3d4/dawnstar-all-glb.log line 5); its closing face stands on a passage, so its
///         neighbor is shown and its variant holds 0 closing quads and still the 1 gate (the shown map's gates
///         stay).
///     </para>
///     <para>
///         <b>Consistency checks only</b>: the instance count against the plain model's border quads, and the
///         reciprocity of every neighbor ("80 directed links all reciprocal" on retail, the remarks of
///         <c>TravelsDungeonLayout</c>). They show the rules hold together on retail, not that the placement is the
///         game's: nothing about a neighbor in 3D was compared with a game.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsSceneNeighborRetailTests
{
    private static readonly int[] CheckedMaps = [1, 2, 10, 19, 28, 37];

    /// <summary>
    ///     In every staged root of both games, map 2's scene holds an instance with the hub's identity
    ///     (0x0100000000000001) translated to (1152, 0, 0); in Dawnstar, map 2's own variant (its first instance's key)
    ///     holds 0 closing quads and 1 gate quad.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailMapTwo_TheHubTouchesItsSouthEdge(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var root in Roots(dawnstar))
        {
            await using var source = Open(dawnstar, root);
            var catalog = await source.LoadCatalogAsync(token);
            var scene = await source.Source.LoadSceneResultAsync(Entry(catalog, MapId(2)), token);
            Assert.NotNull(scene);
            var instances = scene.Document.Instances;
            Assert.Contains(instances, static instance => instance.Id == 0x0100000000000001UL &&
                                                          instance.Transform.Translation == new Vector3(1152, 0, 0));
            if (!dawnstar)
            {
                continue;
            }

            var key = instances[0].ModelKey;
            Assert.StartsWith("travels/dungeon/2/open/", key, StringComparison.Ordinal);
            var model = await source.Source.LoadModelAsync(key, token);
            Assert.NotNull(model);
            Assert.Equal(0, QuadCount(model, TravelsSceneDocuments.ClosingPrimitiveName));
            Assert.Equal(1, QuadCount(model, "gates"));
        }
    }

    /// <summary>
    ///     A consistency check on maps 1, 2, 10, 19, 28 and 37 of each game's first staged root: a scene holds one
    ///     instance more than the sides (told apart by their normals) on which the map's plain model stands a closing
    ///     face or a gate, which lie on its border by construction; the shown map's own model in the scene holds no
    ///     closing quad; every neighbor is reciprocal.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailScenes_ShowAMapBeyondEachPassageEdge(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = Open(dawnstar, Roots(dawnstar)[0]);
        var catalog = await source.LoadCatalogAsync(token);
        foreach (var id in CheckedMaps)
        {
            var scene = await source.Source.LoadSceneResultAsync(Entry(catalog, MapId(id)), token);
            Assert.NotNull(scene);
            var plain = await source.Source.LoadModelAsync(MapId(id), token);
            Assert.NotNull(plain);
            var sides = plain.Meshes[0].Primitives
                .Where(static primitive => primitive.Name == TravelsSceneDocuments.ClosingPrimitiveName ||
                                           primitive.Name == "gates")
                .SelectMany(static primitive => Normals(primitive))
                .Distinct()
                .Count();

            Assert.Equal(1 + sides, scene.Document.Instances.Count);
            Assert.Equal(sides, scene.Neighbors.Count);
            Assert.All(scene.Neighbors, static neighbor => Assert.True(neighbor.Reciprocal));
            var shown = await source.Source.LoadModelAsync(scene.Document.Instances[0].ModelKey, token);
            Assert.NotNull(shown);
            Assert.Equal(0, QuadCount(shown, TravelsSceneDocuments.ClosingPrimitiveName));
        }
    }

    /// <summary>The staged roots of a game; skips when none is.</summary>
    private static List<string> Roots(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        if (dawnstar)
        {
            var dawnstarRoots = new[]
            {
                RealAssetPaths.Travels.DawnstarJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                    "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
            }.OfType<string>().ToList();
            Assert.SkipWhen(dawnstarRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
            return dawnstarRoots;
        }

        var stormholdRoots = new[]
        {
            RealAssetPaths.Travels.StormholdJar(), RealAssetPaths.Travels.StormholdAlternateJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(stormholdRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return stormholdRoots;
    }

    private static TravelsWorldDocumentSource Open(bool dawnstar, string root)
    {
        return dawnstar
            ? TravelsWorldDocumentSource.OpenDawnstar(root, 0)
            : TravelsWorldDocumentSource.OpenStormhold(root, 0);
    }

    private static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>The quads of the walls mesh's primitives of a name: four vertices a quad, none without one.</summary>
    private static int QuadCount(ModelDocument model, string name)
    {
        return model.Meshes[0].Primitives.Where(primitive => primitive.Name == name)
            .Sum(static primitive => primitive.Vertices.Count / 4);
    }

    /// <summary>The normal of each quad of a primitive (its first vertex's).</summary>
    private static IEnumerable<Vector3> Normals(ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices;
        for (var at = 0; at + 3 < vertices.Count; at += 4)
        {
            yield return vertices[at].Normal;
        }
    }
}
