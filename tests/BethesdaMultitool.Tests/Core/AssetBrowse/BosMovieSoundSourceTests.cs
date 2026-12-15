using BethesdaMultitool.CLI.Commands.Video;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Mpeg2;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A PS2 Brotherhood of Steel movie with its sound, on synthetic clumps laid out as the disc's: MOVIES.CLP holds
///     the pieces, the movies and one of the sounds, SFX.CLP beside it the other. Played as Explore prepares it,
///     exported to MP4, and shown and written by the <c>video</c> command. Movie and piece are both 5 pictures, 8,008
///     samples at 48,000 Hz.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class BosMovieSoundSourceTests : IDisposable
{
    private const int MovieSamples = 8008;

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-bos-movie-sound-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     fointro's sound lies in the movie clump and ip's in SFX.CLP: both movies play with one stereo track that
    ///     starts 8,008 samples into the sound and stops with the sound or the picture, whichever ends first. A movie
    ///     the program gives no sound plays alone.
    /// </summary>
    [Fact]
    public async Task AMoviePlaysWithItsSoundFromEitherClump()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await WriteMoviesAsync(token);
        await WriteSoundsAsync(token);
        await using var browser = new BrowserSession();
        var leaves = await OpenAsync(browser, token);

        // fointro: 11,228 samples less the piece. ip: 22,428 less the piece is more than the picture lasts.
        Assert.Equal((null, 11228 - MovieSamples, 8192 / 32768f, -4096 / 32768f),
            await PlayAsync(browser.Current!, leaves["fointro.smg"], token));
        Assert.Equal((null, MovieSamples, 4096 / 32768f, 12288 / 32768f),
            await PlayAsync(browser.Current!, leaves["ip.smg"], token));
        Assert.Equal((null, 0, 0f, 0f), await PlayAsync(browser.Current!, leaves["mainmenu.smg"], token));
    }

    /// <summary>
    ///     Without SFX.CLP the publisher's logo still plays, and its track says which file is missing.
    /// </summary>
    [Fact]
    public async Task AMissingSoundIsStatedAndThePicturePlays()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await WriteMoviesAsync(token);
        await using var browser = new BrowserSession();
        var leaves = await OpenAsync(browser, token);

        var (reason, samples, _, _) = await PlayAsync(browser.Current!, leaves["ip.smg"], token);

        Assert.Contains("iplogo.va1", Assert.IsType<string>(reason), StringComparison.Ordinal);
        Assert.Equal(0, samples);
    }

    /// <summary>
    ///     The second picture starts at sample 1,601.6, so a seek there resumes the sound at the first whole sample
    ///     after it.
    /// </summary>
    [Fact]
    public async Task ASeekMovesTheSoundWithThePicture()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await WriteMoviesAsync(token);
        await WriteSoundsAsync(token);
        await using var browser = new BrowserSession();
        var leaves = await OpenAsync(browser, token);
        await using var prepared = await FlicPreviewPreparation.OpenAsync(browser.Current!, leaves["ip.smg"], token);
        var session = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);

        await session.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(40), session.Selection), token);
        await using var read = Assert.IsType<DecodedAudioSample>(await session.ReadAudioAsync(1, token));

        Assert.Equal((1602, 1), (read.StartFrame, read.FrameCount));
    }

    /// <summary>An MP4 of a movie with a sound holds a sound track; of one without, only the picture's.</summary>
    [Fact]
    public async Task AnExportedMp4HoldsTheSound()
    {
        Assert.SkipUnless(FfmpegRunner.IsAvailable, "Movie encoding requires FFmpeg.");
        var token = TestContext.Current.CancellationToken;
        await WriteMoviesAsync(token);
        await WriteSoundsAsync(token);
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(_folder, "MOVIES.CLP"), sniffContent: true,
            cancellationToken: token);
        var options = new AssetExtractionOptions(null, false, false, null, false, false, null, false, true, false, null,
            false, null, 0, null);

        var tracks = new Dictionary<string, (int Sound, int Picture)>(StringComparer.Ordinal);
        foreach (var name in new[] { "ip.smg", "mainmenu.smg" })
        {
            var node = session.Root.Children.Single(leaf => leaf.Name == name);
            var temp = Directory.CreateDirectory(Path.Combine(_folder, "temp-" + node.Name)).FullName;
            await AssetExtractionMedia.WriteVideoAsync(session, node, options, null, temp, _folder,
                Path.GetFileNameWithoutExtension(name), token);
            var mp4 = await File.ReadAllBytesAsync(Path.Combine(_folder, Path.ChangeExtension(name, ".mp4")), token);
            tracks[name] = (CountTracks(mp4, "soun"u8), CountTracks(mp4, "vide"u8));
        }

        Assert.Equal((1, 1), tracks["ip.smg"]);
        Assert.Equal((0, 1), tracks["mainmenu.smg"]);
    }

    /// <summary>
    ///     <c>video info</c> names the sound and the part of it that plays; <c>video export</c> writes that part beside
    ///     the pictures: 8,008 stereo samples after a 44-byte header.
    /// </summary>
    [Fact]
    public async Task TheVideoCommandShowsAndWritesTheSound()
    {
        RequireFfmpeg();
        var token = TestContext.Current.CancellationToken;
        await WriteMoviesAsync(token);
        await WriteSoundsAsync(token);
        var movies = Path.Combine(_folder, "MOVIES.CLP");
        var output = Path.Combine(_folder, "out");

        var (shown, info) = await SemanticTes3CommandInvoker.InvokeAsync(VideoCommand.Create(),
            ["info", movies, "-e", "ip.smg"], token);
        var (wrote, _) = await SemanticTes3CommandInvoker.InvokeAsync(VideoCommand.Create(),
            ["export", movies, "-e", "ip.smg", "-o", output, "--every", "5"], token);

        Assert.Equal((0, 0), (shown, wrote));
        Assert.Contains("iplogo.va1, stereo, 48000 Hz", info, StringComparison.Ordinal);
        Assert.Equal(["ip.wav", "ip_f00000.png"],
            Directory.GetFiles(output).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(44 + MovieSamples * 4, new FileInfo(Path.Combine(output, "ip.wav")).Length);
    }

    private static void RequireFfmpeg() =>
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode MPEG-2 video.");

    private Task WriteMoviesAsync(CancellationToken token)
    {
        var movie = Mpeg2MediaFixture.Standard();
        return WriteClumpAsync("MOVIES.CLP",
        [
            ("fointro.m2v", movie), ("fointro.smg", movie), ("ip.m2v", movie), ("ip.smg", movie),
            ("mainmenu.smg", movie), ("opening_movie_ch1.va1", BosPs2SoundFixture.Stereo(400, 2, 15))
        ], token);
    }

    private Task WriteSoundsAsync(CancellationToken token) =>
        WriteClumpAsync("SFX.CLP", [("iplogo.va1", BosPs2SoundFixture.Stereo(800, 1, 3))], token);

    private Task WriteClumpAsync(string name, (string Name, byte[] Bytes)[] files, CancellationToken token) =>
        File.WriteAllBytesAsync(Path.Combine(_folder, name), BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
            [.. files.Select(static file => new BosClumpFixture.Entry(BosAssetHash.Compute(file.Name), file.Bytes))]),
            token);

    /// <summary>Opens the movie clump as Explore does and returns its leaves by name.</summary>
    private async Task<Dictionary<string, AssetNode>> OpenAsync(BrowserSession browser, CancellationToken token)
    {
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var session = AssetBrowseSession.OpenArchive(Path.Combine(_folder, "MOVIES.CLP"), sniffContent: true,
            cancellationToken: token);
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), token);
#pragma warning restore CA2000
        return session.Root.Children.ToDictionary(static leaf => leaf.Name, StringComparer.Ordinal);
    }

    /// <summary>Prepares a movie for the player and reads its sound to the end.</summary>
    /// <returns>Why the sound cannot play, its samples a side, and the last sample's two sides.</returns>
    private static async Task<(string? Reason, int Samples, float Left, float Right)> PlayAsync(
        BrowserSnapshot snapshot, AssetNode node, CancellationToken token)
    {
        await using var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token);
        Assert.Null(prepared.StrictDeclineReason);
        var session = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
        var track = session.Description.Tracks.SingleOrDefault(static track => track.Kind == DecodedMediaKind.Audio);
        Assert.Equal(track is { IsSupported: true } ? track.Id : null, session.Selection.AudioTrackId);
        if (track is not { IsSupported: true })
        {
            return (track?.UnsupportedReason, 0, 0, 0);
        }

        var (total, left, right) = (0, 0f, 0f);
        while (await session.ReadAudioAsync(4096, token) is { } read)
        {
            await using (read)
            {
                total += read.FrameCount;
                (left, right) = (read.Samples.Span[^2], read.Samples.Span[^1]);
            }
        }

        return (null, total, left, right);
    }

    /// <summary>
    ///     Counts an MP4's handler boxes of one kind: <c>hdlr</c>, eight bytes of version, flags and a reserved word, then
    ///     the kind. The kind's letters alone also occur in the encoder's own note (videolan.org).
    /// </summary>
    private static int CountTracks(ReadOnlySpan<byte> file, ReadOnlySpan<byte> kind)
    {
        var count = 0;
        for (var at = file.IndexOf("hdlr"u8); at >= 0; at = file.IndexOf("hdlr"u8))
        {
            file = file[(at + 4)..];
            count += file.Length >= 12 && file[8..12].SequenceEqual(kind) ? 1 : 0;
        }

        return count;
    }
}
