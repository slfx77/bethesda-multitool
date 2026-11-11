using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Inspection;

/// <summary>
///     The walker's material refs for Fallout 4 precombined shapes (FO4-PRECOMBINE 3.15 and 3.17, tests 25 and 26): a
///     Data Size 0 BS 130 shape that lists a BSPackedCombinedSharedGeomDataExtra takes its shader and alpha refs from
///     its header, through the one predicate the extractor asks too; every other shape keeps the property map it had
///     at HEAD. Each map is compared with a literal written in the test.
/// </summary>
public sealed class NifSceneGraphWalkerPrecombinedTests
{
    /// <summary>
    ///     Test 25. The one-shape precombined fixture written with alpha maps its shape (block 1) to its
    ///     BSLightingShaderProperty (block 3) and NiAlphaProperty (block 5); the predicate reads its header. Near miss:
    ///     <see cref="NifSceneGraphBlockReader.ParseBsTriShape" /> on that block returns null, today's empty map.
    /// </summary>
    [Fact]
    public void PackedCombinedShape_KeepsShaderAndAlphaRefs()
    {
        const int attributes = NifK6Fallout4Fixtures.VertexBit | NifK6Fallout4Fixtures.FullPrecisionBit;
        var positionDesc = NifK6Fallout4Fixtures.Descriptor(NifK6Fallout4Fixtures.VertexBit);
        var item = new NifK6PrecombinedObject(0xDDF19A67, 0, 3, 0, (1, 0, 0), (0, 3, 3),
            [new NifK6PrecombinedInstance(1f, NifK6Fallout4Fixtures.Identity, (10f, 20f, 30f), 1f, (0f, 0f, 0f, 1f))],
            positionDesc);
        var bytes = NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSTriShape", attributes, (0f, 0f, 0f), NifK6Fallout4Fixtures.Identity, 1f, 1, 3,
                null, [item])
        ], alpha: true);
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        Assert.Equal(1, shape);
        Assert.Equal(3, NifK6Fallout4Fixtures.PrecombinedShaderBlock(1));
        Assert.Equal(5, NifK6Fallout4Fixtures.PrecombinedAlphaBlock(1));

        Assert.Equal("1:3,5", PropertyMap(bytes, nif));

        Assert.True(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif, shape, out var header));
        Assert.Equal(3, header.ShaderRef);
        Assert.Equal(5, header.AlphaRef);
        Assert.Equal(-1, header.SkinRef);
        Assert.Equal(0u, header.DataSize);
        Assert.Equal(3, header.NumVertices);
        Assert.Equal(1, header.NumTriangles);
        Assert.Equal(NifK6Fallout4Fixtures.Descriptor(attributes), header.VertexDesc);

        // Near miss: today's read finds no buffers for the declared counts.
        Assert.Null(NifSceneGraphBlockReader.ParseBsTriShape(bytes, nif.Blocks[shape], nif.BsVersion,
            nif.BinaryVersion, false));

        // The predicate is per block: the extra, the shader and an index past the table are not precombined shapes.
        Assert.False(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif,
            NifK6Fallout4Fixtures.PrecombinedExtraBlock(1, 0), out _));
        Assert.False(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif, 3, out _));
        Assert.False(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif, nif.Blocks.Count, out _));
    }

    /// <summary>
    ///     Test 26 (PR-10, R4-5, C-04). Every other shape keeps HEAD's map, each written here as a literal:
    ///     <list type="bullet">
    ///         <item>the inline K6 scene: shape 1 maps to [2];</item>
    ///         <item>
    ///             the K5 skinned scene: shape 2 maps to [6], and the K5 empty-shape scene: shape 1 maps to [2] (both store
    ///             counts 0, so <see cref="NifSceneGraphBlockReader.ParseBsTriShape" /> already returns their refs);
    ///         </item>
    ///         <item>
    ///             the K6 empty-shape scene, a BS 130 shape declaring three vertices with Data Size 0 and NO packed extra
    ///             (the 335 retail blocks of D29): no entry. Near miss: revision 3's gate (BS 130 and Data Size 0) gives
    ///             it [2];
    ///         </item>
    ///         <item>the same at BS 100: no entry. Near miss: a gate on Data Size 0 alone gives it [2];</item>
    ///         <item>
    ///             the BS 100 shape listing a packed extra: no entry. Near miss: the predicate without its BS 130
    ///             condition gives it [2].
    ///         </item>
    ///     </list>
    /// </summary>
    [Fact]
    public void OtherShapes_KeepTheirMaps()
    {
        Assert.Equal("1:2", PropertyMap(NifK6Fallout4Fixtures.Scene()));
        Assert.Equal("2:6", PropertyMap(NifK5SkyrimSeFixtures.SkinnedScene()));
        Assert.Equal("1:2", PropertyMap(NifK5SkyrimSeFixtures.EmptyShapeScene()));
        Assert.Equal("", PropertyMap(NifK6Fallout4Fixtures.EmptyShapeScene()));
        Assert.Equal("", PropertyMap(NifK5SkyrimSeFixtures.DataSizeZeroWithCountsScene()));
        Assert.Equal("", PropertyMap(NifK5SkyrimSeFixtures.DataSizeZeroWithCountsScene(listPackedExtra: true)));

        // The near misses' inputs are real: each of the last three shapes declares counts with Data Size 0 and
        // carries its shader at block 2, so a looser gate would map it to [2].
        AssertDeclaredWithoutData(NifK6Fallout4Fixtures.EmptyShapeScene());
        AssertDeclaredWithoutData(NifK5SkyrimSeFixtures.DataSizeZeroWithCountsScene());
        var listed = NifK5SkyrimSeFixtures.DataSizeZeroWithCountsScene(listPackedExtra: true);
        AssertDeclaredWithoutData(listed);
        Assert.Equal("BSPackedCombinedSharedGeomDataExtra", Parse(listed).Blocks[4].TypeName);
    }

    private static void AssertDeclaredWithoutData(byte[] bytes)
    {
        var nif = Parse(bytes);
        var shape = nif.Blocks[1];
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(bytes, shape, nif.BsVersion, nif.BinaryVersion,
            false);
        Assert.NotNull(header);
        Assert.Equal(0u, header.Value.DataSize);
        Assert.Equal(3, header.Value.NumVertices);
        Assert.Equal(1, header.Value.NumTriangles);
        Assert.Equal(2, header.Value.ShaderRef);
        Assert.False(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif, 1, out _));
    }

    private static string PropertyMap(byte[] bytes)
    {
        return PropertyMap(bytes, Parse(bytes));
    }

    /// <summary>The walker's shape property map as "shape:ref,ref" entries in shape order, joined by ";".</summary>
    private static string PropertyMap(byte[] bytes, NifInfo nif)
    {
        var nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapePropertyMap = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(bytes, nif, nodeChildren, shapeDataMap, shapePropertyMap);
        return string.Join(";", shapePropertyMap
            .OrderBy(static entry => entry.Key)
            .Select(static entry => entry.Key.ToString(CultureInfo.InvariantCulture) + ":" +
                                    string.Join(",", entry.Value.Select(static r =>
                                        r.ToString(CultureInfo.InvariantCulture)))));
    }

    private static NifInfo Parse(byte[] bytes)
    {
        return Assert.IsType<NifInfo>(NifParser.Parse(bytes));
    }
}
