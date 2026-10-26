using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

public sealed class NifExportSceneBuilderHierarchyTests
{
    /// <summary>Local source and KF transforms survive a zero-scale parent without an inverse or homogeneous rounding.</summary>
    /// <param name="overrideChild">Whether an explicitly selected KF pose supplies the child's effective local.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extract_PreservesEffectiveLocalsBelowSingularParent(bool overrideChild)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString("Root");
        var child = builder.AddString("Child");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.NodeWithTail(writer, 34, root, [1], _ => { },
            translation: (5, 6, 7), scale: 0));
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.NodeWithTail(writer, 34, child, [], _ => { },
            translation: (1, 2, 3), scale: .85f));
        var data = builder.Build();
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var rotation = new Quaternion(0, 0, .6f, .8f);
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? overrides = overrideChild
            ? new() { ["Child"] = new(rotation, true, 7, 8, 9, true, 2) }
            : null;
        var scene = NifExportExtractor.Extract(data, nif, overrides);
        var extracted = Assert.Single(scene.Nodes, node => node.LookupName == "Child");
        var expected = overrideChild
            ? Matrix4x4.CreateScale(2) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(7, 8, 9)
            : Matrix4x4.CreateScale(.85f) * Matrix4x4.CreateTranslation(1, 2, 3);
        Assert.Equal(expected, extracted.LocalTransform);
        Assert.Equal(1f, extracted.LocalTransform.M44);
        Assert.Equal(new Vector3(5, 6, 7), extracted.WorldTransform.Translation);
        Assert.Equal(0, extracted.WorldTransform.M11);
    }

    /// <summary>A rewritten billboard traversal frame still reconstructs relative to its retained graph parent.</summary>
    [Fact]
    public void EffectiveLocals_PreserveRewrittenBillboardFrame()
    {
        var data = NifModelBillboardTests.Fixture(0, [0, -1, 0, 1, 0, 0, 0, 0, 1], rootScale: 2,
            billboardScale: .5f);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var children = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, children, []);
        var worlds = new Dictionary<int, Matrix4x4>();
        var locals = new Dictionary<int, Matrix4x4>();
        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, children, worlds,
            billboardShapes: new Dictionary<int, NifBillboardMode>(), localTransforms: locals);
        Assert.Equal(Matrix4x4.Identity, worlds[1]);
        Assert.Equal(Matrix4x4.CreateScale(.5f), locals[1]);
        Assert.Equal(worlds[1], locals[1] * worlds[0]);
    }

    /// <summary>Shared child nodes retain the existing export parent's reconstruction when traversal used another parent.</summary>
    [Fact]
    public void Extract_RetainsLegacyLocalForAmbiguousParentage()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var names = new[] { "Root", "First", "Second", "Shared" }.Select(builder.AddString).ToArray();
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, names[0], [2, 1]));
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.NodeWithTail(writer, 34, names[1], [3], _ => { },
            translation: (10, 0, 0)));
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.NodeWithTail(writer, 34, names[2], [3], _ => { },
            translation: (20, 0, 0)));
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.NodeWithTail(writer, 34, names[3], [], _ => { },
            translation: (1, 0, 0)));
        var data = builder.Build();
        var scene = NifExportExtractor.Extract(data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
        var node = Assert.Single(scene.Nodes, value => value.LookupName == "Shared");
        Assert.Equal(2, node.ParentBlockIndex);
        Assert.Equal(new Vector3(11, 0, 0), node.WorldTransform.Translation);
        Assert.Equal(new Vector3(-9, 0, 0), node.LocalTransform.Translation);
    }

    [Fact]
    public void AddNodes_EmitsParentBeforeChild_WhenNifBlockOrderIsReversed()
    {
        var nodes = new[]
        {
            Node(4, 8, "Child"),
            Node(8, null, "Parent")
        };
        var scene = new GlbScene();

        var (_, byBlock) = NifExportSceneBuilder.AddNodes(scene, nodes);

        var parentIndex = byBlock[8];
        var childIndex = byBlock[4];
        Assert.True(parentIndex < childIndex);
        Assert.Equal(parentIndex, scene.Nodes[childIndex].ParentIndex);
    }

    [Fact]
    public void AddNodes_RootsOnlyFirstCycleNode_AndRetainsRemainingRelationship()
    {
        var nodes = new[]
        {
            Node(4, 8, "First"),
            Node(8, 4, "Second")
        };
        var scene = new GlbScene();

        var (_, byBlock) = NifExportSceneBuilder.AddNodes(scene, nodes);

        Assert.Equal(GlbScene.RootNodeIndex, scene.Nodes[byBlock[4]].ParentIndex);
        Assert.Equal(byBlock[4], scene.Nodes[byBlock[8]].ParentIndex);
    }

    [Fact]
    public void TryCreateSkinBinding_DoesNotRetargetMissingExactBoneByName()
    {
        var skin = new NifExportExtractor.ExtractedSkinBinding
        {
            BoneBlockIndices = [9],
            BoneNames = ["Bone"],
            InverseBindMatrices = [Matrix4x4.Identity],
            PerVertexInfluences = [[]]
        };

        var resolved = NifExportSceneBuilder.TryCreateSkinBinding(
            skin,
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Bone"] = 3 },
            new Dictionary<int, int> { [4] = 3 },
            out var binding);

        Assert.False(resolved);
        Assert.Null(binding);
    }

    [Fact]
    public void TryCreateSkinBinding_UsesExactBoneIdentityAheadOfDuplicateName()
    {
        var skin = new NifExportExtractor.ExtractedSkinBinding
        {
            BoneBlockIndices = [9],
            BoneNames = ["Bone"],
            InverseBindMatrices = [Matrix4x4.Identity],
            PerVertexInfluences = [[]]
        };

        var resolved = NifExportSceneBuilder.TryCreateSkinBinding(
            skin,
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Bone"] = 3 },
            new Dictionary<int, int> { [9] = 7 },
            out var binding);

        Assert.True(resolved);
        Assert.Equal([7], Assert.IsType<GlbSkinBinding>(binding).JointNodeIndices);
    }

    private static NifExportExtractor.ExtractedNode Node(
        int blockIndex,
        int? parentBlockIndex,
        string name)
    {
        return new NifExportExtractor.ExtractedNode(
            blockIndex,
            name,
            name,
            parentBlockIndex,
            Matrix4x4.Identity,
            Matrix4x4.Identity);
    }
}
