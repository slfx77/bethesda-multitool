using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     <see cref="BosVoiceLineSound" /> over the hand-built sounds of <see cref="BosPs2SoundFixture" /> and
///     <see cref="BosXboxStreamFixture" />: each console's line, the order the two readings are tried in, and what is
///     no line. Expected samples are spelled out from the fixtures' own rules.
/// </summary>
public sealed class BosVoiceLineSoundTests
{
    private const string Name = "Ruby_02.vag";

    /// <summary>A PS2 line plays to its end mark at the module's pitch; its tail of zeros is no part of it.</summary>
    [Fact]
    public void APs2LinePlaysToItsEndMark()
    {
        var line = Ps2Line(3);

        Assert.True(BosVoiceLineSound.IsHead(line, line.Length, Name));
        Assert.True(BosVoiceLineSound.TryRead(line, Name, out var sound, out var error), error);

        Assert.Equal((1, 23977, 3 * 28, (bool?)false),
            (sound.Channels, sound.SampleRate, sound.FrameCount, sound.Loops));
        Assert.Equal(23976.5625, sound.ExactSampleRate);
        Assert.Equal(Enumerable.Repeat((short)(2 * 4096), 3 * 28), sound.Decode(TestContext.Current.CancellationToken));
    }

    /// <summary>An Xbox line plays whole, its silent tail included, at 24,000 Hz.</summary>
    [Fact]
    public void AnXboxLinePlaysWhole()
    {
        var line = BosXboxStreamFixture.Stream(56, 500)[..2048];

        Assert.True(BosVoiceLineSound.IsHead(line, line.Length, Name));
        Assert.True(BosVoiceLineSound.TryRead(line, Name, out var sound, out var error), error);

        // 2,048 bytes hold 28 whole units of 72 bytes, which is 56 blocks of 64 samples.
        Assert.Equal((1, 24000, 56 * 64, (bool?)null),
            (sound.Channels, sound.SampleRate, sound.FrameCount, sound.Loops));
        Assert.Equal(Enumerable.Repeat((short)500, 56 * 64), sound.Decode(TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Blocks that both consoles could have written are a PS2 line when an end mark closes them. Without the mark
    ///     the same bytes are an Xbox line.
    /// </summary>
    [Fact]
    public void TheEndMarkDecidesBetweenTheTwoReadings()
    {
        var line = new byte[2048];
        Assert.True(BosVoiceLineSound.TryRead([.. line], Name, out var xbox, out _));

        line[10 * 16 + 1] = 7;
        Assert.True(BosVoiceLineSound.TryRead(line, Name, out var ps2, out _));

        Assert.Equal((24000, 56 * 64), (xbox.SampleRate, xbox.FrameCount));
        Assert.Equal((23977, 10 * 28), (ps2.SampleRate, ps2.FrameCount));
    }

    /// <summary>
    ///     A clump's sound reader takes a <c>.vag</c> entry as a line before anything else, and leaves a <c>VAGp</c>
    ///     file under that name to its own reader.
    /// </summary>
    [Fact]
    public void TheClumpReaderTriesALineFirstAndKeepsVagFiles()
    {
        var line = BosClumpSound.TryRead(Ps2Line(2), Name);
        var file = BosClumpSound.TryRead(BosPs2SoundFixture.Vag(22050, 2, 3), Name);

        Assert.IsType<BosVoiceLineSound>(line);
        Assert.Equal(22050, Assert.IsType<BosPs2Sound>(file).SampleRate);
        Assert.True(BosClumpSound.IsHead(Ps2Line(2), 2048, Name));
    }

    /// <summary>
    ///     A line that is a RIFF WAVE in Xbox ADPCM, as two of the Xbox disc's recordings are, plays at its header's
    ///     rate. Near miss: the same header stating PCM.
    /// </summary>
    [Fact]
    public void ARiffLinePlaysByItsHeader()
    {
        var blocks = BosXboxStreamFixture.Stream(3, -700)[..(3 * 36)];
        var riff = Riff(0x0069, blocks);

        Assert.True(BosVoiceLineSound.IsHead(riff, riff.Length, Name));
        Assert.True(BosVoiceLineSound.TryRead(riff, Name, out var sound, out var error), error);

        Assert.Equal((1, 22050, 3 * 64), (sound.Channels, sound.SampleRate, sound.FrameCount));
        Assert.Equal(Enumerable.Repeat((short)-700, 3 * 64), sound.Decode(TestContext.Current.CancellationToken));
        Assert.False(BosVoiceLineSound.IsHead(Riff(1, blocks), riff.Length, Name));
        Assert.False(BosVoiceLineSound.TryRead(Riff(1, blocks), Name, out _, out _));
    }

    /// <summary>
    ///     Near misses: another name, a length that is no whole unit, an empty entry, and bytes that are neither
    ///     console's blocks, as the PS2 disc's one unreadable recording opens.
    /// </summary>
    [Fact]
    public void AnythingElseIsNoLine()
    {
        var line = Ps2Line(3);

        // Filter 9 is none of the SPU2's, and an Xbox block's fourth byte is zero.
        var other = new byte[2048];
        other[0] = 0x90;
        other[3] = 1;

        Refused(line, "Ruby_02.anm");
        Refused(line[..2032], Name);
        Refused([], Name);
        Refused(other, Name);

        static void Refused(byte[] bytes, string name)
        {
            Assert.False(BosVoiceLineSound.IsHead(bytes, bytes.Length, name));
            Assert.False(BosVoiceLineSound.TryRead(bytes, name, out _, out var error));
            Assert.Contains(name, error, StringComparison.Ordinal);
        }
    }

    /// <summary>The 48-byte header those lines carry, a 20-byte <c>fmt </c> chunk, then the data.</summary>
    private static byte[] Riff(short format, byte[] data)
    {
        var riff = new byte[48 + data.Length];
        "RIFF"u8.CopyTo(riff);
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(4), riff.Length - 8);
        "WAVEfmt "u8.CopyTo(riff.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(16), 20);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(20), format);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(24), 22050);
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(28), 12403);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(32), 36);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(34), 4);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(36), 2);
        BinaryPrimitives.WriteInt16LittleEndian(riff.AsSpan(38), 64);
        "data"u8.CopyTo(riff.AsSpan(40));
        BinaryPrimitives.WriteInt32LittleEndian(riff.AsSpan(44), data.Length);
        data.CopyTo(riff, 48);
        return riff;
    }

    /// <summary>Blocks of nibble 2, which decode to 8,192, the end mark, then zeros to a whole unit.</summary>
    private static byte[] Ps2Line(int audible)
    {
        var line = new byte[2048];
        for (var block = 0; block < audible; block++)
        {
            BosPs2SoundFixture.Block(2).CopyTo(line, block * 16);
        }

        BosPs2SoundFixture.Block(0, 7).CopyTo(line, audible * 16);
        return line;
    }
}
