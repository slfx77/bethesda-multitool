using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     RECORDS-POLISH-1 items 3 and 4 on the installed Fallout3.esm (opt-in, RUN_BUCKET_B=1). The values were measured
///     by the package's bounded reader (measure/fallout3.txt): MS01 (0x00014E94) stores 29 log entries whose QSDT bytes
///     are 0 (25), 0x01 (2) and 0x02 (2), stage 10's first 0; MS13RemoveCollarEffect (0x0005E0CC) stores -1 in Magic
///     School (+12), Resist Value (+16) and Actor Value (+68); RestoreHealth (0x0000014E) stores Actor Value 16. The
///     quest is read through the Records panel's typed route and `show`'s lookup, which agree; the effect through the
///     rows the reflection route asks for. Near misses (HEAD): "0x00", "0x01", "0x02"; "-1" three times.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout3RecordsPolishRetailTests
{
    private const uint Ms01 = 0x00014E94;
    private const uint RemoveCollar = 0x0005E0CC;
    private const uint RestoreHealth = 0x0000014E;

    private static readonly string[] Ms01Flags =
        ["Complete Quest (0x01)", "Complete Quest (0x01)", "Fail Quest (0x02)", "Fail Quest (0x02)"];

    [Fact]
    public async Task Stage_flags_and_magic_effect_values_read_by_name()
    {
        var esm = RealAssetPaths.Masters.Fallout3();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Fallout3.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        RecordCollection records = result.Records;
        Assert.Equal(BethesdaGame.Fallout3, records.Game);
        var resolver = records.CreateResolver();

        var quest = Assert.Single(records.Quests, candidate => candidate.FormId == Ms01);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(quest, records, resolver, out var panel));
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, resolver, Ms01, null, out var shown));
        var flags = FlagValues(panel!);
        Assert.Equal(flags, FlagValues(shown!));
        Assert.Equal(29, flags.Count);
        Assert.Equal(25, flags.Count(value => value == "None"));
        Assert.Equal(Ms01Flags, flags.Where(value => value != "None").Order(StringComparer.Ordinal));
        var stageTen = panel!.Sections.Single(section => section.Title == "Stages").Entries
            .First(entry => entry.Label.StartsWith("[10]", StringComparison.Ordinal));
        Assert.Equal("None", stageTen.Items!.First(item => item.Label == "Flags").Value);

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

        var health = Assert.Single(records.BaseEffects, effect => effect.FormId == RestoreHealth);
        var named = MagicEffectValueRows.Row(typeof(BaseEffectRecord), "ActorValue", health.ActorValue,
            "Actor Value", "General", resolver);
        Assert.Equal("16", named?.CodeText);
        Assert.NotEqual("16", named?.Value);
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
