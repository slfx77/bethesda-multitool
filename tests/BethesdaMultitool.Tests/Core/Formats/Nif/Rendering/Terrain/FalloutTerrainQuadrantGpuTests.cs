using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

[Trait("Category", TestCategories.Gpu)]
public sealed class FalloutTerrainQuadrantGpuTests
{
    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)2)]
    public void FourCoincidentCornersKeepFourDistinctDrawMaterials(byte hidden)
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var fixture = new TerrainPipelineGpuFixture();
        var pixels = fixture.CaptureFalloutQuadrants(hidden);
        // Four pixel centres immediately around the geometric centre. BGRA output, north is up.
        AssertColor(15, 16, true, false, false);
        AssertColor(16, 16, false, hidden == 0, false);
        AssertColor(15, 15, false, false, true);
        AssertColor(16, 15, true, true, false);

        void AssertColor(int x, int y, bool red, bool green, bool blue)
        {
            var i = (y * TerrainPipelineGpuFixture.Size + x) * 4;
            Assert.Equal(blue, pixels[i] > 32);
            Assert.Equal(green, pixels[i + 1] > 32);
            Assert.Equal(red, pixels[i + 2] > 32);
        }
    }
}
