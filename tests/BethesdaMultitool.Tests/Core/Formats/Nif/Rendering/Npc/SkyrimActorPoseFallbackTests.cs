using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The pose of a Skyrim person whose own start pose cannot be worked out.</summary>
public sealed class SkyrimActorPoseFallbackTests
{
    /// <summary>The plain standing clip wins over earlier idles; without it the first idle serves, else none.</summary>
    [Theory]
    [InlineData("a/idleeat.hkx b/MT_Idle.hkx", "b/MT_Idle.hkx")]
    [InlineData("a/idleeat.hkx b/idle.hkx", "b/idle.hkx")]
    [InlineData("a/walk.hkx b/idle_stand.hkx c/idle_eat.hkx", "b/idle_stand.hkx")]
    [InlineData("a/BleedOutIdle.hkx b/MTIdle_Crouched.hkx c/MTIdle_Standing.hkx", "c/MTIdle_Standing.hkx")]
    [InlineData("a/Bleedout_Idle.hkx b/SpitIdle.hkx c/MainIdle.hkx", "c/MainIdle.hkx")]
    [InlineData("a/BleedOutIdle.hkx b/SpitIdle.hkx", "b/SpitIdle.hkx")]
    [InlineData("a/BleedOutIdle.hkx", null)]
    [InlineData("idles/walk.hkx", null)]
    public void PicksThePlainStandingClip(string paths, string? expected)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Assert.Equal(expected, SkyrimActorPoseFallback.StandingClip(paths.Split(' ')));
    }

    /// <summary>A refused step becomes a note; a mistake of ours stays an error.</summary>
    [Fact]
    public void ARefusedStepBecomesANote()
    {
        var scene = new BethesdaViewerScene("person", BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.Skyrim);
        Assert.False(SkyrimActorPoseFallback.Try(scene, "start pose", () => throw new NotSupportedException("unknown generator")));
        Assert.Equal("Left out: start pose. unknown generator", Assert.Single(scene.SourceNotes));
        Assert.True(SkyrimActorPoseFallback.Try(scene, "start pose", () => { }));
        Assert.Throws<ArgumentException>(() => SkyrimActorPoseFallback.Try(scene, "start pose", () => throw new ArgumentException("ours")));
    }
}
