using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Real schedule-to-rig samples without a wall clock, audio device or renderer.</summary>
public sealed class ActorSpeechPlaybackTests
{
    [Fact]
    public void AudioPositionControlsPauseSeekAndOwnedFrames()
    {
        var timeline = LipSpeechFixture.FirstChannel(0, 1f, 1f);
        var rig = CreateRig();
        var playback = new ActorSpeechPlayback(7, timeline, Delay(0), rig, 30, TestContext.Current.CancellationToken);
        var atPeak = playback.Sample(7, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(0, 0, -0.5f), atPeak.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(atPeak.GetPose(ActorSpeechPartKind.Head).ToArray(),
            playback.Sample(7, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken)
                .GetPose(ActorSpeechPartKind.Head).ToArray());

        var tail = playback.Sample(7, TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.Equal(SpeechRigFixture.HeadRest, tail.GetPose(ActorSpeechPartKind.Head).ToArray());
        var seekBack = playback.Sample(7, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        Assert.Equal(atPeak.Weights.ToArray(), seekBack.Weights.ToArray());
        Assert.Equal(new Vector3(0, 0, -0.5f), atPeak.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(SpeechRigFixture.HeadRest,
            playback.Reset(7, TestContext.Current.CancellationToken).GetPose(ActorSpeechPartKind.Head).ToArray());
        Assert.Equal(atPeak.Weights.ToArray(),
            playback.Sample(7, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken).Weights.ToArray());
    }

    [Fact]
    public void SourceReplacementAndCancellationRefuseBeforeCursorMutation()
    {
        var playback = new ActorSpeechPlayback(11, LipSpeechFixture.FirstChannel(0, 1f, 1f), Delay(0), CreateRig(), 60,
            TestContext.Current.CancellationToken);
        var before = playback.Sample(11, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        var steps = playback.CompletedSteps;
        Assert.Throws<InvalidOperationException>(() => playback.Sample(12, TimeSpan.FromSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => playback.Reset(12));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => playback.Sample(11, TimeSpan.FromSeconds(2), canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => playback.Reset(11, canceled.Token));
        Assert.Equal(steps, playback.CompletedSteps);
        Assert.Equal(before.Weights.ToArray(),
            playback.Sample(11, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken).Weights.ToArray());
    }

    [Fact]
    public void EffectiveDelayAndUnsupportedChannelsRemainExplicit()
    {
        var resolution = SpeechDelayResolver.Resolve([
            new GameSettingSource("master", [Setting(0.5f)]),
            new GameSettingSource("override", [Setting(0f)])], TestContext.Current.CancellationToken);
        var samples = new float[66];
        samples[0] = 1;
        samples[33] = 1;
        samples[32] = 0.5f;
        samples[65] = 0.5f;
        var timeline = LipSpeechFixture.Wrap(0, samples);
        var playback = new ActorSpeechPlayback(1, timeline, resolution, CreateRig(), 30, TestContext.Current.CancellationToken);
        Array.Clear(samples);
        var frame = playback.Sample(1, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        Assert.Same(resolution, playback.SpeechDelay);
        Assert.Equal("override", playback.SpeechDelay.Winner!.SourceName);
        Assert.Single(playback.SpeechDelay.Overridden);
        Assert.Equal(new Vector3(0, 0, -0.5f), frame.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(0.5f, frame.HeadTransformWeights.Span[2]);
        Assert.Empty(frame.UnappliedChannels);
    }

    [Fact]
    public void MissingOrNegativeSettingDoesNotInventPreviewTiming()
    {
        var missing = SpeechDelayResolver.Resolve([], TestContext.Current.CancellationToken);
        var rig = CreateRig();
        var timeline = LipSpeechFixture.Blank(0, 1);
        Assert.Throws<InvalidOperationException>(() => new ActorSpeechPlayback(1, timeline, missing, rig, 30));
        Assert.Throws<NotSupportedException>(() => new ActorSpeechPlayback(1, timeline, Delay(-0.1f), rig, 30));
    }

    private static ActorSpeechRig CreateRig() => ActorSpeechRig.Create([SpeechRigFixture.Head()],
        FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

    private static GameSettingRecord Setting(float value) => new()
    {
        EditorId = SpeechDelayResolver.EditorId, ValueType = GameSettingType.Float, FloatValue = value
    };

    private static SpeechDelayResolution Delay(float value) => SpeechDelayResolver.Resolve(
        [new GameSettingSource("original", [Setting(value)])], TestContext.Current.CancellationToken);
}
