using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindCloudCapTests
{
    [Fact]
    public void BothCapsReceiveQuantizedFogTintAndQuantizedVertexAlpha()
    {
        var rgb = MorrowindCloudCap.Tint(new Vector3(0.25f, 0.5f, 0.75f));
        Assert.Equal(new Vector3(83f, 140f, 198f) / 255f, rgb);
        Assert.Equal(0x80FFFFFFu, MorrowindCloudCap.WeightedColor(0xFFFFFFFFu, 0.5f));
        Assert.Equal(0x20FFFFFFu, MorrowindCloudCap.WeightedColor(0x40FFFFFFu, 0.5f));
        Assert.Equal(0x00FFFFFFu, MorrowindCloudCap.WeightedColor(0x00FFFFFFu, 0.5f));
    }

    [Fact]
    public void OriginalCloudCapUsesThreeIndexedAlphaBands()
    {
        var stored = new byte[65 * 4];
        var colors = Assert.IsType<byte[]>(MorrowindCloudCap.Colors(65, stored));
        Assert.Equal(Enumerable.Repeat((byte)255, 33)
            .Concat(Enumerable.Repeat((byte)64, 16)).Concat(Enumerable.Repeat((byte)0, 16)),
            Enumerable.Range(0, 65).Select(i => colors[i * 4 + 3]));
        Assert.Equal(255, colors[48 * 4]);
        Assert.Equal(255, colors[64 * 4 + 2]);
        Assert.All(stored, value => Assert.Equal(0, value));
    }

    [Fact]
    public void SubstituteTopologyKeepsItsOwnColors()
    {
        byte[] stored = [12, 15, 18, 21];
        Assert.Same(stored, MorrowindCloudCap.Colors(1, stored));
        Assert.Null(MorrowindCloudCap.Colors(64, null));
    }
}
