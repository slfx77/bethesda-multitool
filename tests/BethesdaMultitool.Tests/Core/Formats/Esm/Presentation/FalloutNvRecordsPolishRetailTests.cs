using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     RECORDS-POLISH-1 items 3 and 4 on the installed FalloutNV.esm (opt-in, RUN_BUCKET_B=1), the route New Vegas
///     shares with Fallout 3. The values were measured by the package's bounded reader (measure/falloutnv.txt):
///     VMS55b (0x001638F0) stores four log entries whose QSDT bytes are 0, 0, 0x01 and 0x02; MS13RemoveCollarEffect
///     (0x0005E0CC) stores -1 in Magic School, Resist Value and Actor Value. Near misses (HEAD): "0x00", "0x01",
///     "0x02"; "-1" three times.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutNvRecordsPolishRetailTests
{
    private const uint Vms55B = 0x001638F0;
    private const uint RemoveCollar = 0x0005E0CC;

    private static readonly string[] Vms55BFlags = ["Complete Quest (0x01)", "Fail Quest (0x02)", "None", "None"];

    [Fact]
    public async Task Stage_flags_and_magic_effect_values_read_by_name()
    {
        var esm = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        RecordCollection records = result.Records;
        Assert.Equal(BethesdaGame.FalloutNewVegas, records.Game);
        var resolver = records.CreateResolver();

        var quest = Assert.Single(records.Quests, candidate => candidate.FormId == Vms55B);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(quest, records, resolver, out var panel));
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, resolver, Vms55B, null, out var shown));
        var flags = FlagValues(panel!);
        Assert.Equal(flags, FlagValues(shown!));
        Assert.Equal(Vms55BFlags, flags.Order(StringComparer.Ordinal));

        var collar = Assert.Single(records.BaseEffects, effect => effect.FormId == RemoveCollar);
        foreach (var (property, value) in new[]
                 {
                     ("MagicSchool", collar.MagicSchool), ("ResistValue", collar.ResistValue),
                     ("ActorValue", collar.ActorValue)
                 })
        {
            var row = MagicEffectValueRows.Row(typeof(BaseEffectRecord), property, value, property, "General",
                resolver);
            Assert.Equal(("None", "-1"), (row?.Value, row?.CodeText));
        }
    }

    private static List<string> FlagValues(RecordDetailModel model)
    {
        return model.Sections.Single(section => section.Title == "Stages").Entries
            .SelectMany(entry => entry.Items ?? [])
            .Where(item => item.Label == "Flags")
            .Select(item => item.Value)
            .ToList();
    }
}
