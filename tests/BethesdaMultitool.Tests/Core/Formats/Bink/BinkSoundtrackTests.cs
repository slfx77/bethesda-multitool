using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Utils;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Checks how a Bink movie's sound packets are read, on movies built by hand. The packets hold zero bytes, which
///     both codings decode to silence, so the sizes are what FFmpeg's part of the checks can tell.
/// </summary>
public sealed class BinkSoundtrackTests
{
    private const uint OlderStereo = BinkMediaFixture.StereoTrackDescriptor;
    private const uint NewerStereo = 0x7000AC44;

    /// <summary>The PCM bytes of one stereo block: 1,920 samples a channel.</summary>
    private const int Block = 7680;

    private static readonly byte[] Lumas = [0x50, 128, 16];

    /// <summary>The declared sizes add up, and FFmpeg's whole blocks are cut where the last one ends.</summary>
    /// <param name="descriptor">The track word.</param>
    /// <param name="blockLength">The length of one coded block of zero bytes in that coding.</param>
    [Theory]
    [InlineData(OlderStereo, 356)]
    [InlineData(NewerStereo, 388)]
    public async Task DecodePcm_GivesTheDeclaredSize(uint descriptor, int blockLength)
    {
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        var bytes = Movie(descriptor, Packet(2 * Block, 2 * blockLength), [], Packet(Block / 2, blockLength));
        var movie = BinkFile.Parse(bytes, "sound.bik");

        var sound = BinkSoundtrack.Inspect(movie, 0, token);
        var pcm = await BinkSoundtrack.DecodePcmAsync(movie, sound, token);

        Assert.Equal(new BinkSound(0, 19_200), sound);
        Assert.Equal(new byte[19_200], pcm);
        var wave = await BinkSoundtrack.DecodeAsync(bytes, "sound.bik", token);
        Assert.Equal(44 + 19_200, wave.Length);
        Assert.Equal(44_100, BitConverter.ToInt32(wave, 24));
        Assert.Equal(2, BitConverter.ToInt16(wave, 22));
    }

    /// <summary>The second track's packets are read past the first one's.</summary>
    [Fact]
    public void Inspect_SecondTrack_ReadsItsOwnPackets()
    {
        var movie = BinkFile.Parse(BinkMediaFixture.Create(Lumas, audioTracks: 2, descriptor: NewerStereo,
            sounds: [[Packet(Block, 12), [], []], [Packet(3 * Block, 8), Packet(Block, 4), []]]), "two.bik");

        Assert.Equal(new BinkSound(0, Block), BinkSoundtrack.Inspect(movie, 0, CancellationToken.None));
        Assert.Equal(new BinkSound(1, 4 * Block), BinkSoundtrack.Inspect(movie, 1, CancellationToken.None));
    }

    /// <summary>A coding or a rate that no game uses is refused with its facts, and decoding it throws them.</summary>
    /// <param name="descriptor">The track word.</param>
    /// <param name="rate">The rate the reason names.</param>
    [Theory]
    [InlineData(0x6000AC44, "44100 Hz")]
    [InlineData(0x70002B11, "11025 Hz")]
    public async Task Inspect_OtherKinds_GiveAReason(uint descriptor, string rate)
    {
        var bytes = Movie(descriptor, Packet(Block, 8), [], []);
        var movie = BinkFile.Parse(bytes, "other.bik");

        var sound = BinkSoundtrack.Inspect(movie, 0, CancellationToken.None);

        Assert.False(BinkSoundtrack.IsSupported(movie, 0));
        Assert.Equal(0, sound.PcmBytes);
        Assert.Contains(rate, sound.UnsupportedReason, StringComparison.Ordinal);
        Assert.Contains($"0x{descriptor:X8}", sound.UnsupportedReason, StringComparison.Ordinal);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            BinkSoundtrack.DecodeAsync(bytes, "other.bik", CancellationToken.None));
    }

    /// <summary>
    ///     A packet after a partial block, one that declares nothing, half a sample or more than the header allows, and
    ///     one too short for its size each leave the track without sound, and the reason names the frame.
    /// </summary>
    /// <param name="second">The size the second frame's packet declares; -1 for a packet of two bytes.</param>
    /// <param name="first">The size the first frame's packet declares.</param>
    [Theory]
    [InlineData(Block, Block / 2)]
    [InlineData(0, Block)]
    [InlineData(Block + 2, Block)]
    [InlineData(1 << 24, Block)]
    [InlineData(-1, Block)]
    public void Inspect_WrongSizes_GiveAReason(int second, int first)
    {
        var movie = BinkFile.Parse(
            Movie(NewerStereo, Packet(first, 8), second < 0 ? [1, 2] : Packet(second, 8), []), "wrong.bik");

        var sound = BinkSoundtrack.Inspect(movie, 0, CancellationToken.None);

        Assert.Equal(0, sound.PcmBytes);
        Assert.Contains("frame 1", sound.UnsupportedReason, StringComparison.Ordinal);
    }

    /// <summary>A packet that runs past its frame is a damaged movie, not a movie without sound.</summary>
    [Fact]
    public void Inspect_PacketPastItsFrame_IsInvalid()
    {
        var bytes = Movie(NewerStereo, Packet(Block, 8), [], []);
        var movie = BinkFile.Parse(bytes, "past.bik");
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(movie.FrameStart(0)), bytes.Length);

        Assert.Throws<InvalidDataException>(() => BinkSoundtrack.Inspect(movie, 0, CancellationToken.None));
    }

    /// <summary>A movie without a track has nothing to export.</summary>
    [Fact]
    public async Task Decode_MovieWithoutSound_IsRefused()
    {
        var failure = await Assert.ThrowsAsync<NotSupportedException>(() =>
            BinkSoundtrack.DecodeAsync(BinkMediaFixture.Create(Lumas), "mute.bik", CancellationToken.None));

        Assert.Contains("mute.bik", failure.Message, StringComparison.Ordinal);
    }

    private static byte[] Movie(uint descriptor, params byte[][] packets) =>
        BinkMediaFixture.Create(Lumas, audioTracks: 1, descriptor: descriptor, sounds: [packets]);

    /// <summary>A packet: the size of its sound and zero bytes.</summary>
    private static byte[] Packet(int declared, int length)
    {
        var packet = new byte[sizeof(int) + length];
        BinaryPrimitives.WriteInt32LittleEndian(packet, declared);
        return packet;
    }
}
