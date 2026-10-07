using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Literal Skyrim LE geometry prefixes independent of production field access or material projection.</summary>
internal static class NifSkyrimGeometryPropertyLinkFixtures
{
    /// <summary>The shader reference's body offset: 12-byte ObjectNET, 60-byte AVObject, 17-byte geometry prefix.</summary>
    public const int ShaderOffset = 89;

    /// <summary>The alpha reference immediately follows the shader reference.</summary>
    public const int AlphaOffset = 93;

    /// <summary>
    ///     A nif.xml subclass of BSShaderProperty that declares no fields of its own (nif.xml:14261-14264), so at BS 83
    ///     its body is the 12-byte ObjectNET prefix. It proves a shader target is accepted by inheritance; it is not a
    ///     claim about which shader classes retail Skyrim LE geometry links.
    /// </summary>
    public const string SubclassShaderType = "BSDistantTreeShaderProperty";

    /// <summary>The block index of <see cref="SubclassShaderType" /> in every built file.</summary>
    public const int SubclassShaderIndex = 6;

    /// <summary>The block index of the optional second geometry, which links blocks 4 and 5.</summary>
    public const int SecondGeometryIndex = 7;

    /// <summary>
    ///     Writes seven blocks: geometry, shader, alpha, node, second shader, second alpha and a shader subclass,
    ///     then an optional second geometry. Shader and alpha pairs share their types but retain distinct block
    ///     identities, so same-count reference mutations remain observable.
    /// </summary>
    public static byte[] Build(string type = "NiTriShape", int shader = 1, int alpha = 2, string? secondGeometry = null)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        builder.AddBlock(type, w => Geometry(w, type, shader, alpha));
        builder.AddBlock("BSShaderProperty", ObjectNet);
        builder.AddBlock("NiAlphaProperty", w => { ObjectNet(w); w.U16(0x12ED).U8(0x7B); });
        builder.AddBlock("NiNode", w => { ObjectNet(w); AvObject(w); w.U32(0).U32(0); });
        builder.AddBlock("BSShaderProperty", ObjectNet);
        builder.AddBlock("NiAlphaProperty", w => { ObjectNet(w); w.U16(0x0200).U8(0x61); });
        Assert.Equal(SubclassShaderIndex, builder.AddBlock(SubclassShaderType, ObjectNet));
        if (secondGeometry is { } second)
        {
            Assert.Equal(SecondGeometryIndex, builder.AddBlock(second, w => Geometry(w, second, 4, 5)));
        }

        return builder.Build();
    }

    /// <summary>Decodes the fixture with the real strict schema walk and returns block 0, the first geometry.</summary>
    public static (NifInfo Info, NifSchema Schema, NifDecodedBlock Geometry) Decode(byte[] bytes)
    {
        var (info, schema, blocks) = DecodeAll(bytes);
        return (info, schema, blocks[0]);
    }

    /// <summary>
    ///     Decodes every block with the real parser, header/footer layout check and strict schema walk, without going
    ///     through model-reader admission. Every block must decode completely.
    /// </summary>
    public static (NifInfo Info, NifSchema Schema, IReadOnlyList<NifDecodedBlock> Blocks) DecodeAll(byte[] bytes)
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var schema = NifSchema.LoadEmbedded();
        var decoder = new NifBlockDecoder(schema, info, bytes);
        var footer = decoder.ValidateLayout();
        Assert.Equal(0, Assert.Single(footer.Roots));
        Assert.Equal(info.Blocks[^1].DataOffset + info.Blocks[^1].Size + 8, bytes.Length);
        var blocks = new NifDecodedBlock[info.Blocks.Count];
        for (var index = 0; index < blocks.Length; index++)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            blocks[index] = decoder.Decode(index, NifDecodeMode.Strict);
            Assert.True(blocks[index].IsComplete);
        }

        return (info, schema, blocks);
    }

    /// <summary>A decoded-tree mutation preserves all unrelated source identity and decode facts.</summary>
    public static NifDecodedBlock WithFields(NifDecodedBlock block, IReadOnlyList<NifField> fields)
    {
        return new NifDecodedBlock(block.Index, block.Type, block.Offset, block.Size,
            new NifStructValue(block.Type, fields), block.Spans, block.ConsumedBytes, block.Mode,
            block.Failure, block.Problems);
    }

    private static void Geometry(NifTestBlockWriter w, string type, int shader, int alpha)
    {
        ObjectNet(w);
        AvObject(w);
        w.Ref(-1).Ref(-1); // Data and Skin Instance: this is a property-link fixture, not drawable geometry.
        w.U32(0).I32(-1).Bool(false); // MaterialData: zero names/extras, active -1, no update.
        Assert.Equal(ShaderOffset, w.Length);
        w.Ref(shader);
        Assert.Equal(AlphaOffset, w.Length);
        w.Ref(alpha);
        if (type == "BSLODTriShape")
        {
            w.U32(3).U32(5).U32(7); // LOD0, LOD1 and LOD2 Size.
        }
        else if (type == "BSSegmentedTriShape")
        {
            w.U32(0); // Num Segments, with no Segment entries.
        }
    }

    private static void ObjectNet(NifTestBlockWriter w)
    {
        w.StringIndex(-1).U32(0).Ref(-1);
    }

    private static void AvObject(NifTestBlockWriter w)
    {
        // Unlike the older helper, BS83 has no Num Properties or Properties words.
        w.U32(0x0E).F32(0).F32(0).F32(0);
        w.F32(1).F32(0).F32(0).F32(0).F32(1).F32(0).F32(0).F32(0).F32(1);
        w.F32(1).Ref(-1);
    }
}
