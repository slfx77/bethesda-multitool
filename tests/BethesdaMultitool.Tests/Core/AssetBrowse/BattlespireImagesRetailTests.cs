using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): Explore's session over Battlespire (the Steam build folder and the CD's
///     <c>batspire</c> folder, opened as <see cref="ExploreSourcePlanner" /> and <see cref="BethesdaBrowseSource" />
///     open them) offers every image of BSI.BSA, the characters' and creatures' included, as a picture, and each draws
///     the frames and area an independent census counted: TestOutput/matrix-plan-20261116/BS-ACTORS-TEST/bsi_oracle.py
///     reads the archive by its own arithmetic, unpacks its 576 LZSS entries itself, walks each entry's chunks to END
///     and counts every BHDR's width, height and frames (2,591 entries hold 2,621 images, 5,733 frames, 130,605,835
///     pixels; no pixel decoded, so this pins the route and the decode's completeness, not the colors). BIP.BSI
///     (8 bytes, no image) draws nothing. Both builds ship the same BSI.BSA (MD5 pinned below).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireImagesRetailTests
{
    private const string Steam = "Steam";
    private const string Cd = "CD";

    /// <summary>BSI.BSA of the Steam build and of the 1997 CD (73,113,573 bytes).</summary>
    private const string BsiBsaMd5 = "23feb8fa4758bee83eeafb287b4943bc";

    [Theory]
    [InlineData(Steam)]
    [InlineData(Cd)]
    public async Task EveryImageDrawsTheFramesCountedOutsideTheApp(string install)
    {
        var token = TestContext.Current.CancellationToken;
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(install == Steam
            ? @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)"
            : @"Builds\An Elder Scrolls Legend - Battlespire (1997-11-13, PC - Final)\batspire");
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire " + install));
        var plan = ExploreSourcePlanner.Create(root, token);
        await using var opened = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        var session = opened.Session;
        Assert.Equal(BethesdaGame.Battlespire, session.Profile?.Game);
        // The CD's folder is GameData and its file bsi.bsa; Explore names the source by its profile's GAMEDATA.
        var options = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            RecurseSubdirectories = true
        };
        var archive = Path.GetFullPath(Directory.EnumerateFiles(Path.GetFullPath(root), "BSI.BSA", options).Single());
        Assert.Equal(BsiBsaMd5, Md5(await File.ReadAllBytesAsync(archive, token)));

        var images = Files(session.Root)
            .Where(static node => node.Name.EndsWith(".BSI", StringComparison.OrdinalIgnoreCase))
            .Where(node => string.Equals(node.Source, archive, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static node => node.Name.ToUpperInvariant(), StringComparer.Ordinal).ToList();
        Assert.Equal(2_592, images.Count);
        var lines = new List<string>(images.Count);
        var none = new List<string>();
        var frames = 0;
        var area = 0L;
        foreach (var node in images)
        {
            Assert.True(AssetThumbnailSource.IsPicture(node), node.Name);
            var decoded = AssetImageDecoding.TryDecodeFrames(session, node);
            if (decoded is not { Count: > 0 })
            {
                none.Add(node.Name.ToUpperInvariant());
                continue;
            }

            var pixels = decoded.Sum(static frame => (long)frame.Width * frame.Height);
            Assert.All(decoded, frame => Assert.Equal(frame.Width * frame.Height * 4, frame.Rgba.Length));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{node.Name.ToUpperInvariant()} {decoded.Count} {pixels}"));
            frames += decoded.Count;
            area += pixels;
        }

        Assert.Equal(["BIP.BSI"], none);
        Assert.Equal((2_591, 5_733, 130_605_835L), (lines.Count, frames, area));
        Assert.Equal("4f0191941f1dbe61d4d80f3e6cd4ee8d", Md5(Encoding.ASCII.GetBytes(string.Join('\n', lines))));
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    // MD5 here is a FILE AND FIGURES IDENTITY check against a measured digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351
}
