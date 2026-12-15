using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>The header of a Wwise sound, over hand-built files (<see cref="WwiseFixture" />).</summary>
public sealed class WwiseSoundTests
{
    /// <summary>
    ///     Wwise's two tags at their lengths are claimed. Near misses: the same tags at another length (0xFFFE at 40
    ///     bytes is the standard's extensible format), another tag, a chunk before the format, and a cut head.
    /// </summary>
    [Fact]
    public void OnlyWwisesTwoFormsAreClaimed()
    {
        var vorbis = WwiseFixture.Vorbis(1, 576, 0, [0], [1]);
        var pcm = WwiseFixture.Pcm(2, 48_000, 10);
        Assert.True(WwiseSound.IsWwise(vorbis));
        Assert.True(WwiseSound.IsWwise(pcm));
        Assert.True(WwiseSound.IsWwise(pcm.AsSpan(0, 22)));

        Assert.False(WwiseSound.IsWwise(pcm.AsSpan(0, 21)));
        Assert.False(WwiseSound.IsWwise([]));
        Assert.False(WwiseSound.IsWwise(WwiseFixture.Riff(("fmt ", Tagged(0xFFFE, 40)), ("data", [0, 0]))));
        Assert.False(WwiseSound.IsWwise(WwiseFixture.Riff(("fmt ", Tagged(0xFFFF, 24)), ("data", [0, 0]))));
        Assert.False(WwiseSound.IsWwise(WwiseFixture.Riff(("fmt ", Tagged(1, 24)), ("data", [0, 0]))));
        Assert.False(WwiseSound.IsWwise(WwiseFixture.Riff(("JUNK", [0, 0]), ("fmt ", Tagged(0xFFFF, 66)))));
    }

    /// <summary>A Vorbis sound states its frames; the setup packet follows the seek table, then the packets.</summary>
    [Fact]
    public void AVorbisSoundReadsItsHeaderAndItsPackets()
    {
        var sound = WwiseSound.Read(WwiseFixture.Vorbis(2, 2_076, 100, [0], [1, 7], [1], [4]), "0000487f.wem");

        Assert.Equal((true, 2, 48_000, 2_076L, 100), (sound.IsVorbis, sound.Channels, sound.SampleRate,
            sound.FrameCount, sound.FramesToDrop));
        Assert.Equal((8, 11, 6L), (sound.ShortBlockPower, sound.LongBlockPower, sound.SetupOffset));
        Assert.Equal((0.04325, 8_304L), (sound.DurationSeconds, sound.PcmLength));
        Assert.Equal(WwiseFixture.Setup(2), sound.SetupPacket().ToArray());
        Assert.Equal((byte[])[0], sound.PacketAt(sound.FirstPacketOffset, out var second).ToArray());
        Assert.Equal((byte[])[1, 7], sound.PacketAt(second, out _).ToArray());
    }

    /// <summary>A PCM sound is its data chunk, whatever lies before it.</summary>
    [Fact]
    public void APcmSoundIsItsDataChunk()
    {
        var sound = WwiseSound.Read(WwiseFixture.Pcm(2, 44_100, 50), "1.wem");

        Assert.Equal((false, 2, 44_100, 50L, 200L), (sound.IsVorbis, sound.Channels, sound.SampleRate,
            sound.FrameCount, sound.PcmLength));
        Assert.Equal(WwiseFixture.PcmData(100), sound.Data.ToArray());
    }

    /// <summary>
    ///     A file that does not add up is refused with its name: no Wwise file, no whole data, no whole frames.
    /// </summary>
    [Fact]
    public void ABrokenFileIsRefusedWithItsReason()
    {
        var vorbis = WwiseFixture.Vorbis(1, 576, 0, [0], [1]);
        AssertRefused("'x.wem' is not a Wwise sound.", "RIFF"u8.ToArray());
        AssertRefused("'x.wem' has no whole data chunk.", vorbis[..^1]);
        AssertRefused("'x.wem' has no whole data chunk.", WwiseFixture.Riff(("fmt ", Tagged(0xFFFF, 66))));
        AssertRefused("states 0 channels", Changed(vorbis, 22, 0));
        AssertRefused("0 frames", WwiseFixture.Vorbis(1, 0, 0, [0]));
        AssertRefused("2^5", Changed(vorbis, 20 + 64, 5));
        AssertRefused("2^14", Changed(vorbis, 20 + 65, 14));
        AssertRefused("8-bit PCM", WwiseFixture.Pcm(1, 48_000, 10, 8));
        AssertRefused("6 bytes of 16-bit PCM for 2 channels", WwiseFixture.Riff(
            ("fmt ", WwiseFixture.Pcm(2, 48_000, 1)[20..44]), ("data", new byte[6])));
    }

    /// <summary>A packet is whole and not empty, and the setup packet ends where the audio begins.</summary>
    [Fact]
    public void ABrokenPacketIsRefused()
    {
        var sound = WwiseSound.Read(WwiseFixture.Vorbis(1, 576, 0, [0], [1]), "x.wem");
        var length = sound.Data.Length;
        Assert.Throws<InvalidDataException>(() => sound.PacketAt(length, out _).Length);
        Assert.Throws<InvalidDataException>(() => sound.PacketAt(length - 1, out _).Length);
        Assert.Throws<InvalidDataException>(() => sound.PacketAt(length - 2, out _).Length);

        var empty = WwiseSound.Read(WwiseFixture.Vorbis(1, 576, 0, [], [1]), "x.wem");
        Assert.Throws<InvalidDataException>(() => empty.PacketAt(empty.FirstPacketOffset, out _).Length);

        var moved = WwiseFixture.Vorbis(1, 576, 0, [0], [1]);
        moved[20 + 44]++;
        var shifted = WwiseSound.Read(moved, "x.wem");
        Assert.Throws<InvalidDataException>(() => shifted.SetupPacket().Length);
    }

    private static void AssertRefused(string reason, byte[] bytes)
    {
        var refused = Assert.Throws<InvalidDataException>(() => WwiseSound.Read(bytes, "x.wem"));
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
    }

    private static byte[] Changed(byte[] bytes, int offset, byte value)
    {
        var changed = (byte[])bytes.Clone();
        changed[offset] = value;
        return changed;
    }

    private static byte[] Tagged(int tag, int length)
    {
        var format = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(format, (ushort)tag);
        return format;
    }
}
