// SPDX-License-Identifier: 0BSD
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;
using Group = BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData.Group;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Individual Redguard placements keep their RGM identity through the same lowering, composition and triangle-pick
///     mapping as the world viewer. The synthetic actors share ACTOR.3DC; source rows and literal world positions, rather
///     than mesh names or composition indices, distinguish them.
/// </summary>
public sealed class RedguardWorldPlacementTests
{
    private const ulong AvikId = 0x0500_0000_0000_0000UL;
    private const ulong CoyleId = 0x0500_0000_0000_0001UL;
    private const ulong WallId = 0x0A00_0000_0000_0000UL;
    private const ulong TerrainId = 0x4000_0000_0000_0000UL;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The two MPOB rows stay separately pickable both when they draw the same frame and when COYLE draws frame 1.
    ///     Their descriptions name their source rows and rest frames; an undrawn point marker is never a 3D placement.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ActorRows_RetainDistinctPickIdentitiesAndInspection(int coyleFrame)
    {
        using var install = CreateInstall(coyleFrame);
        await using var documents = RedguardWorldDocumentSource.Open(install.Root, 1);
        var catalog = await documents.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry("redguard/map/TEST", out var entry));
        var scene = await documents.LoadSceneAsync(entry, Token);
        var map = await documents.LoadMapAsync(entry, Token);
        Assert.NotNull(scene);
        Assert.NotNull(map);
        Assert.Equal(new[] { AvikId, CoyleId, WallId, TerrainId }.Order(),
            scene.Document.Instances.Select(static instance => instance.Id).Order());

        var (composition, picks, models) = await Compose(documents.Source, scene.Document);
        var evaluator = ScenePoseEvaluator.CreateInSourceCoordinates(composition.Document, true, Token);
        var pose = evaluator.CreateWorkspace(composition.Document.DefaultSceneIndex, Token);
        var picker = new SceneTriangleInspectionProvider(new object(), 1, pose,
            new SceneTriangleInspectionLimits(100_000, 100_000, 1_000_000, 100_000), Token);
        Assert.True(picks.MatchesPickDomain(picker.Domain));

        int[] occurrences = new int[2];
        ulong[] actorIds = [AvikId, CoyleId];
        string[] names = ["AVIK", "COYLE"];
        for (var actor = 0; actor < actorIds.Length; actor++)
        {
            Assert.True(picks.TryGetPlacement(actorIds[actor], out var placement));
            Assert.True(picks.TryGetPickOccurrence(placement, out occurrences[actor]));
            Assert.True(picks.TryGetPlacementOfPickOccurrence(occurrences[actor], out var picked));
            Assert.True(picks.TryGetPlacementOfNode(picker.NodeIndices[occurrences[actor]], out var byNode));
            Assert.Equal(placement, picked);
            Assert.Equal(picked, byNode);
            Assert.Equal(actorIds[actor], picks.GetElementId(picked));

            var details = scene.DescribeElement!(picks.GetElementId(picked));
            Assert.NotNull(details);
            Assert.Equal(names[actor], details.DisplayName);
            Assert.Equal(names[actor], Property(details.Properties, "Object"));
            Assert.Equal($"MPOB row {actor}, type 1", Property(details.Properties, "Source"));
            var frame = actor == 0 ? 0 : coyleFrame;
            Assert.Equal($"actor frame {frame} of 2 (RAGR group 0's first frame entry)",
                Property(details.Properties, "Rest frame"));
            Assert.Equal("Objects", Property(details.Properties, "Category"));
            Assert.Contains(map.Document.Layers.SelectMany(static layer => layer.Markers),
                marker => marker.Id == actorIds[actor] && marker.Label == names[actor]);
        }

        Assert.NotEqual(occurrences[0], occurrences[1]);
        Assert.Null(scene.DescribeElement!(0x0600_0000_0000_0002UL));
        Assert.Null(scene.DescribeElement!(0x0500_0000_0000_0063UL));
        Assert.Equal("TEST", scene.DescribeElement!(TerrainId)?.DisplayName);

