using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     SKYRIM-QUEST-DNAM, retail (RUN_BUCKET_B=1): the installed original Skyrim.esm opened alone, read through the
///     load-order selection view as the window reads it, each quest's Identity rows through
///     <see cref="SkyrimRecordViewsTests.WindowRows" />. The pinned values are independent readings of the stored DNAM
///     by SKYRIM-QUEST-DNAM/tools/read_dnam.py (measure/dnam-pc.txt): DA15Return 00 00 46 00 .. 00 (Priority 70, Type
///     0), MQ101 00 01 50 00 .. 01 00 00 00 (Flags 0x0100, Priority 80, Type 1), MS05 11 01 3c 00 .. 08 00 00 00
///     (Flags 0x0111, Priority 60, Type 8).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimQuestGeneralRetailTests
{
    private const uint Da15Return = 0x0010FF8F;
    private const uint Mq101 = 0x0003372B;
    private const uint Ms05 = 0x00053511;

    [Fact]
    public async Task A_quest_shows_the_priority_flags_and_type_its_DNAM_stores()
    {
        var records = await RecordsAsync();

        var da15 = Rows(records, Da15Return);
        var mq101 = Rows(records, Mq101);
        var ms05 = Rows(records, Ms05);

        // Near miss, the DATA read before SKYRIM-QUEST-DNAM: Priority 0, Flags 0x00 and Quest Delay 0.00 on all three.
        Assert.Equal("70", SkyrimQuestGeneralTests.Shown(da15, "Priority"));
        Assert.Equal("None", SkyrimQuestGeneralTests.Shown(da15, "Type"));
        Assert.Equal("80", SkyrimQuestGeneralTests.Shown(mq101, "Priority"));
        Assert.Equal("Run Once", SkyrimQuestGeneralTests.Shown(mq101, "Flags"));
        Assert.Equal("0x0100", SkyrimQuestGeneralTests.InAdvanced(mq101, "Flags"));
        Assert.Equal("Main Quest", SkyrimQuestGeneralTests.Shown(mq101, "Type"));
        Assert.Equal("60", SkyrimQuestGeneralTests.Shown(ms05, "Priority"));
        Assert.Equal("Start Game Enabled, Starts Enabled, Run Once", SkyrimQuestGeneralTests.Shown(ms05, "Flags"));
        Assert.Equal("Side Quest", SkyrimQuestGeneralTests.Shown(ms05, "Type"));
        Assert.Null(SkyrimQuestGeneralTests.Shown(ms05, "Quest Delay"));
    }

    private static List<EsmPropertyEntry> Rows(RecordCollection records, uint formId)
    {
        var record = Assert.Single(records.GenericRecords, candidate => candidate.FormId == formId);
        return SkyrimRecordViewsTests.WindowRows(record, records);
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
