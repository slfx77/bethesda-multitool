// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Discriminates original SSE source pairing, float normalization and position-only ownership.</summary>
public sealed class SkyrimSeBodyMorphSceneTests
{
    /// <summary>Shared vertices are blended once from immutable endpoints while other primary streams survive.</summary>
    [Fact]
    public void PartitionBackedSceneRetainsPrimaryStreamsAndDoesNotRecurAtSharedVertices()
    {
        var low = NifK5SkyrimSeFixtures.SkinnedScene();
        var high = NifK5SkyrimSeFixtures.SkinnedScene(positionBytes: vertex =>
        {
            var (x, y, z) = NifK5SkyrimSeFixtures.Positions[vertex];
            return Position(x + 8f, y + 4f, z + 12f);
        });
        var lowBefore = low.ToArray();
        var highBefore = high.ToArray();
        var lowInfo = Assert.IsType<NifInfo>(NifParser.Parse(low));
        var highInfo = Assert.IsType<NifInfo>(NifParser.Parse(high));
        var primary = NifExportExtractor.Extract(low, lowInfo, preserveDismemberPartitions: true);
        var companion = NifExportExtractor.Extract(high, highInfo, preserveDismemberPartitions: true);
        var source = Assert.Single(primary.MeshParts);
        var beforePositions = source.Submesh.Positions.ToArray();

        var result = SkyrimSeBodyMorph.Apply(low, lowInfo, primary, high, highInfo, companion, 75f);
        var actual = Assert.Single(result.MeshParts);

        Assert.Equal(new float[] { 6, 3, 9, 8, 3, 9, 6, 6, 9, 8, 6, 9 }, actual.Submesh.Positions);
        Assert.Equal(source.Submesh.Normals, actual.Submesh.Normals);
        Assert.Equal(source.Submesh.Tangents, actual.Submesh.Tangents);
        Assert.Equal(source.Submesh.Bitangents, actual.Submesh.Bitangents);
        Assert.Equal(source.Submesh.UVs, actual.Submesh.UVs);
        Assert.Equal(source.Submesh.Triangles, actual.Submesh.Triangles);
        Assert.Equal(source.ShapeLocalTransform, actual.ShapeLocalTransform);
        Assert.Equal(source.ShapeWorldTransform, actual.ShapeWorldTransform);
        Assert.Same(source.Skin, actual.Skin);
        Assert.Null(actual.Submesh.BindPosePositions);
        Assert.NotSame(source.Submesh, actual.Submesh);
        Assert.NotSame(source.Submesh.Positions, actual.Submesh.Positions);
        actual.Submesh.Positions[0] = 1000f;
        Assert.Equal(beforePositions, source.Submesh.Positions);
        Assert.Equal(lowBefore, low);
        Assert.Equal(highBefore, high);
    }

    /// <summary>Nine percent distinguishes SSE's rounded multiply from original Skyrim's divide by100.</summary>
    [Fact]
    public void AuthoredWeightUsesOriginalSseMultiplyBeforeComplement()
    {
        var low = NifK5SkyrimSeFixtures.SkinnedScene();
        var high = NifK5SkyrimSeFixtures.SkinnedScene(positionBytes: _ => Position(0, 0, 0));
        var lowInfo = Assert.IsType<NifInfo>(NifParser.Parse(low));
        var highInfo = Assert.IsType<NifInfo>(NifParser.Parse(high));
        var result = SkyrimSeBodyMorph.Apply(low, lowInfo, NifExportExtractor.Extract(low, lowInfo),
            high, highInfo, NifExportExtractor.Extract(high, highInfo), 9f);
        Assert.Equal(0x3FE8F5C3u, BitConverter.SingleToUInt32Bits(Assert.Single(result.MeshParts).Submesh.Positions[3]));
    }

