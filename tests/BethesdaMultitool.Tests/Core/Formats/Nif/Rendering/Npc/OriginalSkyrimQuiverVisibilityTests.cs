using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original quiver count visibility over independent raw hierarchies and actual CPU extraction.</summary>
public sealed class OriginalSkyrimQuiverVisibilityTests
{
    /// <summary>Omitting overrides or supplying an empty map keeps ordinary hidden-shape extraction unchanged.</summary>
    [Fact]
    public void DefaultExtractionRetainsItsAuthoredVisibility()
    {
        var (data, info) = StandardFixture();
        var original = NifExportExtractor.Extract(data, info);
        var empty = NifExportExtractor.Extract(data, info, sourceShapeVisibilityOverrides: new Dictionary<int, bool>());
        Assert.Equal(new[] { 4, 5 }, Blocks(original));
        Assert.Equal(Blocks(original), Blocks(empty));
        Assert.Equal(original.Nodes, empty.Nodes);
        Assert.Equal(original.MeshParts[0].Submesh.Positions, empty.MeshParts[0].Submesh.Positions);
        Assert.Equal(original.MeshParts[0].ShapeWorldTransform, empty.MeshParts[0].ShapeWorldTransform);
    }

    /// <summary>Opt-in decisions resurrect hidden shapes before removal; absent entries and the later name filter retain their meanings.</summary>
    [Fact]
    public void ExtractionAppliesVisibilityBeforeRemovalAndNameFiltering()
    {
        var (data, info) = StandardFixture();
        var decisions = new Dictionary<int, bool> { [2] = true, [4] = false };
        var scene = NifExportExtractor.Extract(data, info, sourceShapeVisibilityOverrides: decisions);
        Assert.Equal(new[] { 2, 5 }, Blocks(scene));
        Assert.Equal(0, scene.Nodes[0].BlockIndex);
        var filtered = NifExportExtractor.Extract(data, info, filterShapeName: "Arrow:0",
            sourceShapeVisibilityOverrides: decisions);
        Assert.Equal(new[] { 2 }, Blocks(filtered));
        Assert.Equal(2, decisions.Count);
        Assert.True(decisions[2]);
    }

