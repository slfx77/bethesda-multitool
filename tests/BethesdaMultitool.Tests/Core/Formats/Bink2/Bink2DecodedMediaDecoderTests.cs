using System.Diagnostics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Media;
using Xunit;
using Flat = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Flat;
using Step = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Step;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     Plays and exports a movie of six gray pictures with silent sound: a key picture at 0 and at 4, and between them
///     pictures that add 20 to the one before, so a picture skipped or decoded twice shows.
/// </summary>
public sealed class Bink2DecodedMediaDecoderTests : IDisposable
{
    private static readonly int[] _grays = [40, 60, 80, 100, 200, 220];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-bink2-").FullName;

    /// <summary>Removes the folder.</summary>
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The movie plays through: each picture once, 1/30 of a second long, with the one sound track.</summary>
    [Fact]
    public async Task EveryPictureShowsInOrder()
    {
        var token = TestContext.Current.CancellationToken;
        await using var adapter = ClassicDecodedMediaDecoders.Open(Movie(), "MOVIE.BK2", "test", null, token);

        var video = adapter.Description.Tracks[0].Video!;
        Assert.Equal((64, 64), (video.StoredWidth, video.StoredHeight));
        Assert.Equal((30, 1), video.NominalFrameRate);
        var audio = Assert.Single(adapter.Description.Tracks, track => track.Kind == DecodedMediaKind.Audio);
        Assert.Equal(("1", audio.Id), (audio.NativeId, adapter.Selection.AudioTrackId));
        var shown = new List<int>();
        while (await adapter.ReadVideoAsync(token) is { } frame)
        {
            Assert.Equal(shown.Count / 30.0, frame.Timestamp.TotalSeconds, 5);
            Assert.Equal(1 / 30.0, frame.Duration.TotalSeconds, 5);
            shown.Add(Gray(frame.Image.Pixels.Span));
        }

        Assert.Equal(_grays, shown);
    }

    /// <summary>
    ///     A jump shows the picture playing through shows: back before the key picture, forward inside a run, and to
    ///     the picture already decoded.
    /// </summary>
    [Fact]
    public async Task AJumpShowsThePictureOfItsTime()
    {
        var token = TestContext.Current.CancellationToken;
        await using var adapter = ClassicDecodedMediaDecoders.Open(Movie(), "movie.bk2", "test", null, token);

        foreach (var frame in new[] { 5, 2, 3, 3, 1, 4, 0 })
        {
            await adapter.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromSeconds((frame + 0.5) / 30),
                adapter.Selection), token);
            var shown = await adapter.ReadVideoAsync(token);

