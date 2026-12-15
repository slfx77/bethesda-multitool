using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mpeg2;

/// <summary>
///     Plays the hand-built two-sequence stream through FFmpeg and checks each frame's color, time and order, seeking,
///     and the declines. The colors are the fixture's own by construction, so a lost, repeated or reordered frame
///     shows.
/// </summary>
public sealed class Mpeg2DecodedMediaDecoderTests : IDisposable
{
    /// <summary>
    ///     The fixture's colors through the BT.601 equations, worked out by hand (see the converter's tests).
    /// </summary>
    private static readonly (byte R, byte G, byte B)[] Expected =
        [(254, 0, 0), (0, 255, 1), (0, 0, 255), (255, 255, 255), (0, 0, 0)];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-mpeg2-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     One video track at 4:3 with the header's rate and no sound; then every frame in order, at its exact time.
    /// </summary>
    [Fact]
    public async Task EveryFrameArrivesOnceInOrderAtItsTime()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await using var movie = new Mpeg2DecodedMediaDecoder(Mpeg2MediaFixture.Standard(), "two.smg", "synthetic:two",
            cancellationToken: token);

        var track = Assert.Single(movie.Description.Tracks);
        Assert.True(track.IsSupported);
        Assert.Equal(new DecodedVideoFormat(16, 16, 16, 12, NominalFrameRate: (30000, 1001)), track.Video);
        Assert.Equal((null, 5), (movie.Selection.AudioTrackId, movie.FrameCount));
        Assert.Equal(TimeSpan.FromTicks(5L * 1001 * TimeSpan.TicksPerSecond / 30000), movie.Description.Duration);

        for (var frame = 0; frame < Expected.Length; frame++)
        {
            await AssertNextFrame(movie, frame, token);
        }

