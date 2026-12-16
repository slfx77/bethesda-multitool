using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>Checks which sound track of a Bink 2 movie plays, what is decoded, and what FFmpeg is handed.</summary>
public sealed class Bink2AudioDecoderTests
{
    /// <summary>The block that fills Oblivion Remastered's sound packets, copied from its movies' bytes.</summary>
    internal const string SilentBlock =
        "00000000000000f0e25824104783b150241006422010080c100ac6c4d4fdf0e1c307" +
        "000000000000005e1c8b04e26830168a04c240080402810142c19898ba1f3e7cf800";

    /// <summary>The track with id 1 plays, wherever it stands; without one the first does.</summary>
    /// <param name="ids">The tracks' ids in file order.</param>
    /// <param name="expected">The position of the track that plays.</param>
    [Theory]
    [InlineData(new uint[0], -1)]
    [InlineData(new uint[] { 0 }, 0)]
    [InlineData(new uint[] { 0, 1, 2 }, 1)]
    [InlineData(new uint[] { 5, 8 }, 0)]
    public void TheTrackWithIdOnePlays(uint[] ids, int expected)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var packets = ids.Select(_ => Bink2MovieFixture.Packet(7680, 1, 2)).ToArray();

        Assert.Equal(expected, Bink2AudioDecoder.DefaultTrack(Movie('j', ids, (packets, true))));
    }

    /// <summary>A track's length is the sum its packets declare; an empty packet holds no sound.</summary>
    [Fact]
    public void TheDeclaredSizesAddUp()
    {
        var movie = Movie('g', [0, 1],
            ([Bink2MovieFixture.Packet(15360, 9), Bink2MovieFixture.Packet(7680, 1, 2)], true),
            ([[], Bink2MovieFixture.Packet(7680, 3, 4)], false),
            ([Bink2MovieFixture.Packet(400, 9), []], false));

        Assert.Equal(new Bink2Sound(0, 15760, false), Inspect(movie, 0));
        Assert.Equal(new Bink2Sound(1, 15360, false), Inspect(movie, 1));
    }

    /// <summary>A size no packet can declare, and a packet after a partial block, are refused.</summary>
    [Fact]
    public void WrongSizesAreRefused()
    {
        foreach (var size in new uint[] { 0, 7682, 154_628 })
        {
            var movie = Movie('g', [0], ([Bink2MovieFixture.Packet(size, 1)], true));
            Assert.Throws<InvalidDataException>(() => Inspect(movie, 0));
        }

        var partial = Movie('g', [0], ([Bink2MovieFixture.Packet(400, 1)], true),
            ([Bink2MovieFixture.Packet(7680, 1)], false));
        Assert.Throws<InvalidDataException>(() => Inspect(partial, 0));
    }

    /// <summary>A track of another rate, in mono, or in the other coding is described as not decoded.</summary>
    /// <param name="descriptor">The track's descriptor word.</param>
    [Theory]
    [InlineData(0x7000AC44)]
    [InlineData(0x5000BB80)]
    [InlineData(0x6000BB80)]
    public async Task AnotherLayoutIsNotDecoded(uint descriptor)
    {
        var bytes = Bink2MovieFixture.Create('g', [0], [([Bink2MovieFixture.Packet(7680, 1)], [0, 0, 0, 0], true)],
            descriptor);
        var movie = Bink2File.Parse(bytes, "movie.bk2");

        var sound = Inspect(movie, 0);

        Assert.Contains(descriptor.ToString("X8", null), sound.UnsupportedReason, StringComparison.Ordinal);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            Bink2AudioDecoder.DecodePcmAsync(movie, sound, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Under the header flag of the other coding, a track that repeats the silent block is silence of its declared
    ///     length, without FFmpeg. Near misses: one other byte, a block too few, and the same packets without the flag,
    ///     which are sound like any other, whatever the version letter.
    /// </summary>
    [Fact]
    public async Task OnlyTheSilentBlockOfTheOtherCodingIsDecoded()
    {
        var block = Convert.FromHexString(SilentBlock);
        byte[] twice = [.. block, .. block];
        var silent = Flagged('n', ([Bink2MovieFixture.Packet(15360, twice)], true),
            ([Bink2MovieFixture.Packet(3840, block)], false));

        var sound = Inspect(silent, 0);
        var pcm = await Bink2AudioDecoder.DecodePcmAsync(silent, sound, TestContext.Current.CancellationToken);

        Assert.Equal(new Bink2Sound(0, 19200, true), sound);
        Assert.Equal(new byte[19200], pcm);

        var other = (byte[])twice.Clone();
        other[100] ^= 1;
        Assert.NotNull(Inspect(Flagged('n', ([Bink2MovieFixture.Packet(15360, other)], true)), 0).UnsupportedReason);
        Assert.NotNull(Inspect(Flagged('j', ([Bink2MovieFixture.Packet(15360, block)], true)), 0).UnsupportedReason);
        Assert.Equal(new Bink2Sound(0, 15360, false),
            Inspect(Movie('n', [0], ([Bink2MovieFixture.Packet(15360, twice)], true)), 0));
    }

    /// <summary>FFmpeg's copy holds the one track, its packets unchanged, under the tag FFmpeg reads.</summary>
    [Fact]
    public void FfmpegIsHandedTheOneTrack()
    {
        var movie = Movie('j', [4, 1],
            ([Bink2MovieFixture.Packet(15360, 9), Bink2MovieFixture.Packet(7680, 1, 2, 3)], true),
            ([Bink2MovieFixture.Packet(7680, 9), []], true),
            ([Bink2MovieFixture.Packet(7680, 9), Bink2MovieFixture.Packet(7680, 5)], false));

        var copy = Bink2File.Parse(
            Bink2AudioDecoder.BuildSoundMovie(movie, 1, TestContext.Current.CancellationToken), "copy");

        Assert.Equal("KB2g", copy.Magic);
        Assert.Equal((64, 64, 3, 30u, 1u),
            (copy.Width, copy.Height, copy.FrameCount, copy.FrameRateDividend, copy.FrameRateDivisor));
        Assert.Equal(movie.SoundTracks[1] with { Index = 0 }, Assert.Single(copy.SoundTracks));
        Assert.Equal([Bink2MovieFixture.Packet(7680, 1, 2, 3), [], Bink2MovieFixture.Packet(7680, 5)],
            Enumerable.Range(0, 3).Select(frame => Packet(copy, frame)));
        Assert.All(Enumerable.Range(0, 3),
            frame => Assert.Equal(-1, copy.ReadPicture(frame).AsSpan().IndexOfAnyExcept((byte)0)));
    }

    private static Bink2File Movie(char version, uint[] ids, params (byte[][] Sound, bool Key)[] frames) =>
        Movie(version, ids, 0, frames);

    private static Bink2File Flagged(char version, params (byte[][] Sound, bool Key)[] frames) =>
        Movie(version, [0], Bink2MovieFixture.OtherSoundFlag, frames);

    private static Bink2File Movie(char version, uint[] ids, uint flags, (byte[][] Sound, bool Key)[] frames) =>
        Bink2File.Parse(Bink2MovieFixture.Create(version, ids,
            [.. frames.Select(frame => (frame.Sound, new byte[4], frame.Key))], flags: flags), "movie.bk2");

    private static Bink2Sound Inspect(Bink2File movie, int track) =>
        Bink2AudioDecoder.Inspect(movie, track, TestContext.Current.CancellationToken);

    private static byte[] Packet(Bink2File movie, int frame)
    {
        var range = movie.GetSoundRange(frame, 0);
        var bytes = new byte[range.Length];
        movie.Read(range, bytes);
        return bytes;
    }
}
