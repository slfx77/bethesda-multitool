using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>Exercises the source effect material and the scene walker's separate editor-marker rule.</summary>
internal static class SkyrimEffectBlendRetailFixture
{
    internal static void AssertEffect(byte[] bytes, uint bsVersion, int block, string sourceName,
        float opacity, bool blends)
    {
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Equal(bsVersion, nif.BsVersion);
        var source = nif.Blocks[block];
        Assert.Equal(sourceName, NifBlockParsers.ReadBlockName(bytes, source, nif));
        var model = Extract();
        if (sourceName == "EditorMarker")
        {
            Assert.DoesNotContain(model.Submeshes, part => part.SourceBlockIndex == block);

            // The stock trap suppresses this shape by name. Isolate the draw of its authored
            // untextured material by changing only the parsed name, leaving the NIF bytes intact.
            var nameIndex = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(source.DataOffset));
            nif.Strings[nameIndex] = "VisibleOpacityProbe";
            model = Extract();
        }

        var shape = Assert.Single(model.Submeshes, part => part.SourceBlockIndex == block);
        Assert.Equal("BSEffectShaderProperty", shape.ShaderMetadata?.PropertyType);
        Assert.Equal(opacity, shape.MaterialAlpha, 5);
        Assert.Equal(blends, shape.HasAlphaBlend);
        Assert.False(shape.HasAlphaTest);
        if (blends)
        {
            Assert.Equal((byte)6, shape.SrcBlendMode);
            Assert.Equal((byte)7, shape.DstBlendMode);
        }

        NifRenderableModel Extract() => Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            bytes, nif, skipSkinning: true, treatRootsAsIdentity: true));
    }
}
