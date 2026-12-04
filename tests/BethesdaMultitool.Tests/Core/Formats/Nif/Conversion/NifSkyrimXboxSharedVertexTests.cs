// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>Checks the two partition-local representations of the original Xbox bear's shape vertex 1733.</summary>
public sealed class NifSkyrimXboxSharedVertexTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void SharedVertexMustHaveTheSameGlobalWeights(bool differentBone, bool differentWeight)
    {
        const float high = 0.60009765625f;
        const float low = 0.39990234375f;
        var skin = new NifSkinPartitionExpander.SkinPartitionData
        {
            NumPartitions = 2,
            Partitions = [Partition([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]), Partition([8, 9, 10])]
        };
        // In the bear, local 9/8 in the first partition and 1/0 in the second select global 9/8.
        // Reverse the second row's slots to exercise semantic equality across palette and slot order.
        var packed = new PackedGeometryData
        {
            NumVertices = 2,
            BoneIndices = [9, 8, 0, 0, 0, differentBone ? (byte)2 : (byte)1, 255, 255],
            BoneWeights = [high, low, 0, 0, differentWeight ? high : low, differentWeight ? low : high, 0, 0]
        };

        if (differentBone || differentWeight)
        {
            var error = Assert.Throws<InvalidDataException>(() => NifDiscovery.ValidateSkyrimPalette(skin, packed));
            Assert.Contains("shared vertex 1733", error.Message, StringComparison.Ordinal);
        }
        else
        {
            NifDiscovery.ValidateSkyrimPalette(skin, packed);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedVertexWithIdenticalWeightsMustAlsoHaveIdenticalTextureCoordinates(bool conflictingUv)
    {
        var skin = new NifSkinPartitionExpander.SkinPartitionData
        {
            NumPartitions = 2,
            Partitions = [Partition([0]), Partition([0])]
        };
        var packed = new PackedGeometryData
        {
            NumVertices = 2,
            BoneIndices = new byte[8],
            BoneWeights = [1, 0, 0, 0, 1, 0, 0, 0],
            UVs = [.25f, .75f, .25f, conflictingUv ? .5f : .75f]
        };
        if (conflictingUv)
        {
            var error = Assert.Throws<InvalidDataException>(() => NifDiscovery.ValidateSkyrimPalette(skin, packed));
            Assert.Contains("attributes for shared vertex 1733", error.Message, StringComparison.Ordinal);
        }
        else
        {
            NifDiscovery.ValidateSkyrimPalette(skin, packed);
        }
    }

    private static NifSkinPartitionExpander.PartitionInfo Partition(ushort[] palette) => new()
    {
        NumVertices = 1,
        NumWeightsPerVertex = 4,
        NumBones = (ushort)palette.Length,
        Bones = palette,
        HasFaces = true,
        HasVertexMap = true,
        VertexMap = [1733]
    };
}