        var avik = scene.Document.Instances.Single(static instance => instance.Id == AvikId);
        var coyle = scene.Document.Instances.Single(static instance => instance.Id == CoyleId);
        Assert.Equal(Matrix4x4.CreateTranslation(1024, 0, -512), avik.Transform);
        Assert.Equal(Matrix4x4.CreateTranslation(2048, 256, -768), coyle.Transform);
        Assert.Equal(coyleFrame == 0, avik.ModelKey == coyle.ModelKey);
        var avikModel = await documents.Source.LoadModelAsync(avik.ModelKey, Token);
        var coyleModel = await documents.Source.LoadModelAsync(coyle.ModelKey, Token);
        Assert.NotNull(avikModel);
        Assert.NotNull(coyleModel);
        Assert.Empty(avikModel.Animations);
        Assert.Empty(coyleModel.Animations);
        if (coyleFrame == 0)
        {
            Assert.Same(avikModel, coyleModel);
            Assert.Same(avikModel.Meshes[0], coyleModel.Meshes[0]);
            Assert.Equal(avikModel.Images.Count, coyleModel.Images.Count);
            for (var index = 0; index < avikModel.Images.Count; index++)
            {
                Assert.Same(avikModel.Images[index], coyleModel.Images[index]);
            }
        }

        var whole = await documents.Source.LoadModelAsync(entry.Id, Token);
        Assert.NotNull(whole);
        AssertMetadataParity(whole, composition, models);
        Assert.Equal(coyleFrame == 0 ? 1 : 2,
            composition.Document.NativeStates.Count(static state => state.Kind == Redguard3DcModelNativeState.StillKind));
        Assert.DoesNotContain(composition.Document.NativeStates,
            static state => state.Kind == Redguard3DcModelNativeState.ClipKind || state.Target.Kind == SceneElementKind.Animation);
        Assert.Equal(new[] { new Vector3(1024, 0, -512), new Vector3(1280, 0, -512),
                new Vector3(1024, 0, -768) },
            WorldVertices(Lower(avikModel, avik.ModelKey), avik.Transform));
        Assert.Equal(new[] { new Vector3(2048, 256, -768), new Vector3(2304, coyleFrame == 0 ? 256 : 320, -768),
                new Vector3(2048, 256, -1024) },
            WorldVertices(Lower(coyleModel, coyle.ModelKey), coyle.Transform));
    }

    /// <summary>
    ///     Document-native payloads and diagnostics survive once. Repeated models retain shared resources and their
    ///     indexed native rows per placement; all local and recomposed targets validate against their resource domains.
    /// </summary>
    [Theory]
    [InlineData("redguard/map/TEST", false)]
    [InlineData("redguard/map/HALL", false)]
    [InlineData("redguard/map/HALL", true)]
    public async Task SplitPlacements_PreserveSharedResourcesAndDocumentMetadata(string key, bool singleStatic)
    {
        using var install = RedguardWorldTestData.CreateInstall();
        if (singleStatic)
        {
            install.Write("maps/HALL.RGM", RedguardSceneTestData.Rgm(("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (32000, 0, 33000), RedguardSceneTestData.IdentityMatrix)))));
        }
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(key, out var entry));
        var scene = await source.LoadSceneAsync(entry, Token);
        var whole = await source.LoadModelAsync(key, Token);
        Assert.NotNull(scene);
        Assert.NotNull(whole);
        var (composition, _, models) = await Compose(source, scene.Document);
        AssertMetadataParity(whole, composition, models);
        Assert.Equal(whole.Diagnostics.Count == 0 ? 0 : 1,
            models.Count(static model => model.Diagnostics.Count > 0));
        var terrainSet = Assert.Single(models.SelectMany(static model => model.LayerSets),
            static layer => layer.Id == "scene.terrain");
        if (key == "redguard/map/HALL")
        {
            Assert.Null(scene.Document.GroundCollision);
            Assert.Empty(terrainSet.Members);
            if (singleStatic)
            {
                Assert.Single(models);
                // This fixture contains only a fully resolved static, so the reader has no warning or information note.
                Assert.Empty(models[0].Diagnostics);
                Assert.NotEmpty(models[0].Meshes);
            }
            else
            {
                Assert.Equal(3, models.Length);
                Assert.Same(models[0], models[1]);
                Assert.Equal(scene.Document.Instances[0].ModelKey, scene.Document.Instances[1].ModelKey);
                Assert.NotEmpty(models[0].NativeStates);
                Assert.Empty(models[0].Diagnostics);
                Assert.Empty(models[2].Nodes);
                Assert.Empty(models[2].Meshes);
                Assert.NotEmpty(models[2].Diagnostics);
                Assert.All(models[2].NativeStates, static state => Assert.Equal(SceneElementKind.Document, state.Target.Kind));
            }
        }
        else
        {
            Assert.NotEmpty(terrainSet.Members);
            Assert.Contains(models.SelectMany(static model => model.Nodes), static node => node.Billboard is not null);
        }

        var before = Draws(Lower(whole, key));
        var after = Draws(composition.Document);
        Assert.Equal(before.Count, after.Count);
        for (var index = 0; index < before.Count; index++)
        {
            Assert.Equal(before[index].World, after[index].World);
            Assert.Equivalent(before[index].Billboard, after[index].Billboard, strict: true);
            AssertSameMaterial(before[index].Document, before[index].Primitive.MaterialIndex,
                after[index].Document, after[index].Primitive.MaterialIndex);
        }
    }

    /// <summary>
    ///     Splitting selectable placements preserves every rendered primitive, vertex, triangle, material and effective
    ///     world matrix of the original whole map. Terrain remains covered by the ground provider; neither actor is.
    /// </summary>
    [Fact]
    public async Task SplitPlacements_PreserveWholeMapGeometryAndTerrainCoverage()
    {
        using var install = CreateInstall(1);
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry("redguard/map/TEST", out var entry));
        var scene = await source.LoadSceneAsync(entry, Token);
        var whole = await source.LoadModelAsync(entry.Id, Token);
        Assert.NotNull(scene);
        Assert.NotNull(whole);
        var (composition, picks, models) = await Compose(source, scene.Document);
        var before = Draws(Lower(whole, entry.Id));
        var after = Draws(composition.Document);
        Assert.Equal(before.Count, after.Count);
        Assert.True(before.Count >= 4);
        for (var draw = 0; draw < before.Count; draw++)
        {
            var a = before[draw];
            var b = after[draw];
            Assert.Equal(a.World, b.World);
            Assert.Equal(a.Primitive.Vertices, b.Primitive.Vertices);
            Assert.Equal(a.Primitive.Indices, b.Primitive.Indices);
            Assert.Equal(a.Primitive.NormalMode, b.Primitive.NormalMode);
            AssertSameMaterial(a.Document, a.Primitive.MaterialIndex, b.Document, b.Primitive.MaterialIndex);
        }

        var terrain = Assert.Single(scene.Document.Instances, static instance => instance.Id == TerrainId);
        Assert.Equal(Matrix4x4.Identity, terrain.Transform);
        var ground = scene.Document.GroundCollision;
        Assert.NotNull(ground);
        Assert.Equal("scene.terrain", ground.LayerSetId);
        Assert.Same(scene.Level.Terrain, Assert.IsType<RedguardTerrainCollision>(ground.Provider).Terrain);
        var covered = ground.FindCoveredNodes(picks, models, Token);
        Assert.Contains(true, covered);
        for (var node = 0; node < covered.Length; node++)
        {
            Assert.True(picks.TryGetPlacementOfNode(node, out var placement));
            if (picks.GetElementId(placement) != TerrainId)
            {
                Assert.False(covered[node]);
            }
            else if (composition.Document.Nodes[node].MeshIndex is not null)
            {
                Assert.True(covered[node]);
            }
        }
    }

    private static RedguardWorldTestData.Install CreateInstall(int coyleFrame)
    {
        var install = RedguardWorldTestData.CreateInstall();
        var meshes = RedguardSceneTestInstall.Standard();
        install.Write(RedguardSceneTestInstall.RobPath, meshes.Files[RedguardSceneTestInstall.RobPath]);
        install.Write(RedguardSceneTestInstall.ActorPath, RedguardSceneTestInstall.Actor());
        AnimatedObject avik = new("AVIK", [("3dart\\actor.3d", 2)], [new Group(0, 1, [Entry(0, 0)])]);
        AnimatedObject coyle = new("COYLE", [("3dart\\actor.3d", 2)], [new Group(0, 1, [Entry(0, coyleFrame)])]);
        install.Write(RedguardSceneTestInstall.MapPath, Rgm([avik, coyle],
            ("MPOB", RedguardWorldTestData.Objects(
                new RedguardWorldTestData.ObjectRow(1, "AVIK", "", (1024, 0, 512)),
                new RedguardWorldTestData.ObjectRow(1, "COYLE", "", (2048, -256, 768)),
                new RedguardWorldTestData.ObjectRow(2, "MARKER", "", (3072, 0, 1024)))),
            ("MPSO", RedguardSceneTestData.Statics(new RedguardSceneTestData.StaticRow("WALL", (896, 0, 64128),
                RedguardSceneTestData.IdentityMatrix))),
            ("MPMK", RedguardSceneTestData.Markers((RedguardWorldTestData.MarkerA, true),
                (RedguardWorldTestData.MarkerB, true)))));
        return install;
    }

    private static async Task<(ModelCompositionResult Composition, WorldSceneCompositionMap Picks,
        ModelDocument[] Models)> Compose(RedguardWorldSource source, WorldSceneDocument document)
    {
        var models = new List<ModelDocument>();
        var placements = new List<ModelScenePlacement>();
        var lowered = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        foreach (var instance in document.Instances)
        {
            var model = await source.LoadModelAsync(instance.ModelKey, Token);
            Assert.NotNull(model);
            models.Add(model);
            if (!lowered.TryGetValue(instance.ModelKey, out var prepared))
            {
                prepared = Lower(model, instance.ModelKey);
                lowered.Add(instance.ModelKey, prepared);
            }
            placements.Add(new ModelScenePlacement(instance.Id.ToString("X16", CultureInfo.InvariantCulture),
                prepared, instance.Transform));
        }

        var composition = ModelSceneComposer.Compose("TEST", placements, document.Units, cancellationToken: Token);
        var picks = WorldSceneCompositionMap.Create(composition,
            document.Instances.Select(static instance => instance.Id).ToArray(),
            document.Instances.Select(static _ => true).ToArray(), Token);
        return (composition, picks, models.ToArray());
    }

    private static ModelDocument Lower(ModelDocument model, string key)
    {
        var layered = WorldSceneLayerLowering.Lower(model, key, Token).Document;
        return WorldSceneSourceLowering.Lower(layered, key, Token).Document;
    }

    private static List<Draw> Draws(ModelDocument document)
    {
        var evaluator = ScenePoseEvaluator.CreateInSourceCoordinates(document, true, Token);
        var pose = evaluator.CreateWorkspace(document.DefaultSceneIndex, Token);
        evaluator.EvaluateRest(pose, Token);
        var worlds = pose.WorldMatrices.ToArray();
        return pose.Instances.Select(instance => new Draw(document,
                document.Meshes[instance.MeshIndex].Primitives[instance.PrimitiveIndex], worlds[instance.NodeIndex],
                document.Nodes[instance.NodeIndex].Billboard))
            .OrderBy(static draw => draw.World.Translation.X)
            .ThenBy(static draw => draw.World.Translation.Y)
            .ThenBy(static draw => draw.World.Translation.Z)
            .ThenBy(static draw => draw.Primitive.Name, StringComparer.Ordinal).ToList();
    }

    private static Vector3[] WorldVertices(ModelDocument document, Matrix4x4 placement)
    {
        return Draws(document).SelectMany(draw => draw.Primitive.Vertices
            .Select(vertex => Vector3.Transform(vertex.Position, draw.World * placement))).ToArray();
    }

    private static string Property(IReadOnlyList<KeyValuePair<string, string>> properties, string name)
    {
        return Assert.Single(properties, property => property.Key == name).Value;
    }

    private static void AssertSameMaterial(ModelDocument a, int? aIndex, ModelDocument b, int? bIndex)
    {
        Assert.Equal(aIndex is null, bIndex is null);
        if (aIndex is not { } left || bIndex is not { } right)
        {
            return;
        }
        var x = a.Materials[left];
        var y = b.Materials[right];
        Assert.Equal((x.Name, x.BaseColor, x.AlphaMode, x.AlphaCutoff, x.DoubleSided, x.Unlit),
            (y.Name, y.BaseColor, y.AlphaMode, y.AlphaCutoff, y.DoubleSided, y.Unlit));
        Assert.Equal(x.LightingModel, y.LightingModel);
        Assert.Equivalent(x.RenderState, y.RenderState, strict: true);
        Assert.Equal(x.Texture is null, y.Texture is null);
        if (x.Texture is { } xt && y.Texture is { } yt)
        {
            Assert.Equal(a.Images[xt.ImageIndex].Name, b.Images[yt.ImageIndex].Name);
            Assert.True(a.Images[xt.ImageIndex].LegacyContent.SequenceEqual(b.Images[yt.ImageIndex].LegacyContent));
            Assert.Equal(a.Samplers[xt.SamplerIndex], b.Samplers[yt.SamplerIndex]);
        }
    }

    private static void AssertMetadataParity(ModelDocument whole, ModelCompositionResult composition,
        IReadOnlyList<ModelDocument> models)
    {
        foreach (var model in models)
        {
            SceneValidation.ValidateStructure(model, Token);
        }
        SceneValidation.ValidateStructure(composition.Document, Token);
        Assert.NotEmpty(whole.NativeStates);
        var expectedIndexed = whole.NativeStates.Where(static state => state.Target.Kind != SceneElementKind.Document);
        var sharedIndexed = models.Distinct().SelectMany(static model => model.NativeStates)
            .Where(static state => state.Target.Kind != SceneElementKind.Document);
        Assert.Equal(expectedIndexed.Select(NativeSignature).Order(StringComparer.Ordinal),
            sharedIndexed.Select(NativeSignature).Order(StringComparer.Ordinal));
        Assert.Equal(whole.NativeStates.Where(static state => state.Target.Kind == SceneElementKind.Document)
                .Select(NativeSignature).Order(StringComparer.Ordinal),
            composition.Document.NativeStates.Where(static state => state.Target.Kind == SceneElementKind.Document)
                .Select(NativeSignature).Order(StringComparer.Ordinal));
        Assert.Equal(models.SelectMany(static model => model.NativeStates).Select(NativeSignature).Order(StringComparer.Ordinal),
            composition.Document.NativeStates.Select(NativeSignature).Order(StringComparer.Ordinal));
        var expected = Lower(whole, whole.SourceIdentity ?? whole.Name);
        Assert.Equal((expected.Meshes.Count, expected.Materials.Count, expected.Images.Count, expected.Palettes.Count),
            (composition.Document.Meshes.Count, composition.Document.Materials.Count, composition.Document.Images.Count,
                composition.Document.Palettes.Count));
        // Per-model sampler indices remain source-scoped; the adopted native descriptor plan shares equal physical
        // samplers across the final composition. Each draw's actual binding value is checked separately above.
        Assert.True(expected.Samplers.ToHashSet().SetEquals(composition.Document.Samplers));
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        Assert.Equal(whole.Diagnostics.Select(diagnostic =>
                (diagnostic.Code, diagnostic.Message.Resolve(strings), diagnostic.Severity)),
            models.SelectMany(static model => model.Diagnostics)
                .Select(diagnostic => (diagnostic.Code, diagnostic.Message.Resolve(strings), diagnostic.Severity)));
    }

    private static string NativeSignature(SceneNativeState state)
    {
        // Independent reads create a fresh in-memory mesh-source ID. Only that ephemeral token is normalized;
        // every payload value, target kind, original element/byte provenance and native-content byte is compared.
        var signature = string.Join("|", state.Kind, state.Version, state.Target.Kind, state.PayloadJson,
            state.SourceLocation?.SourceIdentity, state.SourceLocation?.ElementIdentity,
            state.SourceLocation?.ByteOffset, state.SourceLocation?.ByteLength, state.HasRawContent,
            Convert.ToHexString(state.CopyRawContent()));
        return Regex.Replace(signature, "bmt-redguard-scene-meshes-[0-9a-f]{32}", "mesh-source",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    private sealed record Draw(ModelDocument Document, ScenePrimitive Primitive, Matrix4x4 World, SceneBillboard? Billboard);
}
