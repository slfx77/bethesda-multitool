using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that the Xbox Brotherhood of Steel movies play from the disc image itself
///     (the build's CHD, opened as Explore opens a file the user picks), not only from the extracted folder.
/// </summary>
/// <remarks>
///     The oracle is the dump's own file list, <c>xbox_md5.json</c> beside the extracted tree (a name, an MD5 and a
///     size for every file of the disc, written by the dumper): its 39 .bik entries, all in resx. Checked outside the
///     app on December 17, 2026: the 39 extracted copies equal it, name, size and MD5. 21 of the movies hold a sound
///     track (Bink header word 40), the other 18 none.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosXboxImageMoviesRetailTests
{
    private const string Build = "Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)";
    private const string Image = "Fallout - Brotherhood of Steel (USA).chd";

    /// <summary>
    ///     The disc image lists exactly the dump's 39 movies, each with its size and MD5; each prepares the native
    ///     player's decoded session as a Bink at its stored size, with its sound selected when its header holds one.
    /// </summary>
    /// <returns>A task that completes when every movie was checked.</returns>
    [Fact]
    public async Task EveryMoviePlaysFromTheDiscImage()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var image = RealAssetPaths.DiscMedia(Build, Image);
        var list = RealAssetPaths.SampleFile(Path.Combine("Builds", Build, "xbox_md5.json"));
        Assert.SkipWhen(image is null || list is null, RealAssetPaths.SkipMessage("the Xbox Brotherhood of Steel CHD"));
        var token = TestContext.Current.CancellationToken;
        var expected = DumpedMovies(list!);

        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(image!, token), cancellationToken: token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var snapshot = Assert.IsType<BrowserSnapshot>(browser.Current);
        var movies = Leaves(source.Session.Root)
            .Where(static node => node.Name.EndsWith(".bik", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static node => node.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.Equal(39, expected.Count);
        Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase),
            movies.Select(static node => node.Name), StringComparer.OrdinalIgnoreCase);
        var withSound = 0;
        foreach (var node in movies)
        {
            var (md5, size) = expected[node.Name];
            Assert.Equal(AssetNodeKind.Video, node.Kind);
            Assert.Equal(size, node.Size);
            var bytes = AssetSelectionExtraction.ReadSelected(source.Session.FileSystem, node);
            Assert.Equal(md5, Md5(bytes));
            Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(snapshot, node));
            var width = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(20));
            var height = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24));
            var sound = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40)) > 0;
            withSound += sound ? 1 : 0;

            await using var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token);
            Assert.True(prepared.StrictDeclineReason is null, $"{node.Name}: {prepared.StrictDeclineReason}");
            var session = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
            Assert.Equal("RAD.Bink", session.Description.Tracks[0].Codec);
            Assert.True(sound == session.Selection.AudioTrackId is not null, $"{node.Name}: sound {sound}");
            await using var first = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(token));
            Assert.Equal((TimeSpan.Zero, width, height), (first.Timestamp, first.Image.Width, first.Image.Height));
        }

        Assert.Equal(21, withSound);
    }

    /// <summary>The dump's .bik entries: name, MD5 and size.</summary>
    private static Dictionary<string, (string Md5, long Size)> DumpedMovies(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var movies = new Dictionary<string, (string, long)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            if (entry.Name.EndsWith(".bik", StringComparison.OrdinalIgnoreCase))
            {
                movies.Add(entry.Name.Split('/')[^1], (entry.Value[0].GetString()!, entry.Value[1].GetInt64()));
            }
        }

        return movies;
    }

    private static IEnumerable<AssetNode> Leaves(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Leaves);

    // MD5 here is a FILE IDENTITY check against the dumper's list, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));
#pragma warning restore CA5351
}
