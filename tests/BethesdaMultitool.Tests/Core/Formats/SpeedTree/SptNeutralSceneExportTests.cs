using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SpeedTree;

/// <summary>
///     Pins the SpeedTree neutral route and the vegetation behaviours it must decline rather than approximate.
/// </summary>
/// <remarks>
///     SpeedTree has no adapter of its own by design: the geometry builder already yields a renderable model and
///     the NIF export path already turns that into the scene the NIF adapter consumes. These cases pin that the
///     composition holds and that the behaviours a neutral scene cannot hold are refused with a reason.
/// </remarks>
public sealed class SptNeutralSceneExportTests
{
    private static NifTextureResolver Resolver() => new(static _ => null);

    /// <summary>A minimal scene carrying one submesh whose vegetation state the caller sets.</summary>
    private static GlbScene VegetationScene(Action<RenderableSubmesh> mutate)
    {
        var scene = new GlbScene();
        var node = scene.AddNode("Tree", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Tree");
        var submesh = new RenderableSubmesh
        {
            ShapeName = "Tree",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f],
            Triangles = [0, 1, 2],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f]
        };
        mutate(submesh);
        scene.MeshParts.Add(new GlbMeshPart { Name = "Tree", NodeIndex = node, Submesh = submesh });
        return scene;
    }

    private static string? Decline(GlbScene scene)
    {
        using var resolver = Resolver();
        Assert.False(NifNeutralSceneAdapter.TryAdapt(scene, resolver, "tree", out var document, out var reason,
            TestContext.Current.CancellationToken));
        Assert.Null(document);
        return reason;
    }

    [Fact]
    public void BillboardOrientation_Declines()
    {
        Assert.Equal("SpeedTree billboard orientation is a per-frame runtime behavior and retains the native writer.",
            Decline(VegetationScene(submesh => submesh.IsBillboard = true)));
    }

    [Fact]
    public void LeafBillboard_Declines()
    {
        Assert.Equal("SpeedTree billboard orientation is a per-frame runtime behavior and retains the native writer.",
            Decline(VegetationScene(submesh => submesh.IsLeafBillboard = true)));
    }

    [Fact]
    public void WindRigSpeeds_Decline()
    {
        Assert.Equal("SpeedTree wind-rig speeds drive an unbaked vertex animation and retain the native writer.",
            Decline(VegetationScene(submesh =>
            {
                submesh.IsSpeedTreeBranch = true;
                submesh.SpeedTreeWindSpeeds = new Vector2(2f, 3f);
            })));
    }

    [Fact]
    public void FarLodFallback_Declines()
    {
        var scene = new GlbScene();
        var node = scene.AddNode("Tree", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Tree");
        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = "Tree",
            NodeIndex = node,
            Submesh = new RenderableSubmesh
            {
                ShapeName = "Tree",
                Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f],
                Triangles = [0, 1, 2],
                Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
                UVs = [0f, 0f, 1f, 0f, 0f, 1f],
                IsFarLodFallback = true
            }
        });

        Assert.Equal("A far-LOD fallback shape retains the native writer.", Decline(scene));
    }

    [Fact]
    public void AStillBranchWithDefaultWind_IsCarriedRatherThanDeclined()
    {
        // The decline policy must be narrow. A branch that is not billboarded, carries the default wind
        // speeds and has no LOD set holds nothing a neutral scene cannot express, so refusing it would be
        // over-declining rather than caution.
        using var resolver = Resolver();
        var scene = VegetationScene(submesh => submesh.IsSpeedTreeBranch = true);

        Assert.True(NifNeutralSceneAdapter.TryAdapt(scene, resolver, "tree", out var document, out var reason,
            TestContext.Current.CancellationToken), reason);
        Assert.NotNull(document);
        Assert.Single(document.Meshes);
    }

    [Trait("Category", BucketBTestGuard.Category)]
    [Fact]
    public void RealExtractedTrees_RouteThroughTheNeutralPathOrDeclineWithAReason()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var trees = Path.Combine(SourceContract.RepoRoot, "TestOutput", "fnv_spt", "trees");
        Assert.SkipUnless(Directory.Exists(trees), "Extracted SpeedTree fixtures not present.");

        var files = Directory.GetFiles(trees, "*.spt").OrderBy(static path => path, StringComparer.Ordinal)
            .ToArray();
        Assert.SkipWhen(files.Length == 0, "No extracted SpeedTree fixtures.");

        using var resolver = Resolver();
        var carried = 0;
        var declined = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var path in files)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            SptModel model;
            try
            {
                model = SptFile.Parse(File.ReadAllBytes(path));
            }
            catch (Exception)
            {
                continue;
            }

            var built = SptNeutralSceneExport.TryBuild(model, seed: 1, resolver,
                Path.GetFileNameWithoutExtension(path), out var document, out var reason,
                TestContext.Current.CancellationToken);

            if (built)
            {
                Assert.NotNull(document);
                Assert.Null(reason);
                carried++;
            }
            else
            {
                Assert.Null(document);
                Assert.False(string.IsNullOrWhiteSpace(reason), $"{path}: declined without a reason.");
                reasons[reason!] = reasons.GetValueOrDefault(reason!) + 1;
                declined++;
            }
        }

        Assert.True(carried + declined > 0, "No extracted tree reached the neutral route.");

        // Every decline must be a reason this route knows about. Accepting any reason at all would let
        // the gate keep passing while the route quietly stopped carrying anything for a new cause.
        string[] known =
        [
            "Maps beyond diffuse retain the native material writer.",
            "SpeedTree billboard orientation is a per-frame runtime behavior and retains the native writer.",
            "SpeedTree wind-rig speeds drive an unbaked vertex animation and retain the native writer.",
            "SpeedTree level-of-detail selection is a draw-time choice and retains the native writer.",
            "A far-LOD fallback shape retains the native writer."
        ];
        foreach (var entry in reasons)
        {
            Assert.Contains(entry.Key, known);
        }

        // Recorded state, asserted so it cannot drift unnoticed: the retail trees all carry maps beyond
        // diffuse, so the material census refuses them before any vegetation rule is reached. The neutral
        // route therefore carries no real SpeedTree model today, and the binding constraint is multi-map
        // material support in the shared scene, not the vegetation semantics this route was written for.
        Assert.Equal(0, carried);
        Assert.Equal(files.Length, declined);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"trees {files.Length}, carried {carried}, declined {declined}");
        foreach (var entry in reasons)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"  {entry.Value}x {entry.Key}");
        }
    }
}
