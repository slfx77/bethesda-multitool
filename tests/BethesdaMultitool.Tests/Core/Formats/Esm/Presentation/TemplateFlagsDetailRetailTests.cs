using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     TEMPLATE-FLAGS-PANEL on the installed New Vegas master (opt-in, RUN_BUCKET_B=1): Mags (NPC_ 0x104315) and Lily
///     (CREA 0x13D834), the look's actors, read through the Records tab's typed route, the panel's rows and the schema
///     profile over the load's own tree. The values were measured in FalloutNV.esm by the package's bounded reader
///     (Mags: template flags 0x0016, TPLT NCRTrooperAAMTEMPLATE 0x08D423; Lily: 0x0008, TPLT CrSuperMutant1MeleeA
///     0x03A147). Near miss: before this package neither actor has a Template Flags row and Lily no Template link.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TemplateFlagsDetailRetailTests
{
    private const uint Mags = 0x104315;
    private const uint MagsTemplate = 0x08D423;
    private const uint Lily = 0x13D834;
    private const uint LilyTemplate = 0x03A147;

    [Fact]
    public async Task Mags_and_lily_show_their_measured_template_flags_and_template_links()
    {
        var esm = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.FalloutNewVegas, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var mags = Assert.Single(records.Npcs, npc => npc.FormId == Mags);
        var lily = Assert.Single(records.Creatures, creature => creature.FormId == Lily);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(mags, records, resolver, out var magsModel));
        Assert.True(RecordDetailPresenter.TryBuildForRecord(lily, records, resolver, out var lilyModel));
        var magsProfiled = new NpcProfile().Build(Mags, mags.EditorId, mags.FullName,
            records.DecodedTreesByFormId[Mags], records.Game, resolver, records);
        var lilyProfiled = new CreatureProfile().Build(Lily, lily.EditorId, lily.FullName,
            records.DecodedTreesByFormId[Lily], records.Game, resolver, records);

        foreach (var model in new[] { magsModel!, magsProfiled })
        {
            Assert.Equal("Use Stats, Use Factions, Use AI Data (0x0016)", Entry(model, "Template Flags")?.Value);
            Assert.Equal(MagsTemplate, Entry(model, "Template")?.LinkedFormId);
        }

        foreach (var model in new[] { lilyModel!, lilyProfiled })
        {
            Assert.Equal("Use Actor Effect List (0x0008)", Entry(model, "Template Flags")?.Value);
            Assert.Equal(LilyTemplate, Entry(model, "Template")?.LinkedFormId);
        }

        // The panel's rows, as the look reads them: the names, and the code in the Advanced area.
        var rows = RecordDetailPropertyAdapter.Convert(magsModel!).Where(row => row.Name == "Template Flags").ToList();
        Assert.Equal(["Use Stats, Use Factions, Use AI Data", "0x0016"], rows.Select(row => row.Value));
        Assert.Equal([false, true], rows.Select(row => row.IsAdvanced));
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label) =>
        model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
}
