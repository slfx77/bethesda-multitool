using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class RedguardActorPreviewTests
{
    [Fact]
    public void ActorsReuseMapObjectIdsAndRequireAnActorPlacement()
    {
        var records = ActorsMap("TEST");
        var otherMap = ActorsMap("SECOND");
        var list = ClassicActorLists.For(BethesdaGame.Redguard, records.Concat(otherMap));
        Assert.NotNull(list);
        Assert.Equal(4, list.Actors.Count);
        var actor = Assert.Single(list.Actors, a => a.Name == "AVIK (TEST)");
        Assert.Equal(records.Single(row => Equals(row.Fields.GetValueOrDefault("Label"), "AVIK")).FormId, actor.FormId);
        Assert.Equal(new RedguardActorModel("TEST", "AVIK", "actor", 1, null) { GroupIds = [0] }, actor.RedguardModel);
        Assert.NotEqual(new RedguardActorModel("TEST", "AVIK", "actor", 1, null), actor.RedguardModel);
        Assert.NotEqual(actor.FormId, list.Actors.Single(a => a.Name == "AVIK (SECOND)").FormId);
        var unavailable = list.Actors.Single(a => a.Name == "RAT (TEST)").RedguardModel;
        Assert.NotNull(unavailable);
        Assert.Contains("no RAGR group 0", unavailable.UnavailableReason, StringComparison.Ordinal);
        Assert.Null(unavailable.Frame);
    }

    [Fact]
    public void SelectionUsesTheAuthoredMeshFrameAndRefusesAMissingSegment()
    {
        using var install = new RedguardWorldTestData.Install();
        var files = RedguardSceneTestInstall.Standard().Files;
        foreach (var (path, bytes) in files) install.Write(path, bytes);
        var model = RedguardActors.Build(ActorsMap("TEST")).Actors.Single(a => a.Name == "AVIK (TEST)").RedguardModel;
        Assert.NotNull(model);
        var token = TestContext.Current.CancellationToken;
        var scene = RedguardActorPreviewSource.Load(install.Root, model, token);
        var source = Redguard3DcFile.Parse(files[RedguardSceneTestInstall.ActorPath], "ACTOR.3DC");
        AssertFrame(scene, source, 1);
        Assert.False(Positions(source.KeyframeMesh).SequenceEqual(
            scene.MeshParts.SelectMany(part => part.Submesh.Positions)));
        var missing = model with { Mesh = "MISSING" };
        Assert.Contains("MISSING", Assert.Throws<FileNotFoundException>(
            () => RedguardActorPreviewSource.Load(install.Root, missing, token)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SupersededSelectionStopsBeforeTheNextMaterialIsRead()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("TEXTURE.352", RedguardSceneTestInstall.Texture());
        var textures = new RedguardTextureResolver(install.Root, Palette.FromRgb8(RedguardWorldTestData.TestPaletteRgb()));
        using var cancellation = new CancellationTokenSource();
        IEnumerable<XnGineTriangleMesh> Materials()
        {
            yield return new XnGineTriangleMesh(0, 1f, Vector3.One, [new XnGineSubMesh(352, 0, [], [])]);
            cancellation.Cancel();
            yield return new XnGineTriangleMesh(1, 1f, Vector3.One, [new XnGineSubMesh(352, 1, [], [])]);
        }

        var generated = new Dictionary<string, DecodedTexture>();
        var failure = Assert.Throws<OperationCanceledException>(() =>
        {
            ClassicLevelPreviewSource.ResolveRedguardTextures(Materials(), textures, generated, cancellation.Token);
        });
        Assert.Equal(cancellation.Token, failure.CancellationToken);
        Assert.Equal(RedguardTextureResolver.TexturePathFor(352, 0), Assert.Single(generated.Keys));
        Assert.Equal(1, textures.SoftwareArtHits);
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void IslandAvikUsesHisTexturedRestFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var map = RedguardRgmFile.Parse(File.ReadAllBytes(Path.Combine(root, "maps", "ISLAND.RGM")), "ISLAND.RGM");
        var list = ClassicActorLists.For(BethesdaGame.Redguard, RedguardMapRecordSource.Build("ISLAND", map, null, null));
        Assert.NotNull(list);
        var actor = list.Actors.Single(a => a.Name == "AVIK (ISLAND)");
        var groups = map.Animations.Find("AVIK")!.Groups.Select(static group => group.Id).ToArray();
        Assert.Equal(new RedguardActorModel("ISLAND", "AVIK", "avika001", 1, null) { GroupIds = groups },
            actor.RedguardModel);
        var scene = RedguardActorPreviewSource.Load(root, actor.RedguardModel!, TestContext.Current.CancellationToken);
        var source = Redguard3DcFile.Parse(File.ReadAllBytes(Path.Combine(root, "3dart", "AVIKA001.3DC")), "AVIKA001.3DC");
        AssertFrame(scene, source, 1);
        Assert.NotEmpty(scene.GeneratedTextures);
    }

    private static void AssertFrame(BethesdaViewerScene scene, Redguard3DcFile file, int frame)
    {
        var actual = scene.MeshParts.SelectMany(part => part.Submesh.Positions).ToArray();
        Assert.NotEmpty(actual);
        Assert.Equal(Positions(file.MeshAt(frame)), actual);
    }

    private static float[] Positions(XnGineMesh mesh)
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(XnGineMeshDecomposer.Decompose(mesh), "expected");
        return [.. scene.MeshParts.SelectMany(part => part.Submesh.Positions)];
    }

    private static GenericEsmRecord[] ActorsMap(string stem)
    {
        var map = RedguardRgmFile.Parse(MapFixture(), stem + ".RGM");
        return [.. RedguardMapRecordSource.Build(stem, map, null, null)];
    }

    internal static byte[] MapFixture()
    {
        AnimatedObject actor = new("AVIK", [(@"3dart\actor.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]);
        AnimatedObject rat = actor with { Label = "RAT", Groups = [new Group(1, 1, [Entry(0, 0)])] };
        AnimatedObject prop = actor with { Label = "PROP" };
        var placements = RedguardSceneTestData.Objects(new(1, "AVIK", "", false, default, default),
            new(1, "RAT", "", false, default, default), new(1, "PROP", "DOOR.3D", true, default, default));
        return Rgm([actor, rat, prop], ("MPOB", placements));
    }
}
