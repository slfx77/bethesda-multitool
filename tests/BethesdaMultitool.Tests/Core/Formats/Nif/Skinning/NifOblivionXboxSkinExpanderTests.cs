using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using Xunit;
using S = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxPackedNif;
using Skinned = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxSkinnedNif;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Skinning;

/// <summary>
///     A skinned model of Oblivion's Xbox 360 disc in the PC game's form (<see cref="NifOblivionXboxSkinExpander" />),
///     against the same model laid out by hand in both forms.
/// </summary>
/// <remarks>
///     The whole file is compared, so a weight paired with the wrong one of the four index bytes, a local bone taken
///     for one of the skin's, a second partition's faces left at their own numbers, the marker weight kept, or the two
///     frame streams exchanged each fails.
/// </remarks>
public sealed class NifOblivionXboxSkinExpanderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedSkin_TakesThePcForm(bool colors)
    {
        var data = Skinned.BuildDisc(colors);
        var nif = Parse(data);
        Assert.Equal("BSPackedAdditionalGeometryData", nif.Blocks[Skinned.PackedBlock].TypeName);

        Assert.True(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal), refusal);

        Assert.Equal(Skinned.BuildPc(colors), data);
        Assert.Equal("NiBinaryExtraData", nif.Blocks[Skinned.PackedBlock].TypeName);
        Assert.Equal(data.Length - S.FooterBytes, nif.Blocks[^1].DataOffset + nif.Blocks[^1].Size);
    }

    /// <summary>The draw route reads the result: the seven vertices and both partitions' triangles.</summary>
    [Fact]
    public void PackedSkin_IsDrawn()
    {
        var data = Skinned.BuildDisc(colors: true);
        var nif = Parse(data);
        Assert.Null(NifGeometryExtractor.Extract(data, nif, bindPoseOnly: true));

        Assert.True(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal), refusal);

        var submesh = Assert.Single(NifGeometryExtractor.Extract(data, nif, bindPoseOnly: true)!.Submeshes);
        Assert.Equal(Skinned.Positions, submesh.Positions);
        Assert.Equal(Skinned.Triangles, submesh.Triangles);
        Assert.Equal(Skinned.Uvs, submesh.UVs);
    }

    /// <summary>Static models, models that only list the skin's type and PC models stay the same objects.</summary>
    [Fact]
    public void OtherModels_StayAsTheyAre()
    {
        foreach (var model in new[] { S.Build(), S.Build(listSkinInstance: true), Skinned.BuildPc() })
        {
            var data = model;
            var parsed = Parse(data);
            var nif = parsed;

            Assert.True(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal), refusal);

            Assert.Same(model, data);
            Assert.Same(parsed, nif);
        }
    }

    /// <summary>A form the disc does not have is refused with its reason, and the model is left alone.</summary>
    [Theory]
    [InlineData(3, 4, 0, "a partition gives its vertices 3 weights, not four")]
    [InlineData(4, 5, 0, "shape 3 has 7 packed vertices, and its partitions another number")]
    [InlineData(4, 4, 9, "packed vertex 0 hangs on a bone its partition does not name")]
    public void AnotherForm_IsRefusedWithItsReason(int weightsPerVertex, int partitionVertices, int firstBone,
        string reason)
    {
        var model = Skinned.BuildDisc(weightsPerVertex: (ushort)weightsPerVertex,
            partitionVertices: (ushort)partitionVertices);
        var parsed = Parse(model);

        // The rows end where Shader Index and Total Size begin; the first weight's bone is the last of the index bytes.
        var packed = parsed.Blocks[Skinned.PackedBlock];
        model[packed.DataOffset + packed.Size - 8 - 7 * S.Stride("L3") + 19] = (byte)firstBone;
        var data = model;
        var nif = parsed;

        Assert.False(NifOblivionXboxSkinExpander.TryExpand(ref data, ref nif, out var refusal));

        Assert.Equal($"The skin of this Oblivion Xbox 360 model cannot be read: {reason}.", refusal);
        Assert.Same(model, data);
        Assert.Same(parsed, nif);
    }

    private static NifInfo Parse(byte[] data)
    {
        var nif = NifParser.Parse(data);
        Assert.NotNull(nif);
        return nif;
    }
}