    /// <summary>Only zero normalization skips arithmetic; a positive weight with unit complement still changes signed zero.</summary>
    /// <param name="authoredWeight">A finite authored interior weight selecting either rounded normalization branch.</param>
    /// <param name="expectedBits">The independently expected sign bit of each resulting zero position component.</param>
    [Theory]
    [InlineData(float.Epsilon, 0x80000000u)]
    [InlineData(0.000001f, 0u)]
    public void TinyAuthoredWeightsDistinguishZeroNormalizationFromUnitCoefficient(float authoredWeight, uint expectedBits)
    {
        var low = NifK5SkyrimSeFixtures.SkinnedScene(positionBytes: _ => Position(-0f, -0f, -0f));
        var high = NifK5SkyrimSeFixtures.SkinnedScene(positionBytes: _ => Position(1f, 2f, 3f));
        var lowInfo = Assert.IsType<NifInfo>(NifParser.Parse(low));
        var highInfo = Assert.IsType<NifInfo>(NifParser.Parse(high));
        var primary = NifExportExtractor.Extract(low, lowInfo);
        var companion = NifExportExtractor.Extract(high, highInfo);
        var source = Assert.Single(primary.MeshParts);
        Assert.All(source.Submesh.Positions, value => Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(value)));

        var result = SkyrimSeBodyMorph.Apply(low, lowInfo, primary, high, highInfo, companion, authoredWeight);
        var actual = Assert.Single(result.MeshParts);

        Assert.All(actual.Submesh.Positions, value => Assert.Equal(expectedBits, BitConverter.SingleToUInt32Bits(value)));
        Assert.All(source.Submesh.Positions, value => Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(value)));
        Assert.NotSame(source.Submesh.Positions, actual.Submesh.Positions);
        Assert.Null(actual.Submesh.BindPosePositions);
    }

    /// <summary>A valid companion with a different source stride cannot be interpreted with the primary stride.</summary>
    [Fact]
    public void DifferentEndpointLayoutsFailWithoutChangingBorrowedGeometry()
    {
        var low = NifK5SkyrimSeFixtures.SkinnedScene();
        var high = NifK5SkyrimSeFixtures.SkinnedScene(
            attributes: NifK5SkyrimSeFixtures.SkinnedAttributes | NifK5SkyrimSeFixtures.ColorBit);
        var lowInfo = Assert.IsType<NifInfo>(NifParser.Parse(low));
        var highInfo = Assert.IsType<NifInfo>(NifParser.Parse(high));
        var primary = NifExportExtractor.Extract(low, lowInfo);
        var companion = NifExportExtractor.Extract(high, highInfo);
        var before = Assert.Single(primary.MeshParts).Submesh.Positions.ToArray();
        Assert.Throws<NotSupportedException>(() =>
            SkyrimSeBodyMorph.Apply(low, lowInfo, primary, high, highInfo, companion, 75f));
        Assert.Equal(before, Assert.Single(primary.MeshParts).Submesh.Positions);
    }

    /// <summary>Dynamic face geometry is outside this ordinary partition-backed morph and cannot be reinterpreted.</summary>
    [Fact]
    public void DynamicEndpointFailsWithoutChangingBorrowedGeometry()
    {
        var low = NifK5SkyrimSeFixtures.DynamicScene();
        var high = NifK5SkyrimSeFixtures.DynamicScene();
        var lowInfo = Assert.IsType<NifInfo>(NifParser.Parse(low));
        var highInfo = Assert.IsType<NifInfo>(NifParser.Parse(high));
        var primary = NifExportExtractor.Extract(low, lowInfo);
        var companion = NifExportExtractor.Extract(high, highInfo);
        var before = Assert.Single(primary.MeshParts).Submesh.Positions.ToArray();
        Assert.Throws<NotSupportedException>(() =>
            SkyrimSeBodyMorph.Apply(low, lowInfo, primary, high, highInfo, companion, 75f));
        Assert.Equal(before, Assert.Single(primary.MeshParts).Submesh.Positions);
    }

    /// <summary>Writes independently chosen fixture XYZ values in the original little-endian float32 lanes.</summary>
    /// <param name="x">Authored X component.</param>
    /// <param name="y">Authored Y component.</param>
    /// <param name="z">Authored Z component.</param>
    /// <returns>Twelve bytes for one source position.</returns>
    private static byte[] Position(float x, float y, float z) =>
        [.. BitConverter.GetBytes(x), .. BitConverter.GetBytes(y), .. BitConverter.GetBytes(z)];
}
