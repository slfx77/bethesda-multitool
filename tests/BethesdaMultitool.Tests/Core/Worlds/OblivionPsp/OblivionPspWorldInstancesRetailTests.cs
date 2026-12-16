using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the split scene and the top view (psp-map-and-picking) on the six dated UMD
///     builds, against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         Sources: the verifier's census (TestOutput/psp-map-and-picking-20261027/verify/out/census_BUILD.json, its own
///         pack, world and clump readers: placements, hidden, markers and headings over the markers of both layers; the
///         largest zone's placements, plus one for instance 0) and the staging census over the verifier's readers
///         (TestOutput/psp-map-and-picking-20261027/stage/out/ceiling_BUILD.json, s_ceiling.py: model keys with the ceiling
///         suffix, the name rule of the ceilings set and the enclosure rule the census rejected, with its margins: the
///         selected placements' spheres pass the farthest corner by at least 10.01 units, the rejected by at most -14.39,
///         so float32 cannot flip a decision). Top view: the verifier's up-facing triangle counts (top-view-7, two readers,
///         one-sided) and the ladder census (top-view-6).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspWorldInstancesRetailTests
{
    private const WorldElementStates PresenterExcludedStates =
        WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn;

    /// <summary>The per-build figures (see the type remarks).</summary>
    private static readonly Dictionary<string, Expected> Census = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = new Expected(58, 42, 0, 21, 11, 0, 0, 189, 189),
        ["2006-11-21"] = new Expected(1_017, 146, 0, 343, 31, 24, 24, 2_997, 3_034),
        ["2007-1-11"] = new Expected(1_465, 146, 0, 450, 32, 22, 19, 4_547, 4_589),
        ["2007-1-31"] = new Expected(1_520, 146, 22, 495, 41, 23, 20, 4_605, 4_659),
        ["2007-2-1"] = new Expected(1_520, 146, 22, 495, 41, 23, 20, 4_605, 4_659),
        ["2007-4-27"] = new Expected(151, 118, 40, 66, 33, 0, 0, 371, 371)
    };

    /// <summary>
    ///     The 2007-1-31 ceilings, by (zone, entity ordinal): the 23 placements whose drawn materials name a "sky" texture.
    ///     The enclosure rule selects these but the last three (the RhaltaOb_6, 7 and 8 cloud layers above the ground).
    /// </summary>
    private static readonly (string Zone, int Ordinal)[] Ceilings20070131 =
    [
        ("anticlere_1", 11), ("anticlere_1_demo", 40), ("anticlere_2", 11), ("anticlere_3", 13), ("anticlere_4", 12),
        ("anticlere_5", 12), ("glenpointob_6", 13), ("moonguard_1", 16), ("moonguard_2", 16), ("moonguard_3", 22),
        ("moonguard_4", 24), ("moonguard_5", 29), ("moonguard_6", 18), ("moonguard_7", 19), ("rhaltaob_1", 46),
        ("rhaltaob_2", 53), ("rhaltaob_3", 36), ("rhaltaob_4", 23), ("rhaltaob_4_demo", 23), ("rhaltaob_5", 41),
        ("rhaltaob_6", 50), ("rhaltaob_7", 77), ("rhaltaob_8", 66)
    ];

    /// <summary>
    ///     Per build: the instances (instance 0 plus every drawn placement) over the zones with a view and the largest
    ///     zone's, the hidden placements (their part's editor set holds the root), the model keys (the world parts and the
    ///     distinct placement keys) and the largest zone's, the ceilings set and the enclosure near miss (a strict subset),
    ///     and the markers of both layers with a heading. Every placement instance's identity is an entity marker's of the
    ///     same entity, none repeats, and the composition plan reports no duplicate identity.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public async Task Instances_MatchTheCensus(string date)
    {
        var expected = Census[date];
        await using var source = OblivionPspWorldSource.Open(RetailRoot(date));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        int instances = 0, largest = 0, hidden = 0, keys = 0, largestKeys = 0, ceilings = 0, enclosing = 0;
        int headed = 0, markers = 0;
        var ceilingSet = new List<(string Zone, int Ordinal)>();
        foreach (var entry in catalog.Entries.Where(static entry => entry.HasScene3D))
        {
            var parts = await source.LoadPartsAsync(entry, token);
            var geometry = await source.LoadGeometryAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(parts);
            Assert.NotNull(geometry);
            Assert.NotNull(scene);
            var count = scene.Document.Instances.Count;
            instances += count;
            largest = Math.Max(largest, count);
            hidden += parts.Instances.Count(static instance => instance.Hidden);
            var zoneKeys = 1 + parts.Instances.Select(static instance => instance.ModelKey).Distinct().Count();
            keys += zoneKeys;
            largestKeys = Math.Max(largestKeys, zoneKeys);
            ceilings += parts.Instances.Count(static instance => instance.Ceiling);
            foreach (var instance in parts.Instances.Where(static instance => instance.Ceiling))
            {
                ceilingSet.Add((parts.Zone.Key, instance.EntityOrdinal));
            }

            foreach (var instance in parts.Instances)
            {
                var placement = geometry.Objects.Placements[instance.PlacementIndex];
                var encloses = OblivionPspZoneModelParts.Encloses(placement, geometry.Zone.World);
                enclosing += encloses ? 1 : 0;
                Assert.True(!encloses || instance.Ceiling, entry.Id + " entity " + instance.EntityOrdinal);
                Assert.True(parts.TryGetModel(instance.ModelKey, out var part), instance.ModelKey);
                Assert.Equal(instance.Hidden,
                    part.LayerSets.Single(static set => set.Id == OblivionPspWorldModelBuilder.EditorLayerSet).Members
                        .Contains(0));
            }

            var zoneMarkers = OblivionPspWorldMarkers.Build(parts.Zone);
            var all = zoneMarkers.Entities.Concat(zoneMarkers.Links).ToArray();
            markers += all.Length;
            headed += all.Count(static marker => marker.Heading is not null);
            var byId = all.ToDictionary(static marker => marker.Id);
            Assert.Equal(parts.Instances.Count, parts.Instances.Select(static instance => instance.ElementId).Distinct()
                .Count());
            Assert.All(parts.Instances, instance => Assert.True(byId.ContainsKey(instance.ElementId),
                entry.Id + " entity " + instance.EntityOrdinal + " has no marker"));
            var plan = WorldSceneCompositionPlan.Create(scene.Document, PresenterExcludedStates,
                WorldSceneCompositionPlan.DefaultMaximumPlacements, token);
            Assert.False(plan.IsRefused, entry.Id + ": " + plan.States);
            Assert.Equal(0, (int)(plan.States & WorldSceneCompositionStates.DuplicateElementIds));
        }

        Assert.Equal(expected.Instances, instances);
        Assert.Equal(expected.LargestZone, largest);
        Assert.Equal(expected.Hidden, hidden);
        Assert.Equal(expected.ModelKeys, keys);
        Assert.Equal(expected.LargestZoneKeys, largestKeys);
        Assert.Equal(expected.Ceilings, ceilings);
        Assert.Equal(expected.Enclosing, enclosing);
        Assert.Equal((expected.Headed, expected.Markers), (headed, markers));
        if (date == "2007-1-31")
        {
            Assert.Equal(Sorted(Ceilings20070131), Sorted(ceilingSet));
        }
    }

    /// <summary>
    ///     The split composes as the Shared presenter composes it (design review S-5: the public
    ///     <see cref="ModelSceneComposer" /> over <see cref="WorldSceneCompositionPlan" />, as the capture parity test
    ///     restates Shared's internal composer): 2007-1-31 Rhalta_1_Demo (the largest row bound), Hub_3 (146 instances) and
    ///     2007-1-11 Anticlere_6 (72,452 triangles) pass admission and compose every placement. The composed counts and the
    ///     native sampler estimate (samplers + 1 + distinct sampler keys x 11 against 2,048, restated from Shared
    ///     SceneTextureResources) are recorded, not pinned (Open O-3).
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="key">The zone's key.</param>
    [Theory]
    [InlineData("2007-1-31", "rhalta_1_demo")]
    [InlineData("2007-1-31", "hub_3")]
    [InlineData("2007-1-11", "anticlere_6")]
    public async Task Split_ComposesWithinTheViewerLimits(string date, string key)
    {
        await using var documents = OblivionPspWorldDocumentSource.Open(RetailRoot(date), 0);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        var presentation = await documents.LoadSceneAsync(entry, token);
        Assert.NotNull(presentation);
        var document = presentation.Document;
        var plan = WorldSceneCompositionPlan.Create(document, PresenterExcludedStates,
            WorldSceneCompositionPlan.DefaultMaximumPlacements, token);
        Assert.False(plan.IsRefused, plan.States.ToString());
        var hidden = new HashSet<string>(OblivionPspWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal);
        var models = new List<ModelDocument?>(plan.ModelKeys.Count);
        foreach (var modelKey in plan.ModelKeys)
        {
            var loaded = await document.Content!.LoadModelAsync(modelKey, token);
            Assert.NotNull(loaded);
            var layers = WorldSceneLayerLowering.Lower(loaded, modelKey, hidden, token);
            models.Add(WorldSceneSourceLowering.Lower(layers.Document, modelKey, token).Document);
        }

        var placements = new List<ModelScenePlacement>(plan.PlacementCount);
        var ids = new List<ulong>(plan.PlacementCount);
        var selectable = new List<bool>(plan.PlacementCount);
        for (var placement = 0; placement < plan.PlacementCount; placement++)
        {
            var instance = document.Instances[plan.InstanceIndices[placement]];
            placements.Add(new ModelScenePlacement(
                string.Create(CultureInfo.InvariantCulture, $"{instance.Id:X16}#{placement}"),
                models[plan.ModelIndices[placement]]!, instance.Transform));
            ids.Add(instance.Id);
            selectable.Add(plan.IsSelectable(placement));
        }

        var composition = ModelSceneComposer.Compose(entry.Label, placements, document.Units, null, entry.Id, token);
        var map = WorldSceneCompositionMap.Create(composition, ids, selectable, token);
        Assert.Equal(document.Instances.Count, map.PlacementCount);
        var composed = map.Document;
        var samplerKeys = composed.Materials.Select(static material => material.Texture?.SamplerIndex)
            .Distinct().Count();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{date} {key}: {document.Instances.Count} instances, {plan.ModelKeys.Count} models, {composed.Nodes.Count} nodes, ") +
            string.Create(CultureInfo.InvariantCulture,
                $"{composed.Meshes.Count} meshes, {composed.Materials.Count} materials, {composed.Images.Count} images, ") +
            string.Create(CultureInfo.InvariantCulture,
                $"{composed.Samplers.Count} samplers; sampler estimate {composed.Samplers.Count + 1 + samplerKeys * 11} of 2,048"));
    }

    /// <summary>
    ///     On retail the split draws what the whole-zone document draws (the synthetic equivalence test over every meshed
    ///     node of 2007-1-31 Rhalta_2 and Hub_3: world matrices, vertex streams and materials; 0 differences expected by
    ///     construction). Every actual scene instance must name the compared part at the same transform, and its content
    ///     provider must resolve that exact part; comparing the parts alone would miss a scene that omitted or misrouted one.
    ///     The parts alone hold the MatFX second passes Maps plays: Rhalta_2 has one, its water drip, the one material the
    ///     reader outside the C# code found in that zone (psp-rhalta-uv/original-dual-passes.json); Hub_3 has none.
    /// </summary>
    /// <param name="key">The zone's key.</param>
    /// <param name="secondPass">The name of the zone's one second pass, or null for a zone without one.</param>
    [Theory]
    [InlineData("rhalta_2", "FX_WaterDrip (MatFX second pass)")]
    [InlineData("hub_3", null)]
    public async Task Split_EqualsTheWholeDocument(string key, string? secondPass)
    {
        await using var source = OblivionPspWorldSource.Open(RetailRoot("2007-1-31"));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        var whole = await source.LoadModelAsync(entry.Id, token);
        var parts = await source.LoadPartsAsync(entry, token);
        Assert.NotNull(whole);
        Assert.NotNull(parts);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.NotNull(document.Content);
        Assert.Equal(parts.Instances.Count + 1, document.Instances.Count);
        for (var index = 0; index < document.Instances.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var instance = document.Instances[index];
            if (index == 0)
            {
                Assert.Equal((OblivionPspWorldLegend.GeometryElement, OblivionPspWorldIds.World(parts.Zone.EntryName),
                    Matrix4x4.Identity), (instance.Id, instance.ModelKey, instance.Transform));
            }
            else
            {
                var expected = parts.Instances[index - 1];
                Assert.Equal((expected.ElementId, expected.ModelKey, expected.Transform),
                    (instance.Id, instance.ModelKey, instance.Transform));
            }

            Assert.True(parts.TryGetModel(instance.ModelKey, out var part), instance.ModelKey);
            var loaded = await document.Content.LoadModelAsync(instance.ModelKey, token);
            Assert.Same(part, loaded);
        }

        var secondPasses = new List<string>();
        Assert.True(OblivionPspWorldInstancesTests.AssertSplitEqualsWhole(whole, parts, secondPasses) > 0);
        Assert.Equal(secondPass is null ? [] : [secondPass], secondPasses);
    }

    /// <summary>
    ///     The top view of 2007-1-31: one-sided, Rhalta_2 and Hub_3 keep 14,255 and 18,196 up-facing triangles (11,502 +
    ///     2,753 and 16,416 + 1,780). The independent binary64 census keeps three additional Rhalta_2 triangles: entities
    ///     230, 232 and 233, atomic 0, triangle 278, corners 157/154/163 (zero-based). The .NET 10 binary32 transform
    ///     makes their first two corners identical, so their normals are exactly zero; the unchanged facing rule rejects
    ///     them. The retained psp-topview-precision-r1.json witness reproduces both counts and no Hub_3 differences.
    ///     The two-sided counts the view uses are recorded. Rhalta_4_Demo keeps fewer triangles with
    ///     scene.editor hidden than shown (its 12 hidden containers, V-4). The ladder census: 40 zones at 64 pixels a unit,
    ///     28 at 32 and 4 at 16.
    /// </summary>
    [Fact]
    public async Task TopView_KeepsTheMeasuredSurfaces()
    {
        await using var source = OblivionPspWorldSource.Open(RetailRoot("2007-1-31"));
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        foreach (var (key, triangles) in new[] { ("rhalta_2", 14_255), ("hub_3", 18_196) })
        {
            var (scene, parts, footprint) = await Split(source, catalog, key);
            var options = OblivionPspTopView.Options(footprint);
            var oneSided = await Build(scene, parts, options with { DrawsBothSides = false });
            var twoSided = await OblivionPspTopView.BuildAsync(scene, parts, footprint, token);
            Assert.Empty(twoSided.Census.FailedInstances);
            Assert.Equal(triangles, oneSided.TriangleCount);
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{key}: {oneSided.TriangleCount} one-sided, {twoSided.TriangleCount} two-sided triangles"));
        }

        var (demo, demoParts, demoFootprint) = await Split(source, catalog, "rhalta_4_demo");
        var demoOptions = OblivionPspTopView.Options(demoFootprint);
        var withHidden = await Build(demo, demoParts, demoOptions with
        {
            HiddenLayerSets = new HashSet<string>(StringComparer.Ordinal)
            {
                SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings)
            }
        });
        var hiddenOff = await Build(demo, demoParts, demoOptions);
        Assert.Equal(12, demoParts.Instances.Count(static instance => instance.Hidden));
        Assert.True(withHidden.TriangleCount > hiddenOff.TriangleCount);

        var densities = catalog.Entries.Where(static entry => entry.HasMap2D)
            .Select(entry => source.TryGetTarget(entry.Id, out var target)
                ? Assert.IsType<OblivionPspWorldZone>(target.Zone).World
                : null)
            .OfType<OblivionPspWorldSummary>()
            .Select(static world => OblivionPspTopView.Ladder(OblivionPspWorldFrame.Footprint(world.Inf, world.Sup))
                .FinestPixelsPerUnit)
            .GroupBy(static density => density).ToDictionary(static group => group.Key, static group => group.Count());
        Assert.Equal((40, 28, 4), (densities.GetValueOrDefault(64), densities.GetValueOrDefault(32),
            densities.GetValueOrDefault(16)));
    }

    private static async Task<(WorldSceneDocument Scene, OblivionPspZoneModelParts Parts,
            Slfx77.Multitool.Core.Maps.MapRectangle Footprint)>
        Split(OblivionPspWorldSource source, WorldCatalog catalog, string key)
    {
        var token = TestContext.Current.CancellationToken;
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        var scene = await source.LoadSceneAsync(entry, token);
        var parts = await source.LoadPartsAsync(entry, token);
        Assert.NotNull(scene);
        Assert.NotNull(parts);
        var world = scene.Zone.World!;
        return (scene.Document, parts, OblivionPspWorldFrame.Footprint(world.Inf, world.Sup));
    }

    private static Task<BethesdaMultitool.Core.Rendering.TopDown.TopDownSurfaceSet> Build(WorldSceneDocument scene,
        OblivionPspZoneModelParts parts, BethesdaMultitool.Core.Rendering.TopDown.TopDownBuildOptions options)
    {
        return WorldTopDown.BuildAsync(scene,
            (modelKey, _) => new ValueTask<ModelDocument?>(parts.TryGetModel(modelKey, out var model) ? model : null),
            options, TestContext.Current.CancellationToken);
    }

    private static (string Zone, int Ordinal)[] Sorted(IEnumerable<(string Zone, int Ordinal)> set)
    {
        return set.OrderBy(static item => item.Zone, StringComparer.Ordinal).ThenBy(static item => item.Ordinal)
            .ToArray();
    }

    /// <summary>The build's root, or a skip when Bucket B is off or the build is not staged.</summary>
    private static string RetailRoot(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return root;
    }

    /// <summary>One build's expected figures (see the type remarks).</summary>
    private sealed record Expected(
        int Instances,
        int LargestZone,
        int Hidden,
        int ModelKeys,
        int LargestZoneKeys,
        int Ceilings,
        int Enclosing,
        int Headed,
        int Markers);
}
