using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP template member records (<c>OPTM</c>) and placed spawner
///     records (<c>OPAC</c>) on the six prototype builds, through the record source that <c>stats</c>, <c>list</c>,
///     <c>show</c> and <c>diff</c> run. Every expected value names its measure file and line under
///     <c>TestOutput/mobile-20261111/PSP-ACTORS/measure/</c> (<c>r12.txt</c>, <c>r3-&lt;build&gt;.txt</c>, and
///     <c>out-&lt;build&gt;/spawner-commands.txt</c>, cited SC), written by scripts that share no code with the reader.
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once for the string names, and every template and
///     registry-opening member once for the spawners (13 to 216 MB a build); one record list per build is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspActorRecordsRetailTests
{
    private const uint RazogaFormId = 0x6E563F4C;
    private const uint PrisonGuardTemplateFormId = 0x6F694528;

    private static readonly Dictionary<string, List<GenericEsmRecord>> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>
    ///     P1 and P3: one OPAC per placed spawner (r3-&lt;build&gt;.txt line 6, INDEXSET: 7 / 246 / 492 / 492 / 492 / 36)
    ///     and one OPTM per template member (SC IDENT lines: 2006-6-9 line 337, 2006-11-21 line 7243, 2007-1-11 line
    ///     14532, 2007-1-31 line 14541, 2007-2-1 line 14549, 2007-4-27 line 2060: 3 / 43 / 38 / 38 / 38 / 29); every
    ///     OPAC FormID in domain 0x6E and every FormID of the build distinct (r12.txt lines 88 to 93: 0 index clashes).
    ///     Catches OPTM records of CEnemyBehaviourLoot members only (0 / 38 / 33 / 33 / 33 / 24 by the entity census)
    ///     and spawners outside the zones listed.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="actors">The OPAC records.</param>
    /// <param name="templates">The OPTM records.</param>
    [Theory]
    [InlineData("2006-6-9", 7, 3)]
    [InlineData("2006-11-21", 246, 43)]
    [InlineData("2007-1-11", 492, 38)]
    [InlineData("2007-1-31", 492, 38)]
    [InlineData("2007-2-1", 492, 38)]
    [InlineData("2007-4-27", 36, 29)]
    public void EveryBuild_GivesOneRecordPerSpawnerAndTemplate(string build, int actors, int templates)
    {
        var records = Load(build);

        var actorRecords = Of(records, OblivionPspRecordSource.ActorRecordType);
        Assert.Equal(actors, actorRecords.Count);
        Assert.Equal(templates, Of(records, OblivionPspRecordSource.TemplateRecordType).Count);
        Assert.All(actorRecords, static record =>
            Assert.Equal(OblivionPspRecordSource.ActorDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());

        // The EditorIDs of the whole load (OPAK, OPST, OPTM, OPAC) are distinct ignoring case, so that show reaches
        // every record by its EditorID. Not measured by a script: an OPTM EditorID is unique only if the OPAK ones are
        // (ClassicRecordNaming.ToEditorId maps A.B and A_B alike), so this fails on a pack where they are not.
        Assert.Equal(records.Count,
            records.Select(static record => record.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    ///     P2: the spawner Hub_1/c1f4db5b-3893-42f6-9d97-30f10b5b18cc (entity 31 of Hub_1 in both builds, SC 2007-1-31
    ///     line 2250 and SC 2006-11-21 lines 2123 to 2129) is OPAC 0x6E563F4C <c>Hub_1_c1f4db5b</c>, and
    ///     CEnemyBehaviourLoot.PrisonGuard OPTM 0x6F694528 (r12.txt lines 82 and 83). Catches the AddFold31 indices
    ///     (0x6E4B39F5 and 0x6FBB4DA0, the same lines) and an identity that holds the entity ordinal.
    /// </summary>
    /// <param name="build">The build's date.</param>
    [Theory]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-31")]
    public void Hub1Entity31_AndPrisonGuard_HaveTheMeasuredFormIds(string build)
    {
        var records = Load(build);

        var actor = Assert.Single(records, static record => record.FormId == RazogaFormId);
        Assert.Equal((OblivionPspRecordSource.ActorRecordType, "Hub_1_c1f4db5b"), (actor.RecordType, actor.EditorId));
        var template = Assert.Single(records, static record => record.FormId == PrisonGuardTemplateFormId);
        Assert.Equal((OblivionPspRecordSource.TemplateRecordType, "Template_CEnemyBehaviourLoot_PrisonGuard"),
            (template.RecordType, template.EditorId));
    }

    /// <summary>
    ///     P4: Hub_1_c1f4db5b of 2007-1-31 has the FULL name Razoga, the text of its CLootableSpawner 1 key
    ///     char_name_razoga (SC 2007-1-31 lines 2251 and 19889, key 0x4A3EA6C1). Catches a FULL name from the template,
    ///     which gives Prison Guard (SC line 19854).
    /// </summary>
    [Fact]
    public void Hub1Entity31_IsNamedFromItsOwnKey_20070131()
    {
        var actor = Assert.Single(Load("2007-1-31"), static record => record.FormId == RazogaFormId);

        Assert.Equal("Razoga", actor.FullName);
    }

    /// <summary>
    ///     P5: RhaltaOb_8 entity 36 of 2007-1-31 (GUID a331f3b1-..., SC 2007-1-31 line 7361) holds RO7_Q1 at
    ///     CGenericSpawner 15 (line 7375), a name the pack's conversations do not hold. Catches a conversation taken by
    ///     searching the conversation names (none) or from another index.
    /// </summary>
    [Fact]
    public void RhaltaOb8Entity36_NamesRO7Q1_20070131()
    {
        var actor = Assert.Single(Load("2007-1-31"), static record =>
            record.RecordType == OblivionPspRecordSource.ActorRecordType && record.EditorId == "RhaltaOb_8_a331f3b1");

        Assert.Equal("RO7_Q1", actor.Fields["Conversation"]);
        Assert.Contains("Conversation: CGenericSpawner 15, its character's conversation name (rule Q1b).",
            (string?)actor.Fields["Basis"], StringComparison.Ordinal);
    }

    /// <summary>
    ///     P11: in 2006-11-21 (SPAWN_G23, every spawner: r3-2006-11-21.txt line 7), CGenericSpawner 1 holds a non-empty
    ///     conversation name on 59 of 246 spawners (SC 2006-11-21 line 187, nonDefault=59), Hub1_Razoga_1 on Hub_1
    ///     entity 31 (lines 2123 and 2129); each of their records carries the rule Q1b Basis line, read by one reader for
    ///     that build. Catches index 1 left unread for 2006-11-21, and the line written on an empty slot.
    /// </summary>
    [Fact]
    public void November21_ConversationsCiteRuleQ1b()
    {
        const string line = "Conversation: CGenericSpawner 1, its character's conversation name (rule Q1b).";
        var actors = Of(Load("2006-11-21"), OblivionPspRecordSource.ActorRecordType);

        Assert.Equal(59, actors.Count(static record =>
            ((string?)record.Fields["Basis"] ?? string.Empty).Split('\n').Contains(line, StringComparer.Ordinal)));
        var hub = Assert.Single(actors, static record => record.FormId == RazogaFormId);
        Assert.Contains(line, Assert.IsType<string>(hub.Fields["Basis"]).Split('\n'));
    }

    /// <summary>
    ///     P9: Demo3_Anticlere_1a entity 58 of 2007-4-27 (GUID 81f3567b-..., SC 2007-4-27 line 1425) holds the key
    ///     Demo3_GK at CLootableSpawner 1 (line 1427), whose string is Gatekeeper (line 6518): its FULL name, and the
    ///     shown name stated by BMT's order, the build's name rule not being read. Catches a FULL from the template
    ///     (CEnemyBehaviourLoot.Butty, line 1431) and rule Q8 applied to 2007-4-27.
    /// </summary>
    [Fact]
    public void Demo3Entity58_IsGatekeeper_20070427()
    {
        var actor = Assert.Single(Load("2007-4-27"), static record =>
            record.RecordType == OblivionPspRecordSource.ActorRecordType &&
            record.EditorId == "Demo3_Anticlere_1a_81f3567b");

        Assert.Equal("Gatekeeper", actor.FullName);
        Assert.Equal("Gatekeeper (by BMT's order of keys; not read for this build)", actor.Fields["ShownName"]);
    }

    /// <summary>
    ///     P10: in 2007-1-31, CBaseSpawner 4 holds 1 on 477 spawners and 20 on 15 (SC 2007-1-31 line 226; CBaseSpawner 5
    ///     holds 1 on all 492, line 227), so the Basis line of 477 records says "= 1 creation" and of 15 "= 20
    ///     creations"; Hub_1 entity 31 (trigger ZoneActivate, maximum 1: SC lines 2269 and 2270) reads "when it hears
    ///     "ZoneActivate", at most 1 time". The up-front sentences are not counted: the spawners with an empty trigger
    ///     or template (10 and 2) say no "at most", and which of them hold 20 is not measured. Catches the maximum read
    ///     from CBaseSpawner 5 (492 and 0) and a count read from another index.
    /// </summary>
    [Fact]
    public void Maximums_AreCBaseSpawner4_20070131()
    {
        var actors = Of(Load("2007-1-31"), OblivionPspRecordSource.ActorRecordType);

        Assert.Equal(477, actors.Count(static record => ((string?)record.Fields["Basis"] ?? string.Empty).Contains(
            "At most CBaseSpawner 4 = 1 creation until", StringComparison.Ordinal)));
        Assert.Equal(15, actors.Count(static record => ((string?)record.Fields["Basis"] ?? string.Empty).Contains(
            "At most CBaseSpawner 4 = 20 creations until", StringComparison.Ordinal)));
        var hub = Assert.Single(actors, static record => record.FormId == RazogaFormId);
        Assert.Equal("Creates a character from its template when it hears \"ZoneActivate\", at most 1 time.",
            hub.Fields["Spawner"]);
    }

    /// <summary>
    ///     P6: 2007-1-11 and 2007-1-31 hold the same 492 spawner identities (r12.txt line 22: sharedExactZone=492), so
    ///     <c>diff</c> pairs all 492 OPAC records by FormID, and each pair has the same EditorID, though only 382 keep
    ///     their entity ordinal (the same line). Catches an identity or an EditorID that holds the ordinal (110 pairs
    ///     changed).
    /// </summary>
    [Fact]
    public void ConsecutiveBuilds_PairTheirSpawnersByZoneAndGuid()
    {
        var earlier = Of(Load("2007-1-11"), OblivionPspRecordSource.ActorRecordType)
            .ToDictionary(static record => record.FormId);
        var later = Of(Load("2007-1-31"), OblivionPspRecordSource.ActorRecordType)
            .ToDictionary(static record => record.FormId);

        var shared = earlier.Keys.Where(later.ContainsKey).ToList();
        Assert.Equal(492, shared.Count);
        Assert.All(shared, formId => Assert.Equal(earlier[formId].EditorId, later[formId].EditorId));
    }

    /// <summary>
    ///     P7: the OPAK record of CEnemyBehaviourLoot.PrisonGuard names its OPTM in <c>Template</c>, and the OPAK record of
    ///     Hub_1 names its spawners in <c>Actors</c>, Hub_1_c1f4db5b among them (2007-1-31). Catches the member fields
    ///     dropped or added to another entry.
    /// </summary>
    [Fact]
    public void EntryRecords_NameTheirTemplateAndSpawners_20070131()
    {
        var entries = Of(Load("2007-1-31"), OblivionPspRecordSource.PackEntryRecordType);

        var template = Assert.Single(entries, static record => record.EditorId == "CEnemyBehaviourLoot_PrisonGuard");
        Assert.Equal("Template_CEnemyBehaviourLoot_PrisonGuard", template.Fields["Template"]);
        var zone = Assert.Single(entries, static record => record.EditorId == "Hub_1");
        Assert.Contains("Hub_1_c1f4db5b", Assert.IsType<string>(zone.Fields["Actors"]), StringComparison.Ordinal);
    }

    /// <summary>
    ///     P8: the OPST and OPAK records are as before the new types (OblivionPspStringRecordsRetailTests'
    ///     EveryBuild_GivesOneStringRecordPerKey: keys 1,059 / 1,167 / 1,493 / 1,496 / 1,496 / 1,894, entries 64 / 126 /
    ///     137 / 138 / 138 / 87; docs/formats/reference/oblivion-psp.md, the Records bullet). Catches an entry or string
    ///     lost or doubled by the new read.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="strings">The OPST records.</param>
    /// <param name="entries">The OPAK records.</param>
    [Theory]
    [InlineData("2006-6-9", 1059, 64)]
    [InlineData("2006-11-21", 1167, 126)]
    [InlineData("2007-1-11", 1493, 137)]
    [InlineData("2007-1-31", 1496, 138)]
    [InlineData("2007-2-1", 1496, 138)]
    [InlineData("2007-4-27", 1894, 87)]
    public void EntryAndStringRecords_AreUnchanged(string build, int strings, int entries)
    {
        var records = Load(build);

        Assert.Equal(strings, Of(records, OblivionPspRecordSource.StringRecordType).Count);
        Assert.Equal(entries, Of(records, OblivionPspRecordSource.PackEntryRecordType).Count);
    }

    private static List<GenericEsmRecord> Of(List<GenericEsmRecord> records, string recordType)
    {
        return records.Where(record => record.RecordType == recordType).ToList();
    }

    /// <summary>The build's records, kept for the class's other cases, or a skip naming the build that is not staged.</summary>
    private static List<GenericEsmRecord> Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue(build, out var records))
            {
                var collection = new RecordCollection();
                OblivionPspRecordSource.Populate(root, collection, TestContext.Current.CancellationToken);
                records = collection.GenericRecords;
                Loaded[build] = records;
            }

            return records;
        }
    }
}
