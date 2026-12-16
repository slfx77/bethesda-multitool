using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

public sealed class ParticleSubtextureModifierTests
{
    [Theory]
    [InlineData(16, 15f, 1f, 0.992317f, 15)]
    [InlineData(64, 63f, 1f, 0.190132f, 63)]
    public void SampleFrame_ClampsFudgedStartToAtlasRange(
        int atlasCount,
        float startFrame,
        float startFrameFudge,
        float seed,
        int expected)
    {
        var modifier = new SubtextureModifierDefinition
        {
            StartFrame = startFrame,
            StartFrameFudge = startFrameFudge,
            EndFrame = startFrame,
            LoopStartFrame = startFrame,
            LoopStartFrameFudge = startFrameFudge,
            FrameCount = 1f
        };

        Assert.Equal(expected, modifier.SampleFrame(1f, seed, atlasCount));
    }

    [Fact]
    public void SampleFrame_LoopsWithinClampedAtlasRange()
    {
        var modifier = new SubtextureModifierDefinition
        {
            StartFrame = 0f,
            EndFrame = 100f,
            LoopStartFrame = 0f,
            FrameCount = 100f
        };

        Assert.Equal(4, modifier.SampleFrame(1f, 0f, 16));
    }

    /// <summary>The smoke of a shade: 130 frames in a life of almost seven seconds, from any of the 128 pictures on.</summary>
    [Theory]
    [InlineData(0f, 0f, 0)]
    [InlineData(0.5f, 0f, 65)]
    [InlineData(0.5f, 0.5f, 1)]
    [InlineData(1f, 0f, 2)]
    public void The_frames_are_spread_over_the_life(float lifeFraction, float seed, int expected)
    {
        var smoke = new SubtextureModifierDefinition
        {
            StartFrameFudge = 128f,
            EndFrame = 127f,
            FrameCount = 130f
        };

        Assert.Equal(expected, smoke.SampleFrame(lifeFraction, seed, 128));
    }

    [Theory]
    [InlineData(-1f, 0.5f)]
    [InlineData(0.25f, 0.75f)]
    [InlineData(0.5f, 1f)]
    [InlineData(1f, 2f)]
    public void The_size_follows_its_curve(float lifeFraction, float expected) =>
        Assert.Equal(expected, new ScaleModifierDefinition { Curve = [0.5f, 1f, 2f] }.Sample(lifeFraction));
}