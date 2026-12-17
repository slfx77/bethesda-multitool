using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Avi;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the Daggerfall CDs' AVI trailers play in Explore &gt; Assets: the
///     1.0 CD's <c>DEMOS\SKYNET.AVI</c> and the 1997 re-press's <c>DAGGER.AVI</c>, <c>SKYNET.AVI</c> and
///     <c>xcar.avi</c>. Each CD's folder is opened as Explore opens it; each trailer must be a movie leaf that the
///     browser's movie preparation opens with no decline, and the adapter must show every frame and hand over the sound
///     as an independent read outside the app gives them, and show the same frame after a jump.
/// </summary>
/// <remarks>
///     The expectations come from <c>TestOutput/matrix-plan-20261116/AVI-MOVIES/oracle</c> (December 17, 2026):
///     <c>avi.py</c> reads each file by the public RIFF AVI layout (streams, the movie list, the <c>idx1</c> index);
///     <c>frames.py</c> has FFmpeg 9.1 decode the whole file by its path (its own reading of the container and index)
///     to <c>rgba</c> pictures, shows an empty frame as the picture before it, and hashes every frame's RGBA in order
///     (SHA-256); the sound hash is that of the sound stream's data chunks joined in file order. <c>segments.py</c>
///     checked that a file rebuilt from a key picture on decodes to the same pictures as the whole file, at four key
///     pictures of each trailer.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallCdTrailersRetailTests
{
    private const string FirstCd = "Builds\\The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)";
    private const string Repress = "Builds\\The Elder Scrolls II - Daggerfall (1997-6-26, PC - Final)";

    /// <summary>Each trailer as the independent read gives it.</summary>
    private static readonly Trailer[] Trailers =
    [
        new(FirstCd, "SKYNET.AVI", "IV32", 320, 200, 1646, 1646, 1646, (1000, 57), 22050, 2, 4_320_304,
            "fc9aa8039792dbaba2b3bd069574dc1d055dccf29b6041e8b05d1458ea1e09a5",
            "a3b03fd006201c733955821ee6798a9882c070cc10ca00aeca57dd20001048a0"),
        new(Repress, "DAGGER.AVI", "IV32", 320, 200, 859, 859, 123, (1_000_000, 83_333), 44100, 2, 6_325_048,
            "3f5c2feb4d3bf6f6b479b59fbfff0d524ccde8bef4a41bf92d6ccfd4b0ec6dd3",
            "180cd0fb27e3acb22d8a1682da3c2acfb48bff04faa4268adfa50990088b9bd8"),
        new(Repress, "SKYNET.AVI", "IV32", 320, 200, 1612, 1612, 231, (1000, 57), 22050, 2, 4_096_312,
            "60b5d037c54c2d8dca201bea8eafe3153200abb7b86376aa696d20b329bd91f6",
            "f939c3faf9ca8f491e44c437be2d6c250f00e85950c519db201c5d30260b0f2f"),
        new(Repress, "xcar.avi", "cvid", 320, 240, 657, 635, 635, (15, 1), 22050, 1, 965_790,
            "2c4fa3be1e7117bf85281e4518cc75f325c59d4be595b2aed6abff6606121ca3",
            "4e6d14c804ffd9181e1094c2a73d15a6ad9e2ea2b59de9310e5c3b1e4b3ead3e")
    ];

    /// <summary>
    ///     Every trailer of a CD is a movie in Explore's tree, opens through the browser's movie preparation, and plays
    ///     every frame and its sound as read outside the app; a jump shows the frame the sequential pass showed.
    /// </summary>
    /// <param name="build">The CD's build folder under Sample.</param>
    /// <returns>A task that completes when every trailer of the CD was checked.</returns>
    [Theory]
    [InlineData(FirstCd)]
    [InlineData(Repress)]
    public async Task EveryTrailerPlaysAsReadOutsideTheApp(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode the trailers' pictures.");
        var folder = RealAssetPaths.SampleDirectory(build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(folder!, token);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var snapshot = browser.Current!;
        var session = source.Session;
        var trailers = Trailers.Where(trailer => trailer.Build == build).ToList();
        var movies = Files(session.Root)
            .Where(node => node.Name.EndsWith(".avi", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Equal(trailers.Select(trailer => trailer.Name).Order(StringComparer.OrdinalIgnoreCase),
            movies.Select(node => node.Name).Order(StringComparer.OrdinalIgnoreCase));

        foreach (var trailer in trailers)
        {
            var node = Assert.Single(movies, node => node.Name == trailer.Name);
            Assert.Equal((trailer.Name, AssetNodeKind.Video), (node.Name, node.Kind));
            Assert.True(FlicPreviewPreparation.IsCandidate(snapshot, node), trailer.Name);
            await using (var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token))
            {
                Assert.Equal((trailer.Name, (string?)null), (trailer.Name, prepared.StrictDeclineReason));
                var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
                Assert.Equal("AVI." + trailer.Codec, decoded.Description.Tracks[0].Codec);
            }

            var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
            await CheckTrailerAsync(bytes, trailer, token);
        }
    }

    /// <summary>The index, the sound, every frame in order, then four jumps.</summary>
    private static async Task CheckTrailerAsync(byte[] bytes, Trailer trailer, CancellationToken token)
    {
        var name = trailer.Name;
        var file = AviFile.Parse(bytes, name, token);
        Assert.Equal((name, trailer.Frames, trailer.Pictures, trailer.Keys, true),
            (name, file.FrameCount, file.PictureCount, file.KeyPictureCount, file.KeysFromIndex));
        var sound = file.ReadSoundBytes();
        Assert.Equal((name, trailer.SoundBytes, trailer.SoundSha256),
            (name, sound.Length, Convert.ToHexStringLower(SHA256.HashData(sound))));

        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "retail:" + name, FlicPlayback.Format,
            null, token);
        Assert.IsType<AviDecodedMediaDecoder>(decoder);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        Assert.Equal((name, trailer.Width, trailer.Height, trailer.Frames, trailer.Rate),
            (name, video.StoredWidth, video.StoredHeight, decoder.FrameCount, Assert.NotNull(video.NominalFrameRate)));
        var audio = Assert.IsType<DecodedAudioFormat>(decoder.Description.Tracks[1].Audio);
        Assert.Equal((name, trailer.SoundRate, trailer.Channels), (name, audio.SampleRate, audio.Channels));

        var frames = new List<string>();
        using var whole = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (await decoder.ReadVideoAsync(token) is { } frame)
        {
            var rgba = frame.Image.Pixels.Span;
            whole.AppendData(rgba);
            frames.Add(Convert.ToHexStringLower(SHA256.HashData(rgba)));
        }

        Assert.Equal((name, trailer.Frames, trailer.FramesSha256),
            (name, frames.Count, Convert.ToHexStringLower(whole.GetHashAndReset())));

        // Backward, forward past a run of pictures, into a repeated frame where there is one, and to the start.
        await using var jumper = ClassicDecodedMediaDecoders.Open(bytes, name, "jump:" + name, FlicPlayback.Format,
            null, token);
        int[] targets = [trailer.Frames - 1, (trailer.Frames / 3) + 5, (trailer.Frames / 2) + 3, 1];
        foreach (var target in targets)
        {
            var (rate, scale) = (trailer.Rate.Numerator, trailer.Rate.Denominator);
            var middle = TimeSpan.FromTicks((((2L * target) + 1) * scale * TimeSpan.TicksPerSecond) / (2L * rate));
            await jumper.SeekAsync(new DecodedMediaSeekRequest(middle, jumper.Selection), token);
            var shown = Assert.IsType<VideoFrame>(await jumper.ReadVideoAsync(token));
            Assert.Equal((name, target, frames[target]),
                (name, target, Convert.ToHexStringLower(SHA256.HashData(shown.Image.Pixels.Span))));
        }
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    /// <summary>One trailer as the independent read gives it.</summary>
    private sealed record Trailer(string Build, string Name, string Codec, int Width, int Height, int Frames,
        int Pictures, int Keys, (int Numerator, int Denominator) Rate, int SoundRate, int Channels, int SoundBytes,
        string SoundSha256, string FramesSha256);
}
