using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Preserves declared NIF anisotropy intent and raw cap provenance without inferring a renderer policy.</summary>
public sealed class NifSamplerAnisotropyTests
{
    /// <summary>The real pre-20.5 reader path retains filter 6 with no fabricated authored maximum.</summary>
    [Fact]
    public void OlderFilterSixRetainsUnknownMaximumAndUnqualifiedRendering()
    {
        var bytes = Shape(34, [3], builder =>
        {
            builder.AddBlock("NiTexturingProperty", writer => NifTestBlockLayouts.TexturingProperty(writer, 2,
                map => NifTestBlockLayouts.TexDesc(map, 4, filter: 6)));
            builder.AddBlock("NiSourceTexture", writer =>
                NifTestBlockLayouts.SourceTexture(writer, builder.AddString(@"textures\test\surface.dds")));
        });
        var document = Read(bytes).Document;
        var sampler = Assert.Single(document.Samplers);
        Assert.Equal(SceneTextureFilter.LinearMipmapLinear, sampler.MinFilter);
        Assert.Equal(SceneTextureFilter.Linear, sampler.MagFilter);
        Assert.Null(Assert.IsType<SceneTextureAnisotropy>(sampler.Anisotropy).Maximum);
        Assert.True(sampler.UsesMipmaps);
        var nativeText = string.Join("\n", document.NativeStates.Select(state => state.PayloadJson));
        Assert.Contains("no authored numerical maximum", nativeText, StringComparison.Ordinal);
        Assert.Contains("anisotropic rendering is not yet qualified", nativeText, StringComparison.Ordinal);
    }

    /// <summary>The decoded optional 20.5.0.4+ word keeps absent/zero/positive provenance and never clamps to 16.</summary>
    /// <param name="word">The raw authored ushort, absent before the field's schema version.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(32)]
    [InlineData(65535)]
    public void OptionalWordRetainsRawValueAndPositiveCap(int? word)
    {
        var map = Map(6, word);
        Assert.Equal(word, map.MaxAnisotropy is { } raw ? (int?)raw : null);
        var intent = Assert.IsType<SceneTextureAnisotropy>(NifModelRenderStateMapping.Anisotropy(map));
        Assert.Equal(word is > 0 ? word : null, intent.Maximum);
        var json = JsonNode.Parse(map.ToJson().ToJsonString())!;
        Assert.Equal(word, json["maxAnisotropy"]?.GetValue<int>());
        Assert.Equal(6L, json["filterMode"]!.GetValue<long>());
    }

    /// <summary>A raw maximum word does not turn a bilinear filter into an anisotropy declaration.</summary>
    [Fact]
    public void OtherFilterRetainsWordWithoutInventingIntent()
    {
        var map = Map(1, 8);
        Assert.Null(NifModelRenderStateMapping.Anisotropy(map));
        Assert.Equal(8, JsonNode.Parse(map.ToJson().ToJsonString())!["maxAnisotropy"]!.GetValue<int>());
    }

    /// <summary>Authors the schema-decoded field domain, including the optional raw ushort whose semantics are in question.</summary>
    private static NifTextureMapView Map(int filter, int? word)
    {
        var fields = new List<NifField>
        {
            new("Source", 0, 0, new NifRefValue("Ref", 4, "NiSourceTexture")),
            new("Flags", 0, 1, new NifIntegerValue("TexturingMapFlags", "ushort", 2, false,
                (ulong)(filter << 8 | 3 << 12))),
            new("Has Texture Transform", 0, 3, new NifIntegerValue("bool", "byte", 1, false, 0))
        };
        if (word is { } value)
            fields.Insert(2, new NifField("Max Anisotropy", 0, 2,
                new NifIntegerValue("ushort", "ushort", 2, false, (ulong)value)));
        var decoded = new NifStructValue("TexDesc", fields);
        var block = new NifDecodedBlock(3, "NiTexturingProperty", 0, 0, decoded, [], 0,
            NifDecodeMode.Strict, null, []);
        return NifTextureMapView.Read(block, "Base", decoded);
    }
}
