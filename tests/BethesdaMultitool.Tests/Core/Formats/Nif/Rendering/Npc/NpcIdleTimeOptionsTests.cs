using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>`render npc --idle-time` is admitted only for a full native actor of three games, never ignored.</summary>
public sealed class NpcIdleTimeOptionsTests
{
    /// <summary>A plain native request with an idle time passes every policy step for the three games.</summary>
    [Fact]
    public void ValidIdleTimePassesForTheThreeGames()
    {
        var settings = Settings();

        NpcNativeCapturePolicy.ValidateHavokOptions(settings);
        NpcNativeCapturePolicy.Validate(settings);
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Oblivion);
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Fallout3);
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.FalloutNewVegas);
        Assert.Equal(1.5f, settings.IdleAnimationTime);
    }

    /// <summary>Skyrim (original and Special Edition share the value), Morrowind and Fallout 4 are refused.</summary>
    [Fact]
    public void OtherGamesAreRefused()
    {
        var settings = Settings();

        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Skyrim));
        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Morrowind));
        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Fallout4));
        NpcNativeCapturePolicy.ValidateAnimationGame(Settings(withIdleTime: false), BethesdaGame.Skyrim);
    }

    /// <summary>A time that is not finite or is negative is an argument error.</summary>
    /// <param name="change">The invalid time.</param>
    [Theory]
    [InlineData("negative")]
    [InlineData("nan")]
    [InlineData("infinite")]
    public void InvalidTimesAreArgumentErrors(string change)
    {
        Assert.Throws<ArgumentException>(() => NpcNativeCapturePolicy.ValidateHavokOptions(Settings(change)));
    }

    /// <summary>Every other pose source or route is refused, never silently combined with the idle sample.</summary>
    /// <param name="change">The one competing option.</param>
    [Theory]
    [InlineData("no-gpu")]
    [InlineData("cpu")]
    [InlineData("head-only")]
    [InlineData("bind-pose")]
    [InlineData("anim")]
    [InlineData("portrait")]
    [InlineData("havok")]
    [InlineData("animation-time")]
    [InlineData("animation-steps")]
    [InlineData("animation-frames")]
    public void CompetingOptionsAreRefused(string change)
    {
        var failure = Record.Exception(() => NpcNativeCapturePolicy.ValidateHavokOptions(Settings(change)));

        Assert.True(failure is ArgumentException or NotSupportedException, failure?.ToString());
    }

    /// <summary>The option parses through the real command tree as one value.</summary>
    [Fact]
    public void CommandParsesIdleTime()
    {
        var parsed = Program.CreateCliCommand().Parse(
            ["render", "npc", "m.bsa", "--esm", "e.esm", "-o", "out", "--gpu", "--idle-time", "2"]);

        Assert.Empty(parsed.Errors);
    }

    private static NpcRenderSettings Settings(string? change = null, bool withIdleTime = true) => new()
    {
        EsmPath = "FalloutNV.esm",
        MeshesBsaPath = "Fallout - Meshes.bsa",
        OutputDir = "captures",
        ForceGpu = change != "no-gpu",
        ForceCpu = change == "cpu",
        HeadOnly = change == "head-only",
        BindPose = change == "bind-pose",
        AnimOverride = change == "anim" ? "idle.kf" : null,
        Portrait = change == "portrait",
        HavokAnimation = change == "havok" ? @"actors\character\animations\mt_idle.hkx" : null,
        AnimationTime = change == "animation-time" ? 1f : null,
        AnimationSteps = change == "animation-steps" ? [0.1f] : null,
        AnimationFrames = change == "animation-frames",
        IdleAnimationTime = withIdleTime
            ? change switch
            {
                "negative" => -1f,
                "nan" => float.NaN,
                "infinite" => float.PositiveInfinity,
                _ => 1.5f
            }
            : null
    };
}
