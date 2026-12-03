using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Oblivion branch of the DIAL, QUST and PACK profiles (OB-TOPIC-QUEST-SHOW, 2026-11-17).
///     Every expected value was read from the masters outside BMT, by the lane's bounded reader
///     (TestOutput/matrix-plan-20261116/OB-TOPIC-QUEST-SHOW/measure/tools: tqp_census.py for the counts, tqp_digest.py
///     for the digests): the profiles have to reproduce them through the real loader, decoder and resolver. A digest is
///     SHA-256 over one line a record (FormID ascending, joined by "\n"), built by <see cref="Line" /> from the model:
///     "{TYPE} {FormID:X8}" and every row as "{section}/{label}={value}", a link as its FormID, a list as its items
///     joined by ";" (a linked item by its value, any other as "{label}={value}"); Editor ID, Name, Responses and the
///     INFO Records list are left out (names and INFO counts are the loader's, not this view's).
///     <para>
///         The Steam master (SHA-256 a26e21ea...) holds 3,817 DIAL, 390 QUST and 7,209 PACK; the Xbox 360 master of
///         the 2006-2-13 build (SHA-256 ecaa3ad3...) 2,871, 328 and 5,877. The Xbox 360 file is little-endian (it
///         starts "TES4"). It also stores 14,397 INFO records outside every group (8,392 at the top level after the
///         last group, 6,005 inside its TOFT block: the review's rev_toft.py, OB-TOPIC-QUEST-SHOW/review/
///         toft-x360.txt), each a copy, by FormID, of an INFO in a topic group, carrying the NAM1 text the in-group
///         copy lacks. BMT reads them as records and links each to its topic by FormID; the Oblivion view counts and
///         lists a FormID once (Attack: 220, not 439). Each fact runs only on the file whose SHA-256 the lane
///         measured: another file is skipped, not failed.
///     </para>
///     <para>
///         The digests are expected values from tqp_digest.py, written with the package's own formatting rules
///         (xEdit's names, the flags as "0x{hex} ({names})"); what they pin independently is the bytes: every type,
///         flag, priority, quest, stage, target, schedule, location and target field at its offset in every record.
///         The PACK lines include the stored operand for every location of kind 2 or 3.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionTopicQuestPackageProfileRetailTests
{
    private const uint AttackTopic = 0x000000DC;
    private const uint HaskillSummonQuest = 0x00091D1A;
    private const uint FlagonQuest = 0x00002E60;
    private const uint WorshipPackage = 0x00097641;
    private const uint ReadPackage = 0x00000F2A;
    private const uint ExplorePackage = 0x000292A7;
    private const uint FollowPackage = 0x00000A01;

    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const string Xbox360MasterSha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";

    // Rows of New Vegas's views a field of Oblivion's DIAL, QUST and PACK does not back.
    private static readonly string[] FalloutOnlyRows =
        ["Journal Index", "Speaker", "Dummy Prompt", "Quest Delay", "Repeatable", "Linked Start", "Summary"];

    private static readonly string[] SteamTopicTypes =
    [
        "Topic 3184", "Conversation 555", "Combat 16", "Persuasion 39", "Detection 4", "Service 14", "Miscellaneous 5"
    ];

    private static readonly string[] Xbox360TopicTypes =
    [
        "Topic 2448", "Conversation 345", "Combat 16", "Persuasion 39", "Detection 4", "Service 14", "Miscellaneous 5"
    ];

    private static readonly string[] SteamPackageTypes =
    [
        "Find 741", "Follow 208", "Escort 75", "Eat 829", "Sleep 725", "Wander 1820", "Travel 1924", "Accompany 40",
        "Use Item At 751", "Ambush 80", "Flee Not Combat 11", "Cast Magic 5"
    ];

    private static readonly string[] Xbox360PackageTypes =
    [
        "Find 618", "Follow 160", "Escort 67", "Eat 738", "Sleep 668", "Wander 1583", "Travel 1374", "Accompany 40",
        "Use Item At 563", "Ambush 50", "Flee Not Combat 11", "Cast Magic 5"
    ];

    private static readonly string[] FlagonStages = ["[22]=1 log entry", "[33]=1 log entry", "[95]=1 log entry"];

    private static readonly uint[] FlagonTargets = [0x00047534u, 0x0000BC6Du];

    // FGC03Flagon's QSDT stores 0, 0 and 1 for the stages 22, 33 and 95.
    private static readonly string[] FlagonCompleteQuest =
        ["Complete Quest|No", "Complete Quest|No", "Complete Quest|Yes"];

    [Fact]
    public async Task OblivionEsm_TopicsQuestsAndPackagesReadOblivionsFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var esm = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipUnless(await Sha256OfAsync(esm, ct) == SteamMasterSha256,
            $"{esm} is not the measured Steam master (SHA-256 {SteamMasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAsync(esm, ct);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var topics = Build(records, resolver, new DialogTopicProfile());
        Assert.Equal(3817, topics.Count);
        AssertDigest("890ef5e7b2e882fb1efc34b10adf3c13265d0e97ada91a32cb912c79ea296823", topics, "DIAL");
        Assert.Equal(SteamTopicTypes, TypeCounts(topics, OblivionTopicQuestPackageFields.TopicTypeNames));
        AssertModel(topics, AttackTopic, model =>
        {
            Assert.Equal("Combat", Row(model, "Identity", "Type"));
            Assert.Equal(38, Items(model, "Associated Quests").Count);
            Assert.Equal(0x00027F96u, Items(model, "Associated Quests")[0].LinkedFormId);
            // 302 INFO records sit in the topic's group (tqp_census.py); Responses counts the same records the list
            // holds.
            Assert.Equal("302", Row(model, "Identity", "Responses"));
            Assert.Equal(302, Items(model, "INFO Records").Count);
        });

        // `show` reaches the topic through its typed record and must print the same view.
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, resolver, AttackTopic, null, out var shown));
        Assert.Equal("Combat", Row(shown!, "Identity", "Type"));
        Assert.Equal(38, Items(shown!, "Associated Quests").Count);
        Assert.Null(Row(shown!, "Identity", "Journal Index"));

        var quests = Build(records, resolver, new QuestProfile());
        Assert.Equal(390, quests.Count);
        AssertDigest("4510939619dc14410170e91ad481ebc8bbe6f19ee93b914f8dad07b99cf5d4ad", quests, "QUST");
        Assert.Equal(208, quests.Count(q => Row(q.Model, "Identity", "Flags")?.Contains("Start game enabled",
            StringComparison.Ordinal) == true));
        Assert.Equal(240, quests.Count(q => q.Model.Sections.Any(s => s.Title == "Targets")));
        AssertModel(quests, HaskillSummonQuest, model =>
        {
            Assert.Equal("0x01 (Start game enabled)", Row(model, "Identity", "Flags"));
            Assert.Equal("0", Row(model, "Identity", "Priority"));
            Assert.Equal(0x00091D19u, Entry(model, "References", "Script")?.LinkedFormId);
            Assert.DoesNotContain(model.Sections, s => s.Title is "Stages" or "Targets" or "Objectives");
        });
        AssertFlagon(records, resolver, quests);

        var packages = Build(records, resolver, new PackageProfile());
        Assert.Equal(7209, packages.Count);
        AssertDigest("5187c5e0d62ece4d27913d372eacd4912a6e60471fc526d52840a63052f7b862", packages, "PACK");
        Assert.Equal(SteamPackageTypes, TypeCounts(packages, OblivionTopicQuestPackageFields.PackageTypeNames));
        AssertModel(packages, WorshipPackage, model =>
        {
            Assert.Equal("Travel", Row(model, "Identity", "Type"));
            Assert.Equal("0x00000000", Row(model, "Identity", "Flags"));
            Assert.Equal("Any", Row(model, "Schedule", "Month"));
            Assert.Equal("19", Row(model, "Schedule", "Time"));
            Assert.Equal("2", Row(model, "Schedule", "Duration"));
            Assert.Equal("Near Reference", Row(model, "Location", "Type"));
            Assert.Equal(0x00066D13u, Entry(model, "Location", "Reference")?.LinkedFormId);
        });
        AssertFollowPackage(packages);

        AssertNoFalloutRows(topics.Concat(quests).Concat(packages));
    }

    [Fact]
    public async Task OblivionXbox360Esm_TheSameTopicsQuestsAndPackagesReadTheSameFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var esm = RealAssetPaths.Consoles.OblivionX360Master();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm (Xbox 360)"));
        Assert.SkipUnless(await Sha256OfAsync(esm, ct) == Xbox360MasterSha256,
            $"{esm} is not the measured Xbox 360 master (SHA-256 {Xbox360MasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result. Loaded alone: the Steam master may be resident.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, ct);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var topics = Build(records, resolver, new DialogTopicProfile());
        Assert.Equal(2871, topics.Count);
        AssertDigest("597aaf75488a79b37cc26d6d401a0234395bfe92cf40be6cddd1a7d5380a624e", topics, "DIAL");
        Assert.Equal(Xbox360TopicTypes, TypeCounts(topics, OblivionTopicQuestPackageFields.TopicTypeNames));
        AssertModel(topics, AttackTopic, model =>
        {
            Assert.Equal("Combat", Row(model, "Identity", "Type"));
            Assert.Equal(27, Items(model, "Associated Quests").Count);
            // 220 INFO in the topic's group, each also stored once more outside the groups (219 copies): a FormID
            // is counted and listed once, and its row carries the copy's text (near miss: 439 rows, or "(no text)").
            Assert.Equal("220", Row(model, "Identity", "Responses"));
            var infos = Items(model, "INFO Records");
            Assert.Equal(220, infos.Count);
            Assert.Equal(220, infos.Select(item => item.LinkedFormId).Distinct().Count());
        });

        var quests = Build(records, resolver, new QuestProfile());
        Assert.Equal(328, quests.Count);
        AssertDigest("c72cffa4c19c2485981c4c8426cd01176c54ff6888c8b0f0f0d719d58cc90d34", quests, "QUST");
        Assert.Equal(169, quests.Count(q => Row(q.Model, "Identity", "Flags")?.Contains("Start game enabled",
            StringComparison.Ordinal) == true));
        AssertFlagon(records, resolver, quests);

        var packages = Build(records, resolver, new PackageProfile());
        Assert.Equal(5877, packages.Count);
        AssertDigest("4d4250a6e80c9af6ef35bfdba0560d8f6b89cc08235f699edaadf50ae00d35c1", packages, "PACK");
        Assert.Equal(Xbox360PackageTypes, TypeCounts(packages, OblivionTopicQuestPackageFields.PackageTypeNames));
        AssertModel(packages, ReadPackage, model =>
        {
            Assert.Equal("Use Item At", Row(model, "Identity", "Type"));
            Assert.Equal("0x00000001 (Offers Services)", Row(model, "Identity", "Flags"));
            Assert.Equal("Object Type", Row(model, "Target", "Type"));
            Assert.Equal("Books", Row(model, "Target", "Object Type"));
            Assert.Equal("0", Row(model, "Target", "Count"));
        });
        AssertModel(packages, ExplorePackage, model =>
        {
            Assert.Equal("Travel", Row(model, "Identity", "Type"));
            Assert.Equal("0xFC82 (Must Reach Location, Unlock Doors At Package End, Once Per Day, 0x0800, "
                         + "Skip Fallout Behavior, Always Run, 0x4000, 0x8000)", Row(model, "Identity", "Flags"));
            Assert.Equal("Near Editor Location", Row(model, "Location", "Type"));
            Assert.Equal("0x00000000", Row(model, "Location", "Operand (ignored on load)"));
            Assert.Equal("0", Row(model, "Location", "Radius"));
        });
        AssertFollowPackage(packages);

        AssertNoFalloutRows(topics.Concat(quests).Concat(packages));
    }

    // FGC03Flagon, a base-game quest both masters store alike: its stages, targets and icon, and the stage section
    // `show` and the panel append from the record's subrecords (Complete Quest by xEdit's name).
    private static void AssertFlagon(
        RecordCollection records, FormIdResolver resolver, List<(uint FormId, RecordDetailModel Model)> quests)
    {
        AssertModel(quests, FlagonQuest, model =>
        {
            Assert.Equal("0x00", Row(model, "Identity", "Flags"));
            Assert.Equal("60", Row(model, "Identity", "Priority"));
            Assert.Equal(0x000A78D5u, Entry(model, "References", "Script")?.LinkedFormId);
            Assert.Equal(FlagonStages, Items(model, "Stages").Select(item => $"{item.Label}={item.Value}").ToArray());
            Assert.Equal(FlagonTargets,
                Items(model, "Targets").Select(item => item.LinkedFormId ?? 0).ToArray());
            Assert.Equal(@"Quest\icon_fighters_guild.dds", Row(model, "Presentation", "Icon Filename"));

            var record = records.GenericRecords.Single(r => r.RecordType == "QUST" && r.FormId == FlagonQuest);
            var built = QuestStageEntrySection.AppendFor(model, record, BethesdaGame.Oblivion, resolver);
            var stages = Assert.Single(built.Sections, section => section.Title == "Stages");
            Assert.Equal(FlagonCompleteQuest,
                stages.Entries.Select(entry => $"{entry.Items![0].Label}|{entry.Items![0].Value}").ToArray());
        });
    }

    // GlarthirContactPlayer, in both masters: a target with a count and a time of 255 as stored.
    private static void AssertFollowPackage(List<(uint FormId, RecordDetailModel Model)> packages)
    {
        AssertModel(packages, FollowPackage, model =>
        {
            Assert.Equal("Follow", Row(model, "Identity", "Type"));
            Assert.Equal("0x00001000 (Skip Fallout Behavior)", Row(model, "Identity", "Flags"));
            Assert.Equal("255", Row(model, "Schedule", "Time"));
            Assert.Equal("Specific Reference", Row(model, "Target", "Type"));
            Assert.Equal(0x00000014u, Entry(model, "Target", "Reference")?.LinkedFormId);
            Assert.Equal("580", Row(model, "Target", "Count"));
            Assert.DoesNotContain(model.Sections, section => section.Title == "Location");
        });
    }

    private static void AssertNoFalloutRows(IEnumerable<(uint FormId, RecordDetailModel Model)> built)
    {
        var rows = built.SelectMany(b => b.Model.Sections.SelectMany(section => section.Entries))
            .Select(entry => entry.Label)
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(FalloutOnlyRows, label => Assert.DoesNotContain(label, rows));
    }

    private static string[] TypeCounts(List<(uint FormId, RecordDetailModel Model)> built, string[] names)
    {
        return names
            .Select(name => name + " " + built.Count(b => Row(b.Model, "Identity", "Type") == name)
                .ToString(CultureInfo.InvariantCulture))
            .ToArray();
    }

    private static List<(uint FormId, RecordDetailModel Model)> Build(
        RecordCollection records, FormIdResolver resolver, IRecordProfile profile)
    {
        var built = new List<(uint, RecordDetailModel)>();
        foreach (var record in records.GenericRecords.Where(r => r.RecordType == profile.RecordType)
                     .OrderBy(r => r.FormId))
        {
            // DecodedTree decodes on each read when a tree source is attached: read it once.
            if (record.DecodedTree is not { Count: > 0 } tree)
            {
                continue;
            }

            built.Add((record.FormId, profile.Build(record.FormId, record.EditorId, record.FullName, tree,
                records.Game, resolver, records)));
        }

        return built;
    }

    // The digest line of one model (the class summary gives the form).
    private static string Line(string recordType, uint formId, RecordDetailModel model)
    {
        var parts = new List<string> { $"{recordType} {formId:X8}" };
        foreach (var section in model.Sections.Where(section => section.Title != "INFO Records"))
        {
            foreach (var entry in section.Entries)
            {
                if (entry.Label is "Editor ID" or "Name" or "Responses")
                {
                    continue;
                }

                parts.Add($"{section.Title}/{entry.Label}={LineValue(entry)}");
            }
        }

        return string.Join("|", parts);
    }

    // One entry's value in the digest line: a list's items joined, a link's id, else the stored text.
    private static string? LineValue(RecordDetailEntry entry)
    {
        if (entry.Kind == RecordDetailEntryKind.List)
        {
            return string.Join(";", (entry.Items ?? []).Select(item =>
                item.LinkedFormId is null ? $"{item.Label}={item.Value}" : item.Value));
        }

        return entry.LinkedFormId is { } linked ? $"0x{linked:X8}" : entry.Value;
    }

    private static void AssertModel(
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, Action<RecordDetailModel> check)
    {
        var match = built.Where(b => b.FormId == formId).ToList();
        Assert.True(match.Count == 1, $"Expected one record 0x{formId:X8}; found {match.Count}.");
        check(match[0].Model);
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    private static void AssertDigest(
        string expected, List<(uint FormId, RecordDetailModel Model)> built, string recordType)
    {
        var lines = built.Select(b => Line(recordType, b.FormId, b.Model)).ToList();
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        Assert.True(expected == actual,
            $"{recordType} digest {actual} is not {expected}; first lines:\n{string.Join("\n", lines.Take(5))}");
    }

    private static List<RecordDetailListItem> Items(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? [])
            .ToList();
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string section, string label)
    {
        return Entry(model, section, label)?.Value;
    }
}