    /// <summary>Only the scoped Arrow:0 is unculled; count two restores Arrow1 and hides Arrow2 without touching the sibling.</summary>
    [Fact]
    public void ScopedCountRestoresHiddenArrowsAndPreservesSibling()
    {
        var (data, info) = StandardFixture();
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 2);
        Assert.True(visibility[2]);
        Assert.True(visibility[3]);
        Assert.False(visibility[4]);
        Assert.True(visibility[5]);
        Assert.False(visibility[6]);
        Assert.Equal(new[] { 2, 3, 5 }, Blocks(NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: visibility)));
    }

    /// <summary>The strict integer i&lt;count rule stops at Arrow19, keeps absent names absent and never matches alternate spellings.</summary>
    [Theory]
    [InlineData(0, false, false, false)]
    [InlineData(1, false, false, false)]
    [InlineData(2, true, false, false)]
    [InlineData(19, true, true, false)]
    [InlineData(20, true, true, true)]
    [InlineData(int.MaxValue, true, true, true)]
    public void CountUsesQualifiedTwentyLimitAndExactNames(int count, bool first, bool second, bool nineteenth)
    {
        var (data, info) = Fixture([
            new("ArrowQuiver", Children: [1, 2, 3, 4, 5, 6, 7]),
            new("Arrow:0", true), new("Arrow1", true), new("Arrow2"), new("Arrow19"),
            new("Arrow20"), new("Arrow01", true), new("Arrow0", true)
        ]);
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, count);
        Assert.Equal(7, visibility.Count);
        Assert.True(visibility[1]);
        Assert.Equal(first, visibility[2]);
        Assert.Equal(second, visibility[3]);
        Assert.Equal(nineteenth, visibility[4]);
        Assert.True(visibility[5]);
        Assert.False(visibility[6]);
        Assert.False(visibility[7]);
    }

    /// <summary>Lookup uses the first raw child-order depth-first match, including hidden branches, and only the first quiver.</summary>
    [Fact]
    public void LookupUsesRawChildOrderAndFirstScopedMatch()
    {
        var (data, info) = Fixture([
            new("Root", Children: [1, 2]), new("ArrowQuiver", Children: [5, -1, 3, 4]),
            new("ArrowQuiver", Children: [7]), new("Arrow1", true), new("Unrelated"),
            new("Branch", Children: [6]), new("Arrow1", true), new("Arrow1", true)
        ]);
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 2);
        Assert.True(visibility[6]);
        Assert.False(visibility[3]);
        Assert.False(visibility[7]);
        Assert.Equal(new[] { 4, 6 }, Blocks(NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: visibility)));
    }

    /// <summary>A named hidden node is found and unculled, but a separately hidden ancestor still suppresses its descendant.</summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void EffectiveVisibilityIncludesAllAncestors(bool rootHidden, bool quiverHidden, bool expected)
    {
        var (data, info) = Fixture([
            new("Root", rootHidden, [1]), new("ArrowQuiver", quiverHidden, [2]),
            new("Arrow1", true, [3]), new("ArrowMesh")
        ]);
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 2);
        Assert.Equal(expected, visibility[3]);
        Assert.Equal(expected ? new[] { 3 } : [], Blocks(NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: visibility)));
    }

    /// <summary>Earlier texture-swap culling can be overwritten on an exact count target, but survives an ancestor's uncull.</summary>
    [Fact]
    public void TextureSwapCullingPrecedesCountAndRemainsLocalToEachObject()
    {
        var (data, info) = Fixture([
            new("ArrowQuiver", Children: [1, 2, 4]), new("Arrow1"),
            new("Arrow2", true, [3]), new("ArrowMesh"), new("Body")
        ]);
        var earlierVisibility = new Dictionary<int, bool> { [1] = false, [3] = false, [4] = false };
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 3, earlierVisibility);
        Assert.True(visibility[1]);
        Assert.False(visibility[3]);
        Assert.False(visibility[4]);
        Assert.Equal(new[] { 1 }, Blocks(NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: visibility)));
        Assert.All(earlierVisibility.Values, value => Assert.False(value));
    }

    /// <summary>Absent ArrowQuiver never permits a model-wide matching Arrow:0 or Arrow1 mutation.</summary>
    [Fact]
    public void MissingQuiverKeepsSourceVisibility()
    {
        var (data, info) = Fixture([
            new("Root", Children: [1, 2, 3]), new("Arrow:0", true), new("Arrow1", true), new("Body")
        ]);
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 12);
        Assert.False(visibility[1]);
        Assert.False(visibility[2]);
        Assert.True(visibility[3]);
        Assert.Equal(new[] { 3 }, Blocks(NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: visibility)));
    }

    /// <summary>Reading multiple counts owns each result and never changes source bytes, metadata, transforms, material or geometry.</summary>
    [Fact]
    public void ResultsAreOwnedAndSourceGeometryIsPreserved()
    {
        var (data, info) = StandardFixture();
        var snapshot = (byte[])data.Clone();
        var names = info.Strings.ToArray();
        var hidden = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 1);
        var shown = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 2);
        Assert.False(hidden[3]);
        Assert.True(shown[3]);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<int, bool>)shown)[3] = false);
        var scene = NifExportExtractor.Extract(data, info, sourceShapeVisibilityOverrides: shown);
        var arrow = Assert.Single(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 3);
        Assert.Equal(new float[] { 0, 0, 0, 2, 0, 0, 0, 3, 0 }, arrow.Submesh.Positions);
        Assert.Equal(new ushort[] { 0, 1, 2 }, arrow.Submesh.Triangles);
        Assert.Equal(@"textures\quiver-test.dds", arrow.Submesh.DiffuseTexturePath);
        Assert.Equal(3, arrow.ShapeLocalTransform.M41);
        Assert.Equal(1, arrow.ParentNodeBlockIndex);
        Assert.Null(arrow.Skin);
        Assert.Equal(snapshot, data);
        Assert.Equal(names, info.Strings);
        Assert.Equal(new[] { 4, 5 }, Blocks(NifExportExtractor.Extract(data, info)));
    }

    /// <summary>Overrides cannot use a node, data block or nonexistent identity to bypass classification.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(999)]
    public void OverridesRequireShapeIdentities(int index)
    {
        var (data, info) = StandardFixture();
        var overrides = new Dictionary<int, bool> { [index] = true };
        Assert.Throws<InvalidDataException>(() => NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: overrides));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 12, overrides));
    }

    /// <summary>Negative inventory counts cannot enter the qualified count loop.</summary>
    [Fact]
    public void NegativeCountIsRejected()
    {
        var (data, info) = StandardFixture();
        Assert.Throws<ArgumentOutOfRangeException>(() => OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, -1));
    }

    /// <summary>Other revisions and malformed hierarchies fail closed instead of redirecting name lookup.</summary>
    [Theory]
    [InlineData("big-endian")]
    [InlineData("version")]
    [InlineData("user-version")]
    [InlineData("bs-version")]
    [InlineData("multiple-roots")]
    [InlineData("bad-child")]
    [InlineData("negative-child")]
    [InlineData("cycle")]
    [InlineData("repeated")]
    [InlineData("unknown")]
    [InlineData("orphan")]
    [InlineData("bad-name")]
    [InlineData("truncated-header")]
    public void RefusesUnqualifiedSource(string mutation)
    {
        int[] children = mutation switch
        {
            "bad-child" => [999], "negative-child" => [-2], "cycle" => [0],
            "repeated" => [1, 1], "orphan" => [], _ => [1]
        };
        var (data, info) = Fixture([
            new("ArrowQuiver", Children: children), new("Arrow1", Type: mutation == "unknown" ? "UnknownGeometry" : "NiTriShape")
        ], mutation == "multiple-roots");
        switch (mutation)
        {
            case "big-endian": info.IsBigEndian = true; break;
            case "version": info.BinaryVersion = 0x14000005; break;
            case "user-version": info.UserVersion = 11; break;
            case "bs-version": info.BsVersion = 100; break;
            case "bad-name": BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(info.Blocks[1].DataOffset), 999); break;
            case "truncated-header": info.Blocks[1].Size = 4; break;
        }
        var exception = Record.Exception(() => OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, 12));
        Assert.True(exception is InvalidDataException or NotSupportedException, exception?.ToString());
    }

    /// <summary>Produces source block identities in stable extraction order for visible geometry.</summary>
    /// <param name="scene">The production extraction result.</param>
    /// <returns>Original shape block indices.</returns>
    private static int[] Blocks(NifExportExtractor.ExtractedScene scene) =>
        scene.MeshParts.Select(part => part.Submesh.SourceBlockIndex).ToArray();

    /// <summary>Contains an initially hidden scoped base arrow and numbered arrow, plus a hidden identically named sibling.</summary>
    /// <returns>Owned original-profile bytes and matching metadata.</returns>
    private static (byte[] Data, NifInfo Info) StandardFixture() => Fixture([
        new("Root", Children: [1, 6]), new("ArrowQuiver", Children: [2, 3, 4, 5]),
        new("Arrow:0", true), new("Arrow1", true), new("Arrow2"), new("ArrowQuiver:0"), new("Arrow:0", true)
    ]);

    /// <summary>Authors actual BS83 rigid triangle geometry with independently specified child arrays and flag bits.</summary>
    /// <param name="objects">Scene objects in block order; child order is independently authored.</param>
    /// <param name="multipleRoots">Whether to write a deliberately unsupported second footer root.</param>
    /// <returns>Owned bytes and metadata parsed by the production parser.</returns>
    private static (byte[] Data, NifInfo Info) Fixture(ObjectSpec[] objects, bool multipleRoots = false)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var geometry = objects.Length;
        for (var index = 0; index < objects.Length; index++)
        {
            var item = objects[index];
            var name = builder.AddString(item.Name);
            var x = index;
            builder.AddBlock(item.Children is null ? item.Type : "NiNode", writer =>
            {
                NifTestBlockLayouts.ObjectNet(writer, name);
                writer.U32(item.Hidden ? 0x0Fu : 0x0Eu).F32s(x, 2, 3)
                    .F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
                if (item.Children is not null)
                {
                    NifTestBlockLayouts.NodeTail(writer, item.Children);
                }
                else
                {
                    writer.Ref(geometry).Ref(-1).U32(0).I32(-1).Bool(false).Ref(geometry + 1).Ref(-1);
                }
            });
        }
        builder.AddBlock("NiTriShapeData", writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0).U32(0x20).F32s(0, 0, 1, 1).Ref(geometry + 2);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1);
            writer.F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            @"textures\quiver-test.dds", "", "", "", "", "", "", "", ""));
        if (multipleRoots)
        {
            builder.WithFooterRootsOverride(0, 1);
        }
        var data = builder.Build();
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }

    /// <summary>Independent authoring inputs; null Children denotes geometry rather than a scene node.</summary>
    private sealed record ObjectSpec(string Name, bool Hidden = false, int[]? Children = null, string Type = "NiTriShape");
}
