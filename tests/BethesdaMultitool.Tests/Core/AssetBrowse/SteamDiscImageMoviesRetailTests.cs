using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the Steam Battlespire and Redguard movies play from the raw CD
///     image each Steam build ships them in (Battlespire.bin, REDGUARD.bin), the image opened as Explore opens a file
///     the user picks: every movie is listed, holds the bytes an independent ISO 9660 walk reads, takes the native
///     player and is shown as its game shows it.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app by
///     <c>TestOutput/matrix-plan-20261116/STEAM-IMAGE-MOVIES/oracle/image_movies.py</c>, which walks each image's
///     ISO 9660 tree over 2,352-byte sectors: Battlespire.bin holds 121 files, its six movies in VIDEOS; REDGUARD.bin
///     holds 14 files, the Play disc's eleven movies at its root. Every movie equals, byte for byte, the copy on the
///     retail CDs (the Battlespire CD's videos folder, Redguard's Disc 2), whose decode the other Smacker tests check.
///     The display: GAME.EXE doubles a movie whose header sets Y bit 2 or 4 (chop2, female, male, story; JUMP and
///     ANCHORS are stored at 480 lines); RG.EXE doubles every movie when SYSTEM.INI says <c>smk_interlace=0</c>, as the
///     Steam install's own SYSTEM.INI, beside the image, does.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SteamDiscImageMoviesRetailTests
{
    private const string BattlespireSteam = @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)";
    private const string RedguardSteam = @"Builds\The Elder Scrolls Adventures - Redguard (2026-8-31, Steam - Final)";

    /// <summary>Each image's movies, by path.</summary>
    private static readonly Dictionary<string, ImageMovie[]> Movies = new(StringComparer.Ordinal)
    {
        ["Battlespire.bin"] =
        [
            new("VIDEOS/ANCHORS.SMK", 1_084_328, 480, true,
                "6202f6eb4a8f558852ed1bb397a37ba39ead30ec53d24907c02de1c8568d18ab"),
            new("VIDEOS/CHOP2.SMK", 1_529_888, 240, true,
                "cb3d6579f6c54d398c409e09cd628598e371dcb02fc71b874efe2af0d31d63b7"),
            new("VIDEOS/FEMALE.SMK", 35_890_784, 240, true,
                "a9806582d0b820227a8720f0ab7124dc831eabe5d82eed03223a81b1204a8404"),
            new("VIDEOS/JUMP.SMK", 1_063_668, 480, false,
                "9c538564acd45ea6c8384657a6f38b7f9cc0031143607ae8a9ebc11809e3722e"),
            new("VIDEOS/MALE.SMK", 35_673_096, 240, true,
                "14e0aaae7924dada2883f0ee0105c0c719fc4eeb84be70cba34f5b98d4b8d2aa"),
            new("VIDEOS/STORY.SMK", 44_714_940, 240, true,
                "25aabb7e5581a1ee315004411cc895d90ec37e83f08731da0afc35a5d338dc92")
        ],
        ["REDGUARD.bin"] =
        [
            new("A_RUINS1.SMK", 876_284, 240, true,
                "5dd7c5b6f7ce51685c18fd976d2f88bdc93130027e618214b2055028e201bbce"),
            new("A_RUINS2.SMK", 872_472, 240, true,
                "7599154043f1a9d9a38845e2abdab774d127039c88d81a5e4fe7010b9739519a"),
            new("B_RUINS1.SMK", 1_754_360, 240, true,
                "646406070bb0022a37d3fa2dbdba3a12551a9b5080ea6aa4e4d48f0e824a97ad"),
            new("B_RUINS2.SMK", 2_103_352, 240, true,
                "54649734f5f489101e032a555b970d249608e8d048f9939f618ed43ffee239d1"),
            new("C_RUINS1.SMK", 2_084_596, 240, true,
                "abe34ea0d624c524d5e4e937d6ee9afda421e484e58d80e6a167bfd731bbb434"),
            new("C_RUINS2.SMK", 2_104_148, 240, true,
                "724305da573ecc202901970a473aa881658553d8e701331f5d4c4fc863a9d569"),
            new("INTRO.SMK", 184_615_680, 240, true,
                "6d271a2fb0f8854d6cfd3228d860d41c6ec5d7f66d1be8bf87e7bd71e119b6f6"),
            new("SCENE10.SMK", 104_705_776, 240, true,
                "f82ae28cbacd91b07194bc2d403b11888af15d4176245d393c6466740ac50211"),
            new("SCENE3.SMK", 39_167_792, 240, true,
                "8e9485c52c4ce5c34f7cd38c2fcbdf1401870b2c664c796644a77d3e5ad29805"),
            new("SCENE7.SMK", 85_759_260, 240, true,
                "af44e3ee001b38833947e54d10f8dc224409501884569d021cfe9327d4485056"),
            new("WIN.SMK", 54_463_016, 240, true,
                "d4b8073a607201db8a5baa8dcbe67b1845d365e50e13b236ebbd9908aa8e36da")
        ]
    };

    /// <summary>
    ///     The image opened as an Explore source lists exactly its movies, each with the stored bytes; each prepares
    ///     the native player's decoded session, its sound selected when it has one, at 640 x 480: a movie stored at
    ///     240 lines is shown line-doubled (every odd line equal to the one above it in a frame with more than one
    ///     color), one stored at 480 as stored (some odd line differs from the one above it: the check can fail).
    /// </summary>
    /// <param name="build">The Steam build under the sample corpus.</param>
    /// <param name="image">The image's path in the build.</param>
    /// <returns>A task that completes when every movie was checked.</returns>
    [Theory]
    [InlineData(BattlespireSteam, "Battlespire.bin")]
    [InlineData(RedguardSteam, @"Redguard\REDGUARD.bin")]
    public async Task EveryMoviePlaysFromTheImageAsItsGameShowsIt(string build, string image)
    {
        ArgumentNullException.ThrowIfNull(image);
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(build);
        var path = root is null ? null : Path.Combine(root, image);
        Assert.SkipWhen(path is null || !File.Exists(path), RealAssetPaths.SkipMessage(image));
        var token = TestContext.Current.CancellationToken;
        var expected = Movies[Path.GetFileName(image)];

        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path!, token), cancellationToken: token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var snapshot = Assert.IsType<BrowserSnapshot>(browser.Current);
        var movies = Leaves(source.Session.Root)
            .Where(static node => node.Name.EndsWith(".smk", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static node => Key(node.VirtualPath).ToUpperInvariant(), StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected.Select(static movie => movie.Path),
            movies.Select(static node => Key(node.VirtualPath).ToUpperInvariant()));
        var asStored = 0;
        foreach (var (node, movie) in movies.Zip(expected))
        {
            Assert.Equal(AssetNodeKind.Video, node.Kind);
            Assert.Equal(movie.Size, node.Size);
            var bytes = AssetSelectionExtraction.ReadSelected(source.Session.FileSystem, node);
            Assert.Equal(movie.Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(snapshot, node));

            await using var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token);
            Assert.True(prepared.StrictDeclineReason is null, $"{movie.Path}: {prepared.StrictDeclineReason}");
            var session = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
            Assert.Equal("RAD.Smacker", session.Description.Tracks[0].Codec);
            Assert.Equal(movie.Sound, session.Selection.AudioTrackId is not null);
            var (width, height, doubled) = await FirstColorfulFrameAsync(session, movie.Path, token);
            Assert.Equal((640, 480), (width, height));
            Assert.Equal(movie.Lines == 240, doubled);
            asStored += doubled ? 0 : 1;
        }

        Assert.Equal(expected.Count(static movie => movie.Lines == 480), asStored);
    }

    /// <summary>
    ///     The first frame with more than one color among the movie's first 120: its size and whether every odd line
    ///     equals the line above it.
    /// </summary>
    private static async Task<(int Width, int Height, bool Doubled)> FirstColorfulFrameAsync(
        IDecodedMediaSession session, string name, CancellationToken token)
    {
        for (var frame = 0; frame < 120; frame++)
        {
            await using var sample = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(token));
            var image = sample.Image;
            var pixels = image.Pixels.Span;
            if (!HasTwoColors(pixels))
            {
                continue;
            }

            var row = image.Width * 4;
            var doubled = true;
            for (var y = 1; y < image.Height && doubled; y += 2)
            {
                doubled = pixels.Slice(y * row, row).SequenceEqual(pixels.Slice((y - 1) * row, row));
            }

            return (image.Width, image.Height, doubled);
        }

        Assert.Fail($"{name}: none of its first 120 frames holds more than one color.");
        return default;
    }

    private static bool HasTwoColors(ReadOnlySpan<byte> rgba)
    {
        for (var index = 4; index + 4 <= rgba.Length; index += 4)
        {
            if (!rgba.Slice(index, 4).SequenceEqual(rgba[..4]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A member path with forward slashes.</summary>
    private static string Key(string virtualPath) => virtualPath.Replace('\\', '/');

    private static IEnumerable<AssetNode> Leaves(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Leaves);

    /// <summary>One movie of an image.</summary>
    /// <param name="Path">Its path in the image.</param>
    /// <param name="Size">Its bytes.</param>
    /// <param name="Lines">The lines its header stores.</param>
    /// <param name="Sound">Whether its header holds a sound track.</param>
    /// <param name="Sha256">The SHA-256 of its bytes, from the oracle's walk.</param>
    private sealed record ImageMovie(string Path, long Size, int Lines, bool Sound, string Sha256);
}
