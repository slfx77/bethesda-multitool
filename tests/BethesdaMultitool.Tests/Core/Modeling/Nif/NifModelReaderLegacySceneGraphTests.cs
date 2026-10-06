using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 slice K1: <see cref="NifModelReader" /> reads a little-endian 20.0.0.4 (user 10 or 11, BS 11) scene graph
///     whose blocks are all among <see cref="NifModelProbe.LegacySceneGraphBlockTypes" /> for its nodes
///     (<see cref="NifModelLegacySceneGraphReader" />), over the synthetic <see cref="NifKf2004Fixtures.BuildSkeleton" />
///     written field by field from nif.xml at 20.0.0.4 (never through the reader's decoder): names stored inline, the TRS
///     rule, the hierarchy with its null child slot, the hidden layer set, every other block native with its reason, and
///     every block decoded strictly.
/// </summary>
/// <remarks>
///     Controls, each able to fail alone: a ninth block of a type outside the bound (an NiShadeProperty whose layout
///     walks) is declined by name at the read; a type nif.xml does not define, which the legacy measure walk cannot size,
///     is declined by name too, never reported as corrupt, while the decoder alone over the same bytes reports corrupt
///     input (the pre-decode bound is what makes it a decline); the 10.x per-block word planted before every block is
///     refused as invalid data (20.0.0.4 has no such word, so the measure walk desynchronizes), while the same file
///     without it reads; and the inline name differs from what the 20.2.0.7 string-index reading of the same bytes would
///     give (an index outside the legacy header's empty table).
/// </remarks>
public sealed class NifModelReaderLegacySceneGraphTests
{
    private const string MeshPath = "meshes/test/legacy.nif";

    /// <summary>
    ///     The document is the four nodes in pre-order (the placed NiTriStrips included, as a node with no mesh), the
    ///     root's children skip its null slot, 'Bip01' keeps its translation and quarter turn, the hidden 'Bip01 Pelvis'
    ///     is the one default-off layer set, and nothing else is typed: no mesh, material, image, skin, clip or camera.
    ///     Coverage: the three NiNode blocks Typed; BSXFlags native as other extra data; the NiTriStrips, its data and its
    ///     material native with <see cref="NifModelCoverage.LegacyNodesOnlyReason" />; the unreferenced
    ///     NiStringExtraData unreachable. The block rows carry the inline names (no string-table index), every block
    ///     decoded strictly and completely, and one nodes-only diagnostic counts the native blocks.
    /// </summary>
    [Theory]
    [InlineData(10u)]
    [InlineData(11u)]
    public void LegacySkeleton_TypesNodesGeometryAndMaterial_AndKeepsOtherBlocksNative(uint userVersion)
    {
        var result = Read(NifKf2004Fixtures.BuildSkeleton(userVersion), path: MeshPath);
        var document = result.Document;

        Assert.Equal(NifKf2004Fixtures.SkeletonNodeNames, document.Nodes.Select(static node => node.Name));
        Assert.Equal(new[] { 0 }, Assert.Single(document.Scenes).RootNodeIndices);
        Assert.Equal(new[] { 1, 3 }, document.Nodes[0].Children);
        Assert.Equal(new[] { 2 }, document.Nodes[1].Children);
        Assert.Equal(0, document.Nodes[3].MeshIndex);
        var primitive = Assert.Single(Assert.Single(document.Meshes).Primitives);
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, primitive.Indices);
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.Equal(0, primitive.MaterialIndex);
        var material = Assert.Single(document.Materials).Source!;
        Assert.Equal(new Vector4(1f, 1f, 1f, 1f), material.BaseColor);
        Assert.Equal(10f, material.Glossiness);
        Assert.Empty(document.Images);
        Assert.Empty(document.Skins);
        Assert.Empty(document.Animations);
        Assert.Empty(document.Cameras);

        var bip01 = document.Nodes[1];
        Assert.NotNull(bip01.LocalTrs);
        var mapped = Vector3.Transform(Vector3.UnitX, bip01.LocalTransform);
        Assert.Equal(1f, mapped.X, 1e-5f);
        Assert.Equal(3f, mapped.Y, 1e-5f);
        Assert.Equal(3f, mapped.Z, 1e-5f);

        var hidden = Assert.Single(document.LayerSets);
        Assert.Equal("hidden:3", hidden.Id);
        Assert.Equal(new[] { 2 }, hidden.Members);
        Assert.False(hidden.DefaultOn);
        Assert.Equal(NifModelLayerReader.HiddenSourceKind, hidden.SourceKind);

        var coverage = result.Coverage;
        Assert.Equal(NifKf2004Fixtures.SkeletonBlockTypes, coverage.Elements.Select(static e => e.Kind));
        Assert.Equal(0, coverage.DroppedCount);
        Assert.Equal(new[] { "block:0", "block:2", "block:3", "block:4", "block:5", "block:6" }, coverage.Classifications
            .Where(static c => c.Kind == ModelSourceCoverageKind.Typed).Select(static c => c.ElementIdentity));
        Assert.Equal(NifModelCoverage.ExtraDataReason, coverage.GetClassification("block:1").Reason);
        Assert.Equal(NifModelCoverage.UnreachableReason, coverage.GetClassification("block:7").Reason);

