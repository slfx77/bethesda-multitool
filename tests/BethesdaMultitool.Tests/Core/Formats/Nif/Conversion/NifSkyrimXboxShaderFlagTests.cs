using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     Skyrim stores Shader Flags 1 and 2 as one 64-bit value, so an Xbox 360 model holds the second word first, and
///     marks its packed tangents there. A model laid out by hand for both must leave the converter as the PC one.
/// </summary>
public sealed class NifSkyrimXboxShaderFlagTests
{
    private const uint Flags1 = 0x82400303;
    private const uint Flags2 = 0x00208021;
    private const uint PackedTangent = 0x100;

    [Theory]
    [InlineData("BSLightingShaderProperty")]
    [InlineData("BSEffectShaderProperty")]
    [InlineData("BSWaterShaderProperty")]
    [InlineData("BSSkyShaderProperty")]
    public void Convert_PutsTheTwoFlagWordsInThePcOrder(string type)
    {
        var result = NifConverter.Convert(Model(type, true));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(Block(Model(type, false)), Block(Assert.IsType<byte[]>(result.OutputData)));
    }

    private static byte[] Block(byte[] model)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(model));
        Assert.False(info.IsBigEndian);
        var block = info.Blocks[1];
        return model.AsSpan(block.DataOffset, block.Size).ToArray();
    }

    private static byte[] Model(string type, bool xbox)
    {
        var file = new NifTestFileBuilder(xbox, 83, 12);
        file.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1).U32(0).U32(0);
        });
        file.AddBlock(type, writer =>
        {
            if (type == "BSLightingShaderProperty")
            {
                writer.U32(0);
            }

            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(xbox ? Flags2 | PackedTangent : Flags1).U32(xbox ? Flags1 : Flags2).F32s(0, 0, 1, 1);
            _ = type switch
            {
                "BSLightingShaderProperty" => writer.Ref(-1).F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1)
                    .F32s(1, 1, 1, 1).F32s(0, 0),
                "BSEffectShaderProperty" => writer.SizedString("a.dds").U32(0x0000FF03).F32s(1, 1, 1, 1)
                    .F32s(1, 1, 1, 1).F32s(1, 100).SizedString(""),
                "BSWaterShaderProperty" => writer.U32(0xC4),
                _ => writer.SizedString("b.dds").U32(3)
            };
        });
        return file.Build();
    }
}
