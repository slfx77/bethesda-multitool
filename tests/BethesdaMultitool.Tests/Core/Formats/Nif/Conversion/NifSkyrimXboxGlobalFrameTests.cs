// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

public sealed class NifSkyrimXboxGlobalFrameTests
{
    [Theory]
    [InlineData(0x675, "PWinUt")]
    [InlineData(0x677, "PWincUt")]
    public void GlobalVertexBufferOmitsUnaddressedFrameAndRetainsGeometry(int key, string fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var packed = NifSkyrimXboxGeometryProfilesTests.Payload((uint)key, fields, 3);
        var stride = (int)BinaryPrimitives.ReadUInt32BigEndian(packed.AsSpan(packed.Length - 4));
        var firstRow = packed.AsSpan(packed.Length - 8 - 3 * stride);
        // This unused split-bitangent component must never be evaluated as a shape position or direction.
        BinaryPrimitives.WriteUInt16BigEndian(firstRow[6..], 0x7e00);
        var result = NifConverter.Convert(NifSkyrimXboxGeometryProfilesTests.GlobalSkinFile(packedRows: packed));
        Assert.True(result.Success, result.ErrorMessage);
        Assert.True(result.IsPartial);
        Assert.Contains("block 2: tangent frame omitted", result.Notes, StringComparison.Ordinal);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var mesh = Assert.IsType<RenderableSubmesh>(NifSubmeshExtractor.ExtractSubmesh(bytes, nif, 0, 1, new()));
        Assert.Equal(3, mesh.VertexCount);
        Assert.Equal(2, mesh.TriangleCount);
        Assert.Equal(9, Assert.IsType<float[]>(mesh.Normals).Length);
        Assert.Equal(6, Assert.IsType<float[]>(mesh.UVs).Length);
        Assert.Null(mesh.Tangents);
        Assert.Null(mesh.Bitangents);
    }
}
