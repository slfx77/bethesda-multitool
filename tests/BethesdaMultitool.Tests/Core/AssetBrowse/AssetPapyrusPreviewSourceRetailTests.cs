using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>; skipped when the data is missing): the Assets Papyrus preview of one Skyrim quest
///     script, read from the Steam Disc build's <c>Skyrim - Misc.bsa</c> opened alone as Explore opens a lone archive (the
///     archive the Archive Extractor's View Papyrus was used on). The script and its fragments are the ones
///     <c>PapyrusScriptRetailTests</c> opens through the records panel's link.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetPapyrusPreviewSourceRetailTests
{
    /// <summary>
    ///     QF_DA15Return_0010FF8F opens with its whole source and listing, named from the archive. Near misses: the
    ///     archive's drive path in the line, and one fragment shown in place of the whole script.
    /// </summary>
    [Fact]
    public void A_skyrim_quest_script_opens_from_the_misc_archive()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(
            @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data\Skyrim - Misc.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The Skyrim Steam Disc build's Skyrim - Misc.bsa"));
        using var session = AssetBrowseSession.OpenArchive(path!);
        var scripts = Assert.Single(session.Root.Children,
            child => child.Name.Equals("scripts", StringComparison.OrdinalIgnoreCase));
        var node = Assert.Single(scripts.Children,
            child => child.Name.Equals("QF_DA15Return_0010FF8F.pex", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AssetPreviewSurface.Papyrus, AssetPreviewRouting.Select(null, node, nativeDocumentAvailable: true));

        var view = AssetPapyrusPreviewSource.Load(session, node, ApplicationStrings.Create(CultureInfo.InvariantCulture),
            TestContext.Current.CancellationToken);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(node.VirtualPath + " from Skyrim - Misc.bsa", view.Message);
        Assert.DoesNotContain(Path.GetDirectoryName(path!)!, view.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Function Fragment_3()", view.FullSource, StringComparison.Ordinal);
        Assert.Contains("Function Fragment_5()", view.FullSource, StringComparison.Ordinal);
        Assert.NotNull(view.Listing);
    }
}
