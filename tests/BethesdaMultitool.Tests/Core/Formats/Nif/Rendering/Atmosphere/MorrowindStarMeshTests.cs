using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindStarMeshTests
{
    [Fact]
    public void OnlyExactGrey245IsTransparentAndTheVisitorReplacesArtistAlpha()
    {
        byte[] input = [245,245,245,255, 245,245,244,0, 246,245,245,73, 255,255,255,127];
        Assert.Equal(new byte[] { 245,245,245,0, 245,245,244,255, 246,245,245,255, 255,255,255,255 },
            MorrowindStarMesh.AlphaMask(input));
        Assert.Equal(255, input[3]);
        Assert.Null(MorrowindStarMesh.AlphaMask(null));
    }

    [Theory]
    [InlineData(0.001f, 0)]
    [InlineData(0.125f, 32)]
    [InlineData(0.5f, 128)]
    [InlineData(1f, 255)]
    public void FadeIsStoredAsOneAlphaByteBeforeRasterization(float fade, int alpha)
    {
        Assert.Equal(alpha / 255f, MorrowindStarMesh.PackedFade(fade));
    }
}
