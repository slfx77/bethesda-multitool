using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Pins Oblivion's cloud-layer rules read in Oblivion.exe 1.2.0416 (OB-SKYHDR C8, C16-C18): Clouds::Initialize
///     overwrites every cloud vertex's RGB with (1, 0, 0) and keeps its alpha (0x541790), and Clouds::Update integrates
///     the engine timer's frame time, capped at 0.166 s (0x47D170). Each test names the near miss it rejects.
/// </summary>
public sealed class Tes4SkyCloudRulesTests
{
    /// <summary>
    ///     The stored selectors of Clouds.nif's two caps are (1, 0, 1), (1, 0, 0) and (0, 0, 1); after the load every
    ///     one is (1, 0, 0) with its alpha kept. Near miss: an R-only weight on the STORED bytes gives 0 for the (0, 0, 1)
    ///     vertex, the 121 black vertices of CloudDome:1.
    /// </summary>
    [Fact]
    public void LoadTimeVertexColors_OverwritesRgbKeepsAlpha()
    {
        byte[] stored = [0, 0, 255, 61, 255, 0, 255, 5, 255, 0, 0, 255];
        var original = (byte[])stored.Clone();

        var colors = Tes4SkyCloudRules.LoadTimeVertexColors(stored, 3);

        Assert.Equal(new byte[] { 255, 0, 0, 61, 255, 0, 0, 5, 255, 0, 0, 255 }, colors);
        Assert.Equal(original, stored);
        Assert.NotSame(stored, colors);
        // Near miss: the stored red channel as the selector blackens vertex 0.
        Assert.Equal(0, stored[0]);
        Assert.Equal(255, colors[0]);
    }

    /// <summary>
    ///     A shape with no color array, or one too short for its vertices, takes the engine's created (1, 1, 1, 1) array
    ///     before the overwrite: (255, 0, 0, 255) everywhere. Near miss: copying the short array's one alpha (7) into
    ///     vertex 0. The null case is an invariant (BMT's renderer default packs the same bytes).
    /// </summary>
    [Fact]
    public void LoadTimeVertexColors_NullOrShortArrayCreatesOpaque()
    {
        byte[] expected = [255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255];

        Assert.Equal(expected, Tes4SkyCloudRules.LoadTimeVertexColors(null, 3));

        byte[] shortArray = [9, 9, 9, 7];
        var fromShort = Tes4SkyCloudRules.LoadTimeVertexColors(shortArray, 3);
        Assert.Equal(expected, fromShort);
        Assert.NotEqual(7, fromShort[3]);
        Assert.Equal(new byte[] { 9, 9, 9, 7 }, shortArray);

        Assert.Empty(Tes4SkyCloudRules.LoadTimeVertexColors(shortArray, 0));
    }

    /// <summary>
    ///     The timer: above 166.67 ms the frame integrates 0.166 s, else at least 1 ms; nothing for a non-positive or
    ///     non-finite delta. Near miss: the raw 0.5 s frame (three times the cap).
    /// </summary>
    [Theory]
    [InlineData(0.5f, 0.166f)]
    [InlineData(0.16668f, 0.166f)]
    [InlineData(0.1666f, 0.1666f)]
    [InlineData(0.016f, 0.016f)]
    [InlineData(0.0002f, 0.001f)]
    [InlineData(0f, 0f)]
    [InlineData(-0.01f, 0f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    public void CloudFrameSeconds_FollowsEngineTimer(float delta, float expected)
    {
        var seconds = Tes4SkyCloudRules.CloudFrameSeconds(delta);

        Assert.Equal(expected, seconds);
        if (delta > Tes4SkyCloudRules.FrameCapThresholdSeconds && float.IsFinite(delta))
        {
            Assert.NotEqual(delta, seconds);
        }
    }

    [Fact]
    public void EngineConstants_AreTheReadValues()
    {
        Assert.Equal(2, Tes4SkyCloudRules.RequiredCloudLayers);
        Assert.Equal("Missing expected geometry layer in Clouds.nif", Tes4SkyCloudRules.MissingLayerMessage);
    }
}
