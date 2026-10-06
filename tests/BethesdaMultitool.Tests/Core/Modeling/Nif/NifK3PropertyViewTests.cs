using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Old-field controls assert independently written values, including conflicting flags, wide enum sentinels,
///     exact inline path bytes and an intentionally modern TexDesc inside an old file. Counts alone cannot pass them.
/// </summary>
public sealed class NifK3PropertyViewTests
{
    /// <summary>The three measured legacy identities covered by the K3 header-layout prerequisite.</summary>
    public static TheoryData<uint, uint> LegacyKeys => new()
    {
        { 0x14000004u, 10u }, { 0x14000004u, 11u }, { 0x14000005u, 11u }
    };

    /// <summary>Explicit old fields and transform values survive without synthetic packed flags.</summary>
    [Theory]
    [MemberData(nameof(LegacyKeys))]
    public void TexturingKeepsSeparateFieldsAndExactTransform(uint version, uint userVersion)
    {
        var block = Decode("NiTexturingProperty", w => NifK3PropertyFixtures.Texturing(w), version, userVersion);
        var property = NifTexturingPropertyView.Read(block);
        Assert.Null(property.Flags);
        Assert.Equal(4L, property.ApplyMode);
        Assert.Equal("Property-\u00e9", NifModelPropertyFields.Name(block));
        var map = Assert.Single(property.Maps);
        Assert.Null(map.Flags);
        Assert.Equal("Base", map.Slot);
        Assert.Equal(0x1234L, map.UvSet);
        Assert.Equal(2L, map.ClampMode);
        Assert.Equal(5L, map.FilterMode);
        Assert.True(map.HasTransform);
        Assert.Equal(new Vector2(0.25f, -0.5f), map.Translation);
        Assert.Equal(new Vector2(2, 3), map.Scale);
        Assert.Equal(0.75f, map.Rotation);
        Assert.Equal(1u, map.TransformMethod);
        Assert.Equal(new Vector2(0.125f, 0.875f), map.Center);
        Assert.Null(property.ToJson()["flags"]);
        Assert.Null(property.ToJson()["multitexture"]);
        Assert.Null(property.ToJson()["decalCount"]);
    }

    /// <summary>Same-width fields must win over disagreeing packed bits in vertex-color and depth properties.</summary>
    [Theory]
    [MemberData(nameof(LegacyKeys))]
    public void VertexAndDepthUseExplicitEnumsInsteadOfPackedBits(uint version, uint userVersion)
    {
        var vertex = NifVertexColorPropertyView.Read(Decode("NiVertexColorProperty", w =>
        {
            w.Write((ushort)0x38); // modern source mode 3, lighting 1
            w.Write(1u); // old source mode Emissive
            w.Write(0u); // old lighting Emissive
        }, version, userVersion));
        Assert.Equal(0x38, vertex.Flags);
        Assert.Equal(1L, vertex.SourceVertexMode);
        Assert.Equal(0L, vertex.LightingMode);
        Assert.Equal(SceneVertexColorSource.Emissive, NifModelRenderStateMapping.VertexColorSource(vertex.SourceVertexMode));
        var depth = NifZBufferPropertyView.Read(Decode("NiZBufferProperty", w =>
        {
            w.Write((ushort)0x1F); // modern function NEVER
            w.Write(4u); // old function GREATER
        }, version, userVersion));
        Assert.True(depth.Test);
        Assert.True(depth.Write);
        Assert.Equal(4L, depth.TestFunction);
        Assert.Equal(SceneCompareFunction.Greater, NifModelRenderStateMapping.TestFunction(depth.TestFunction));
    }

    /// <summary>Stencil enums, raw reference and mask retain their independent old locations and meanings.</summary>
    [Theory]
    [MemberData(nameof(LegacyKeys))]
    public void StencilReadsItsOldByteAndSevenUInts(uint version, uint userVersion)
    {
        var view = NifStencilPropertyView.Read(Decode("NiStencilProperty",
            w => NifK3PropertyFixtures.Stencil(w), version, userVersion));
        Assert.Null(view.Flags);
        Assert.True(view.Enabled);
        Assert.Equal(0x12345678u, view.Reference);
        Assert.Equal(0xABCDEF01u, view.Mask);
        Assert.Equal(3L, view.FailAction);
        Assert.Equal(4L, view.DepthFailAction);
        Assert.Equal(2L, view.PassAction);
        Assert.Equal(2L, view.DrawMode);
        Assert.Equal(5L, view.TestFunction);
        Assert.Equal(SceneCompareFunction.NotEqual, NifModelRenderStateMapping.StencilFunction(view.TestFunction));
    }

