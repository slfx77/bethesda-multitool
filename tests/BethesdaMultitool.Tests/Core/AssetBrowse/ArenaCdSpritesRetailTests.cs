using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): Explore's session over the Arena CD (v1.07, the build folder opened as
///     <see cref="ExploreSourcePlanner" /> and <see cref="BethesdaBrowseSource" /> open it) offers every creature, NPC
///     and effect sprite of its GLOBAL.BSA as a picture, and each draws every frame at the size an independent census
///     counted: TestOutput/matrix-plan-20261116/ARENA-CD-ACTORS-TEST/cfa_oracle.py reads the archive by its own
///     arithmetic and each .CFA header's width, height and frame count (340 sprites, 2,327 frames; no pixel decoded,
///     so this pins the route and the decode's completeness, not the pixels; ArenaFloppyAssetsRetailTests compares
///     three sprites pixel for pixel with the Steam install's). The CD's GLOBAL.BSA is the floppy's and Steam's byte
///     for byte; the 20 sprites of the Delta V demo's GLOBAL.BSA in DEMOS\DELTAV are another game's and are not
///     counted.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaCdSpritesRetailTests
{
    private const string Build = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    /// <summary>GLOBAL.BSA of the CD, the v1.04 floppy release and the Steam install (16,802,136 bytes).</summary>
    private const string GlobalBsaMd5 = "397de2bfc678e98347a8727b35299406";

    [Fact]
    public async Task EverySpriteOfGlobalBsaDrawsTheFramesCountedOutsideTheApp()
    {
        var token = TestContext.Current.CancellationToken;
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Arena CD build"));
        var plan = ExploreSourcePlanner.Create(root, token);
        await using var opened = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        var session = opened.Session;
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);
        var global = session.FileSystem.TryReadAllBytes("GLOBAL.BSA");
        Assert.NotNull(global);
        Assert.Equal(GlobalBsaMd5, Md5(global));

        var archive = Path.Combine(Path.GetFullPath(root), "GLOBAL.BSA");
        var sprites = Files(session.Root)
            .Where(static node => node.Name.EndsWith(".CFA", StringComparison.OrdinalIgnoreCase))
            .Where(node => string.Equals(node.Source, archive, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static node => node.Name.ToUpperInvariant(), StringComparer.Ordinal).ToList();
        Assert.Equal(340, sprites.Count);
        var lines = new List<string>(sprites.Count);
        var frames = 0;
        var area = 0L;
        foreach (var node in sprites)
        {
            Assert.True(AssetThumbnailSource.IsPicture(node), node.Name);
            var decoded = AssetImageDecoding.TryDecodeFrames(session, node);
            Assert.NotNull(decoded);
            Assert.NotEmpty(decoded);
            var (width, height) = (decoded[0].Width, decoded[0].Height);
            Assert.All(decoded, frame => Assert.Equal((width, height), (frame.Width, frame.Height)));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{node.Name.ToUpperInvariant()} {decoded.Count} {width} {height}"));
            frames += decoded.Count;
            area += (long)decoded.Count * width * height;
        }

        Assert.Equal((2_327, 16_954_710L), (frames, area));
        Assert.Equal("49f5fe6fc521afae704bc4aa0ba32c1b", Md5(Encoding.ASCII.GetBytes(string.Join('\n', lines))));
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    // MD5 here is a FILE AND FIGURES IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351
}