        var root = BlockPayload(document, 0);
        Assert.Equal(NifKf2004Fixtures.SceneGraphNodeName, (string)root["name"]!["text"]!);
        Assert.Null(root["name"]!["index"]);
        Assert.Equal(NifModelNodeFacts.InlineNameSource, (string)root["node"]!["nameSource"]!);
        Assert.Equal(NifModelNodeFacts.InlineNameSource, (string)root["node"]!["nameStorage"]!);
        Assert.Null(root["node"]!["nameIndex"]);
        Assert.Equal(3, (int)root["node"]!["childSlots"]!);
        Assert.Equal(new[] { 1 }, root["node"]!["nullChildOrdinals"]!.AsArray().Select(static n => (int)n!));
        for (var block = 0; block < NifKf2004Fixtures.SkeletonBlockTypes.Length; block++)
        {
            var decode = BlockPayload(document, block)["decode"]!;
            Assert.Equal(nameof(NifDecodeMode.Strict), (string)decode["mode"]!);
            Assert.True((bool)decode["complete"]!, $"block {block} did not decode completely");
        }

        Assert.DoesNotContain(document.Diagnostics,
            static d => d.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     Control: a ninth, unreferenced block whose type is outside the bound is declined by the read with the
    ///     later-cut(2) reason naming it, whether nif.xml lays it out (NiShadeProperty: the layout walks, so the decline
    ///     is the bound's) or does not define it at all (the legacy measure walk cannot size it, so without the bound on the
    ///     header's block table the decoder would report corrupt input, which the second assertion shows on the decoder
    ///     alone). The same file without the block reads (the theory above).
    /// </summary>
    [Theory]
    [InlineData(NifKf2004Fixtures.OutOfBoundType, false)]
    [InlineData(NifKf2004Fixtures.UnmeasuredType, true)]
    public void LegacySceneGraph_WithATypeOutsideTheBound_IsDeclinedByName(string blockType, bool layoutUnwalkable)
    {
        var bytes = NifKf2004Fixtures.BuildSkeleton(extraBlockType: blockType);

        var refusal = Assert.Throws<NotSupportedException>(() => Read(bytes, path: MeshPath));

        Assert.StartsWith(NifModelProbe.LaterCutTwoCategory, refusal.Message, StringComparison.Ordinal);
        Assert.Contains($"; {blockType} is not among them", refusal.Message, StringComparison.Ordinal);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        Assert.Equal(layoutUnwalkable, info.Blocks.Count != info.BlockCount);
        if (layoutUnwalkable)
        {
            Assert.Throws<InvalidDataException>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes));
        }
    }

    /// <summary>
    ///     Control: with the 10.x per-block word planted before every block the read fails as invalid data (20.0.0.4 has no
    ///     such word, so NifParser does not skip it and the measure walk desynchronizes), never as a decline and never as a
    ///     document; the same file without the word reads its four nodes.
    /// </summary>
    [Fact]
    public void LegacySkeleton_WithAPlantedPerBlockWord_IsInvalid()
    {
        var planted = NifKf2004Fixtures.BuildSkeleton(plantPerBlockWord: true);

        Assert.Throws<InvalidDataException>(() => Read(planted, path: MeshPath));
        Assert.Equal(4, Read(NifKf2004Fixtures.BuildSkeleton(), path: MeshPath).Document.Nodes.Count);
    }

    /// <summary>
    ///     The name is the inline string's bytes: block 0's Name field starts with its SizedString length, which the
    ///     20.2.0.7 string-index reading would take as an index into the header's string table, and the legacy header has
    ///     no table, so that reading names nothing. Control: the comparison of the two readings is not vacuous, the index
    ///     being the name's length and outside the empty table.
    /// </summary>
    [Fact]
    public void LegacyNodeName_IsTheInlineString_NotAStringTableIndex()
    {
        var bytes = NifKf2004Fixtures.BuildSkeleton();
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var block = info.Blocks[0];
        var asIndex = BitConverter.ToInt32(bytes, block.DataOffset);

        var document = Read(bytes, path: MeshPath).Document;

        Assert.Equal(NifKf2004Fixtures.SceneGraphNodeName, document.Nodes[0].Name);
        Assert.Equal(NifKf2004Fixtures.SceneGraphNodeName.Length, asIndex);
        Assert.Empty(info.Strings);
        Assert.True(asIndex >= info.Strings.Count, string.Create(CultureInfo.InvariantCulture,
            $"read as a 20.2.0.7 index, {asIndex} would name a string of the {info.Strings.Count}-entry table"));
    }
}
