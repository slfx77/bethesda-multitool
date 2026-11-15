// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Checks the exact SSE idle identity tuple; original-source integration is covered by the retail tests.</summary>
public sealed class SkyrimSeFrozenIdleQualificationTests
{
    private const string _graphSha256 = "e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9";
    private const string _maleSha256 = "18acc5a60644a5a9d3b10c6bfa1d35ce891c7687869084893ab1cc602433c18c";
    private const string _femaleSha256 = "2a6884e58c6db44c42c710c88476abd88b0fb5847fc2e8e20ac6f0457432e935";
    private const float _duration = 9.133333206176758f;

    /// <summary>Both original animation identities share the independently decoded SSE graph and sole trigger tuple.</summary>
    [Fact]
    public void ExactMaleAndFemaleSourceTuplesQualify()
    {
        var clip = Clip();
        var trigger = new Havok2010ClipTrigger(-2, 2, null, true, false, false);
        var triggers = new Havok2010ClipTriggerArray(new(2, 4320), [trigger]);
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(
            _graphSha256, _maleSha256, clip, triggers, _duration, "PickNewIdle"));
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(
            _graphSha256, _femaleSha256, clip, triggers, _duration, "PickNewIdle"));
    }

    /// <summary>Independent source, pointer, event and timing changes cannot borrow the exact original qualification.</summary>
    /// <param name="change">One source identity or authored field changed independently of the accepted tuple.</param>
    [Theory]
    [InlineData("graph")]
    [InlineData("animation")]
    [InlineData("section")]
    [InlineData("clip")]
    [InlineData("trigger-pointer")]
    [InlineData("array-section")]
    [InlineData("array")]
    [InlineData("event-name")]
    [InlineData("event-id")]
    [InlineData("time")]
    [InlineData("payload")]
    [InlineData("relative")]
    [InlineData("acyclic")]
    [InlineData("annotation")]
    [InlineData("crop-start")]
    [InlineData("crop-end")]
    [InlineData("duration")]
    [InlineData("extra-trigger")]
    [InlineData("missing-trigger")]
    [InlineData("legacy-animation")]
    public void IndependentNearMissesRemainRefused(string change)
    {
        var clip = Clip();
        var trigger = new Havok2010ClipTrigger(-2, 2, null, true, false, false);
        var triggers = new Havok2010ClipTriggerArray(new(2, 4320), [trigger]);
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(
            _graphSha256, _maleSha256, clip, triggers, _duration, "PickNewIdle"));

        var changedClip = clip with
        {
            Address = new(change == "section" ? 1 : 2, change == "clip" ? 4001 : 4000),
            Triggers = change == "trigger-pointer" ? new Havok2010Address(2, 4321) : clip.Triggers,
            CropStartAmountLocalTime = change == "crop-start" ? .1f : 0,
            CropEndAmountLocalTime = change == "crop-end" ? .1f : 0
        };
        var changedTrigger = trigger with
        {
            EventId = change == "event-id" ? 3 : 2,
            LocalTime = change == "time" ? -1 : -2,
            Payload = change == "payload" ? new Havok2010Address(2, 5000) : null,
            RelativeToEndOfClip = change != "relative",
            Acyclic = change == "acyclic",
            IsAnnotation = change == "annotation"
        };
        var changedTriggers = triggers with
        {
            Address = new(change == "array-section" ? 1 : 2, change == "array" ? 4321 : 4320),
            Triggers = [changedTrigger]
        };
        if (change == "extra-trigger")
        {
            changedTriggers = changedTriggers with { Triggers = [trigger, trigger] };
        }
        else if (change == "missing-trigger")
        {
            changedTriggers = changedTriggers with { Triggers = [] };
        }
        var animation = change switch
        {
            "animation" => "0" + _maleSha256[1..],
            "legacy-animation" => "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89",
            _ => _maleSha256
        };
        Assert.False(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(
            change == "graph" ? "0" + _graphSha256[1..] : _graphSha256,
            animation, changedClip, changedTriggers, change == "duration" ? 10 : _duration,
            change == "event-name" ? "Other" : "PickNewIdle"));
    }

    /// <summary>Creates the admitted unit-speed SSE clip fields using the original virtual-object and trigger-array identities.</summary>
    /// <returns>A detached test record; supplied hashes exercise the matcher, not source-byte acquisition.</returns>
    private static Havok2010ClipGenerator Clip() =>
        new(new(2, 4000), null, "Idle", @"Animations\male\MT_Idle.HKX", new(2, 4320),
            0, 0, 0, 1, 0, 0, -1, 1, 0);
}
