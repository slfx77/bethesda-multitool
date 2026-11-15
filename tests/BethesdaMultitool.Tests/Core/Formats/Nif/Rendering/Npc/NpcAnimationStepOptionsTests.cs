using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Explicit authored-idle updates retain order and reject incompatible capture routes before source allocation.</summary>
public sealed class NpcAnimationStepOptionsTests
{
    private static readonly float[] ExpectedFrameSteps = [0f, 0.125f];

    /// <summary>Existing commands retain static portraits without inventing a frame rate or an update.</summary>
    [Fact]
    public void DefaultCommandKeepsAnimationHistoryAbsent()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Skyrim.esm", "-o", "output", "--gpu", "--portrait"]);

        Assert.Empty(parsed.Errors);
        Assert.False(parsed.GetResult(StepOption(command)) is { Implicit: false });
        Assert.False(parsed.GetValue(FramesOption(command)));
        var settings = Settings();
        Assert.Null(settings.AnimationSteps);
        Assert.Null(settings.AnimationTime);
        Assert.False(settings.AnimationFrames);
        NpcNativeCapturePolicy.ValidateHavokOptions(settings);
    }

    /// <summary>Frame output is an explicit switch and retains the caller's ordered update history.</summary>
    [Fact]
    public void AnimationFramesAcceptsExplicitOrderedSteps()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Skyrim.esm", "-o", "output", "--gpu",
            "--animation-frames", "--animation-step", "0", "--animation-step", "0.125"]);

        Assert.Empty(parsed.Errors);
        Assert.True(parsed.GetValue(FramesOption(command)));
        Assert.False(parsed.GetResult(StepOption(command))!.Implicit);
        Assert.Equal(ExpectedFrameSteps, parsed.GetValue(StepOption(command)));
        var settings = Settings(parsed.GetValue(StepOption(command)), animationFrames: true);
        NpcNativeCapturePolicy.Validate(settings);
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Skyrim);
    }

    /// <summary>The frame switch cannot invent an update history or accept an explicitly empty one.</summary>
    [Fact]
    public void AnimationFramesRequiresAnExplicitNonemptyHistory()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Skyrim.esm", "-o", "output", "--gpu",
            "--animation-frames"]);

        Assert.Empty(parsed.Errors);
        Assert.True(parsed.GetValue(FramesOption(command)));
        Assert.False(parsed.GetResult(StepOption(command)) is { Implicit: false });
        Assert.Throws<ArgumentException>(() =>
            NpcNativeCapturePolicy.ValidateHavokOptions(Settings(animationFrames: true)));
        Assert.Throws<ArgumentException>(() =>
            NpcNativeCapturePolicy.ValidateHavokOptions(Settings([], animationFrames: true)));
    }

    /// <summary>Repeated options preserve each explicit Float32 delta, including zero and repeated values.</summary>
    [Fact]
    public void RepeatedAnimationStepsKeepExactOrderAndValues()
    {
        var command = RenderNpcCommand.Create();
        var parsed = command.Parse(["meshes.bsa", "--esm", "Skyrim.esm", "-o", "output", "--gpu",
            "--animation-step", "0", "--animation-step", "0.125", "--animation-step", "0.003",
            "--animation-step", "0.125"]);

        Assert.Empty(parsed.Errors);
        Assert.Equal(new[] { 0f, 0.125f, 0.003f, 0.125f }, parsed.GetValue(StepOption(command)));
        Assert.False(parsed.GetResult(StepOption(command))!.Implicit);
    }

    /// <summary>Malformed, negative or nonfinite input remains a parser error without invoking the pipeline.</summary>
    /// <param name="value">The explicitly supplied elapsed update value, or null for a missing argument.</param>
    [Theory]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("not-a-number")]
    [InlineData(null)]
    public void InvalidAnimationStepValuesAreParseErrors(string? value)
    {
        var command = RenderNpcCommand.Create();
        var arguments = new List<string> { "meshes.bsa", "--esm", "Skyrim.esm", "-o", "output", "--gpu", "--animation-step" };
        if (value is not null) { arguments.Add(value); }

        var parsed = command.Parse(arguments.ToArray());

        Assert.NotEmpty(parsed.Errors);
    }

    /// <summary>A complete native portrait accepts caller-authored deltas without modifying their history.</summary>
    [Fact]
    public void CompleteSkyrimPortraitAcceptsExplicitUpdates()
    {
        float[] history = [0f, 0.01f, 0.03f];
        var settings = Settings(history);

        NpcNativeCapturePolicy.Validate(settings);
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, BethesdaGame.Skyrim);

        Assert.Equal(new[] { 0f, 0.01f, 0.03f }, history);
        Assert.True(settings.Portrait);
        Assert.Null(settings.HavokAnimation);
        Assert.Null(settings.HavokSkeleton);
        Assert.Null(settings.AnimationTime);
    }

    /// <summary>Invalid histories and competing pose sources cannot silently fall back to a static or different animation.</summary>
    /// <param name="change">The single incompatible request applied to otherwise admitted settings.</param>
    [Theory]
    [InlineData("empty")]
    [InlineData("negative")]
    [InlineData("nan")]
    [InlineData("infinite")]
    [InlineData("animation")]
    [InlineData("skeleton")]
    [InlineData("time")]
    [InlineData("pair")]
    [InlineData("no-gpu")]
    [InlineData("cpu")]
    [InlineData("head-only")]
    [InlineData("bind-pose")]
    [InlineData("legacy-animation")]
    public void InvalidOrCompetingPlaybackRequestsAreRejected(string change)
    {
        float[] steps = change switch
        {
            "empty" => Array.Empty<float>(),
            "negative" => [0.1f, -0.1f],
            "nan" => [float.NaN],
            "infinite" => [float.PositiveInfinity],
            _ => new[] { 0.1f }
        };

        foreach (var animationFrames in new[] { false, true })
        {
            var failure = Record.Exception(() =>
                NpcNativeCapturePolicy.ValidateHavokOptions(Settings(steps, change, animationFrames)));

            Assert.True(failure is ArgumentException or NotSupportedException, failure?.ToString());
        }
    }

    /// <summary>Game admission runs independently of source loading and rejects both native and legacy fallback families.</summary>
    /// <param name="game">A game without a qualified original Skyrim composed-idle graph.</param>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void OtherGamesAreRejectedBeforeCaptureSelection(BethesdaGame game)
    {
        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateAnimationGame(Settings([0.1f]), game));
        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateAnimationGame(Settings([0.1f], animationFrames: true), game));
        NpcNativeCapturePolicy.ValidateAnimationGame(Settings(), game);
    }

    /// <summary>Creature composition cannot silently ignore a humanoid authored-idle request.</summary>
    [Fact]
    public void CreaturesRejectAuthoredNeutralIdleUpdates()
    {
        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.ValidateCreatureOptions(Settings([0f])));
        Assert.Throws<NotSupportedException>(() =>
            NpcNativeCapturePolicy.ValidateCreatureOptions(Settings([0f], animationFrames: true)));
    }

    /// <summary>Finds the actual float-array option from the public command definition.</summary>
    private static Option<float[]?> StepOption(Command command) =>
        Assert.IsType<Option<float[]?>>(Assert.Single(command.Options, option => option.Name == "--animation-step"));

    /// <summary>Finds the real opt-in frame-output switch without invoking source loading or rendering.</summary>
    private static Option<bool> FramesOption(Command command) =>
        Assert.IsType<Option<bool>>(Assert.Single(command.Options, option => option.Name == "--animation-frames"));

    /// <summary>Creates allocation-free actor settings with a single optional conflicting switch.</summary>
    private static NpcRenderSettings Settings(float[]? steps = null, string? change = null,
        bool animationFrames = false)
    {
        return new NpcRenderSettings
        {
            MeshesBsaPath = "meshes.bsa",
            EsmPath = "Skyrim.esm",
            OutputDir = "output",
            ForceGpu = change != "no-gpu",
            ForceCpu = change == "cpu",
            Portrait = true,
            HeadOnly = change == "head-only",
            BindPose = change == "bind-pose",
            AnimOverride = change == "legacy-animation" ? "legacy.kf" : null,
            AnimationSteps = steps,
            AnimationFrames = animationFrames,
            HavokAnimation = change is "animation" or "pair" ? "animation.hkx" : null,
            HavokSkeleton = change is "skeleton" or "pair" ? "skeleton.hkx" : null,
            AnimationTime = change == "time" ? 0f : null
        };
    }
}
