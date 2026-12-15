using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     <see cref="BosXboxStream" /> over synthetic streams (<see cref="BosXboxStreamFixture" />): the channels its
///     block headers give, the rate of the slot each plays in, the extent the game plays, and what it refuses.
/// </summary>
public sealed class BosXboxStreamTests
{
    /// <summary>
    ///     A mono stream plays at 24,000 Hz, not the 22,050 its slot is created with, and to the last whole 72 bytes:
    ///     20,480 bytes are 284 units, so 568 blocks of 64 samples, the zero tail included.
    /// </summary>
    [Fact]
    public void AMonoStream_IsReadAsTheGamePlaysIt()
    {
        var section = BosXboxStreamFixture.Stream(512, 1000);

        Assert.True(BosXboxStream.TryRead(section, "speech.va1", out var stream, out var error), error);

        Assert.Equal((1, 24000, 24000.0, 568 * 64), (stream.Channels, stream.SampleRate, stream.ExactSampleRate,
            stream.FrameCount));
        Assert.Null(stream.Loops);
        Assert.Equal("Xbox ADPCM stream, no header", stream.Form);
        var samples = stream.Decode(TestContext.Current.CancellationToken);
        Assert.Equal(568 * 64, samples.Length);
        Assert.All(samples[..(512 * 64)], static sample => Assert.Equal(1000, sample));
        Assert.All(samples[(512 * 64)..], static sample => Assert.Equal(0, sample));
    }

    /// <summary>A stereo stream plays at 48,000 Hz with the first header's side, the left, first.</summary>
    [Fact]
    public void AStereoStream_IsReadLeftFirst()
    {
        var section = BosXboxStreamFixture.Stream(256, 1000, -2000);

        Assert.True(BosXboxStream.TryRead(section, "music.va1", out var stream, out var error), error);

        Assert.Equal((2, 48000, 284 * 64), (stream.Channels, stream.SampleRate, stream.FrameCount));
        var samples = stream.Decode(TestContext.Current.CancellationToken);
        Assert.Equal((1000, -2000), ((int)samples[0], (int)samples[1]));
        Assert.Equal((1000, -2000), ((int)samples[256 * 64 * 2 - 2], (int)samples[256 * 64 * 2 - 1]));
        Assert.Equal(0, samples[256 * 64 * 2]);
        var wave = stream.ToWave(TestContext.Current.CancellationToken);
        Assert.Equal((2, 48000, 284 * 64 * 4), ((int)BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)),
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40))));
    }

    /// <summary>
    ///     Refused, each one change away from a stream: zeros, which both layouts fit; a voice bank by its name; a
    ///     section shorter than a read of the disc; a step index of 89 and a nonzero fourth byte in the second block.
    /// </summary>
    [Fact]
    public void WhatIsNotOneStream_IsRefusedByItsHead()
    {
        var step = BosXboxStreamFixture.Stream(512, 1000);
        step[36 + 2] = 89;
        var reserved = BosXboxStreamFixture.Stream(512, 1000);
        reserved[36 + 3] = 1;
        var highest = BosXboxStreamFixture.Stream(512, 1000);
        highest[36 + 2] = 88;

        Assert.False(IsHead(new byte[20480], "#11111111"));
        Assert.False(IsHead(BosXboxStreamFixture.Stream(512, 1000), "bar.vat"));
        Assert.False(IsHead(BosXboxStreamFixture.Stream(512, 1000)[..2047], "#11111111"));
        Assert.True(IsHead(BosXboxStreamFixture.Stream(512, 1000)[..2048], "#11111111"));
        Assert.False(IsHead(step, "#11111111"));
        Assert.False(IsHead(reserved, "#11111111"));
        Assert.True(IsHead(highest, "#11111111"));
    }

    /// <summary>
    ///     A bad header past the first 16,384 bytes passes the head and is refused when the section is read.
    /// </summary>
    [Fact]
    public void ABadHeaderPastTheHead_IsRefusedWhenRead()
    {
        var section = BosXboxStreamFixture.Stream(512, 1000);
        section[36 * 460 + 2] = 89;

        Assert.True(IsHead(section, "speech.va1"));
        Assert.False(BosXboxStream.TryRead(section, "speech.va1", out _, out var error));
        Assert.Contains("speech.va1", error, StringComparison.Ordinal);
        Assert.Null(BosClumpSound.TryRead(section, "speech.va1"));
    }

    /// <summary>
    ///     A stream whose opening fits both layouts is told by its later blocks, as the disc's movie trailer is. Here
    ///     the bytes a stereo reading takes for the right side's step index and zero byte hold for 5,040 bytes.
    /// </summary>
    [Fact]
    public void AnOpeningBothLayoutsFit_IsToldByLaterBlocks()
    {
        var section = BosXboxStreamFixture.Stream(512, 1000);
        for (var at = 0; at < 70 * 72; at += 72)
        {
            section[at + 6] = 0;
            section[at + 7] = 0;
        }

        Assert.False(BosXboxStream.IsHead(section.AsSpan(0, 4096), 4096, "trailer.va1"));
        Assert.True(IsHead(section, "trailer.va1"));
        Assert.True(BosXboxStream.TryRead(section, "trailer.va1", out var stream, out var error), error);
        Assert.Equal((1, 568 * 64), (stream.Channels, stream.FrameCount));
    }

    /// <summary>Neither console's stream is taken for the other's, and the base class finds the right reader.</summary>
    [Fact]
    public void TheTwoConsolesStreams_AreToldApart()
    {
        var xbox = BosXboxStreamFixture.Stream(512, 1000);
        var ps2 = BosPs2SoundFixture.Mono(400, 1);

        Assert.False(BosPs2Sound.IsHead(xbox, xbox.Length, "a.va1"));
        Assert.False(BosXboxStream.IsHead(ps2, ps2.Length, "a.va1"));
        Assert.IsType<BosXboxStream>(BosClumpSound.TryRead(xbox, "a.va1"));
        Assert.IsType<BosPs2Sound>(BosClumpSound.TryRead(ps2, "a.va1"));
        Assert.Null(BosClumpSound.TryRead("not a sound"u8.ToArray(), "a.va1"));
    }

    private static bool IsHead(byte[] section, string name)
    {
        return BosXboxStream.IsHead(section.AsSpan(0, Math.Min(section.Length, BosClumpSound.HeadLength)),
            section.Length, name);
    }
}
