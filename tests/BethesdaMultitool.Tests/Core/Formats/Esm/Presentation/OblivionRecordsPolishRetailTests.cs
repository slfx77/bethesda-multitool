using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     RECORDS-POLISH-1 items 5 and 6 on the installed Steam Oblivion.esm (opt-in, RUN_BUCKET_B=1), through the views
///     the Records panel and `show` take. The values were measured by the package's bounded reader
///     (measure/oblivion.txt): 2,393 SCPT, each with one 20-byte SCHR whose u32 Type at +16 is 0 (2,031), 1 (265) or
///     0x100 (97) and whose bytes 18 and 19 are 00 00 in all; AbandonedMineTrap02Script (0x00033B09) SCHR 00 00 00 00
///     02 00 00 00 64 00 00 00 01 00 00 00 00 00 00 00, one local "triggered" (index 1, long or short), SCRO 0x00033B00
///     and 0x00000014; SE13JyggalagKnockDownSpellSCRIPT (0x000948DF) Type 0x100; SESacellumSpeechScript (0x00092B0E)
///     Type 1; MCDoubleBed02R (0x00086E66) MNAM 02 00 00 80 and LCChair01F (0x0002F18A) MNAM 0C 00 00 40. Near
///     misses (HEAD): the typed script rows ("Is Compiled" False on all 2,393; `show`'s "Compiled flag"), and the
///     marker flags as their stored bytes.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionRecordsPolishRetailTests
{
    private const uint MineTrap = 0x00033B09;
    private const uint Jyggalag = 0x000948DF;
    private const uint Sacellum = 0x00092B0E;
    private const uint DoubleBed = 0x00086E66;
    private const uint Chair = 0x0002F18A;

    private static readonly string[] MineTrapHeader = ["Object", "1", "2", "100"];

    private static readonly string[] MineTrapReferences = ["0x00033B00", "0x00000014"];

    [Fact]
    public async Task Scripts_read_oblivions_layout_and_furniture_markers_read_by_number()
    {
        var esm = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        RecordCollection records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var types = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var script in records.Scripts)
        {
            Assert.True(OblivionScriptFields.TryBuildForRecord(script, records, resolver, out var model));
            Assert.DoesNotContain(model!.Sections.SelectMany(section => section.Entries),
                entry => entry.Label is "Is Compiled" or "Last Variable ID" or "Quest Script Delay");
            var type = Entry(model, "Basic Script Data", "Type")?.Value ?? "";
            types[type] = types.GetValueOrDefault(type) + 1;
        }

        Assert.Equal(2393, records.Scripts.Count);
        Assert.Equal(2031, types.GetValueOrDefault("Object"));
        Assert.Equal(265, types.GetValueOrDefault("Quest"));
        Assert.Equal(97, types.GetValueOrDefault("Magic Effect"));

        var mineTrap = Build(records, resolver, MineTrap);
        Assert.Equal(MineTrapHeader,
            mineTrap.Sections.Single(section => section.Title == "Basic Script Data").Entries.Select(e => e.Value));
        var local = Assert.Single(Items(mineTrap, "Local Variables"));
        Assert.Equal(("triggered", "Index 1, Is Long Or Short: Yes"), (local.Label, local.Value));
        Assert.Equal(MineTrapReferences, Items(mineTrap, "References").Select(item => $"0x{item.LinkedFormId:X8}"));
        Assert.Equal("Magic Effect", Entry(Build(records, resolver, Jyggalag), "Basic Script Data", "Type")?.Value);
        Assert.Equal("Quest", Entry(Build(records, resolver, Sacellum), "Basic Script Data", "Type")?.Value);
        var panel = RecordDetailPropertyAdapter.Convert(mineTrap);
        Assert.Equal("0", panel.Single(row => row.Name == "Type" && row.IsAdvanced).Value);

        // `show` takes the same view first in its chain.
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            Assert.True(ShowCommand.TryRender(records, resolver, MineTrap, null, new ShowRenderContext(console)));
        });
        Assert.Contains("Type: Object", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Compiled flag", output, StringComparison.Ordinal);

        Assert.Equal("0x80000002 (Marker 1, Sleeping)", MarkerFlags(records, resolver, DoubleBed));
        Assert.Equal("0x4000000C (Marker 2, Marker 3, Sitting)", MarkerFlags(records, resolver, Chair));
    }

    private static RecordDetailModel Build(RecordCollection records, FormIdResolver resolver, uint formId)
    {
        Assert.True(OblivionScriptFields.TryBuildForLookup(records, resolver, formId, null, out var model));
        return model!;
    }

    private static string? MarkerFlags(RecordCollection records, FormIdResolver resolver, uint formId)
    {
        Assert.True(OblivionWorldObjectFields.TryBuildForLookup(records, resolver, formId, null, out var model));
        return Entry(model!, "Furniture", "Marker Flags")?.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static List<RecordDetailListItem> Items(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? []).ToList();
    }
}
