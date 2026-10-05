using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Tri;

/// <summary>
///     The shipped FNV human-part TRIs against the per-part channel table of Shared docs/m5-lip-clock-binding.md:96-117,
///     identified by content hash (the archive itself is not pinned).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FaceGenMorphNamePolicyRetailTests
{
    /// <summary>LIP tracks 0 to 29: every facial channel; tracks 30 to 32 are head transforms, not morphs.</summary>
    private static readonly string[] _facialChannels = [.. LipTimeline.Tracks.Take(30).Select(static track => track.Name)];

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public FaceGenMorphNamePolicyRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     Each part maps exactly the documented channels under the repair policy, with no ambiguity; Eee binds a raw
    ///     Ee on exactly the head and lower teeth. Control: under the exact-source policy Eee is missing on every part,
    ///     so the head would carry 29 channels instead of the documented 30.
    /// </summary>
    [Theory]
    [InlineData("headhuman", "6262171ec744cf58ee7cf4e1fbe18482a8d589b948e6c968ff6caaa8712c227c",
        "Aah BigAah BMP ChJSh DST Eee Eh FV I K N Oh OohQ R Th W BlinkLeft BlinkRight BrowDownLeft BrowDownRight BrowInLeft BrowInRight BrowUpLeft BrowUpRight LookDown LookLeft LookRight LookUp SquintLeft SquintRight",
        true)]
    [InlineData("mouthhuman", "898b57abb60a4706da6c706b3950bfcecf91f5d6597ccc612cced158c67cd744", "Aah BigAah W", false)]
    [InlineData("teethlowerhuman", "0336df3eef0f45841186712d29d3235f2dfb1c8d00f731c1a7d999d57cb46e76",
        "Aah BigAah Eee Eh I K N Oh Th W", true)]
    [InlineData("teethupperhuman", "328d3d6c53d1d01d376aed350fcc627206770e1cfb1142a963de0a3f42986574", "", false)]
    [InlineData("tonguehuman", "8c5105369f0efb1d9e009b1cc7d5c8cca6e44254faaf26b941527a476780e38c",
        "Aah BigAah Eh N Oh Th W", false)]
    [InlineData("eyelefthuman", "ab68e44b6227585116093e461562812a444466b1f648f192fa1612263a10019b",
        "LookDown LookLeft LookRight LookUp", false)]
    [InlineData("eyerighthuman", "50ab3df4c932dfc658c534b7c3c604c461237d07e7334bac9020588404b92cd3",
        "LookDown LookLeft LookRight LookUp", false)]
    public void HumanPartMapsTheDocumentedChannels(string part, string sha256, string expectedChannels, bool repairsEee)
    {
        var archive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Meshes.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Fallout - Meshes.bsa"));
        using var extractor = new BsaExtractor(archive);
        var record = extractor.Archive.FindFile($@"meshes\characters\head\{part}.tri");
        Assert.NotNull(record);
        var document = TriReader.Read(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
        Assert.Equal(sha256.ToUpperInvariant(), document.SourceHash);
        var policy = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility;

        var mapped = new List<string>();
        foreach (var channel in _facialChannels)
        {
            var result = policy.Resolve(document, channel);
            Assert.NotEqual(FaceGenMorphNameStatus.Ambiguous, result.Status);
            Assert.Equal(repairsEee && channel == FaceGenMorphNamePolicy.CanonicalEeeChannel, result.UsedEeCompatibility);
            Assert.Empty(result.Conflicts);
            if (result.Status == FaceGenMorphNameStatus.Mapped)
            {
                mapped.Add(channel);
            }
        }

        Assert.Equal(expectedChannels.Split(' ', StringSplitOptions.RemoveEmptyEntries), mapped);
        Assert.Equal(FaceGenMorphNameStatus.Missing, FaceGenMorphNamePolicy.ExactSource.Resolve(document, "Eee").Status);
        foreach (var transform in new[] { "HeadPitch", "HeadRoll", "HeadYaw" })
        {
            Assert.Equal(FaceGenMorphNameStatus.Missing, policy.Resolve(document, transform).Status);
        }
    }
}
