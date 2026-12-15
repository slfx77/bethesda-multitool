using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using Slfx77.Multitool.Media.Audio;
using Xunit;
using BitList = BethesdaMultitool.Tests.Core.Formats.Audio.Wwise.WwiseFixture.BitList;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>
///     The Ogg Vorbis stream rebuilt from a Wwise sound, over hand-built ones (<see cref="WwiseFixture" />): every bit
///     Wwise drops is where the Vorbis I specification has it, and Shared's container reader accepts the pages.
/// </summary>
public sealed class WwiseVorbisStreamTests
{
    /// <summary>
    ///     The three headers: the identification, an empty comment, and the setup with the codebooks in full, the
    ///     transforms, the floor, mapping, window and transform types and the framing bit back in. Mono, and stereo
    ///     with a coupling and two submaps.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheHeadersAreTheStandards(int channels)
    {
        var packets = Rebuild(WwiseFixture.Vorbis(channels, 576, 0, [0], [1]), out _);

        // Version 0, the channels, 48,000 Hz, no bit rates, then 2^8 and 2^11 samples.
        byte[] identification =
            [1, .. "vorbis"u8, 0, 0, 0, 0, (byte)channels, 0x80, 0xBB, 0, 0, .. new byte[12], 0xB8, 1];
        byte[] comment = [3, .. "vorbis"u8, .. new byte[8], 1];
        Assert.Equal(identification, packets[0].Data);
        Assert.Equal(comment, packets[1].Data);
        Assert.Equal(WwiseFixture.StandardSetup(channels), packets[2].Data);
    }

    /// <summary>
    ///     Each audio packet gets its type bit back and, from a long block, the size of the blocks beside it, none
    ///     before the first and after the last. A page holds one packet and the frames complete at its end, the last
    ///     one less the frames the header drops.
    /// </summary>
    [Fact]
    public void ThePacketsGetTheirTypeAndTheirNeighborsBack()
    {
        // Short, long, long, short, long: the lowest bit is the mode.
        var packets = Rebuild(
            WwiseFixture.Vorbis(1, 2_652, 100, [0xAA, 0x0F], [0x55, 0x33, 0x01], [0xFF], [0x00], [0x01, 0x80]),
            out var info);

        Assert.Equal(8, packets.Count);
        Assert.Equal(new BitList().Add(0, 1).Add(0, 1).Add(0x55, 7).Add(0x0F, 8).ToBytes(), packets[3].Data);
        Assert.Equal(
            new BitList().Add(0, 1).Add(1, 1).Add(0, 1).Add(1, 1).Add(0x2A, 7).Add(0x33, 8).Add(1, 8).ToBytes(),
            packets[4].Data);
        Assert.Equal(new BitList().Add(0, 1).Add(1, 1).Add(1, 1).Add(0, 1).Add(0x7F, 7).ToBytes(), packets[5].Data);
        Assert.Equal(new BitList().Add(0, 1).Add(0, 8).ToBytes(), packets[6].Data);
        Assert.Equal(new BitList().Add(0, 1).Add(1, 1).Add(0, 1).Add(0, 1).Add(0, 7).Add(0x80, 8).ToBytes(),
            packets[7].Data);

        // (256 + 2048) / 4 = 576 across a change of size, 2048 / 2 = 1024 between two long ones.
        Assert.Equal((long[])[0, 0, 0, 0, 576, 1_600, 2_176, 2_652],
            packets.Select(static packet => packet.Granule).ToArray());
        Assert.Equal((byte[])[2, 0, 0, 0, 0, 0, 0, 4], packets.Select(static packet => packet.Flags).ToArray());
        Assert.Equal((2_652L, 48_000, 1), (info.SampleFrames, info.SampleRate, info.Channels));
    }

