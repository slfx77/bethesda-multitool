using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the .anm reader and sampler (BoS level plan, slice S9c) on <see cref="BosAnimationFixture" />:
///     the layout read through the header pointers, the key stream, the sound tables, every refusal the verifier asked for,
///     the streaming-tail mode, and the channels at frames 0, 7 and 7.5. Every expected value was computed independently
///     (S9c scratch/scripts/synthetic_expect.py: the verifier's parser for the layout, the investigator's exact-rational
///     decoder for the channels), never read back from the code under test.
/// </summary>
public sealed class BosAnimationTests
{
    private const double Tolerance = 1e-12;

    /// <summary>
    ///     ⚑ "Walk" (316 bytes): n 3, duration 30, the tables at 0x60 / 0x70 / 0x90 through +0x10 / +0x0C / +0x08, depths
    ///     (0, 1, 1), the offsets and initial poses as written, w stored first; keys (frame, bone, kind): (0, 0, position
    ///     s16 512 0 -256), (0, 1, rotation s8 0 0 0 64), (7, 0, position s8 -16 32 0), (7, 2, rotation s16 0 1024 0 0); the
    ///     stream from 186 to 217 (the FF 7F included), the 40-byte block, the names at 260 ("step"), the keys at 284 (one),
    ///     the animation ending at 316; sound class 7, mode 2.
    /// </summary>
    [Fact]
    public void Walk_ParsesThroughTheHeaderPointers()
    {
        var bytes = BosAnimationFixture.Build(BosAnimationFixture.Walk);
        Assert.Equal(316, bytes.Length);

        Assert.True(BosAnimation.TryParse(bytes, "walk", BosAnimationTail.None, out var animation, out var error), error);
        Assert.Equal((3, 30), (animation.BoneCount, animation.Duration));
        Assert.Equal((0x90, 0x70, 0x60), (animation.InitialPoseAt, animation.OffsetsAt, animation.DepthsAt));
        Assert.Equal([0, 1, 1], animation.Depths);
        Assert.Equal(1, animation.MaximumDepth);
        Assert.Equal(new BosAnimationOffset(64, 0, -64, 0), animation.Offsets[2]);
        Assert.Equal(new BosAnimationBonePose(0, 128, 0, 2896, 0, 0, 2896), animation.InitialPose[1]);
        Assert.Equal(
        [
            new BosAnimationKey(0, 0, false, false, 512, 0, -256, 0),
            new BosAnimationKey(0, 1, true, true, 0, 0, 0, 64),
            new BosAnimationKey(7, 0, false, true, -16, 32, 0, 0),
            new BosAnimationKey(7, 2, true, false, 0, 1024, 0, 0)
        ], animation.Keys);
        Assert.Equal((186, 217, 316, 0), (animation.StreamOffset, animation.StreamEnd, animation.End, animation.TailLength));
        Assert.Equal((7, false), (animation.LastKeyFrame, animation.IsStatic));
        Assert.Equal((260, 284, 1), (animation.SoundNamesAt, animation.SoundKeysAt, animation.SoundKeyCount));
        Assert.Equal(["step"], animation.SoundNames);
        Assert.Equal(((byte)7, (byte)2), (animation.SoundClass, animation.SoundMode));
        Assert.True(animation.HasSoundTables);
    }

    /// <summary>
    ///     ⚑ Channels (units, rotation w first): frame 0 keeps the initial values (bone 0 at (1, 0, 2), bone 1 turned
    ///     (0.70703125, 0, 0, 0.70703125)); frame 7 integrates bone 0's s16 velocity for 7 frames at 1/512 to (8, 0, -1.5)
    ///     and bone 1's z at 2^-17 to 0.71044921875; frame 7.5 extrapolates bone 0's new s8 velocity to (7.984375, 0.03125,
    ///     -1.5), bone 1's z to 0.710693359375 and bone 2's x to 0.00390625. ⛔ Rivals written out: a 1/256 position unit
    ///     would put bone 0 at x 15 at frame 7, a 2^-16 rotation unit bone 1's z at 0.7138671875.
    /// </summary>
    [Fact]
    public void Sampler_IntegratesEachKeyThenExtrapolatesItsVelocity()
    {
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(BosAnimationFixture.Walk), "walk");

