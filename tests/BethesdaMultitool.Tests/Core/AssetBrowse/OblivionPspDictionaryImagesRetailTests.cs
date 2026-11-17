using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the June 2006 build's loose texture dictionaries in Explore &gt; Assets
///     (<see cref="OblivionPspDictionaryImages" />), on the build tree opened as Explore opens it. The one census pin is the
///     number of members named <c>.txd</c>; the raster counts and sizes are printed (FIRST-RUN), and the decode is a
///     consistency check: its frames come from the same reader that counts the rasters.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspDictionaryImagesRetailTests(ITestOutputHelper output)
{
    private const string June2006 = "2006-6-9";

    // Measured: TestOutput/mobile-20261111/PSP-CLUMP/measure/census-2006-6-9.txt, line key M10|2006-6-9|ext|txd (value
    // 5): five members of the June 2006 pack are named .txd (no other build's census has an ext|txd line).
    private const int JuneDictionaries = 5;

    private static readonly IStringCatalog English = new EnglishCatalog();

    /// <summary>
    ///     The five <c>.txd</c> members at the tree root are textures of the pack, each decodes with no raster skipped, and
    ///     each routes to the image preview, whose frames are the decode's. FIRST-RUN: each member's raster count and
    ///     frame sizes and the total raster count are printed, not pinned; each member must give at least one frame.
    ///     Catches: the tree as it was (Raw: the kind assertion), a layer label the rule does not recognize on the retail
    ///     mount, a retail raster the decode skips (the diagnostic names it), a frame whose pixel count does not match
    ///     its size.
    /// </summary>
    [Fact]
    public void June2006_FiveDictionaries_AreTexturesThatDecode()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(June2006);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + June2006));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: token);
        Assert.NotNull(session);
        var dictionaries = session.Root.Children
            .Where(static node => node.Kind != AssetNodeKind.Folder &&
                                  node.Name.EndsWith(".txd", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(JuneDictionaries, dictionaries.Length);
        var rasters = 0;
        foreach (var node in dictionaries)
        {
            Assert.Equal(AssetNodeKind.Texture, node.Kind);
            Assert.True(OblivionPspDictionaryImages.IsCandidate(node), node.Name + " from " + node.Source);
            var decoded = OblivionPspDictionaryImages.TryDecode(session, node,
                OblivionPspDictionaryImages.MaximumDecodedBytes, token);
            Assert.NotNull(decoded);
            Assert.True(decoded.Diagnostic is null, node.Name + ": " + decoded.Diagnostic?.Resolve(English));
            Assert.NotEmpty(decoded.Frames);
            Assert.All(decoded.Frames, static frame =>
                Assert.Equal((long)frame.Width * frame.Height * 4, frame.Rgba.LongLength));
            Assert.Equal(AssetPreviewSurface.Image, AssetPreviewRouting.Select(null, node, true));
            var preview = AssetImagePreviewSource.TryLoad(session, node, token);
            Assert.NotNull(preview);
            Assert.Equal(decoded.Frames.Count, preview.Frames.Count);

            rasters += decoded.Frames.Count;
            output.WriteLine(node.Name + ": " + decoded.Frames.Count.ToString(CultureInfo.InvariantCulture) +
                             " raster(s): " + string.Join(", ", decoded.Frames.Select(static frame =>
                                 frame.Label + " " + frame.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                                 frame.Height.ToString(CultureInfo.InvariantCulture))));
        }

        // FIRST-RUN: the total is printed for the first run to record; no census line holds it.
        output.WriteLine("FIRST-RUN total rasters of the five dictionaries: " +
                         rasters.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The English resources as a catalog, for a readable failure message; an unknown key stays the key.</summary>
    private sealed class EnglishCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => EnglishResources.All.TryGetValue(key, out var value) ? value : key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            string.Format(CultureInfo.InvariantCulture, GetString(key), arguments);
    }
}
