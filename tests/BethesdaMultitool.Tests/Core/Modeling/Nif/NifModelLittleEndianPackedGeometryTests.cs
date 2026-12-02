using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;
using S = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxPackedNif;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The model reader (<c>mesh info</c>, <c>mesh convert</c>, Model Tools' normalized export) on the Oblivion Xbox
///     360 final's form (OB-X360-PACKED-NIF): a little-endian 20.0.0.5 file whose static shape keeps its streams in a
///     BSPackedAdditionalGeometryData is admitted and typed, every half read in the byte order the header declares; a
///     skinned layout is kept native with its own reason; an NiAdditionalGeometryData is admitted and kept native
///     beside the inline streams it accompanies.
/// </summary>
/// <remarks>
///     The files are hand-laid by <c>SyntheticOblivionXboxPackedNif</c>, the expected values are its literals.
///     Near misses: a big-endian reading of the same bytes gives about 3.7e-6 for the first position component (1.5
///     stored 00 3E) and puts every fourth half at 0x003C, so the position and census assertions fail; a reading that
///     took the upper frame stream as the tangent xyz gives (0, 1, 0); a reader whose bound left out either type
///     declines the file at the probe.
/// </remarks>
public sealed class NifModelLittleEndianPackedGeometryTests
{
    private static readonly int[] OneTriangle = [0, 1, 2];
    private static readonly int[] GeometryBlocks = [S.ShapeBlock, S.DataBlock, S.PackedBlock];

    private static readonly Dictionary<string, string> Ps3 =
        new() { [BethesdaModelRegistration.PlatformOption] = NifPackedPlatformOption.Ps3Value };

    /// <summary>
    ///     L1 (NiTriShape, with colors) and L2 (NiTriStrips) type the widened little-endian halves: positions, +Z
    ///     normals, UV set 0, the tangent from the lower frame stream, the colors in the stored A, R, G, B order, every
    ///     fourth half 1.0, the shape, data and packed blocks typed and the byte order stated.
    /// </summary>
    [Theory]
    [InlineData("L1", false)]
    [InlineData("L2", true)]
    public void StaticLayouts_TypeTheLittleEndianHalves(string layout, bool strips)
    {
        var bytes = S.Build(layout, strips);
        Assert.Equal(ModelProbeKind.Supported, Probe(bytes).Kind);

        var result = Read(bytes);
        var document = result.Document;

        var primitive = Assert.Single(Assert.Single(document.Meshes).Primitives);
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal(OneTriangle, primitive.Indices);
        for (var i = 0; i < 3; i++)
        {
            var vertex = primitive.Vertices[i];
            Assert.Equal(new Vector3(S.Positions[i * 3], S.Positions[i * 3 + 1], S.Positions[i * 3 + 2]),
                vertex.Position);
            Assert.Equal(Vector3.UnitZ, vertex.Normal);
            Assert.Equal(new Vector2(S.Uvs[i * 2], S.Uvs[i * 2 + 1]), vertex.TexCoord);

            // xyz = the lower frame stream (+U); w = sign(dot(cross(N, lower), -upper)) = -1 for +Z, +X, +Y.
            Assert.Equal(new Vector4(1f, 0f, 0f, -1f), primitive.Tangents!.Values[i]);
        }

        Assert.NotEqual(S.ReadBigEndian(S.Positions[0]), primitive.Vertices[0].Position.X);
        if (layout == "L1")
        {
            for (var i = 0; i < 3; i++)
            {
                var expected = new Vector4(S.ColorsRgba[i * 4] / 255f, S.ColorsRgba[i * 4 + 1] / 255f,
                    S.ColorsRgba[i * 4 + 2] / 255f, S.ColorsRgba[i * 4 + 3] / 255f);
                Assert.Equal(expected, primitive.Vertices[i].Color);
            }
        }
        else
        {
            Assert.Null(primitive.PrimaryColorAttributeIndex);
        }

        foreach (var block in GeometryBlocks)
        {
            Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification($"block:{block}").Kind);
        }

        var payload = PrimitivePayload(document, 0);
        Assert.False((bool)payload["inlineVerticesBesidePacked"]!);
        var packed = payload["packed"]!;
        Assert.Equal(layout, (string)packed["layout"]!);
        Assert.Equal("little-endian", (string)packed["byteOrder"]!);
        var censuses = packed["fourthHalves"]!.AsArray();
        Assert.Equal(4, censuses.Count);
        foreach (var census in censuses)
        {
            Assert.Equal(3, (int)census!["fourthHalfExactlyOne"]!);
            Assert.Equal(0, (int)census["fourthHalfOther"]!);
        }

        Assert.DoesNotContain(document.Diagnostics, d => d.Code == NifPackedGeometryReader.NotTypedDiagnostic);
        Assert.DoesNotContain(document.Diagnostics,
            d => d.Code == NifPackedGeometryReader.PlatformAssumedDiagnostic);
        Assert.False((bool)packed["platform"]!["assumed"]!);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     A little-endian file's colors are read in the measured X360 order whatever <c>--platform</c> says: the
    ///     header names the Oblivion Xbox 360 final, so <c>ps3</c> changes nothing and no assumption is reported.
    ///     Near miss: under the PS3 order (A, G, B, R) vertex 0 reads (0xC0, 0x10, 0x50), not (0x10, 0x50, 0xC0).
    /// </summary>
    [Fact]
    public void LittleEndianColors_IgnoreThePlatformOption()
    {
        var bytes = S.Build();
        var plain = Assert.Single(Assert.Single(Read(bytes).Document.Meshes).Primitives);
        var underPs3 = Read(bytes, Ps3).Document;

        var primitive = Assert.Single(Assert.Single(underPs3.Meshes).Primitives);
        for (var i = 0; i < 3; i++)
        {
            var expected = new Vector4(S.ColorsRgba[i * 4] / 255f, S.ColorsRgba[i * 4 + 1] / 255f,
                S.ColorsRgba[i * 4 + 2] / 255f, S.ColorsRgba[i * 4 + 3] / 255f);
            Assert.Equal(expected, primitive.Vertices[i].Color);
            Assert.Equal(expected, plain.Vertices[i].Color);
        }

        Assert.NotEqual(new Vector4(0xC0 / 255f, 0x10 / 255f, 0x50 / 255f, 0x80 / 255f), primitive.Vertices[0].Color);
        Assert.DoesNotContain(underPs3.Diagnostics, d => d.Code == NifPackedGeometryReader.PlatformAssumedDiagnostic);
        var platform = PrimitivePayload(underPs3, 0)["packed"]!["platform"]!;
        Assert.False((bool)platform["assumed"]!);
        Assert.Equal(NifPackedGeometryReader.LittleEndianPlatformEvidence, (string)platform["source"]!);
    }

    /// <summary>
    ///     A block that keeps a float copy of its vertices beside the packed block (every retail static block below 64
    ///     vertices does) types the packed halves, the one rule for every block, and says so in its facts. Near miss:
    ///     the float copy here is the halves plus 1/1024, so a reader typing the floats fails the position assertion.
    /// </summary>
    [Fact]
    public void FloatCopy_IsRecordedAndThePackedHalvesAreTyped()
    {
        var copy = S.Positions.Select(static value => value + 1f / 1024).ToArray();
        var result = Read(S.Build("L2", inlineVertices: copy));

        var primitive = Assert.Single(Assert.Single(result.Document.Meshes).Primitives);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(new Vector3(S.Positions[i * 3], S.Positions[i * 3 + 1], S.Positions[i * 3 + 2]),
                primitive.Vertices[i].Position);
            Assert.NotEqual(copy[i * 3], primitive.Vertices[i].Position.X);
        }

        Assert.True((bool)PrimitivePayload(result.Document, 0)["inlineVerticesBesidePacked"]!);
    }

    /// <summary>
    ///     A skinned layout (L3, L4) in a little-endian file is kept native with
    ///     <see cref="NifModelCoverage.PackedLittleEndianSkinnedReason" />: its vertex order and bone bytes were not
    ///     measured. Near miss: without that rule the same shape, which names no skin instance, would stay native with
    ///     <see cref="NifModelCoverage.PackedPayloadReason" /> ("names no skin instance").
    /// </summary>
    [Theory]
    [InlineData("L3")]
    [InlineData("L4")]
    public void SkinnedLayout_IsNativeOnly_WithTheLittleEndianReason(string layout)
    {
        var result = Read(S.Build(layout));

        Assert.Empty(result.Document.Meshes);
        foreach (var block in GeometryBlocks)
        {
            var row = result.Coverage.GetClassification($"block:{block}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
            Assert.Equal(NifModelCoverage.PackedLittleEndianSkinnedReason, row.Reason);
        }

        var notTyped = result.Document.Diagnostics
            .Where(static d => d.Code == NifPackedGeometryReader.NotTypedDiagnostic)
            .Select(DiagnosticText);
        Assert.Contains(notTyped, text => text.Contains($"layout {layout} is skinned", StringComparison.Ordinal));
        SceneValidation.ValidateStructure(result.Document);
    }

    /// <summary>
    ///     The skinned reason is named before any channel is decoded: an L3 block whose first position half is a NaN
    ///     (stored 00 7E) still reads native with the little-endian reason. Near miss: a reader that decodes first
    ///     throws <see cref="InvalidDataException" /> on the non-finite position.
    /// </summary>
    [Fact]
    public void SkinnedLayout_IsNamedBeforeItsChannelsAreDecoded()
    {
        var bytes = S.Build("L3");
        var payload = S.PayloadOffset(bytes, "L3");
        Assert.Equal((byte)0x3E, bytes[payload + 1]); // Vertex 0's x is 1.5, stored 00 3E.
        bytes[payload + 1] = 0x7E;

        var result = Read(bytes);

        var row = result.Coverage.GetClassification($"block:{S.PackedBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.PackedLittleEndianSkinnedReason, row.Reason);
    }

    /// <summary>
    ///     An NiAdditionalGeometryData (257 static Oblivion Xbox 360 files, every one beside a data block that keeps
    ///     its floats) is inside the 20.0.0.5 bound: the probe admits the file, the inline streams are typed and the
    ///     additional block stays native with <see cref="NifModelCoverage.AdditionalGeometryReason" />. Near miss: the
    ///     bound without it declines the file at the probe.
    /// </summary>
    [Fact]
    public void AdditionalGeometryData_IsAdmitted_AndKeptNative()
    {
        var bytes = S.Build(inlineVertices: S.Positions, additionalGeometry: true);
        Assert.Equal(ModelProbeKind.Supported, Probe(bytes).Kind);

        var result = Read(bytes);

        var primitive = Assert.Single(Assert.Single(result.Document.Meshes).Primitives);
        Assert.Equal(new Vector3(S.Positions[0], S.Positions[1], S.Positions[2]), primitive.Vertices[0].Position);
        var row = result.Coverage.GetClassification($"block:{S.PackedBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.AdditionalGeometryReason, row.Reason);
        SceneValidation.ValidateStructure(result.Document);
    }
}
