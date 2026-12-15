using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>Pins Fallout 4's distances and the limits of what a texture can drop.</summary>
public sealed class Fallout4TextureDegradePolicyTests
{
    [Theory]
    [InlineData(800f, 0f, 0)] // the game compares with "greater than": the distance itself keeps the finer level
    [InlineData(801f, 0f, 1)]
    [InlineData(1500f, 0f, 1)]
    [InlineData(1501f, 0f, 2)]
    [InlineData(1501f, 100f, 1)] // the radius counts toward the viewer
    [InlineData(40_000f, 0f, 2)]
    public void An_object_asks_for_the_level_of_its_distance(float distance, float radius, int expected) =>
        Assert.Equal(expected, Fallout4TextureDegradePolicy.DesiredLevel(
            new Vector3(10f, 20f, 30f + distance), radius, new Vector3(10f, 20f, 30f)));

    [Theory]
    [InlineData(2, 2048, 2048, 12, true, 2)]
    [InlineData(2, 512, 64, 10, true, 2)]   // one long side is enough
    [InlineData(2, 256, 256, 9, true, 0)]   // too small to degrade
    [InlineData(2, 1024, 1024, 1, true, 0)] // nothing left to drop
    [InlineData(2, 1024, 1024, 2, true, 1)] // one mip must remain
    [InlineData(2, 600, 600, 10, true, 1)]  // 150 is not a multiple of four, 300 is
    [InlineData(2, 600, 600, 10, false, 2)] // which only block compression needs
    public void A_texture_drops_only_what_it_can(
        int desired, int width, int height, int mips, bool blockCompressed, int expected) =>
        Assert.Equal(expected, Fallout4TextureDegradePolicy.ApplicableLevel(desired, width, height, mips, blockCompressed));
}