        Assert.Null(await movie.ReadVideoAsync(token));
    }

    /// <summary>
    ///     A seek into the second sequence, back into the first, and forward inside it: each lands on the frame on
    ///     screen at that time, and reading continues from there.
    /// </summary>
    [Fact]
    public async Task ASeekLandsOnTheFrameOnScreenInEitherSequence()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await using var movie = new Mpeg2DecodedMediaDecoder(Mpeg2MediaFixture.Standard(), "two.smg", "synthetic:two",
            cancellationToken: token);

        foreach (var frame in new[] { 4, 0, 2, 3, 1 })
        {
            var inside = Start(frame) + TimeSpan.FromMilliseconds(10);
            var position = await movie.SeekAsync(new DecodedMediaSeekRequest(inside, movie.Selection), token);

            Assert.Equal(Start(frame), position.Position);
            await AssertNextFrame(movie, frame, token);
            if (frame + 1 < Expected.Length)
            {
                await AssertNextFrame(movie, frame + 1, token);
            }
        }
    }

    /// <summary>
    ///     A canceled read consumes nothing: the same frame arrives on the next read, from a new FFmpeg process.
    /// </summary>
    [Fact]
    public async Task ACanceledReadLosesNoFrame()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        using var decoder = new Mpeg2VideoDecoder(Mpeg2VideoFile.Parse(Mpeg2MediaFixture.Standard(), "two.smg", token));
        Assert.Equal(Expected[0], Color(decoder.DecodeFrameRgba(0, token)));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        Assert.ThrowsAny<OperationCanceledException>(() => decoder.DecodeFrameRgba(1, canceled.Token));

        Assert.Equal(Expected[1], Color(decoder.DecodeFrameRgba(1, token)));
        Assert.Equal(Expected[4], Color(decoder.DecodeFrameRgba(4, token)));
    }

    /// <summary>
    ///     A stream that ends inside a picture: the index counts the picture its header announces, FFmpeg cannot finish
    ///     it, and the read fails with the frame's number instead of handing out a partial picture.
    /// </summary>
    [Fact]
    public void AStreamFfmpegCannotFinishFailsAtItsFrame()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        var picture = Mpeg2MediaFixture.Picture(1, Mpeg2MediaFixture.Colors[1]);
        byte[] data =
        [
            .. Mpeg2MediaFixture.Sequence(), .. Mpeg2MediaFixture.Group(),
            .. Mpeg2MediaFixture.Picture(0, Mpeg2MediaFixture.Colors[0]), .. picture.AsSpan(0, 8)
        ];
        using var decoder = new Mpeg2VideoDecoder(Mpeg2VideoFile.Parse(data, "cut.m2v", token));

        Assert.Equal(Expected[0], Color(decoder.DecodeFrameRgba(0, token)));
        var failure = Assert.Throws<InvalidDataException>(() => decoder.DecodeFrameRgba(1, token));

        Assert.Contains("frame 1", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Declines before anything decodes: no FFmpeg (with the sentence every FFmpeg-backed feature states), a
    ///     program that cannot be started, a 16:9 header, and each limit.
    /// </summary>
    [Fact]
    public void WhatCannotPlayIsDeclinedWithItsReason()
    {
        var token = TestContext.Current.CancellationToken;
        var data = Mpeg2MediaFixture.Standard();
        var movie = Mpeg2VideoFile.Parse(data, "two.smg", token);

        Assert.Contains(FfmpegRunner.MissingFfmpegMessage,
            Assert.Throws<NotSupportedException>(() => new Mpeg2VideoDecoder(movie, null)).Message,
            StringComparison.Ordinal);
        using (var missing = new Mpeg2VideoDecoder(movie, Path.Combine(_folder, "no-such-ffmpeg.exe")))
        {
            Assert.Contains("could not be started",
                Assert.Throws<IOException>(() => missing.DecodeFrameRgba(0, token)).Message, StringComparison.Ordinal);
        }

        byte[] wide =
        [
            .. Mpeg2MediaFixture.Sequence(aspect: 3), .. Mpeg2MediaFixture.Group(),
            .. Mpeg2MediaFixture.Picture(0, Mpeg2MediaFixture.Colors[0]), .. Mpeg2MediaFixture.End()
        ];
        Assert.Contains("aspect code 3", Declined(wide, new ClassicVideoDecodeLimits()), StringComparison.Ordinal);
        Assert.Contains("encoded MPEG-2 limit",
            Declined(data, new ClassicVideoDecodeLimits { MaximumEncodedBytes = data.Length - 1 }),
            StringComparison.Ordinal);
        Assert.Contains("frame or canvas limit", Declined(data, new ClassicVideoDecodeLimits { MaximumFrames = 4 }),
            StringComparison.Ordinal);
        Assert.Contains("frame or canvas limit",
            Declined(data, new ClassicVideoDecodeLimits { MaximumCanvasPixels = 255 }), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A clump opened in Explore: a section under a movie's name and one whose name nothing gives are both movies,
    ///     and the gallery's poster decodes from each. Near misses: a section whose bytes are no stream, and the same
    ///     stream outside a clump under no name, which stays unread.
    /// </summary>
    [Fact]
    public async Task AClumpsMoviesAreListedByNameAndByContent()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_folder, "MOVIES.CLP");
        await File.WriteAllBytesAsync(path, BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
        [
            new BosClumpFixture.Entry(BosAssetHash.Compute("fointro.smg"), Mpeg2MediaFixture.Standard()),
            new BosClumpFixture.Entry(0x4A0E867B, Mpeg2MediaFixture.Standard()),
            new BosClumpFixture.Entry(0x11111111, new byte[72])
        ]), token);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var leaves = session.Root.Children.ToDictionary(static leaf => leaf.Name, StringComparer.Ordinal);

        Assert.Equal((AssetNodeKind.Video, AssetNodeKind.Video, AssetNodeKind.Raw),
            (leaves["fointro.smg"].Kind, leaves["#4A0E867B"].Kind, leaves["#11111111"].Kind));
        foreach (var name in new[] { "fointro.smg", "#4A0E867B" })
        {
            Assert.True(AssetVideoPosterSource.CanRender(leaves[name]));
            using var poster = AssetVideoPosterSource.TryOpen(Mpeg2MediaFixture.Standard(), name, token,
                out var reason);
            Assert.Null(reason);
            Assert.NotNull(poster);
            Assert.Equal((16, 16, 5), (poster.ImageInfo.Width, poster.ImageInfo.Height, poster.ImageInfo.FrameCount));
            Assert.NotNull(poster.TryDecodePoster(token));
        }

        Assert.False(AssetVideoPosterSource.CanRender(leaves["#11111111"]));
        Assert.Null(AssetVideoPosterSource.TryOpen(new byte[72], "#11111111", token, out _));
    }

    private static string Declined(byte[] data, ClassicVideoDecodeLimits limits) =>
        Assert.Throws<NotSupportedException>(() => new Mpeg2DecodedMediaDecoder(data, "two.smg", "synthetic:declined",
            limits, cancellationToken: TestContext.Current.CancellationToken)).Message;

    private static void RequireFfmpeg() =>
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode MPEG-2 video.");

    /// <summary>A frame's start at 30000/1001 frames a second, in whole ticks.</summary>
    private static TimeSpan Start(int frame) => TimeSpan.FromTicks(frame * 1001L * TimeSpan.TicksPerSecond / 30000);

    private static async Task AssertNextFrame(Mpeg2DecodedMediaDecoder movie, int frame, CancellationToken token)
    {
        var read = await movie.ReadVideoAsync(token);
        Assert.NotNull(read);
        Assert.Equal((16, 16, Start(frame)), (read.Image.Width, read.Image.Height, read.Timestamp));
        Assert.Equal(Start(frame + 1) - Start(frame), read.Duration);
        Assert.Equal(Expected[frame], Color(read.Image.Pixels));
    }

    /// <summary>The one color of a flat opaque picture.</summary>
    private static (byte R, byte G, byte B) Color(ReadOnlyMemory<byte> rgba)
    {
        var pixels = rgba.Span;
        Assert.Equal(16 * 16 * 4, pixels.Length);
        for (var at = 4; at < pixels.Length; at += 4)
        {
            Assert.True(pixels.Slice(at, 4).SequenceEqual(pixels[..4]), "The picture is not flat.");
        }

        Assert.Equal(255, pixels[3]);
        return (pixels[0], pixels[1], pixels[2]);
    }
}
