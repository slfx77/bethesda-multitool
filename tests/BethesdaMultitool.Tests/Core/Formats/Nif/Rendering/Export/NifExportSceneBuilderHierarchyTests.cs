using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;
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

    /// <summary>
    ///     An admitted UV ramp survives native scene assembly without baking time into geometry. Inactive,
    ///     clamped and UV-less controls stay static; the ordinary export traversal retains the same authored buffers.
    /// </summary>
    /// <param name="flags">The stored NiUVController active and cycle flags.</param>
    /// <param name="hasUvs">Whether the shape supplies a UV stream.</param>
    /// <param name="scrolls">Whether the existing constant-loop resolver admits this shape.</param>
    [Theory]
    [InlineData((ushort)8, true, true)]
    [InlineData((ushort)0, true, false)]
    [InlineData((ushort)12, true, false)]
    [InlineData((ushort)8, false, false)]
    public void Build_PreservesAdmittedUvScrollWithoutBakingGeometry(ushort flags, bool hasUvs, bool scrolls)
    {
        var data = UvScrollScene(flags, hasUvs);
        var originalBytes = data.ToArray();
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var expected = scrolls ? new Vector2(0f, -2f) : Vector2.Zero;
        var authoredPositions = NifK8MorrowindFixtures.Positions.SelectMany(static p => new[] { p.X, p.Y, p.Z });
        var authoredUvs = NifK8MorrowindFixtures.Uv0.SelectMany(static uv => new[] { uv.X, uv.Y });

        foreach (var collectBillboards in new[] { false, true })
        {
            var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, "UV ramp", collectBillboards));
            var part = Assert.Single(scene.MeshParts);
            Assert.Equal(1, part.Submesh.SourceBlockIndex);
            Assert.Equal(expected, part.Submesh.UvScrollVelocity);
            // This fixture has no render properties: TES3 still disables specular and keeps lit vertex colors.
            Assert.True(part.Submesh.EngineSpecularOff);
            Assert.True(part.Submesh.UseVertexColors);
            Assert.True(part.Submesh.UseVertexAlphaForOpacity);
            Assert.False(part.Submesh.IsEmissive);
            Assert.Equal(NifLegacyEmissiveSource.None, part.Submesh.LegacyEmissiveSource);
            Assert.Null(part.Submesh.Tes3ZBufferFlags);
            Assert.Equal(authoredPositions, part.Submesh.Positions);
            Assert.Equal(NifK8MorrowindFixtures.Triangle, part.Submesh.Triangles);
            if (hasUvs)
            {
                Assert.Equal(authoredUvs, part.Submesh.UVs);
            }
            else
            {
                Assert.Null(part.Submesh.UVs);
            }
            var nodeIndex = Assert.IsType<int>(part.NodeIndex);
            Assert.Equal(Matrix4x4.Identity, scene.Nodes[nodeIndex].LocalTransform);
            Assert.Equal(new Vector3(3, 4, 5), scene.Nodes[nodeIndex].WorldTransform.Translation);

            var viewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(scene, "UV ramp", BethesdaViewerScenePurpose.RawNif);
            Assert.Same(part.Submesh, Assert.Single(viewer.MeshParts).Submesh);
            Assert.Equal(expected, viewer.MeshParts[0].Submesh.UvScrollVelocity);
            var clone = RenderableSubmeshCloner.DeepClone(viewer.MeshParts[0].Submesh);
            Assert.Equal(expected, clone.UvScrollVelocity);
            Assert.NotSame(part.Submesh.Positions, clone.Positions);
            clone.UvScrollVelocity = new Vector2(7, 9);
            Assert.Equal(expected, part.Submesh.UvScrollVelocity);
        }
        Assert.Equal(originalBytes, data);
    }

    /// <summary>
    ///     The standalone native path and world extractor both retain MW-K8 depth, specular and vertex-color
    ///     semantics, with independent expected routes. Authored geometry, UVs and vertex-color bytes are unchanged.
    /// </summary>
    /// <param name="vertexMode">The stored vertex mode, or null to omit the property.</param>
    /// <param name="lightingMode">The stored lighting mode, or null to omit the property.</param>
    /// <param name="zFlags">The stored depth flags, or null to omit the property.</param>
    /// <param name="useColors">Whether vertex RGB and alpha participate in this fixture's draw.</param>
    /// <param name="unlit">Whether vertex colors supply the unlit surface.</param>
    [Theory]
    [InlineData(0u, 1u, (ushort)1, false, false)]
    [InlineData(1u, 0u, (ushort)0, true, true)]
    [InlineData(2u, 1u, (ushort)3, true, false)]
    [InlineData(2u, 1u, (ushort)2, true, false)]
    [InlineData(null, null, null, true, false)]
    public void Build_Tes3FixedFunctionStateMatchesWorldExtraction(
        uint? vertexMode, uint? lightingMode, ushort? zFlags, bool useColors, bool unlit)
    {
        var data = NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            VertexColor = vertexMode is { } mode && lightingMode is { } lighting ? ((ushort)0, mode, lighting) : null,
            ZBufferFlags = zFlags,
            SpecularFlags = 1
        });
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var world = Assert.Single(Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(data, nif)).Submeshes);
        var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, "TES3 fixed function"));
        var viewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(scene, "TES3 fixed function", BethesdaViewerScenePurpose.RawNif);
        var standalone = Assert.Single(viewer.MeshParts).Submesh;
        foreach (var submesh in new[] { world, standalone })
        {
            Assert.Equal(zFlags, submesh.Tes3ZBufferFlags);
            Assert.True(submesh.EngineSpecularOff);
            Assert.Equal((0.5f, 0.5f, 0.5f), submesh.SpecularColor);
            Assert.False(NifSpecularPolicy.IsEnabled(submesh));
            Assert.Equal(useColors, submesh.UseVertexColors);
            Assert.Equal(useColors, submesh.UseVertexAlphaForOpacity);
            Assert.Equal(unlit, submesh.IsEmissive);
            Assert.Equal(unlit ? NifLegacyEmissiveSource.VertexColors : NifLegacyEmissiveSource.None,
                submesh.LegacyEmissiveSource);
        }
        Assert.Equal(world.Positions, standalone.Positions);
        Assert.Equal(world.Triangles, standalone.Triangles);
        Assert.Equal(world.UVs, standalone.UVs);
        Assert.Equal(world.VertexColors, standalone.VertexColors);
    }

    /// <summary>A TES4 source/lighting pair that TES3 would suppress retains the standalone path's existing defaults.</summary>
    [Fact]
    public void Build_NonTes3KeepsExistingMaterialDefaults()
    {
        var card = new Tes4FlameCardTestData(0, 1, Vector3.Zero);
        var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(card.Data, card.Info, "TES4 control"));
        var submesh = Assert.Single(scene.MeshParts).Submesh;
        Assert.False(submesh.EngineSpecularOff);
        Assert.Null(submesh.Tes3ZBufferFlags);
        Assert.True(submesh.UseVertexColors);
        Assert.True(submesh.UseVertexAlphaForOpacity);
        Assert.False(submesh.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.None, submesh.LegacyEmissiveSource);
        Assert.Equal(Vector2.Zero, submesh.UvScrollVelocity);
    }

    /// <summary>Uses the existing TES3 block writer for a translated triangle and a linear V ramp of -2 units/second.</summary>
    /// <param name="flags">The controller flags used by the admission controls.</param>
    /// <param name="hasUvs">Whether the triangle has its authored UV set.</param>
    /// <returns>A complete NetImmerse 4.0.0.2 file; no external textures or original payloads are required.</returns>
    private static byte[] UvScrollScene(ushort flags, bool hasUvs)
    {
        var stream = new NifK8Stream();
        var root = stream.Reserve();
        var shape = stream.Reserve();
        var geometry = stream.Reserve();
        var controller = stream.Reserve();
        var keys = stream.Reserve();
        stream.Set(root, "NiNode", writer => NifK8MorrowindFixtures.Node(writer, "Root", [shape], [],
            translation: new Vector3(3, 4, 5)));
        stream.Set(shape, "NiTriShape", writer => NifK8MorrowindFixtures.TriShape(writer, "Shape", geometry, [],
            controller: controller));
        stream.Set(geometry, "NiTriShapeData", writer => NifK8MorrowindFixtures.TriShapeData(writer,
            NifK8MorrowindFixtures.Positions, null, null, hasUvs ? [NifK8MorrowindFixtures.Uv0] : [],
            NifK8MorrowindFixtures.Triangle));
        stream.Set(controller, "NiUVController", writer =>
        {
            writer.Write(-1); // next controller
            writer.Write(flags);
            writer.Write(1f); // frequency
            writer.Write(0f); // phase
            writer.Write(0f); // start
            writer.Write(1f); // stop
            writer.Write(shape);
            writer.Write((ushort)0); // texture set
            writer.Write(keys);
        });
        stream.Set(keys, "NiUVData", writer =>
        {
            writer.Write(0u); // U translation
            writer.Write(2u); // V translation keys
            writer.Write(1u); // linear interpolation
            writer.Write(0f);
            writer.Write(0f);
            writer.Write(1f);
            writer.Write(-2f);
            writer.Write(0u); // U scale
            writer.Write(0u); // V scale
        });
        return stream.Build(root);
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