    /// <summary>Inline paths retain high bytes and do not acquire a fictitious header-string index.</summary>
    [Theory]
    [MemberData(nameof(LegacyKeys))]
    public void SourceTextureKeepsInlineLatinOnePath(uint version, uint userVersion)
    {
        var view = NifSourceTextureView.Read(Decode("NiSourceTexture", NifK3PropertyFixtures.SourceTexture,
            version, userVersion));
        Assert.True(view.IsExternal);
        Assert.Null(view.FileName);
        Assert.NotNull(view.InlineFileName);
        Assert.Equal("textures/caf\u00e9.dds", view.FileNameText);
        Assert.Equal(Encoding.Latin1.GetBytes("textures/caf\u00e9.dds"), view.FileNameBytes.ToArray());
        Assert.Null(view.ToJson()["fileNameIndex"]);
        Assert.Equal("inline SizedString", view.ToJson()["fileNameSource"]!.GetValue<string>());
    }

    /// <summary>Invalid high bits remain invalid rather than narrowing into valid small enum values or UV set 255.</summary>
    [Fact]
    public void WideValuesArePreservedAndCannotMasqueradeAsValidEnums()
    {
        var view = NifTexturingPropertyView.Read(Decode("NiTexturingProperty", w =>
            NifK3PropertyFixtures.Texturing(w, uvSet: uint.MaxValue, clamp: uint.MaxValue,
                filter: uint.MaxValue, apply: uint.MaxValue)));
        var map = Assert.Single(view.Maps);
        Assert.Equal(4294967295L, view.ApplyMode);
        Assert.Equal(4294967295L, map.UvSet);
        Assert.Equal(4294967295L, map.ClampMode);
        Assert.Equal(4294967295L, map.FilterMode);
        Assert.Null(NifModelRenderStateMapping.Clamp(map.ClampMode));
        Assert.Null(NifModelRenderStateMapping.Filter(map.FilterMode));
        var stencil = NifStencilPropertyView.Read(Decode("NiStencilProperty", w =>
            NifK3PropertyFixtures.Stencil(w, uint.MaxValue, uint.MaxValue)));
        Assert.Equal(4294967295L, stencil.TestFunction);
        Assert.Equal(4294967295L, stencil.FailAction);
        Assert.Null(NifModelRenderStateMapping.StencilFunction(stencil.TestFunction));
        Assert.Null(NifModelRenderStateMapping.StencilAction(stencil.FailAction));
    }

    /// <summary>The old-field support must preserve the modern bitfield layouts with no separate fields.</summary>
    [Fact]
    public void ModernPropertiesStillReadTheirPackedBits()
    {
        var builder = new NifTestFileBuilder(false, 34);
        builder.AddBlock("NiVertexColorProperty", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, -1);
            w.U16(0x28); // source mode 2, lighting mode 1
        });
        builder.AddBlock("NiZBufferProperty", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, -1);
            w.U16(0x07); // test/write enabled, LESS
        });
        builder.AddBlock("NiStencilProperty", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, -1);
            w.U16(0x1981).U32(0x12345678).U32(0xABCDEF01); // function 1, draw 2, pass 3, enabled
        });
        var bytes = builder.Build();
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        decoder.ValidateLayout();
        var vertex = NifVertexColorPropertyView.Read(decoder.Decode(0, NifDecodeMode.Strict));
        Assert.Null(vertex.LegacyVertexMode);
        Assert.Null(vertex.LegacyLightingMode);
        Assert.Equal(2L, vertex.SourceVertexMode);
        Assert.Equal(1L, vertex.LightingMode);
        var depth = NifZBufferPropertyView.Read(decoder.Decode(1, NifDecodeMode.Strict));
        Assert.Null(depth.LegacyFunction);
        Assert.Equal(1L, depth.TestFunction);
        var stencil = NifStencilPropertyView.Read(decoder.Decode(2, NifDecodeMode.Strict));
        Assert.Equal((ushort)0x1981, stencil.Flags);
        Assert.Equal(1L, stencil.TestFunction);
        Assert.Equal(2L, stencil.DrawMode);
        Assert.Equal(3L, stencil.PassAction);
        Assert.True(stencil.Enabled);
    }

    /// <summary>The shorter modern TexDesc cannot tile or decode as an old separate-field map.</summary>
    [Theory]
    [MemberData(nameof(LegacyKeys))]
    public void ModernTexDescPlantedInLegacyBytesIsRejected(uint version, uint userVersion)
    {
        var failure = Record.Exception(() => Decode("NiTexturingProperty",
            w => NifK3PropertyFixtures.Texturing(w, modernMap: true), version, userVersion));
        Assert.NotNull(failure);
        Assert.True(failure is InvalidDataException or NifDecodeException, failure.ToString());
    }

    private static NifDecodedBlock Decode(string type, Action<BinaryWriter> body, uint version = 0x14000004,
        uint userVersion = 11)
    {
        var bytes = NifK3PropertyFixtures.Build(type, body, version, userVersion);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        var footer = decoder.ValidateLayout();
        Assert.Equal(new[] { 0 }, footer.Roots.ToArray());
        var block = decoder.Decode(0, NifDecodeMode.Strict);
        Assert.True(block.IsComplete);
        return block;
    }
}