        var zero = BosAnimationSampler.Sample(animation, 0);
        AssertChannels(new BosAnimationChannels(1, 0, 2, 1, 0, 0, 0), zero.Bones[0]);
        AssertChannels(new BosAnimationChannels(0, 2, 0, 0.70703125, 0, 0, 0.70703125), zero.Bones[1]);
        AssertChannels(new BosAnimationChannels(-1, 0, 0, 1, 0, 0, 0), zero.Bones[2]);

        var seven = BosAnimationSampler.Sample(animation, 7);
        AssertChannels(new BosAnimationChannels(8, 0, -1.5, 1, 0, 0, 0), seven.Bones[0]);
        AssertChannels(new BosAnimationChannels(0, 2, 0, 0.70703125, 0, 0, 0.71044921875), seven.Bones[1]);
        AssertChannels(new BosAnimationChannels(-1, 0, 0, 1, 0, 0, 0), seven.Bones[2]);
        Assert.NotEqual(15.0, seven.Bones[0].X);
        Assert.NotEqual(0.7138671875, seven.Bones[1].QZ);

        var half = BosAnimationSampler.Sample(animation, 7.5);
        AssertChannels(new BosAnimationChannels(7.984375, 0.03125, -1.5, 1, 0, 0, 0), half.Bones[0]);
        AssertChannels(new BosAnimationChannels(0, 2, 0, 0.70703125, 0, 0, 0.710693359375), half.Bones[1]);
        AssertChannels(new BosAnimationChannels(-1, 0, 0, 1, 0.00390625, 0, 0), half.Bones[2]);
        Assert.False(half.ReachesTerminator);
    }

    /// <summary>
    ///     The terminator lies 255 frames past the last key (7): frame 261.5 samples as asked; frames 262 and 300 reach
    ///     it and sample frame 262, the channels just before the misread bone-63 key; a negative frame is refused.
    /// </summary>
    [Fact]
    public void Sampler_StopsAtTheTerminatorsReach()
    {
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(BosAnimationFixture.Walk), "walk");

        var before = BosAnimationSampler.Sample(animation, 261.5);
        Assert.Equal((261.5, false), (before.SampledFrame, before.ReachesTerminator));
        var at = BosAnimationSampler.Sample(animation, 262);
        var past = BosAnimationSampler.Sample(animation, 300);
        Assert.Equal((262.0, true), (at.SampledFrame, at.ReachesTerminator));
        Assert.Equal((262.0, true), (past.SampledFrame, past.ReachesTerminator));
        Assert.Equal(at.Bones, past.Bones);
        Assert.Throws<ArgumentOutOfRangeException>(() => BosAnimationSampler.Sample(animation, -1));
    }

    /// <summary>
    ///     The census net: n 1..64 and the three pointers inside [0x40, length). ⛔ n 0, a pointer at 0x3C, a pointer at
    ///     the length and a 0x5F-byte section are not candidates.
    /// </summary>
    [Fact]
    public void IsCandidate_IsTheCensusNet()
    {
        var bytes = BosAnimationFixture.Build(BosAnimationFixture.Walk);
        Assert.True(BosAnimation.IsCandidate(bytes, bytes.Length));
        Assert.False(BosAnimation.IsCandidate(With(bytes, 0, 0), bytes.Length));
        Assert.False(BosAnimation.IsCandidate(With(bytes, 0x10, 0x3C), bytes.Length));
        Assert.False(BosAnimation.IsCandidate(With(bytes, 0x08, (uint)bytes.Length), bytes.Length));
        Assert.False(BosAnimation.IsCandidate(bytes, 0x5F));
    }

    /// <summary>
    ///     ⚑ A streaming section: the animation then 2,048 zero bytes and four bytes of other data. Strict parsing refuses it
    ///     (the animation ends at 316); the streaming mode keeps the 2,052-byte tail and asks nothing of it.
    /// </summary>
    [Fact]
    public void StreamingTail_KeepsWhatFollowsTheAnimation()
    {
        var animation = BosAnimationFixture.Build(BosAnimationFixture.Walk);
        var section = new byte[animation.Length + 2048 + 4];
        animation.CopyTo(section, 0);
        section[^1] = 0x5A;

        Assert.False(BosAnimation.TryParse(section, "t", BosAnimationTail.None, out _, out var error));
        Assert.Contains("ends at 316, not at the section's end 2368", error, StringComparison.Ordinal);
        Assert.True(BosAnimation.TryParse(section, "t", BosAnimationTail.Streaming, out var streamed, out error), error);
        Assert.Equal((316, 2052), (streamed.End, streamed.TailLength));
    }

    /// <summary>⛔ Every refusal the reports name, each on one changed byte or word of a section that parses.</summary>
    [Fact]
    public void Refusals_NameTheRuleBroken()
    {
        var walk = BosAnimationFixture.Build(BosAnimationFixture.Walk);
        var depths = BosAnimationFixture.Build(BosAnimationFixture.DepthStack);
        Assert.True(BosAnimation.TryParse(depths, "depths", BosAnimationTail.None, out _, out var ok), ok);

        AssertRefused(With(walk, 0, 0), "bone count 0 is not 1 to 64");
        AssertRefused(With(walk, 0, 65), "bone count 65 is not 1 to 64");
        AssertRefused(With(walk, 4, unchecked((uint)-1)), "duration -1 is negative");
        AssertRefused(With(walk, 0x10, 0x61), "are not at 96, 112 and 144");
        AssertRefused(Set(walk, 0x63, 1), "padding between the tables is not zero");
        AssertRefused(Set(walk, 0x40, 1), "runtime header byte in 0x40..0x5F is not zero");
        AssertRefused(Set(walk, 0x60, 1), "bone 0's depth is 1, not 0");
        AssertRefused(Set(depths, 0x62, 3), "bone 2's depth 3 after bone 1's 1");
        AssertRefused(Set(walk, 0x61, 0xFF), "bone 1's depth -1 after bone 0's 0");
        AssertRefused(Set(walk, 0xBB, 0x03), "names bone 3 of an animation of 3 bones");
        AssertRefused(depths.AsSpan(0, depths.Length - 4).ToArray(), "key stream runs past the section's end at 200");
        AssertRefused(Set(walk, 0xD9, 1), "stream padding after 217 is not zero");
        AssertRefused(With(walk, 0x34, 264), "sound names at 264 are not at the padded stream's end 220 + 0x28");
        AssertRefused(With(walk, 0x38, 0), "one sound table is named without the other");
        AssertRefused(With(walk, 0x38, 260), "sound keys at 260 start before the names end at 276");
        AssertRefused(With(walk, 0x104, 5000), "is not a NUL-terminated string of the section");
        AssertRefused(walk.Concat(new byte[4]).ToArray(), "ends at 316, not at the section's end 320");
    }

    private static void AssertRefused(byte[] section, string reason)
    {
        Assert.False(BosAnimation.TryParse(section, "x", BosAnimationTail.None, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    private static void AssertChannels(BosAnimationChannels expected, BosAnimationChannels actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Z, actual.Z, Tolerance);
        Assert.Equal(expected.W, actual.W, Tolerance);
        Assert.Equal(expected.QX, actual.QX, Tolerance);
        Assert.Equal(expected.QY, actual.QY, Tolerance);
        Assert.Equal(expected.QZ, actual.QZ, Tolerance);
    }

    private static byte[] With(byte[] section, int at, uint value)
    {
        var copy = section.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(at), value);
        return copy;
    }

    private static byte[] Set(byte[] section, int at, byte value)
    {
        var copy = section.ToArray();
        copy[at] = value;
        return copy;
    }
}
