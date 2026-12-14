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
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the original v1.04 floppy release's fourteen movies play in Explore
///     &gt; Assets as Arena's own player draws them. Disk 1's image is opened as Explore opens it (the installer mounted
///     as the ARENA directory it installs) and published as the browser's current opening; every movie sits at the
///     mount's root and is prepared through the browser's one movie preparation, which must give a decoded session with
///     Arena's fill (<see cref="FlicPlayback.ArenaAcd" />) and no decline.
/// </summary>
/// <remarks>
///     Thirteen of the fourteen are the CD's files byte for byte (the MD5s below were measured on December 14, 2026 from
///     the CD build's root, where <see cref="BethesdaMultitool.Tests.Core.Formats.Xngine.Flic.FlicFileArenaCdRetailTests" />
///     decodes them). The floppy's KING.FLC is its own file: 19 frames, none of them one of the CD's 90. Its display
///     frames are pinned from an independent Python decoder (flic_oracle.py of the ARENA-FLOPPY-MOVIES-TEST package),
///     written from the fill rule docs/formats/reference/media-video.md states for ACD.EXE and checked against all 210
///     frames the CD test pins for MAGE.CEL and KING.FLC under both fills; FFmpeg 9.1, run as a black box, decodes the
///     same frames. Arena's fill and the format's draw this file alike (no repeat pair it stores lands differently), so
///     on KING.FLC the test checks the frames, and the preparation test checks that Arena's player is the one chosen.
///     The release ships no INTRO.FLC.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaFloppyMoviesRetailTests
{
    /// <summary>The thirteen movies the floppy shares with the CD, with the CD files' MD5.</summary>
    private static readonly (string Name, string Md5)[] SharedWithTheCd =
    [
        ("END01.FLC", "a24c40add4a85d5efdbd4f641089cc53"),
        ("END02.FLC", "acd9b707ebdd4b31649627e0b8987872"),
        ("JAGAR.FLC", "d95ec86c09efebde44bc327c790c872c"),
        ("JAGARDTH.FLC", "6866ca3660f26e0617e5cd1053029252"),
        ("JAGRSHLD.FLC", "12437e07a78752ff7fedba2cd2c43b9e"),
        ("MORPH.FLC", "acebe9c09e9a98a0c26abf3950bb6d41"),
        ("SCROLL.FLC", "51750246a829c69403116bca7e63c04c"),
        ("VISION.FLC", "937f2934bd793d739a4baa68954aae33"),
        ("CHAOSVSN.FLC", "b7675274dc14764c80e1a7481d7b1404"),
        ("WARHAFT.FLC", "1f04436679d40cae1dc4309a0b609caf"),
        ("MAGE.CEL", "16f2493fb3b06fa64395b487bb66be4e"),
        ("ROGUE.CEL", "964a4590c03c0fcb8290dd6261c83c52"),
        ("WARRIOR.CEL", "b3a62a42e75ce719bd900aaf3f6161b9")
    ];

    /// <summary>The CD's KING.FLC (2,061,420 bytes), which the floppy's is not.</summary>
    private const string CdKingMd5 = "3bf2a14792a46edca0a569cd669fbb96";

    /// <summary>The floppy's KING.FLC: 37,478 bytes, 320 x 200, 19 frames of 114 milliseconds (500/57 a second).</summary>
    private const string KingSha256 = "65c7fd3ed969a32343452a45db6f34dc11f4666397af4ed8295040328415b920";

    private const int KingBytes = 37_478;
    private const int KingWidth = 320;
    private const int KingHeight = 200;
    private const int KingFrames = 19;
    private const int KingRateNumerator = 500;
    private const int KingRateDenominator = 57;

    /// <summary>
    ///     SHA-256 of KING.FLC's 19 display frames as RGB, in order: flic_oracle.py with Arena's fill and with the
    ///     format's, and FFmpeg 9.1's first 19 frames, all the same.
    /// </summary>
    private const string KingRgbSha256 = "33e30c516b7d0881cc8365495c49d8a5a2fb185ab9ac412f755dbd0c3042338b";

    /// <summary>
    ///     Every movie is a file at the mount's root, and the browser's movie preparation gives Arena's player for it: a
    ///     decoded session with the FLIC codec and no decline.
    /// </summary>
    /// <returns>A task that completes when all fourteen were prepared.</returns>
    [Fact]
    public async Task EveryMovieIsPreparedForArenasPlayerAtTheMountsRoot()
    {
        var token = TestContext.Current.CancellationToken;
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var floppy = OpenFloppy(token);
        await browser.ReplaceAsync(floppy, token);
#pragma warning restore CA2000
        var snapshot = browser.Current!;
        var session = floppy.Session;
        Assert.DoesNotContain(session.Root.Children,
            static child => child.Name.Equals("INTRO.FLC", StringComparison.OrdinalIgnoreCase));

        foreach (var name in SharedWithTheCd.Select(static movie => movie.Name).Append("KING.FLC"))
        {
            var node = FindAtRoot(session, name);
            Assert.True(FlicPreviewPreparation.IsCandidate(snapshot, node), name);
            await using var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token);
            Assert.Equal((name, (string?)null), (name, prepared.StrictDeclineReason));
            Assert.Equal((name, FlicPlayback.ArenaAcd), (name, prepared.Playback));
            var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
            Assert.Equal("Autodesk.FLC", decoded.Description.Tracks[0].Codec);
        }
    }

    /// <summary>
    ///     Thirteen movies read from the installer are the CD's bytes (so the CD's tests decode them), and KING.FLC is the
    ///     floppy's own file.
    /// </summary>
    /// <returns>A task that completes when every file was compared.</returns>
    [Fact]
    public async Task ThirteenMoviesAreTheCdsBytesAndKingIsTheFloppysOwn()
    {
        var token = TestContext.Current.CancellationToken;
        await using var floppy = OpenFloppy(token);
        foreach (var (name, md5) in SharedWithTheCd)
        {
            var bytes = Read(floppy.Session, name);
            Assert.Equal((name, md5), (name, Md5(bytes)));
        }

        var king = Read(floppy.Session, "KING.FLC");
        Assert.Equal(KingBytes, king.Length);
        Assert.Equal(KingSha256, Convert.ToHexStringLower(SHA256.HashData(king)));
        Assert.NotEqual(CdKingMd5, Md5(king));
    }

    /// <summary>
    ///     The floppy's KING.FLC shows the independent decoder's (and FFmpeg's) frames at its stored size and rate, with
    ///     Arena's fill as the player draws it and with the format's.
    /// </summary>
    /// <returns>A task that completes when both fills were decoded.</returns>
    [Fact]
    public async Task FloppyKingShowsTheFramesTheIndependentDecoderDraws()
    {
        var token = TestContext.Current.CancellationToken;
        await using var floppy = OpenFloppy(token);
        var king = Read(floppy.Session, "KING.FLC");
        Assert.Equal(KingRgbSha256, await DecodeKingAsync(king, FlicPlayback.ArenaAcd, token));
        Assert.Equal(KingRgbSha256, await DecodeKingAsync(king, FlicPlayback.Format, token));
    }

    /// <summary>
    ///     Opens the strict FLIC adapter on KING.FLC with <paramref name="playback" />, checks its stored size, frame count
    ///     and nominal rate, and returns the hash of the frames it shows.
    /// </summary>
    private static async Task<string> DecodeKingAsync(byte[] king, FlicPlayback playback, CancellationToken token)
    {
        await using var decoder = ClassicDecodedMediaDecoders.Open(king, "KING.FLC", "floppy:KING.FLC", playback, null,
            token);
        Assert.IsType<FlicDecodedMediaDecoder>(decoder);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        Assert.Equal((KingWidth, KingHeight, KingFrames), (video.StoredWidth, video.StoredHeight, decoder.FrameCount));
        Assert.Equal((KingRateNumerator, KingRateDenominator), Assert.NotNull(video.NominalFrameRate));
        return await HashShownFramesAsync(decoder, token);
    }

    /// <summary>Disk 1's image opened as Explore opens it, with the content sniff.</summary>
    private static BethesdaBrowseSource OpenFloppy(CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disk1 = RealAssetPaths.Classics.ArenaFloppyImage(1);
        Assert.SkipWhen(disk1 is null, RealAssetPaths.SkipMessage("Arena v1.04 floppy Disk 1"));
        var plan = ExploreSourcePlanner.Create(disk1, token);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        var floppy = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        Assert.Equal(BethesdaGame.Arena, floppy.Session.Profile?.Game);
        return floppy;
    }

    /// <summary>The file named <paramref name="name" /> among the root's own children (not inside a folder).</summary>
    private static AssetNode FindAtRoot(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children,
            child => child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static byte[] Read(AssetBrowseSession session, string name) =>
        Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(FindAtRoot(session, name).VirtualPath));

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

    // MD5 here is a FILE IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351
}
