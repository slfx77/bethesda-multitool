using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Guards Morrowind lava rendering (<c>i\in_lava_1024.nif</c>, "lava renders untextured"): its
///     renderable shapes sit under <c>NiBSAnimationNode</c> roots (a Bethesda NiNode subclass) with
///     UV-scroll animation (NiUVController) and carry ordinary NiTexturingProperty → NiSourceTexture
///     chains (Tx_lava_molten/crust.tga) — all of which must classify + resolve like any NiNode
///     scene. Reads the real Morrowind.bsa; skips when absent (CI).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public class Tes3LavaNifProbe
{
    private const string MeshPath = @"meshes\i\in_lava_1024.nif";
    private static readonly string? Bsa = RealAssetPaths.SteamGameFile("Morrowind", @"Data Files\Morrowind.bsa");

    [Fact]
    public void LavaShapes_ClassifyAndResolveTextures()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(File.Exists(Bsa), "Morrowind.bsa not present (dev-machine-only asset).");

        using var extractor = new BsaExtractor(Bsa);
        var archive = BsaParser.Parse(Bsa);
        var file = archive.AllFiles.First(f => string.Equals(f.FullPath, MeshPath, StringComparison.OrdinalIgnoreCase));
        var data = extractor.ExtractFile(file);

        var nif = NifParser.Parse(data);
        Assert.NotNull(nif);

        // The scene roots are NiBSAnimationNode — they must be walked as nodes or their shapes
        // never inherit transforms / get reached by node-driven consumers.
        Assert.Contains(nif.Blocks, b => b.TypeName == "NiBSAnimationNode");

        var nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapePropertyMap = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap, shapePropertyMap);

        // Every NiBSAnimationNode must have been classified as a NODE (children parsed).
        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            if (nif.Blocks[i].TypeName == "NiBSAnimationNode")
            {
                Assert.True(nodeChildren.ContainsKey(i),
                    $"NiBSAnimationNode block {i} was not classified as a scene node");
            }
        }

        // The renderable shapes (Tri Magma / Tri Magma01 / Tri In_Lava_1024) must classify with
        // resolvable diffuse textures. MW-K8 (owner call 7.1): an ordinary AvoidNode is traversed,
        // but its geometry still inherits a RootCollisionNode ancestor's exclusion. In this retail
        // fixture the collision root owns both the AvoidNode subtree and a direct hull shape.
        var texturedShapes = shapeDataMap.Keys
            .Where(i => shapePropertyMap.TryGetValue(i, out var p)
                        && NifTexturingPropertyReader.ResolveBaseTexturePath(data, nif, p) is { } tex
                        && tex.Contains("lava", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(texturedShapes.Count >= 3,
            $"expected >=3 lava-textured shapes, got {texturedShapes.Count} " +
            $"(shapeDataMap={shapeDataMap.Count}, withProps={shapePropertyMap.Count})");

        // Byte-confirmed retail ancestry: collision 25 -> AvoidNode 26 -> shape 27 (data 28),
        // and collision 25 -> shape 29 (data 30). Standalone AvoidNode visibility is covered by
        // NifGeometryExtractorTes3Tests.AvoidNodeShapeDrawsAndTheCollisionHullDoesNot.
        Assert.Equal("RootCollisionNode", nif.Blocks[25].TypeName);
        Assert.Equal("AvoidNode", nif.Blocks[26].TypeName);
        Assert.Equal(new[] { 26, 29 }, NifBlockParsers.ParseNodeChildren(data, nif.Blocks[25], nif.BsVersion,
            nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings));
        Assert.Equal(new[] { 27 }, nodeChildren[26]);
        var avoidShapes = ShapesUnder(data, nif, "AvoidNode");
        Assert.Equal(new[] { 27 }, avoidShapes.Order().ToArray());
        var collisionShapes = ShapesUnder(data, nif, "RootCollisionNode");
        Assert.Equal(new[] { 27, 29 }, collisionShapes.Order().ToArray());
        Assert.All(collisionShapes,
            shape => Assert.False(shapeDataMap.ContainsKey(shape), $"collision shape {shape}"));
    }

    /// <summary>The NiTriShape blocks at or below every block of the given node type.</summary>
    private static List<int> ShapesUnder(byte[] data, NifInfo nif, string nodeType)
    {
        var shapes = new List<int>();
        var pending = new Stack<int>(Enumerable.Range(0, nif.Blocks.Count)
            .Where(index => nif.Blocks[index].TypeName == nodeType));
        var seen = new HashSet<int>();
        while (pending.Count > 0)
        {
            var index = pending.Pop();
            if (!seen.Add(index))
            {
                continue;
            }

            if (nif.Blocks[index].TypeName == "NiTriShape")
            {
                shapes.Add(index);
                continue;
            }

            foreach (var child in NifBlockParsers.ParseNodeChildren(data, nif.Blocks[index], nif.BsVersion,
                         nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings) ?? [])
            {
                if (child >= 0 && child < nif.Blocks.Count)
                {
                    pending.Push(child);
                }
            }
        }

        return shapes;
    }
}