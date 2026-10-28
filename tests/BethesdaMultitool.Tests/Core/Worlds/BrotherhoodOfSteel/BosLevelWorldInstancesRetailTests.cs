using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Brotherhood of Steel per-object instances (bos-level-instances, design
///     4.B.8, 4.B.9 and 4.B.11) on both discs, every level, against the counts the instances investigator and the
///     independent verifier measured (TestOutput/bos-map-layers-20261027/verify/VERDICT.txt in-1, in-8 and V-4, CONFIRMED),
///     which equal BMT's own pins of the placed-object pass (BosLevelSceneObjectRetailTests: "Meshless 390, Placed 7799 /
///     7701"; BosLevelSceneActorRetailTests: "Placed 2568 / 2501", weapons "Drawn 1047 / 1045, EmptyHardpoint 5").
/// </summary>
/// <remarks>
///     Each level's scene reads its parts (a Preview read with decoded textures), so a run reads every level of a disc once
///     (the source keeps one level's parts at a time); expect minutes, not seconds.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelWorldInstancesRetailTests
{
    /// <summary>
    ///     ⚑ Summed over the disc's levels, the scenes place 7,799 / 7,701 object instances, 2,568 / 2,501 actor instances
    ///     and 1,047 / 1,045 weapon instances (PS2 / Xbox; in-1, in-8, V-4), one world instance a level and a ground instance
    ///     wherever the level draws a ground record, every identity distinct within its level; the largest level is WARE_2
    ///     with 517 instances on both discs (its world, 515 placements, no weapon, its ground; V-4, correcting the
    ///     investigator's 621). Per level, the map's object and actor markers carry exactly the object and actor instances'
    ///     identities (design R14). ⛔ Controls: the placements the record checks would draw if the meshless ones counted,
    ///     8,189 / 8,091 (in-1; the 390 meshless object placements of classes 1 and 2), are asserted not to be the object
    ///     count, and the 5 weapons on empty hardpoints (CRB_2) have no instance (owner call O-7: 1,052 / 1,050 spawned with
    ///     a mesh, 5 left out).
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    [Theory]
    [InlineData("ps2")]
    [InlineData("xbox")]
    public async Task EveryLevel_PlacesItsObjects_AndMarksThemWithTheSameIds(string console)
    {
        var root = Root(console);
        var ps2 = console == "ps2";
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root, 1);
        var catalog = await source.LoadCatalogAsync(token);
        var (objects, actors, weapons, meshless, emptyHardpoints) = (0, 0, 0, 0, 0);
        var (largest, largestLevel) = (0, string.Empty);

        foreach (var entry in catalog.Entries.Where(static entry => (entry.Capabilities & WorldCapabilities.Scene3D) != 0))
        {
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            var instances = scene.Document.Instances;
            var ids = instances.Select(static instance => instance.Id).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.Equal(BosLevelWorldIds.GeometryElement, ids[0]);
            var kinds = ids.Select(static id =>
            {
                Assert.True(BosLevelWorldIds.TryDecode(id, out var kind, out _, out _),
                    "0x" + id.ToString("X16", CultureInfo.InvariantCulture));
                return kind;
            }).ToList();
            objects += kinds.Count(static kind => kind == BosLevelWorldElementKind.Object);
            actors += kinds.Count(static kind => kind == BosLevelWorldElementKind.Actor);
            weapons += kinds.Count(static kind => kind == BosLevelWorldElementKind.Weapon);
            meshless += scene.Elements.Outcomes.Count(static outcome =>
                outcome.Kind == BosLevelSceneObjectKind.Meshless && outcome.Class != 0);
            emptyHardpoints += scene.Elements.Elements
                .Where(static element => element.Kind == BosLevelWorldElementKind.Actor)
                .Sum(static element => element.Properties.Where(static row => row.Key == "Weapons")
                    .Sum(static row => CountOf(row.Value, "no instance and no marker (owner call O-7)")));
            if (instances.Count > largest)
            {
                (largest, largestLevel) = (instances.Count, entry.Id);
            }

            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var marked = map.Document.Layers
                .Where(static layer => layer.Id is BosLevelWorldMapBuilder.ObjectsLayerId or
                    BosLevelWorldMapBuilder.ActorsLayerId)
                .SelectMany(static layer => layer.Markers)
                .Select(static marker => marker.Id)
                .Order()
                .ToList();
            var placed = ids.Where((_, index) =>
                    kinds[index] is BosLevelWorldElementKind.Object or BosLevelWorldElementKind.Actor)
                .Order()
                .ToList();
            Assert.Equal(placed, marked);
        }

        Assert.Equal(ps2 ? 7799 : 7701, objects);
        Assert.Equal(ps2 ? 2568 : 2501, actors);
        Assert.Equal(ps2 ? 1047 : 1045, weapons);
        Assert.Equal(390, meshless);
        Assert.NotEqual(ps2 ? 8189 : 8091, objects);
        Assert.Equal(ps2 ? 8189 : 8091, objects + meshless);
        Assert.Equal(5, emptyHardpoints);
        Assert.Equal(517, largest);
        Assert.EndsWith("/ware_2", largestLevel, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A measurement (design 4.B.11, in-5 PARTIAL; owner request S-2 is raised only past 1,024) of WARE_2 (the level with
    ///     the most documents) on both discs: an UPPER BOUND of the native stack's shader-visible sampler descriptors, which
    ///     Shared caps at 2,048 (SceneTextureResources.MaximumSamplerDescriptors, pin 7cd2f98c). The native count is the
    ///     referenced sampler rows + 1 (the private default) + the base-color component samplers + 11
    ///     (NativeSceneMaterialLayout.TextureCount) per distinct material sampler table, a table being the tuple of a
    ///     material's eleven role sampler indices (-1 for an absent role; the all -1 table, the private fallback, is always
    ///     there). Counted here per distinct model as Shared's composition appends each source's samplers: every sampler row
    ///     of the model, and every distinct table of the materials its primitives name (a table with a sampler is distinct
    ///     across models, its indices offset by the composition; the all -1 table counts once), so both terms bound the
    ///     drawn and merged count from above. ⚠ The base-color component samplers (only where component views are prepared)
    ///     are not in the asserted figure; their bound (the distinct base-color sampler identities plus one) is written
    ///     beside it. ⛔ The sampler rows alone are a proxy, not the native count: the assertion is on the bound.
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    [Theory]
    [InlineData("ps2")]
    [InlineData("xbox")]
    public async Task Ware2_NativeSamplerDescriptorsStayUnderTheCap(string console)
    {
        var root = Root(console);
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(root, 1);
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Assert.Single(catalog.Entries, static entry => entry.Id.EndsWith("/ware_2", StringComparison.Ordinal));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var plan = WorldSceneCompositionPlan.Create(scene.Document, cancellationToken: token);
        Assert.False(plan.IsRefused);

        var (rows, tables, componentBound) = (0, 1, 1);
        foreach (var key in plan.ModelKeys)
        {
            var model = await source.LoadModelAsync(key, token);
            Assert.NotNull(model);
            rows += model.Samplers.Count;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var baseColorSamplers = new HashSet<int>();
            foreach (var index in model.Meshes.SelectMany(static mesh => mesh.Primitives)
                         .Select(static primitive => primitive.MaterialIndex)
                         .OfType<int>()
                         .Distinct())
            {
                var material = model.Materials[index];
                var table = SamplerTable(material);
                if (table.Any(static sampler => sampler >= 0))
                {
                    keys.Add(string.Join(",", table));
                }

                if (material.Texture is { } baseColor)
                {
                    baseColorSamplers.Add(baseColor.SamplerIndex);
                }
            }

            tables += keys.Count;
            componentBound += baseColorSamplers.Count;
        }

        var native = rows + 1 + tables * 11;
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{console} WARE_2: {plan.ModelKeys.Count} distinct models, {rows} sampler rows (the proxy), {tables} " +
            $"sampler tables, native sampler descriptors at most {native} without the component samplers " +
            $"(at most {componentBound} more where component views are prepared), cap 2,048"));
        Assert.InRange(rows, 1, 2047);
        Assert.InRange(native, rows + 12, 2047);
    }

    private static int[] SamplerTable(SceneMaterial material)
    {
        return
        [
            Sampler(material.Texture), Sampler(material.NormalTexture), Sampler(material.OcclusionTexture),
            Sampler(material.MetallicRoughnessTexture), Sampler(material.SpecularTexture),
            Sampler(material.EmissiveTexture), Sampler(material.SpecularColorTexture),
            Sampler(material.TransmissionTexture), Sampler(material.ClearcoatTexture),
            Sampler(material.ClearcoatRoughnessTexture), Sampler(material.ClearcoatNormalTexture)
        ];
    }

    private static int Sampler(SceneTextureBinding? binding)
    {
        return binding?.SamplerIndex ?? -1;
    }

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0;
             at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Root(string console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = console switch
        {
            "ps2" => RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "xbox" => RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(),
            _ => throw new ArgumentOutOfRangeException(nameof(console), console, "Not a console.")
        };
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel " + console + " build"));
        Assert.SkipWhen(!Directory.Exists(root),
            RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel " + console + " build"));
        return root;
    }
}
