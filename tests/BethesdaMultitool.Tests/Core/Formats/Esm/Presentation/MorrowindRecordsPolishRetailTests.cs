using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     RECORDS-POLISH-1 items 1 and 2 on the installed Morrowind.esm (opt-in, RUN_BUCKET_B=1), through the Records
///     panel's Morrowind route (Tes3RecordPropertyAdapter, then PanelRowRules, as EsmBrowserTreeBuilder.BuildProperties
///     shows them). The values were measured by the package's bounded reader (measure/morrowind.txt): the Iron Dagger's
///     WPDT flags (+28) and Yatur gro-Shak's AIDT services (+8) are 0; a_netch_m_boot_f stores FNAM "Argonian" and
///     BYDT 09 00 00 02; the master holds 1,125 BODY records, every FNAM a RACE id. Near misses (HEAD): the dagger's
///     Flags only under Advanced and the Services row "0x00000000"; the boot part titled "Argonian" with a
///     "Name Argonian" row. Fix pass: the 430 SOUN records, "Stone Door Open 1" storing FNAM "Fx\Stone01.wav"
///     (measure/morrowind-fix.txt), titled by their ids; near miss, the sound titled by its file.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindRecordsPolishRetailTests
{
    [Fact]
    public async Task Zero_flags_read_none_and_body_parts_are_titled_by_their_ids()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        RecordCollection records = result.Records;
        var resolver = records.CreateResolver();

        var dagger = Rows(Find(records, "WEAP", "iron dagger"), records, resolver);
        Assert.Equal("None", Value(dagger, "Data", "Flags", false));
        Assert.Equal("0x00000000", Value(dagger, "Data", "Flags", true));
        var yatur = Rows(Find(records, "NPC_", "yatur gro-shak"), records, resolver);
        Assert.Equal("None", Value(yatur, "AI", "Services", false));
        Assert.Equal("0x00000000", Value(yatur, "AI", "Services", true));

        var merchant = Rows(Find(records, "NPC_", "mebestian ence"), records, resolver);
        Assert.Equal("0x0000369F", Value(merchant, "AI", "Services", true));
        var services = Value(merchant, "AI", "Services", false)?.Split(", ");
        Assert.NotNull(services);
        Assert.Contains("Repair Items", services);
        Assert.DoesNotContain("Repair", services);

        var boot = Find(records, "BODY", "a_netch_m_boot_f");
        Assert.Null(boot.FullName);
        Assert.False(records.FormIdToDisplayName.ContainsKey(boot.FormId));
        var bootRows = Rows(boot, records, resolver);
        Assert.DoesNotContain(bootRows, row => row.Name == "Name");
        Assert.Equal("Argonian", Assert.Single(bootRows, row => row.Name == "Skin Race").Value);

        var bodies = records.GenericRecords.Where(record => record.RecordType == "BODY").ToList();
        Assert.Equal(1125, bodies.Count);
        Assert.All(bodies, body => Assert.Null(body.FullName));

        // Fix pass: a SOUN's FNAM is its file, not its name (430 SOUN, each with an FNAM: measure/morrowind-fix.txt).
        var sound = Find(records, "SOUN", "Stone Door Open 1");
        Assert.Null(sound.FullName);
        var soundRows = Rows(sound, records, resolver);
        Assert.DoesNotContain(soundRows, row => row.Name == "Name");
        Assert.Equal(@"Fx\Stone01.wav", Assert.Single(soundRows, row => row.Name == "Sound Filename").Value);
        var sounds = records.GenericRecords.Where(record => record.RecordType == "SOUN").ToList();
        Assert.Equal(430, sounds.Count);
        Assert.All(sounds, record => Assert.Null(record.FullName));
    }

    private static GenericEsmRecord Find(RecordCollection records, string type, string id)
    {
        var found = records.GenericRecords.Where(record =>
                record.RecordType == type && string.Equals(record.EditorId, id, StringComparison.OrdinalIgnoreCase))
            .MaxBy(record => record.FormId);
        Assert.NotNull(found);
        return found;
    }

    private static List<EsmPropertyEntry> Rows(GenericEsmRecord record, RecordCollection records,
        FormIdResolver resolver)
    {
        return PanelRowRules.Apply(Tes3RecordPropertyAdapter.Convert(record, records, resolver));
    }

    private static string? Value(List<EsmPropertyEntry> rows, string category, string name, bool advanced)
    {
        return rows.SingleOrDefault(row =>
            row.Category == category && row.Name == name && row.IsAdvanced == advanced && !row.IsExpandable)?.Value;
    }
}
