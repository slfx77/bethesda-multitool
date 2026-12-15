using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Daggerfall's texture sets (<c>TEXTURE.nnn</c>), which hold the
///     creature and NPC billboards beside the textures of the world, reach Explore &gt; Assets as pictures with every
///     frame, on the Steam install, the 1.0 CD (1996-9-6), the 1997 re-press and the two 1996 demos. The folder that
///     holds each install's ARENA2 is opened as Explore opens a chosen folder, and every set is drawn through the
///     decode behind the tile and the preview pane (<see cref="AssetImageDecoding.TryDecode" />).
/// </summary>
/// <remarks>
///     Measured December 14, 2026 outside the app (TestOutput/matrix-plan-20261116/DF-ACTORS-TEST: tex_census.py and
///     tex_frames_oracle.py), from the public layout of the file (UESP), not from the C# reader: the three installs
///     hold the same 472 sets, byte for byte. A record's 28-byte descriptor states its width, height and frame count,
///     and every frame of a record has the record's size. TEXTURE.000 and .001 are solid swatches, 128 records of one
///     32 x 32 frame each. TEXTURE.215 and .217 end inside their record headers and TEXTURE.436 declares a 959 x 0
///     geometry with no frame: those three have no picture. The other 469 hold 11,211 frames covering 80,424,502
///     pixels; the MD5 pinned here is that of their lines <c>TEXTURE.nnn frames area</c>, sorted by name and joined by
///     line feeds, so a set drawn with a frame too few or of the wrong size fails by name in the measured figures.
///     The October 1996 demo gives the same figures; the November one ships 121 sets, 119 of them with 5,162 frames
///     covering 33,682,939 pixels, and lacks TEXTURE.436 (measured December 15, 2026 with the same script).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallBillboardsRetailTests
{
    private const string Steam = "Steam";
    private const string FirstCd = "1.0 CD";
    private const string Repress = "1997 CD";
    private const string OctoberDemo = "October 1996 demo";
    private const string NovemberDemo = "November 1996 demo";
    private const string Build = "The Elder Scrolls II - Daggerfall";
    private const string RetailDigest = "c4d63757128edad562a76b8750122280";
    private const string RetailMalformed = "TEXTURE.215 TEXTURE.217 TEXTURE.436";

    /// <summary>
    ///     Every texture set the install lists is offered as a picture, and the decode draws, set by set, the frames
    ///     and the area the independent reader counted; the malformed sets draw nothing.
    /// </summary>
    /// <param name="install">The install, one of this class's five names.</param>
    /// <param name="listed">The texture sets it lists.</param>
    /// <param name="frames">The frames of those that draw.</param>
    /// <param name="area">Their pixels.</param>
    /// <param name="digest">The MD5 of their lines.</param>
    /// <param name="malformed">The sets that draw nothing.</param>
    /// <returns>A task that completes when every set was drawn.</returns>
    [Theory]
    [InlineData(Steam, 472, 11_211, 80_424_502L, RetailDigest, RetailMalformed)]
    [InlineData(FirstCd, 472, 11_211, 80_424_502L, RetailDigest, RetailMalformed)]
    [InlineData(Repress, 472, 11_211, 80_424_502L, RetailDigest, RetailMalformed)]
    [InlineData(OctoberDemo, 472, 11_211, 80_424_502L, RetailDigest, RetailMalformed)]
    [InlineData(NovemberDemo, 121, 5_162, 33_682_939L, "9fe075de9bd15f76121bcc8c22dc5b12",
        "TEXTURE.215 TEXTURE.217")]
    public async Task EveryTextureSetDrawsTheFramesReadOutsideTheApp(string install, int listed, int frames,
        long area, string digest, string malformed)
    {
        var token = TestContext.Current.CancellationToken;
        BucketBTestGuard.SkipUnlessEnabled();
        var dagger = DaggerFolder(install);
        var plan = ExploreSourcePlanner.Create(dagger, token);
        await using var opened = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        var session = opened.Session;
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);

        var sets = Files(session.Root).Where(node => IsTextureSet(node.Name))
            .OrderBy(node => node.Name.ToUpperInvariant(), StringComparer.Ordinal).ToList();
        Assert.Equal(listed, sets.Count);
        var lines = new List<string>();
        var noPicture = new List<string>();
        var (drawnFrames, drawnArea) = (0, 0L);
        foreach (var node in sets)
        {
            token.ThrowIfCancellationRequested();
            var name = node.Name.ToUpperInvariant();
            Assert.True(AssetThumbnailSource.IsPicture(node), $"{name}: {node.Kind}, not offered as a picture");
            var decode = AssetImageDecoding.TryDecode(session, node, cancellationToken: token);
            if (decode is not { Frames.Count: > 0 } drawn)
            {
                noPicture.Add(name);
                continue;
            }

            var setArea = drawn.Frames.Sum(frame => (long)frame.Width * frame.Height);
            lines.Add($"{name} {drawn.Frames.Count} {setArea}");
            (drawnFrames, drawnArea) = (drawnFrames + drawn.Frames.Count, drawnArea + setArea);
        }

        Assert.Equal(malformed, string.Join(' ', noPicture));
        Assert.Equal((frames, area), (drawnFrames, drawnArea));
        Assert.Equal(digest, Md5(string.Join('\n', lines)));
    }

    /// <summary>The folder the install's ARENA2 sits in.</summary>
    private static string DaggerFolder(string install)
    {
        var dagger = install switch
        {
            Steam => RealAssetPaths.Classics.Daggerfall() is { } arena2
                ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(arena2)))
                : null,
            FirstCd => RealAssetPaths.SampleDirectory($@"Builds\{Build} (1996-9-6, PC - Final)\DAGGER"),
            Repress => RealAssetPaths.SampleDirectory($@"Builds\{Build} (1997-6-26, PC - Final)\DAGGER"),
            OctoberDemo => RealAssetPaths.SampleDirectory($@"Builds\{Build} (1996-10-21, PC - Demo)\Dag\DAGDEMO"),
            NovemberDemo => RealAssetPaths.SampleDirectory($@"Builds\{Build} (1996-11-27, PC - Demo)\DAGLITE"),
            _ => throw new ArgumentOutOfRangeException(nameof(install), install, "Not one of the five installs.")
        };
        Assert.SkipWhen(dagger is null, RealAssetPaths.SkipMessage($"Daggerfall ({install})"));
        return dagger;
    }

    /// <summary>True for a name of the form <c>TEXTURE.nnn</c>.</summary>
    private static bool IsTextureSet(string name) =>
        name.Length == 11 && name.StartsWith("TEXTURE.", StringComparison.OrdinalIgnoreCase) &&
        name.AsSpan(8).IndexOfAnyExceptInRange('0', '9') < 0;

    // MD5 here is a FIGURES IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(string text) => Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes(text)));
#pragma warning restore CA5351

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