    /// <summary>
    ///     A packet longer than a page holds, 255 pieces of 255 bytes, goes on to a second page that says so; the
    ///     first states no frame count. One of exactly that length needs the second page for its empty last piece.
    /// </summary>
    [Theory]
    [InlineData(65_100)]
    [InlineData(255 * 255 - 1)]
    public void ALongPacketGoesOnToTheNextPage(int length)
    {
        var packet = new byte[length];
        packet[0] = 1;
        packet[^1] = 0xC0;
        var ogg = WwiseVorbisStream.ToOgg(
            WwiseSound.Read(WwiseFixture.Vorbis(1, 576, 0, [0], packet), "x.wem"),
            WwiseFixture.Library(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        var pages = Pages(ogg);

        Assert.Equal(6, pages.Count);
        Assert.Equal((-1L, (byte)0, 255), (pages[4].Granule, pages[4].Flags, pages[4].Laces.Length));
        Assert.Equal((576L, (byte)5), (pages[5].Granule, pages[5].Flags));
        // Three bits more than the packet had, its type and its two neighbors, move the last two bits on.
        byte[] whole = [.. pages[4].Body, .. pages[5].Body];
        Assert.Equal((length + 1, (byte)6), (whole.Length, whole[^1]));
        Assert.NotNull(OggVorbisContainerReader.Read(ogg, cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A sound that does not add up is refused, never passed on cut: a frame count its packets do not give, a mode
    ///     its setup does not define, a setup packet with a byte too many, and PCM.
    /// </summary>
    [Fact]
    public void ASoundThatDoesNotAddUpIsRefused()
    {
        AssertRefused("states 577 frames and its packets hold 576", WwiseFixture.Vorbis(1, 577, 0, [0], [1]));
        AssertRefused("states 576 frames and its packets hold 0", WwiseFixture.Vorbis(1, 576, 0, [0]));
        AssertRefused("is PCM, not Vorbis", WwiseFixture.Pcm(1, 48_000, 10));
        AssertRefused("ends inside a field", WithSetup(WwiseFixture.Setup(1)[..^1]));
        AssertRefused("bytes no field takes", WithSetup([.. WwiseFixture.Setup(1), 0]));

        // Three modes take two bits, and a packet can then name a fourth.
        var setup = new BitList().Add(0, 8).Add(1, 10).Add(0, 6).Add(0, 5).Add(0, 2).Add(7, 4);
        setup.Add(0, 6).Add(1, 2).Add(0, 24).Add(16, 24).Add(7, 24).Add(0, 6).Add(0, 8).Add(0, 3).Add(0, 1);
        setup.Add(0, 6).Add(0, 1).Add(0, 1).Add(0, 2).Add(0, 24);
        setup.Add(2, 6).Add(0, 1).Add(0, 8).Add(1, 1).Add(0, 8).Add(1, 1).Add(0, 8);
        AssertRefused("a mode it does not define", WithSetup(setup.ToBytes(), 3));
    }

    /// <summary>A one-packet sound with a setup packet of its own.</summary>
    private static byte[] WithSetup(byte[] setup, byte packet = 0)
    {
        var format = WwiseFixture.Vorbis(1, 576, 0, [0])[20..86];
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(40), 0);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(44), 2 + setup.Length);
        return WwiseFixture.Riff(("fmt ", format),
            ("data", [(byte)setup.Length, (byte)(setup.Length >> 8), .. setup, 1, 0, packet]));
    }

    private static void AssertRefused(string reason, byte[] wem)
    {
        var token = TestContext.Current.CancellationToken;
        var refused = Assert.Throws<InvalidDataException>(() =>
            WwiseVorbisStream.ToOgg(WwiseSound.Read(wem, "x.wem"), WwiseFixture.Library(token), token));
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>Rebuilds a sound whose packets fit a page each, checks the container and returns the packets.</summary>
    private static List<(byte[] Data, long Granule, byte Flags)> Rebuild(byte[] wem, out OggVorbisContainerInfo info)
    {
        var token = TestContext.Current.CancellationToken;
        var ogg = WwiseVorbisStream.ToOgg(WwiseSound.Read(wem, "x.wem"), WwiseFixture.Library(token), token);
        info = Assert.IsType<OggVorbisContainerInfo>(
            OggVorbisContainerReader.Read(ogg, cancellationToken: token));
        return [.. Pages(ogg).Select(static page => (page.Body, page.Granule, page.Flags))];
    }

    private static List<(long Granule, byte Flags, byte[] Laces, byte[] Body)> Pages(byte[] ogg)
    {
        var pages = new List<(long Granule, byte Flags, byte[] Laces, byte[] Body)>();
        for (var offset = 0; offset < ogg.Length;)
        {
            var header = ogg.AsSpan(offset, 27);
            var laces = ogg.AsSpan(offset + 27, header[26]).ToArray();
            var body = offset + 27 + laces.Length;
            var length = laces.Sum(static lace => lace);
            pages.Add((BinaryPrimitives.ReadInt64LittleEndian(header[6..]), header[5], laces,
                ogg[body..(body + length)]));
            offset = body + length;
        }

        return pages;
    }
}
