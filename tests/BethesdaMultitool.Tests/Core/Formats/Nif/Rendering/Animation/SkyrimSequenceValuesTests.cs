using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>One lit triangle whose glow, glow color and alpha test are driven by the sequences "Rest" and "Strike".</summary>
public sealed class SkyrimSequenceValuesTests
{
    [Fact]
    public void A_sequence_that_goes_round_gives_its_first_values()
    {
        var part = Draw("Rest", 0, out var applied, out _);

        Assert.True(applied);
        Assert.Equal(new Vector3(2f, 4f, 8f), part.ShaderMetadata!.SkyrimGlow!.Value.Color);
        Assert.Equal(70, part.AlphaTestThreshold);
    }

    [Fact]
    public void A_sequence_that_ends_gives_its_last_values()
    {
        var part = Draw("Rest", 2, out _, out _);

        Assert.Equal(new Vector3(1.5f, 3f, 6f), part.ShaderMetadata!.SkyrimGlow!.Value.Color);
        Assert.Equal(90, part.AlphaTestThreshold);
    }

    [Fact]
    public void The_sequence_is_marked_as_the_one_that_plays()
    {
        Draw("Rest", 0, out _, out var nif);

        Assert.Equal("NiControllerSequence", nif.Blocks[nif.PlayedSequence!.Value].TypeName);
    }

    [Fact]
    public void Without_the_sequence_the_stored_values_stay()
    {
        var part = Draw("Sleep", 0, out var applied, out var nif);

        Assert.False(applied);
        Assert.Null(nif.PlayedSequence);
        Assert.Equal(new Vector3(3f), part.ShaderMetadata!.SkyrimGlow!.Value.Color);
        Assert.Equal(128, part.AlphaTestThreshold);
    }

    private static RenderableSubmesh Draw(string sequence, uint cycle, out bool applied, out NifInfo nif)
    {
        var data = Model(cycle);
        nif = NifParser.Parse(data)!;
        applied = SkyrimSequenceValues.Apply(data, nif, sequence);
        return Assert.Single(NifGeometryExtractor.Extract(data, nif)!.Submeshes);
    }

    private static readonly string[] Names = ["Root", "Shape", "Rest"];

    private static byte[] Model(uint cycle)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var names = Names.Select(builder.AddString).ToArray();
        builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, names[0]);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, [1]);
        });
        builder.AddBlock("NiTriShape", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, names[1]);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.Ref(2).Ref(-1).U32(0).I32(-1).Bool(false).Ref(3).Ref(5);
        });
        builder.AddBlock("NiTriShapeData", static writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("BSLightingShaderProperty", static writer =>
        {
            writer.U32(2);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0x400000).U32(0x21).F32s(0, 0, 1, 1).Ref(4);
            writer.F32s(1, 1, 1, 3).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", static writer => NifTestBlockLayouts.TextureSet(writer,
            "textures\\body.dds", "", "textures\\body_g.dds", "", "", "", "", "", ""));
        builder.AddBlock("NiAlphaProperty", static writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U16(0x12EC).U8(128);
        });
        Controller(builder, "BSLightingShaderPropertyFloatController", 3, 11);
        Controller(builder, "BSLightingShaderPropertyColorController", 3, 1);
        Controller(builder, "BSNiAlphaPropertyTestRefController", 5, null);
        builder.AddBlock("NiFloatInterpolator", static writer => writer.F32(float.MinValue).Ref(10));
        builder.AddBlock("NiFloatData", static writer => writer.U32(2).U32(1).F32s(0, 8, 1, 6));
        builder.AddBlock("NiPoint3Interpolator", static writer => writer.F32s(0.25f, 0.5f, 1f).Ref(-1));
        builder.AddBlock("NiFloatInterpolator", static writer => writer.F32(float.MinValue).Ref(13));
        builder.AddBlock("NiFloatData", static writer => writer.U32(2).U32(1).F32s(0, 70, 1, 90));
        builder.AddBlock("NiControllerSequence", writer =>
        {
            writer.StringIndex(names[2]).U32(3).U32(1);
            foreach (var (interpolator, controller) in new[] { (9, 6), (11, 7), (12, 8) })
            {
                writer.Ref(interpolator).Ref(controller).U8(0).StringIndex(names[1]).I32(-1).I32(-1).I32(-1).I32(-1);
            }

            writer.F32(1).Ref(-1).U32(cycle).F32s(1, 0, 1).Ref(-1).I32(-1).U16(0);
        });
        return builder.Build();
    }

    private static void Controller(NifTestFileBuilder builder, string type, int target, uint? driven) => builder.AddBlock(type, writer =>
    {
        writer.Ref(-1).U16(0x6C).F32s(1, 0, 0, 1).Ref(target).Ref(-1);
        if (driven is { } value)
        {
            writer.U32(value);
        }
    });
}
