using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the two 1995 Daggerfall demos' movies play in Explore &gt; Assets:
///     the nine <c>BEASTY00</c> to <c>BEASTY08.FLC</c> and <c>PANEL01.CEL</c>, found in no other build, and the three
///     class CELs (Steam's bytes). Each demo is opened as Explore opens an install and published as its current
///     opening; each file is prepared through the browser's one movie preparation, which must give a decoded session
///     with the format's drawing, and the strict FLIC adapter shows the display frames FFmpeg decodes.
/// </summary>
/// <remarks>
///     The expectations are FFmpeg 9.1's, run as a black box on December 14, 2026 on the October demo's files (the
///     November demo's are the same bytes): each file decoded to <c>rgb24</c> with no error, its first N frames
///     hashed in order (SHA-256), N the header's frame count. FFmpeg also returns the loop-back frame, which the
///     adapter does not show; in all thirteen it equals the first frame. ffprobe's frame rates are 200/17 for the
///     FLCs and 1000/71 for the CELs, the 85 and 71 milliseconds their headers store. The adapter's RGBA frames are
///     hashed without their alpha bytes.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDemoMoviesRetailTests
{
    private const string DaggerfallPrefix = "Builds\\The Elder Scrolls II - Daggerfall (";

    /// <summary>Each file's size, display frames, frame time and FFmpeg's hash of those frames.</summary>
    private static readonly (string Name, int Width, int Height, int Frames, int Milliseconds, string Sha256)[] Movies =
    [
        ("BEASTY00.FLC", 320, 200, 16, 85, "4d6224df7896e1d00ccd5cb386be0113afd09232ba3202448ccd935bb62f6eb9"),
        ("BEASTY01.FLC", 320, 200, 16, 85, "1dd901cf7de3246d9f2d1b32d4dc80a3dd7c74cfd110ada51cbe27a599bc3a0d"),
        ("BEASTY02.FLC", 320, 200, 16, 85, "e49f55f248f5ff5a93c6b0c0d9a157657e262116f13774a64adeaa7a8f6cf5ad"),
        ("BEASTY03.FLC", 320, 200, 14, 85, "a48ac087bad9f89fd486134938cc708022db61cf3e5936b00766bda47cd470d8"),
        ("BEASTY04.FLC", 320, 200, 16, 85, "313c5b928fb3fcfa75836ac376adf20c6b9f4b2746a5d1496cf1cc5f8bae17fd"),
        ("BEASTY05.FLC", 320, 200, 16, 85, "7c1b54cdd847cdb9e87becbec139e578c40d7bbe5b55f4b0eb7a2342780b102b"),
        ("BEASTY06.FLC", 320, 200, 16, 85, "2be417fa647cc8ea317130427355e891ff8a627e57b8f13e8bb8c2f524a17263"),
        ("BEASTY07.FLC", 320, 200, 16, 85, "fef389c19fa71469d93e2dded39d0ce1d1fc1c344ed84581e3dea60a77c1008c"),
        ("BEASTY08.FLC", 320, 200, 16, 85, "aae8d9c8b5310ae6f86eeb6929d94287851c43c8b9db5112b02aab10b6068a41"),
        ("MAGE.CEL", 110, 119, 15, 71, "e81e9981832936b82db1e43e02eaa6c52b3054bde078f905459f2b40a956bf29"),
        ("PANEL01.CEL", 64, 64, 1, 71, "c3eabfce71a71daf3dd667ad565ab6ae0c6639dac532b52c21002cf66161f325"),
        ("ROGUE.CEL", 175, 119, 10, 71, "014efcc6dd92e798fd269cea5a98a0617d485965fab17265f95559dda6c22e33"),
        ("WARRIOR.CEL", 183, 119, 15, 71, "e8a3aafdb40e41e7d6b6ae047dd1c50280fdabb8bd7c5345dd8bb91344beebea")
    ];

    /// <summary>
    ///     Every movie of the demo's ARENA2 folder (at the root of the game-root mount, where Explore lists it) is
    ///     prepared as Explore prepares it (a decoded session, no decline, the format's drawing) and its display frames
    ///     are FFmpeg's, pixel for pixel.
    /// </summary>
    /// <param name="build">The demo's build folder under Sample, after the common prefix.</param>
    /// <param name="root">The install root inside it; empty for the build folder itself.</param>
    /// <returns>A task that completes when every movie of the demo was checked.</returns>
    [Theory]
    [InlineData("1995-10, PC - Demo)", "")]
    [InlineData("1995-11-9, PC - Demo)", "Game")]
    public async Task EveryMoviePlaysThroughExploreAsFfmpegDecodesIt(string build, string root)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(DaggerfallPrefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(DaggerfallPrefix + build));
        var install = string.IsNullOrEmpty(root) ? folder! : Path.Combine(folder!, root);
        var token = TestContext.Current.CancellationToken;
        var session = AssetBrowseSession.TryOpenGameRoot(install, cancellationToken: token);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), token);
#pragma warning restore CA2000
        var snapshot = browser.Current!;

        foreach (var (name, width, height, frames, milliseconds, sha256) in Movies)
        {
            var node = Find(session, name);
            Assert.True(FlicPreviewPreparation.IsCandidate(snapshot, node), name);
            await using (var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token))
            {
                Assert.Null(prepared.StrictDeclineReason);
                Assert.Equal(FlicPlayback.Format, prepared.Playback);
                var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
                Assert.Equal("Autodesk.FLC", decoded.Description.Tracks[0].Codec);
            }

            var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
            Assert.Equal((name, sha256), (name, await DecodeShownFramesAsync(bytes, name, width, height, frames,
                milliseconds == 85 ? (200, 17) : (1000, 71), token)));
        }
    }

    /// <summary>
    ///     Opens the strict FLIC adapter with the format's drawing, checks its stored size, frame count and nominal rate,
    ///     and returns the hash of the frames it shows.
    /// </summary>
    private static async Task<string> DecodeShownFramesAsync(byte[] bytes, string name, int width, int height,
        int frames, (int, int) rate, CancellationToken token)
    {
        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "retail:" + name,
            FlicPlayback.Format, null, token);
        Assert.IsType<FlicDecodedMediaDecoder>(decoder);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        Assert.Equal((name, width, height, frames), (name, video.StoredWidth, video.StoredHeight,
            decoder.FrameCount));
        Assert.Equal((name, rate), (name, Assert.NotNull(video.NominalFrameRate)));
        return await HashShownFramesAsync(decoder, token);
    }

    /// <summary>The SHA-256 of every frame the adapter shows, in order, as RGB with the alpha bytes left out.</summary>
    private static async Task<string> HashShownFramesAsync(IClassicMovieDecoder decoder, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (await decoder.ReadVideoAsync(token) is { } frame)
        {
            var rgba = frame.Image.Pixels.Span;
            var rgb = new byte[rgba.Length / 4 * 3];
            for (int source = 0, target = 0; source < rgba.Length; source += 4, target += 3)
            {
                rgb[target] = rgba[source];
                rgb[target + 1] = rgba[source + 1];
                rgb[target + 2] = rgba[source + 2];
            }

            hash.AppendData(rgb);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static AssetNode Find(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children,
            child => child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
