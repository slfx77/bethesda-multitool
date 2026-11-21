using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     SKYRIM-RECORD-VIEWS, retail (RUN_BUCKET_B=1): the installed original Skyrim.esm opened alone, read through the
///     load-order selection view as the window reads it (its records are the rebaser's clones, read through their
///     origin). Pinned values are independent readings: the stage indexes, QSDT bytes and NNAM string id by
///     SKYRIM-RECORD-VIEWS/tools/read_qust.py (measure/skyrim-pc.txt, the text from Skyrim_English.STRINGS), the
///     fragment names and LvlDamage3 = 50 by the VMAD-PAPYRUS design's expected-skyrim.txt (VMAD-DECODE Evidence 1, 3)
///     and again by SKYRIM-RECORD-VIEWS/tools/read_vmad.py (measure/da15return-vmad-pc.txt, jailquest-vmad-pc.txt,
///     blade-vmad-pc.txt).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimRecordViewsRetailTests
{
    private const uint Da15Return = 0x0010FF8F;
    private const uint JailQuest = 0x0010D9F4;
    private const uint TrapBladeSwinging01DustFX = 0x000F8C9B;

    private static readonly string[] Da15ReturnStages =
    [
        "[0]|Flags 0x00; Papyrus Fragment_6",
        "[10]|Flags 0x00; Papyrus Fragment_5",
        "[200]|Flags 0x00; Papyrus Fragment_3"
    ];

    // Stage 10's INDX stores Flags 0x02 (Start Up Stage) and no log entry: the row shows 0x00, the QSDT reading.
    private static readonly string[] JailQuestStages =
    [
        "[10]|Flags 0x00",
        "[20]|Flags 0x00; Papyrus Fragment_0",
        "[100]|Flags 0x01; Papyrus Fragment_1"
    ];

    private static readonly string[] JailQuestObjectives = ["[10]|Retrieve your posessions"];

    [Fact]
    public async Task A_quest_shows_its_annotated_stages_and_its_objective_text()
    {
        var records = await RecordsAsync();
        var da15 = Assert.Single(records.GenericRecords, record => record.FormId == Da15Return);
        var jail = Assert.Single(records.GenericRecords, record => record.FormId == JailQuest);

        var da15Rows = SkyrimRecordViewsTests.WindowRows(da15, records);
        var jailRows = SkyrimRecordViewsTests.WindowRows(jail, records);

        // Near misses, build 40R's window: no Stages list (so no "[10]: Flags 0x00; Papyrus Fragment_5") and the
        // objective "(no text)".
        Assert.Equal(Da15ReturnStages, SkyrimRecordViewsTests.Items(da15Rows, "Stages"));
        Assert.Equal(JailQuestStages, SkyrimRecordViewsTests.Items(jailRows, "Stages"));
        Assert.Equal(JailQuestObjectives, SkyrimRecordViewsTests.Items(jailRows, "Objectives"));
    }

    [Fact]
    public async Task The_activator_under_World_Objects_shows_BladeTrap()
    {
        var records = await RecordsAsync();
        var typed = Assert.Single(records.Activators, activator => activator.FormId == TrapBladeSwinging01DustFX);

        var rows = PapyrusScriptPropertyRows.AppendTo([], typed, typed.FormId, records, null,
            PapyrusScriptSectionsTests.Strings);

        // Near miss, build 40R's window (the look's 02-blade.png): no Papyrus row at all for the typed record.
        var script = Assert.Single(rows, row => row.Category == "Papyrus Scripts" && row.Name == "BladeTrap");
        var property = Assert.Single(script.SubItems!, item => item.Name == "LvlDamage3");
        Assert.Equal("Int32 = 50", property.Value);
    }

    private static async Task<RecordCollection> RecordsAsync()
    {
        var path = RealAssetPaths.Masters.Skyrim();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Skyrim.esm"));

        // Never disposed: RealAssetEsmCache owns the result and keeps its file open, as the window's session does.
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var order = PrimaryPluginOrder.Create(path, [], PluginLoadOrder.ReadMasters);
        return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]).Records;
    }
}
