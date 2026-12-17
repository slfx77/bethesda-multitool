using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Mp4;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mp4;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Oblivion Remastered's one MP4 movie,
///     <c>OblivionRemastered\Content\Movies\ShaderLoadingScreen.mp4</c>, plays in Explore &gt; Assets: its folder
///     is opened as Explore opens it, the movie is a movie leaf that the browser's movie preparation opens with no
///     decline, and the adapter shows every picture and hands over the sound as an independent read outside the app
///     gives them.
/// </summary>
/// <remarks>
///     <para>
///         The expectations come from <c>TestOutput/matrix-plan-20261116/MP4-MOVIE/oracle</c> (December 17, 2026):
///         <c>mp4_index.py</c> reads the file by the ISO base media file format (boxes, sample tables, edit lists,
///         <c>avcC</c> and the AAC configuration); <c>frames.py</c> has FFmpeg 9.1 decode the file by its path (its
///         own reading of the container and its edit list) to <c>rgba</c> pictures, hashes them in order (SHA-256) and
///         lists their timestamps, and decodes its sound. The edit shows 606 of the 607 pictures, picture 604 for two
///         tenths of a second. FFmpeg's sound keeps 1,024 more silent sample frames than the 2,667,520 the track's
///         tables present: the last AAC frame's stored duration is 0.
///     </para>
///     <para>
///         Every picture of this movie is black (each of 2,073,600 pixels is 0, 0, 0, 255) and every sample of its
///         sound is zero, so a jump here is told by the shown picture's time alone: <see cref="Mp4EncodedMovieTests" />
///         checks the jumps and the sound's cut on a movie of distinct pictures.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ObrShaderLoadingMovieRetailTests
{
    private const string Name = "ShaderLoadingScreen.mp4";

    /// <summary>SHA-256 of all 606 pictures' RGBA, in order, as FFmpeg 9.1 decodes the file.</summary>
    private const string PicturesSha256 = "abbae79e760dbec123966a699969b33893cdfe27318a4f920ee7f1ab050ae8ea";

    /// <summary>SHA-256 of each picture's RGBA: all pixels black.</summary>
    private const string PictureSha256 = "d7489c5f92e95426f405806b89a221d798c8dd31992b20de26caf7a97789fc99";

    /// <summary>SHA-256 of the 2,667,520 stereo 16-bit sample frames the sound track presents.</summary>
    private const string SoundSha256 = "a4ca53ef8db41906175854d1a7351e4004a018127ee349d8cb936557cae3bf70";

    /// <summary>
    ///     The movie is a movie leaf of its folder in Explore, opens through the browser's movie preparation, and plays
    ///     every picture at its time and its sound as read outside the app; a jump shows the picture there.
    /// </summary>
    /// <returns>A task that completes when the movie was checked.</returns>
    [Fact]
    public async Task TheMoviePlaysAsReadOutsideTheApp()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode the movie.");
        var path = RealAssetPaths.SteamGameFile("Oblivion Remastered", @"OblivionRemastered\Content\Movies\" + Name);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Oblivion Remastered's " + Name));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(Path.GetDirectoryName(path)!, token);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var snapshot = browser.Current!;
        var node = Assert.Single(Files(source.Session.Root),
            node => node.Name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((Name, AssetNodeKind.Video), (node.Name, node.Kind));
        Assert.True(FlicPreviewPreparation.IsCandidate(snapshot, node));
        await using (var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token))
        {
            Assert.Null(prepared.StrictDeclineReason);
            var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
            Assert.Equal("MP4.avc1", decoded.Description.Tracks[0].Codec);
        }

        var bytes = Assert.IsType<byte[]>(source.Session.FileSystem.TryReadAllBytes(node.VirtualPath));
        Assert.Equal(18_983_089, bytes.Length);
        var file = Mp4File.Parse(bytes, Name, token);
        Assert.Equal((606, 3, 1920, 1080, 10240u), (file.PictureCount, file.KeyPictureCount, file.Video.Width,
            file.Video.Height, file.Video.Timescale));
        Assert.Equal((617_472L, 618_496L, 620_544L, 621_568L, (long?)null), (file.PictureStarts[603],
            file.PictureStarts[604], file.PictureStarts[605], file.PictureStarts[606], file.PictureDuration));
        int[] keys = [0, 250, 500];
        Assert.Equal(keys, Enumerable.Range(0, file.PictureCount).Select(file.KeyPictureAtOrBefore).Distinct());
        var sound = Assert.IsType<Mp4Sound>(file.Sound);
        Assert.Equal((44100, 2, 2606, 0L, 2_667_520L, (string?)null), (sound.SampleRate, sound.Channels,
            sound.FrameCount, sound.SkipFrames, sound.SampleFrames, sound.UnavailableReason));
        var pcm = await Mp4Soundtrack.DecodePcmAsync(file, token);
        Assert.Equal((10_670_080, SoundSha256), (pcm.Length, Convert.ToHexStringLower(SHA256.HashData(pcm))));

        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, Name, "retail:" + Name, null, token);
        Assert.IsType<Mp4DecodedMediaDecoder>(decoder);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        Assert.Equal((1920, 1080, 606), (video.StoredWidth, video.StoredHeight, decoder.FrameCount));
        Assert.Null(video.NominalFrameRate);
        var audio = decoder.Description.Tracks[1];
        Assert.Equal(("MP4.AAC", true), (audio.Codec, audio.IsSupported));
        Assert.Equal((44100, 2), (audio.Audio!.SampleRate, audio.Audio.Channels));

        // FFmpeg's timestamps: a tenth of a second apart, but 604 to 606 for pictures 604 and 605, which ends at 607.
        List<(TimeSpan Start, TimeSpan Length)> times = [];
        using var whole = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (await decoder.ReadVideoAsync(token) is { } frame)
        {
            whole.AppendData(frame.Image.Pixels.Span);
            times.Add((frame.Timestamp, frame.Duration));
        }

        Assert.Equal((606, PicturesSha256), (times.Count, Convert.ToHexStringLower(whole.GetHashAndReset())));
        var tenth = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 10);
        Assert.All(Enumerable.Range(0, 604), picture => Assert.Equal((tenth * picture, tenth), times[picture]));
        Assert.Equal(((tenth * 604, tenth * 2), (tenth * 606, tenth)), (times[604], times[605]));

        // Backward into the last group, into the first, and forward across two key pictures.
        foreach (var target in new[] { 605, 3, 251, 520 })
        {
            var (from, to) = (file.PictureStarts[target], file.PictureStarts[target + 1]);
            var at = TimeSpan.FromTicks((from + to) * TimeSpan.TicksPerSecond / (2 * 10240));
            await decoder.SeekAsync(new DecodedMediaSeekRequest(at, decoder.Selection), token);
            var shown = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
            // Every picture is black, so the time names which one was shown.
            var hash = Convert.ToHexStringLower(SHA256.HashData(shown.Image.Pixels.Span));
            Assert.Equal((times[target], PictureSha256), ((shown.Timestamp, shown.Duration), hash));
        }
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
