using System.Globalization;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Papyrus;

/// <summary>
///     Opt-in (VMAD-PAPYRUS-LINK): one Skyrim quest fragment through the installed Data folder, as the records panel's
///     link opens it. DA15Return's VMAD names Fragment_6, Fragment_5 and Fragment_3 for stages 0, 10 and 200 (design
///     section 7, out/expected-skyrim.txt); the installed folder holds no loose script and 9,286 of its 9,357 VMAD
///     script names resolve to Skyrim - Misc.bsa (design D11, out/pex-skyrim.txt). No master is parsed: only the mount
///     is touched (the archive tables up to Skyrim - Misc.bsa, lazily).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class PapyrusScriptRetailTests
{
    /// <summary>
    ///     The stage 10 fragment opens on Fragment_5 alone, read from Skyrim - Misc.bsa. Near misses: the whole script
    ///     (which also holds Fragment_3), and a function the script lacks, which is stated instead.
    /// </summary>
    [Fact]
    public void A_skyrim_quest_fragment_opens_on_its_function()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipUnless(master is not null, "Skyrim.esm not found (install Skyrim or set BETHESDA_TEST_DATA_ROOT).");
        var folder = Path.GetDirectoryName(Path.GetFullPath(master)) ?? "";
        Assert.SkipUnless(File.Exists(Path.Combine(folder, "Skyrim - Misc.bsa")),
            $"Skyrim - Misc.bsa is not beside {master}: a master copied alone has no scripts to open.");
        var strings = ApplicationStrings.Create(CultureInfo.InvariantCulture);

        var view = PapyrusScriptViewer.OpenForPlugin(master, BethesdaGame.Skyrim,
            new PapyrusScriptLink("QF_DA15Return_0010FF8F", "Fragment_5"), strings);
        var missing = PapyrusScriptViewer.OpenForPlugin(master, BethesdaGame.Skyrim,
            new PapyrusScriptLink("QF_DA15Return_0010FF8F", "Fragment_99"), strings);

        Assert.Equal(PapyrusScriptOutcome.Opened, view.Outcome);
        Assert.Equal(@"Scripts\QF_DA15Return_0010FF8F.pex from Skyrim - Misc.bsa", view.Message);
        Assert.StartsWith("Function Fragment_5()", view.FunctionSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Function Fragment_3()", view.FunctionSource, StringComparison.Ordinal);
        Assert.Contains("Function Fragment_3()", view.FullSource, StringComparison.Ordinal);
        Assert.Equal(PapyrusScriptOutcome.FunctionMissing, missing.Outcome);
        Assert.NotNull(missing.FullSource);
    }
}
