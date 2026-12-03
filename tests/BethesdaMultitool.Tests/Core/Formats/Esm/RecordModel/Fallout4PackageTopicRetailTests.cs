using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Fallout 4 GMST, PACK and DIAL views (VIEWS-FO4-REST) over the installed Fallout4.esm,
///     through the real loader, its plugin tables (Fallout4 - Interface.ba2), the lazy decoder and the registered
///     profiles. Every expected number was measured outside BMT by the package's tools/measure_fo4.py, census2.py and
///     census3.py (a bounded reader of the master and its English .STRINGS), so BMT has to reproduce them: what the
///     synthetic cases cannot show is that the master's 1,207 string settings resolve through its own table loaded
///     the way the app loads it, and that the combat-style and schedule rules hold over every retail package.
///     SeventySix.esm (about 9 GB to load) is not loaded: Fallout 76 is pinned by the synthetic cases.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public class Fallout4PackageTopicRetailTests
{
    private const long MeasuredSize = 330_776_576;

    [Fact]
    public async Task Fallout4Esm_GameSettingsPackagesAndTopics()
    {
        var esm = RealAssetPaths.Masters.Fallout4();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        Assert.SkipWhen(new FileInfo(esm).Length != MeasuredSize,
            $"{esm} is not the measured file ({MeasuredSize:N0} bytes); the pins need re-measuring.");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        AssertGameSettings(records);
        AssertPackages(records, resolver);
        AssertTopics(records, resolver);
        Assert.DoesNotContain(records.GenericRecords, record => record.RecordType == "CREA");
    }

    // 2,039 settings, every DATA four bytes and decoded; 1,207 string settings: 1,156 resolved in .STRINGS, 51 id 0,
    // none missing. Near miss (HEAD): every one was "<4 bytes>".
    private static void AssertGameSettings(RecordCollection records)
    {
        var settings = records.GenericRecords.Where(record => record.RecordType == "GMST")
            .Select(record => (record.FormId, record.EditorId, Data: Data(record)))
            .ToList();
        Assert.Equal(2039, settings.Count);
        Assert.All(settings, setting => Assert.False(setting.Data.IsRaw, $"{setting.FormId:X8} stays raw"));

        var strings = settings.Where(setting => setting.EditorId is { Length: > 0 } id && id[0] == 's').ToList();
        Assert.Equal(1207, strings.Count);
        Assert.All(strings, setting => Assert.Equal(LStringKind.Strings, setting.Data.StringTable));
        Assert.Equal(51, strings.Count(setting => setting.Data.RawValue is 0u && setting.Data.Value == ""));
        Assert.Equal(0, strings.Count(setting =>
            setting.Data.Value?.StartsWith(LStringFieldKinds.NotFoundText, StringComparison.Ordinal) == true));
        Assert.Equal(1156, strings.Count(setting => !string.IsNullOrEmpty(setting.Data.Value)));

        Assert.Equal("OK", Text(settings, 0x000D4DDF));
        Assert.Equal("Yes", Text(settings, 0x000D49D1));
        Assert.Equal("No", Text(settings, 0x000D4D1A));
        Assert.Equal("Cancel", Text(settings, 0x000D49C4));
        Assert.Equal("0.8", Text(settings, 0x00249BBD)); // fBarterSellMax
    }

    // 3,828 packages: type 18 on 3,720 and 19 on 108; a combat style on 18 (near miss: 2,088 hold a four-byte CNAM
    // somewhere, the first CNAM rule); month 0 on 1,872 and -1 on 1,956; an owner quest on 2,015.
    private static void AssertPackages(RecordCollection records, FormIdResolver resolver)
    {
        var profile = RecordProfiles.Get("PACK")!;
        var packages = records.GenericRecords.Where(record => record.RecordType == "PACK")
            .Select(record => (record.FormId, Tree: record.DecodedTree!,
                Model: profile.Build(record.FormId, record.EditorId, record.FullName, record.DecodedTree!,
                    records.Game, resolver, null)))
            .ToList();
        Assert.Equal(3828, packages.Count);
        Assert.Equal(3720, packages.Count(p => Row(p.Model, "Type") == "Package"));
        Assert.Equal(108, packages.Count(p => Row(p.Model, "Type") == "Package Template"));
        Assert.Equal(18, packages.Count(p => Row(p.Model, "Combat Style") is not null));
        Assert.Equal(2088, packages.Count(p => p.Tree.Any(node => node.Signature == "CNAM" && node.RawValue is uint)));
        Assert.Equal(1872, packages.Count(p => Row(p.Model, "Month") == "0"));
        Assert.Equal(1956, packages.Count(p => Row(p.Model, "Month") == "-1"));
        Assert.Equal(2015, packages.Count(p => Row(p.Model, "Owner Quest") is not null));
        Assert.DoesNotContain(packages, p => p.Model.Sections.Any(section =>
            section.Title is "Location" or "Target" or "Use Weapon"));

        var jacob = packages.Single(p => p.FormId == 0x00248D84).Model; // MS17JacobDaytimePackage
        Assert.Equal("0x0000", Row(jacob, "Guard page flags"));
        Assert.Equal(4, packages.Count(p => Entry(p.Model, "Guard page flags")?.CodeText == "0x0004"));
        Assert.Equal(3824, packages.Count(p => Row(p.Model, "Guard page flags") == "0x0000"));
        foreach (var id in new[] { 0x000604C5u, 0x00180117u })
        {
            var guard = Entry(packages.Single(p => p.FormId == id).Model, "Guard page flags");
            Assert.Equal("Remain Near Reference to Guard", guard?.CodeMeaning);
            Assert.Equal("0x0004", guard?.CodeText);
        }

        Assert.Equal("Package", Row(jacob, "Type"));
        Assert.Equal("Run", Row(jacob, "Preferred Speed"));
        Assert.Equal("0", Row(jacob, "Month"));
        Assert.Equal("12", Row(jacob, "Hour"));
        Assert.Equal("360", Row(jacob, "Duration (minutes)"));
        Assert.Equal("15", Row(jacob, "Data Input Count"));
        Assert.Equal(0x00022A08u, Entry(jacob, "Owner Quest")?.LinkedFormId);
        Assert.Equal(0x00002CB1u, Entry(jacob, "Package Template")?.LinkedFormId);
    }

    // 35,443 topics, each with its QNAM quest; the categories by Fallout 4's schema. DialogueDiamondCitySharedQuestion
    // through `show`'s lookup.
    private static void AssertTopics(RecordCollection records, FormIdResolver resolver)
    {
        var profile = RecordProfiles.Get("DIAL")!;
        var topics = records.GenericRecords.Where(record => record.RecordType == "DIAL")
            .Select(record => profile.Build(record.FormId, record.EditorId, record.FullName, record.DecodedTree!,
                records.Game, resolver, null))
            .ToList();
        Assert.Equal(35443, topics.Count);
        Assert.All(topics, topic => Assert.NotNull(Entry(topic, "Quest")?.LinkedFormId));
        var categories = string.Join(", ", topics.GroupBy(topic => Row(topic, "Category"))
            .OrderBy(group => Entry(group.First(), "Category")?.CodeText, StringComparer.Ordinal)
            .Select(group => group.Key + " " + group.Count().ToString(CultureInfo.InvariantCulture)));
        Assert.Equal("Player 1981, Command 18, Scene 31330, Combat 494, Favor 94, Detection 368, Service 2, "
                     + "Miscellaneous 1156", categories);

        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, resolver, 0x0001DAD7, null, out var shown));
        Assert.Equal("Player", Row(shown!, "Category"));
        Assert.Equal("2", Row(shown!, "Subtype"));
        Assert.Equal("RUMO", Row(shown!, "Subtype Name"));
        Assert.Equal("43", Row(shown!, "Info Count"));
        Assert.Equal(0x00003648u, Entry(shown!, "Quest")?.LinkedFormId);
        Assert.Equal(0x0001DADAu, Entry(shown!, "Branch")?.LinkedFormId);
        Assert.Null(Row(shown!, "Journal Index"));
    }

    private static DecodedNodeView Data(GenericEsmRecord record)
    {
        var node = Assert.Single(record.DecodedTree!, candidate => candidate.Signature == "DATA");
        return new DecodedNodeView(node.Value, node.RawValue, node.StringTable, node.IsRaw);
    }

    private static string? Text(List<(uint FormId, string? EditorId, DecodedNodeView Data)> settings, uint formId)
    {
        return settings.Single(setting => setting.FormId == formId).Data.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }

    // What the test keeps of a GMST's DATA node, so the lazy tree need not stay referenced.
    private sealed record DecodedNodeView(string? Value, object? RawValue, LStringKind? StringTable, bool IsRaw);
}
