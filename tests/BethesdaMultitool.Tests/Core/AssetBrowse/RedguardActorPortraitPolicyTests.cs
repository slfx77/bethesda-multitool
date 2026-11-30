using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class RedguardActorPortraitPolicyTests
{
    private static readonly RedguardAnimationGroupNames Names = RedguardAnimationGroupNames.Parse("""
        auto
        	anim_panic
        	anim_walk
        	anim_draw_sword
        	anim_talk1
        	anim_talk2
        	anim_talk3
        	number_anim_groups
        endauto
        """);

    [Theory]
    [InlineData(new ushort[] { 0, 1, 2 }, true)]
    [InlineData(new ushort[] { 0, 4 }, true)]
    [InlineData(new ushort[] { 0, 1 }, false)]
    [InlineData(new ushort[] { }, false)]
    public void APersonSpeaksOrDrawsASword(ushort[] groups, bool person)
    {
        Assert.Equal(person, RedguardActorPortraitPolicy.IsPerson(groups, Names));
    }

    [Fact]
    public void HeadRegionIsTheTopSeventhOverItsOwnWidth()
    {
        // A 7-unit figure: a wide body from 0 to 6 and a narrow head from 6 to 7, on a node moved +10 in X.
        var scene = Scene(Matrix4x4.CreateTranslation(10, 0, 0),
            new Vector3(-2, -1, 0), new Vector3(2, 1, 0), new Vector3(-2, 1, 5.9f),
            new Vector3(-0.5f, -0.4f, 6.2f), new Vector3(0.5f, 0.4f, 6.5f), new Vector3(0, 0, 7));
        Assert.True(RedguardActorPortraitPolicy.TryResolveHeadRegion(scene, out var region));
        Assert.Equal(new Vector3(9.5f, -0.4f, 6f), region.Minimum);
        Assert.Equal(new Vector3(10.5f, 0.4f, 7f), region.Maximum);
    }

    [Fact]
    public void AnAnimatedOrFlatSceneHasNoRegion()
    {
        var flat = Scene(Matrix4x4.Identity, new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(0, 1, 1));
        Assert.False(RedguardActorPortraitPolicy.TryResolveHeadRegion(flat, out _));
        var sparse = Scene(Matrix4x4.Identity, new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 7));
        Assert.False(RedguardActorPortraitPolicy.TryResolveHeadRegion(sparse, out _));
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void IslandPersonsAndOthersFollowTheirGroups()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var loaded = RedguardAnimationGroupNames.Load(root, out var reason);
        Assert.True(loaded is not null, reason);
        var names = Assert.IsType<RedguardAnimationGroupNames>(loaded);
        var map = RedguardRgmFile.Parse(File.ReadAllBytes(Path.Combine(root, "maps", "ISLAND.RGM")), "ISLAND.RGM");
        var actors = RedguardActors.Build(RedguardMapRecordSource.Build("ISLAND", map, null, null)).Actors
            .ToDictionary(actor => actor.EditorId, actor => actor.RedguardModel!);
        string[] persons = ["ISLAND_AVIK", "ISLAND_BRENNAN", "ISLAND_COYLE", "ISLAND_GUARD01", "ISLAND_THUGIS1"];
        Assert.All(persons, id => Assert.True(RedguardActorPortraitPolicy.IsPerson(actors[id].GroupIds, names), id));
        string[] others = ["ISLAND_BULL", "ISLAND_SEAGULL", "ISLAND_FLAG", "ISLAND_BOATMAN"];
        Assert.All(others, id => Assert.False(RedguardActorPortraitPolicy.IsPerson(actors[id].GroupIds, names), id));

        // Brennan's head region sits at the top of his rest mesh and is narrower than his whole figure.
        var scene = RedguardActorPreviewSource.Load(root, actors["ISLAND_BRENNAN"], TestContext.Current.CancellationToken);
        Assert.True(RedguardActorPortraitPolicy.TryResolveHeadRegion(scene, out var head));
        var complete = scene.Bounds!.Value;
        Assert.Equal(complete.Maximum.Z, head.Maximum.Z);
        Assert.True(head.Size.X < complete.Size.X && head.Size.Y < complete.Size.Y);
    }

    private static BethesdaViewerScene Scene(Matrix4x4 node, params Vector3[] points)
    {
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        var positions = new List<float>();
        foreach (var point in points)
        {
            var world = Vector3.Transform(point, node);
            minimum = Vector3.Min(minimum, world);
            maximum = Vector3.Max(maximum, world);
            positions.AddRange([point.X, point.Y, point.Z]);
        }

        var scene = new BethesdaViewerScene("figure", BethesdaViewerScenePurpose.ClassicMesh,
            new BethesdaViewerBounds(minimum, maximum));
        scene.Nodes.Add(new BethesdaViewerNode
        {
            Name = "figure",
            ParentIndex = BethesdaViewerScene.RootNodeIndex,
            LocalTransform = node,
            WorldTransform = node,
            Role = BethesdaViewerNodeRole.Attachment
        });
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "figure",
            NodeIndex = 1,
            Submesh = new RenderableSubmesh { Positions = [.. positions], Triangles = [0, 1, 2] }
        });
        return scene;
    }
}