            Assert.Equal((frame, _grays[frame]), (frame, Gray(shown!.Image.Pixels.Span)));
        }
    }

    /// <summary>A picture that breaks off fails by itself; the next key picture plays.</summary>
    [Fact]
    public async Task AKeyPictureRecoversADamagedMovie()
    {
        var token = TestContext.Current.CancellationToken;
        await using var adapter = ClassicDecodedMediaDecoders.Open(Movie(damaged: 2), "movie.bk2", "test", null, token);

        Assert.Equal(40, Gray((await adapter.ReadVideoAsync(token))!.Image.Pixels.Span));
        Assert.Equal(60, Gray((await adapter.ReadVideoAsync(token))!.Image.Pixels.Span));
        await Assert.ThrowsAsync<InvalidDataException>(async () => await adapter.ReadVideoAsync(token));
        await adapter.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromSeconds(4.5 / 30), adapter.Selection), token);

        Assert.Equal(200, Gray((await adapter.ReadVideoAsync(token))!.Image.Pixels.Span));
    }

    /// <summary>
    ///     The MP4 of the whole movie, and of the part from its third to its fifth picture, hold those pictures and a
    ///     sound track; an empty part is refused.
    /// </summary>
    [Fact]
    public async Task AnExportedMp4HoldsThePicturesAndTheSound()
    {
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_folder, "movie.bk2"), Movie(), token);
        using var session = AssetBrowseSession.OpenFolder(_folder, false, token);
        var node = session.Root.Children.Single(leaf => leaf.Name == "movie.bk2");

        Assert.Equal((6, 1), await ExportAsync(session, node, 0, null, _grays, token));
        Assert.Equal((3, 1), await ExportAsync(session, node, 2 / 30.0, 5 / 30.0, _grays[2..5], token));
        await Assert.ThrowsAsync<InvalidDataException>(() => ExportAsync(session, node, 0.25, null, [], token));
    }

    private async Task<(int Pictures, int Sounds)> ExportAsync(AssetBrowseSession session, AssetNode node, double start,
        double? end, int[] expected, CancellationToken token)
    {
        var options = new AssetExtractionOptions(null, false, false, null, false, false, null, false, true, false, null,
            false, node.VirtualPath, start, end);
        var temporary = Directory.CreateDirectory(Path.Combine(_folder, "temp")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(_folder, "out")).FullName;
        await AssetExtractionMedia.WriteVideoAsync(session, node, options, Path.Combine(_folder, "movie.bk2"),
            temporary, output, "movie", token);

        var mp4 = Path.Combine(output, "movie.mp4");
        var pixels = Path.Combine(output, "movie.rgba");
        using var decoding = Process.Start(new ProcessStartInfo(FfmpegLocator.FfmpegPath!,
            $"-nostdin -loglevel error -y -i \"{mp4}\" -fps_mode passthrough -f rawvideo -pix_fmt rgba \"{pixels}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        await decoding.WaitForExitAsync(token);
        var shown = (await File.ReadAllBytesAsync(pixels, token)).Chunk(64 * 64 * 4).ToList();
        Assert.Equal(expected.Length, shown.Count);
        for (var picture = 0; picture < expected.Length; picture++)
        {
            // H.264 stores the gray in 8 bits of limited range, which moves it by a step or two.
            Assert.InRange(shown[picture][0], expected[picture] - 3, expected[picture] + 3);
        }

        return (shown.Count, CountSoundTracks(await File.ReadAllBytesAsync(mp4, token)));
    }

    /// <summary>The movie's bytes; a damaged picture keeps its first eight bytes only.</summary>
    private static byte[] Movie(int damaged = -1)
    {
        const uint Flags = Bink2PictureFixture.NoSmoothing;
        var next = Bink2PictureFixture.Follow(Flags, Step.MoveAndAdd(0, 0, 20), Step.MoveAndAdd(0, 0, 20),
            Step.MoveAndAdd(0, 0, 20), Step.MoveAndAdd(0, 0, 20));
        byte[][] pictures = [Key(40), next, next, next, Key(200), next];
        if (damaged >= 0)
        {
            pictures[damaged] = pictures[damaged][..8];
        }

        // Six pictures last 9,600 sample frames: five blocks, all in the first frame's packet.
        var block = Convert.FromHexString(Bink2AudioDecoderTests.SilentBlock);
        var sound = Bink2MovieFixture.Packet(5 * 7680, [.. block, .. block, .. block, .. block, .. block]);
        return Bink2MovieFixture.Create('n', [1],
            [.. pictures.Select((picture, index) => (new[] { index == 0 ? sound : [] }, picture, index is 0 or 4))],
            flags: Bink2MovieFixture.OtherSoundFlag);

        static byte[] Key(int gray) => Bink2PictureFixture.Key(Flags, new Flat(gray), new(gray), new(gray), new(gray));
    }

    /// <summary>The gray all pixels of a picture have.</summary>
    private static int Gray(ReadOnlySpan<byte> rgba)
    {
        Assert.Equal(64 * 64 * 4, rgba.Length);
        for (var pixel = 0; pixel < rgba.Length; pixel += 4)
        {
            Assert.Equal((rgba[0], rgba[0], rgba[0], 255),
                (rgba[pixel], rgba[pixel + 1], rgba[pixel + 2], rgba[pixel + 3]));
        }

        return rgba[0];
    }

    private static int CountSoundTracks(ReadOnlySpan<byte> mp4)
    {
        var count = 0;
        for (var at = mp4.IndexOf("hdlr"u8); at >= 0; at = mp4.IndexOf("hdlr"u8))
        {
            mp4 = mp4[(at + 4)..];
            count += mp4.Length >= 12 && mp4[8..12].SequenceEqual("soun"u8) ? 1 : 0;
        }

        return count;
    }
}
