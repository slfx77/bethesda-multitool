using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The Oblivion PSP template member records (<c>OPTM</c>) and placed spawner records (<c>OPAC</c>) on synthetic packs
///     written by <c>OblivionPspFixtures</c> and <c>OblivionPspStringFixtures</c>; nothing reads game data. The index
///     tables of the spawner fixture are typed here from the layout study
///     (<c>TestOutput/mobile-20261111/PSP-ACTORS/design/DESIGN.md</c> sections 2.4 to 2.6), and the sentences from the
///     wording revision (<c>design/WORDING-R4.md</c> sections 1 to 3 as <c>design/RULINGS.md</c> section 8 rules them).
///     The literal FormIDs are measured (<c>PSP-ACTORS/measure/r12.txt</c> lines 82 and 83), and so are the two string
///     keys (<c>out-2007-1-31/spawner-commands.txt</c> lines 19854 and 19889); no test computes an index. The build label
///     is injected (<see cref="OblivionPspActorRecords" />'s internal Build) where a test needs a recognized build.
/// </summary>
public sealed class OblivionPspActorRecordsTests : IDisposable
{
    private const string UsMember = "English__United_States_.sdb";
    private const string PrisonGuard = "CEnemyBehaviourLoot.PrisonGuard";
    private const string PaperDoll = "CEnemyBehaviourLoot.PaperDoll";
    private const string Blank = "CEnemyBehaviourLoot.Blank";
    private const string LootableClass = "CLootableSpawner";
    private const string GenericSection = "CGenericSpawner";
    private const string BaseSection = "CBaseSpawner";
    private const string TemplateSection = "CEnemyBehaviourLoot";
    private const string DisableMovement = "MSG_DISABLE_MOVEMENT";
    private const string RazogaKey = "char_name_razoga";
    private const string PrisonGuardKey = "psp_name_prisonguard";

    /// <summary>The key of <c>char_name_razoga</c> (spawner-commands.txt of 2007-1-31, line 19889: Razoga).</summary>
    private const uint RazogaKeyValue = 0x4A3EA6C1;

    /// <summary>The key of <c>psp_name_prisonguard</c> (the same file, line 19854: Prison Guard).</summary>
    private const uint PrisonGuardKeyValue = 0x345A3820;

    /// <summary>The OPAC FormID of <c>Hub_1/c1f4db5b-...</c> (r12.txt line 82, formIdByNameHash).</summary>
    private const uint RazogaFormId = 0x6E563F4C;

    /// <summary>The OPTM FormID of <c>CEnemyBehaviourLoot.PrisonGuard</c> (r12.txt line 83, formIdByNameHash).</summary>
    private const uint PrisonGuardTemplateFormId = 0x6F694528;

    /// <summary>The OPAK FormID of the same member: domain 0x4F and the same index (r12.txt line 83).</summary>
    private const uint PrisonGuardEntryFormId = 0x4F694528;

    private const string ReadHowToRead =
        "Field names are BMT's labels for stored commands. What this record says the game does was read in the {0} program; each rule's mark in Rules says whether one reader or two read it. Basis names the stored commands behind the lines above.";

    private const string NoRuleHowToRead =
        "Field names are BMT's labels for stored commands. This record states stored values only.";

    private const string ExactNameSentence = "Names a template that no member of this pack has under that exact name.";

    private const string UnreadHowToRead =
        "Field names are BMT's labels for stored commands. This build's program was not read: the record states stored values only.";

    private const string LayoutSentence = " This build's spawners hold the layout SPAWN_G36 of the 2007-1-31 build, whose program was read; that the two programs agree is not read.";

    /// <summary>The spawner of Hub_1 entity 31 in 2007-1-31 (spawner-commands.txt of 2007-1-31, line 2250).</summary>
    private static readonly Guid RazogaGuid = new("c1f4db5b-3893-42f6-9d97-30f10b5b18cc");

    private static readonly Guid ZoneGuid = new("b2b2b2b2-0000-0000-0000-000000000001");
    private static readonly Guid TemplateGuid = new("b2b2b2b2-0000-0000-0000-000000000002");
    private static readonly Guid SharedShortA = new("0000000a-0001-0000-0000-000000000000");
    private static readonly Guid SharedShortB = new("0000000a-0002-0000-0000-000000000000");
    private static readonly Guid EntryShaped = new("0000000c-0001-0000-0000-000000000000");
    private static readonly byte[] Opaque = [1, 2, 3, 4];
    private static readonly HashSet<string> NoEditorIds = new(StringComparer.Ordinal);

    private static readonly string[] RecordOrder =
    [
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.StringRecordType,
        OblivionPspRecordSource.TemplateRecordType,
        OblivionPspRecordSource.ActorRecordType
    ];

    private static readonly string[] ReadActorFields =
    [
        "Spawner", "ShownName", "Zone", "Template", "Conversation", "HowToRead", "Rules", "Basis", "StartMessage",
        "ListenerSlots", "TriggerMessage", "DeathMessage", "OtherMessage", "FixedMessages", "BehaviourName",
        "EffectName", "LootTag", "Pairs", "Layout", "Entity", "Matrix", "Commands"
    ];

    private static readonly string[] UnreadActorFields =
    [
        "Spawner", "ShownName", "Zone", "Template", "Conversation", "HowToRead", "Basis", "StartMessage",
        "ListenerSlots", "TriggerMessage", "DeathMessage", "OtherMessage", "FixedMessages", "BehaviourName",
        "EffectName", "LootTag", "Pairs", "Layout", "Entity", "Matrix", "Commands"
    ];

    private static readonly string[] BareActorFields =
        ["Spawner", "ShownName", "Zone", "HowToRead", "Basis", "Layout", "Entity", "Matrix", "Commands", "Notes"];

    private static readonly string[] TemplateFields =
    [
        "TemplateMember", "ShownName", "SpawnedBy", "Model", "Member", "HowToRead", "Basis", "Entities", "Commands",
        "ActorBodyUnavailable"
    ];

    private static readonly string[] ZoneEntryFields = ["Index", "Offset", "Size", "Kind", "Actors"];

    private static readonly string[] TemplateEntryFields = ["Index", "Offset", "Size", "Kind", "Template"];

    private static readonly string[] StringEntryFields = ["Index", "Offset", "Size", "Kind", "Strings"];

    private static readonly string[] AddedFieldNames = ["Actors", "Template"];

    private static readonly string[] January31Rules =
    [
        "rule Q1a", "rule Q1b", "rule Q3", "rule Q4", "rule Q4s", "rule Q5", "rule Q6", "rule Q7", "rule Q8",
        "rule Q10", "conversation rule 12"
    ];

    private static readonly string[] April27Rules =
        ["rule Q1a", "rule Q1b", "rule Q3", "rule Q5d", "rule Q10", "conversation rule 12"];

    private static readonly string[] OnlyQ1a = ["rule Q1a"];

    private static readonly string[] Q1aAndQ1b = ["rule Q1a", "rule Q1b"];

    private static readonly string[] January31Basis =
    [
        "Spawner: created when it hears CBaseSpawner 2 \"ZoneActivate\" (rule Q4), and the character takes this spawner's commands (rule Q1a). At most CBaseSpawner 4 = 20 creations until its reset message, CBaseSpawner 3 (rule Q5).",
        "ShownName: CLootableSpawner 1 \"char_name_razoga\", the name key of its character (rule Q8); its string has the key 0x4A3EA6C1 by the read database's own key rule (which hash the game looks it up by is not read).",
        "Template: named by CGenericSpawner 0, compared exactly (rule Q3).",
        "Conversation: CGenericSpawner 15, its character's conversation name (rule Q1b)."
    ];

    private static readonly string[] January31Fixed =
    [
        "Names its character listens for (rule Q10):",
        "CGenericSpawner 1 \"MSG_DISABLE_MOVEMENT\": turns its movement off",
        "CGenericSpawner 2 \"MSG_ENABLE_MOVEMENT\": turns its movement on",
        "CGenericSpawner 3 \"\": empty",
        "CGenericSpawner 4 \"\": empty",
        "CGenericSpawner 5 \"\": empty",
        "CGenericSpawner 6 \"\": empty",
        "CGenericSpawner 7 \"\": empty",
        "CGenericSpawner 8 \"\": empty"
    ];

    private static readonly string[] January31Pairs =
    [
        "Items its character holds, added after its template's and then cut to its loot kind's maximum (rule Q6): name and count from CLootableSpawner 13.",
        "13/14: GOLDCOIN, 250",
        "15/16: TORCH, 0 (counted as 1, rule Q6)",
        "17/18: <None>, 1 (skipped by the game, rule Q6)"
    ];

    private static readonly string[] UnreadPairs =
    [
        "Texts and the word after each, from CLootableSpawner 13; not read for this build.",
        "13/14: GOLDCOIN, 250",
        "15/16: TORCH, 0",
        "17/18: <None>, 1"
    ];

    /// <summary>Lane names and words a record must never print (RULINGS section 8 and WORDING-R4 3.7).</summary>
    private static readonly string[] ForbiddenText =
        ["spawns", "NPC", "talks", "AR Q", "(AR", "CV ", "QUESTIONS", "RV", "RE Q", "package", "later", "read once"];

    /// <summary>
    ///     The full quotes of the rules whose text or marks WORDING-R5 section 1 changed, as a 2007-1-31 record prints
    ///     them: the parenthesis is the mark table's rows (every build and part of the rule), then the text.
    /// </summary>
    private static readonly string[] January31Quotes =
    [
        "rule Q1a (read by both readers in the 2007-1-31 program; in the 2007-4-27 and 2006-11-21 programs, the same order of reads with the spawner's kept block: read by both readers; that a template loaded ahead of its use is parsed without making a character: read by one reader; that a test on the template's data can stop the creation, and that the spawner's value is not written last across readers: read by one reader): a spawner's character is made from its template: the template's own readers run as the character is made, then the spawner's whole block and the template's are read into it by the same readers, each finding its section by class name, so the spawner's commands become the character's. Where one reader writes a field from both blocks, the spawner's value is written last; that is not true across readers. Before the character is made, a test on the template's data can stop the creation; what it tests is not read. A template loaded ahead of its use is parsed without making a character.",
        "rule Q4 (read by both readers in the 2007-1-31 program; the conditions of 0 and 1, the second pending trigger ignored, a pending trigger kept when 9 is zero, and 3 cancelling a running wait: read by one reader): a spawner listens for the messages named by its CBaseSpawner 0 to 3: 0 pauses it (when not paused), 1 resumes it (when paused), 2 triggers it, 3 resets its count and also cancels a running wait. On its trigger it waits CBaseSpawner 6 seconds (0 or less: no wait) and then creates; a trigger during that wait is ignored. A trigger while paused is kept as pending (a second one is ignored) and is acted on at resume only when CBaseSpawner 9 is not zero; otherwise it stays pending. CBaseSpawner 8 is a group number whose group, if one exists, may refuse. A zone sends ZoneActivate as it goes live, and every resident spawner hears it, whatever its zone.",
        "rule Q4s (read by both readers in the 2007-1-31 program; the moments it is sent: read by one reader): CBaseSpawner 11 is the message the created character sends when it begins dying, and 12 the one it sends when it has died, together with the game's enemy-died statistics message.",
        "rule Q5 (read by both readers in the 2007-1-31 program): each time it acts, a spawner whose count since its last reset is below CBaseSpawner 4 makes one character for each entity of its template, unless its group refuses (when paused it only marks the trigger pending). Every template a placed spawner names holds one entity. How many are made depends on play.",
        "rule Q6 (read by both readers in the 2007-1-31 program; the cut to the loot kind's maximum and that the character holds the items: read by one reader): the pairs are an item name and a count; the template's CEnemyBehaviourLoot pairs, then the spawner's CLootableSpawner pairs, are looked up by name in the item table and put in the created character's own item list; a count of 0 counts as 1; a name that is <None> is skipped; if CLootableSpawner 12 is not zero, the spawner's pair k replaces the template's pair k instead of being added. Last, the list is cut to a maximum set by the character's loot kind. The character holds the items; how the player gets them (from the body, a dropped sack or a shop) is not read.",
        "rule Q8 (read by both readers in the 2007-1-31 program; where the game fetches and shows it: read by one reader): the created character's name key is the template's CEnemyBehaviourLoot 1, replaced by the spawner's CLootableSpawner 1 when that text is not empty; with neither, psp_name_character. The game fetches that key in the player's HUD code and for the \"unconscious\" message and shows its string there. Whether the talk menu shows it is not read.",
        "rule Q10 (read by both readers in the 2007-1-31 program; in the 2007-4-27 program only that CGenericSpawner 1, 8, 9 to 16 and 34 are names the character listens for and 7 its conversation name, of which 8: read by both readers; 9 to 16, 34, 1 and 7: read by one reader): every CGenericSpawner command is the created character's data; 1 turns its movement off and 2 on (3 to 8: their effect is not read); 16 is a message on which it opens its conversation when its conversation's state allows; 25 is a text it keeps and 30 a sound effect name it keeps."
    ];

    /// <summary>
    ///     The whole parenthesis of every rule a record can cite, written from WORDING-R5 section 1's marks as the third
    ///     verification (W1: the second reader's own parts of rules Q1a and Q4) and the main session (W4: the 2007-4-27
    ///     slots read by one reader) amend them; never computed from the product's table.
    /// </summary>
    private static readonly Dictionary<string, string> ExpectedParentheses = new(StringComparer.Ordinal)
    {
        ["rule Q1a"] = "(read by both readers in the 2007-1-31 program; in the 2007-4-27 and 2006-11-21 programs, the same order of reads with the spawner's kept block: read by both readers; that a template loaded ahead of its use is parsed without making a character: read by one reader; that a test on the template's data can stop the creation, and that the spawner's value is not written last across readers: read by one reader)",
        ["rule Q1b"] = "(read by both readers in the 2007-1-31 program; read by one reader in the 2006-11-21 program; in the 2007-4-27 program, 9 to 16 as the names it listens for: read by one reader; in the 2007-4-27 program, 7 as its conversation name: read by one reader)",
        ["rule Q3"] = "(read by both readers in the 2007-1-31 program; in the 2007-4-27 program only that command 0 is kept as the name: read by one reader)",
        ["rule Q3e"] = "(read by both readers in the 2007-1-31 program)",
        ["rule Q4"] = "(read by both readers in the 2007-1-31 program; the conditions of 0 and 1, the second pending trigger ignored, a pending trigger kept when 9 is zero, and 3 cancelling a running wait: read by one reader)",
        ["rule Q4s"] = "(read by both readers in the 2007-1-31 program; the moments it is sent: read by one reader)",
        ["rule Q5"] = "(read by both readers in the 2007-1-31 program)",
        ["rule Q5d"] = "(read by one reader in the 2007-4-27 program)",
        ["rule Q6"] = "(read by both readers in the 2007-1-31 program; the cut to the loot kind's maximum and that the character holds the items: read by one reader)",
        ["rule Q7"] = "(read by both readers in the 2007-1-31 program)",
        ["rule Q8"] = "(read by both readers in the 2007-1-31 program; where the game fetches and shows it: read by one reader)",
        ["rule Q10"] = "(read by both readers in the 2007-1-31 program; in the 2007-4-27 program only that CGenericSpawner 1, 8, 9 to 16 and 34 are names the character listens for and 7 its conversation name, of which 8: read by both readers; 9 to 16, 34, 1 and 7: read by one reader)",
        ["rule Q15"] = "(read by both readers in the 2007-1-31 program)",
        ["conversation rule 12"] = "(read by both readers in the 2007-1-31 program; read by one reader in the 2007-4-27 program)",
        ["the model rule"] = "(read by both readers in the 2007-1-31 program)"
    };

    private const string Modelled = "CEnemyBehaviourLoot.Modelled";

    private static readonly Guid ClumpGuid = new("b2b2b2b2-0000-0000-0000-000000000013");

    private const string Conversation12Quote =
        "conversation rule 12 (read by both readers in the 2007-1-31 program; read by one reader in the 2007-4-27 program): a character listens to up to 8 names; on one, the number a sender's message carries becomes its conversation's current State.";

    /// <summary>Words that state a rule read for 2007-1-31 or 2007-4-27 only.</summary>
    private static readonly string[] ReadOnlyWords = ["hears", "at most", "listens for", "rule Q"];

    private static readonly (string Identity, uint Index)[] SharedIndex =
        [("Hub_1/a", 0x123456u), ("Hub_2/b", 0x123456u)];

    private static readonly (string Identity, uint Index)[] DistinctIndices =
        [("Hub_1/a", 0x123456u), ("Hub_2/b", 0x123457u)];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-actor-records-{Guid.NewGuid():N}");

    public OblivionPspActorRecordsTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     T01: a zone, a template member and a string database give the entry records, then the string record, then the
    ///     template record, then the spawner record. Catches the new records before the entry or string records, and
    ///     spawners before templates.
    /// </summary>
    [Fact]
    public void Records_AreOrdered_EntriesStringsTemplatesSpawners()
    {
        var records = Records(("Hub_1", Zone(new Spawner { Guid = RazogaGuid })),
            (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (UsMember, OblivionPspStringFixtures.Database((PrisonGuardKeyValue, "Prison Guard"))));

        Assert.Equal(RecordOrder, records.Select(static record => record.RecordType));
    }

    /// <summary>
    ///     T02: the spawner of GUID c1f4db5b-... in Hub_1 is OPAC 0x6E563F4C and the member CEnemyBehaviourLoot.PrisonGuard
    ///     is OPTM 0x6F694528 beside its OPAK 0x4F694528 (r12.txt lines 82 and 83). Catches the AddFold31 indices
    ///     (0x6E4B39F5 and 0x6FBB4DA0, the same lines), an identity without the zone or in another GUID form, and an OPTM
    ///     index other than its member's.
    /// </summary>
    [Fact]
    public void FormIds_AreTheMeasuredNameHashes()
    {
        var records = Records(("Hub_1", Zone(new Spawner { Guid = RazogaGuid })), (PrisonGuard, LootTemplate(null)));

        var actor = Assert.Single(records, static record => record.FormId == RazogaFormId);
        Assert.Equal(OblivionPspRecordSource.ActorRecordType, actor.RecordType);
        Assert.Equal("Hub_1_c1f4db5b", actor.EditorId);
        var template = Assert.Single(records, static record => record.FormId == PrisonGuardTemplateFormId);
        Assert.Equal(OblivionPspRecordSource.TemplateRecordType, template.RecordType);
        var entry = Assert.Single(records, static record => record.FormId == PrisonGuardEntryFormId);
        Assert.Equal(OblivionPspRecordSource.PackEntryRecordType, entry.RecordType);
    }

    /// <summary>
    ///     The records carry their links beside them: the spawner its zone's entry, the template its member's entry and the
    ///     template member's entry its template. Catches links dropped by the record source, set on the wrong record or
    ///     lost from the instance the records list holds.
    /// </summary>
    [Fact]
    public void Links_NameTheZoneTheTemplateAndTheMember()
    {
        var records = Records(("Hub_1", Zone(new Spawner { Guid = RazogaGuid })), (PrisonGuard, LootTemplate(null)));

        var zone = Assert.Single(records, static record =>
            record.RecordType == OblivionPspRecordSource.PackEntryRecordType && record.EditorId == "Hub_1");
        var actor = Assert.Single(records, static record => record.FormId == RazogaFormId);
        Assert.Equal(zone.FormId, OblivionPspRecordLinks.Of(actor)?.ZoneRecordId);
        var template = Assert.Single(records, static record => record.FormId == PrisonGuardTemplateFormId);
        Assert.Equal(PrisonGuardEntryFormId, OblivionPspRecordLinks.Of(template)?.MemberRecordId);
        var entry = Assert.Single(records, static record => record.FormId == PrisonGuardEntryFormId);
        Assert.Equal(PrisonGuardTemplateFormId, OblivionPspRecordLinks.Of(entry)?.TemplateRecordId);
        Assert.Null(OblivionPspRecordLinks.Of(zone)?.TemplateRecordId);
    }

    /// <summary>
    ///     T03: the same spawner in a zone spelled <c>hub_1</c> gets the same index (the name hash ignores case, as the
    ///     OPAK hash does), and in a zone <c>Hub_2</c> another one. Done with two packs: one pack holding both spellings
    ///     would throw by design. Catches a case-sensitive identity and an identity without the zone.
    /// </summary>
    [Fact]
    public void Identity_IgnoresTheZonesCase_AndHoldsTheZone()
    {
        var upper = Actors(Records(("Hub_1", Zone(new Spawner { Guid = RazogaGuid })))).Single();
        var lower = Actors(Records(("hub_1", Zone(new Spawner { Guid = RazogaGuid })))).Single();
        var other = Actors(Records(("Hub_2", Zone(new Spawner { Guid = RazogaGuid })))).Single();

        Assert.Equal(RazogaFormId, upper.FormId);
        Assert.Equal(RazogaFormId, lower.FormId);
        Assert.Equal("hub_1_c1f4db5b", lower.EditorId);
        Assert.NotEqual(RazogaFormId, other.FormId);
    }

    /// <summary>
    ///     T04: two identities of one index (0x123456, written here; no hash collision is needed) throw, naming both and
    ///     the index; two indices do not. Catches a check that renumbers, keeps the first silently, or names one identity.
    /// </summary>
    [Fact]
    public void EnsureUnique_ThrowsNamingBothIdentities()
    {
        var error = Assert.Throws<InvalidOperationException>(() => OblivionPspActorRecords.EnsureUnique(SharedIndex));

        Assert.Contains("'Hub_1/a'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'Hub_2/b'", error.Message, StringComparison.Ordinal);
        Assert.Contains("0x123456", error.Message, StringComparison.Ordinal);
        OblivionPspActorRecords.EnsureUnique(DistinctIndices);
    }

    /// <summary>
    ///     T05: EditorIDs. The short form <c>Hub_1_c1f4db5b</c>; two spawners of Hub_2 whose GUIDs share their first 8 hex
    ///     digits both take the whole GUID with a note; a spawner whose short form is a pack entry's EditorID in another
    ///     case (<c>hub_2_0000000C</c>) takes the whole GUID with a note; the template <c>Template_</c> and the member's OPAK
    ///     EditorID. Catches an EditorID with the entity ordinal, a clash resolved for one of the two only, a
    ///     case-sensitive clash check, and a clash check against the spawners only.
    /// </summary>
    [Fact]
    public void EditorIds_ShortForm_AndTheWholeGuidOnAClash()
    {
        var records = Records(("Hub_1", Zone(new Spawner { Guid = RazogaGuid })),
            ("Hub_2", Zone(new Spawner { Guid = SharedShortA }, new Spawner { Guid = SharedShortB },
                new Spawner { Guid = EntryShaped })),
            ("hub_2_0000000C", Opaque),
            (PrisonGuard, LootTemplate(null)));

        var actors = Actors(records);
        Assert.Equal(4, actors.Count);
        Assert.Equal("Hub_1_c1f4db5b", actors[0].EditorId);
        Assert.False(actors[0].Fields.ContainsKey("EditorIdNote"));
        Assert.Equal("Hub_2_0000000a_0001_0000_0000_000000000000", actors[1].EditorId);
        Assert.Equal("Hub_2_0000000a_0002_0000_0000_000000000000", actors[2].EditorId);
        Assert.Equal("two spawners share the short form Hub_2_0000000a; the whole GUID is used",
            actors[1].Fields["EditorIdNote"]);
        Assert.Equal(actors[1].Fields["EditorIdNote"], actors[2].Fields["EditorIdNote"]);
        Assert.Equal("Hub_2_0000000c_0001_0000_0000_000000000000", actors[3].EditorId);
        Assert.Equal("another record of this source has the EditorID Hub_2_0000000c, ignoring case; the whole GUID is used",
            actors[3].Fields["EditorIdNote"]);
        var template = Assert.Single(records,
            static record => record.RecordType == OblivionPspRecordSource.TemplateRecordType);
        Assert.Equal("Template_CEnemyBehaviourLoot_PrisonGuard", template.EditorId);
    }

    /// <summary>
    ///     T06: field order for a pack no build label names. A SPAWN_G36 spawner holding every named value has the
    ///     up-front fields, Basis (no Rules: no rule applies) and every detail; one of 37 CGenericSpawner commands (no
    ///     layout) has no Template, no Conversation (absent when empty, WORDING-R4 3.1) and none of the details 7 to 17;
    ///     the template has its fields in order, the last why its body is not known (no build label, so no index of a
    ///     part name); the OPAK records gain Actors and Template after their own fields, the
    ///     string member none. The field names are those of every other build (T07). Catches a field written when empty,
    ///     a Rules field without a rule, fields in another order, and the OPAK fields on the wrong member.
    /// </summary>
    [Fact]
    public void Fields_AreInTheirOrder_AndEmptyFieldsAreAbsent()
    {
        var bare = new Spawner
        {
            Guid = SharedShortA,
            GenericCount = 37
        };

        var records = Records(("Hub_1", Zone(FullG36(), bare)), (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (UsMember, OblivionPspStringFixtures.Database((RazogaKeyValue, "Razoga"))));

        var actors = Actors(records);
        Assert.Equal(UnreadActorFields, actors[0].Fields.Keys);
        Assert.Equal(BareActorFields, actors[1].Fields.Keys);
        Assert.Equal("No layout: CGenericSpawner holds 37 commands, a layout this reader does not know.",
            actors[1].Fields["Layout"]);
        Assert.Equal("A spawner; this build's program was not read. Its commands match no known layout.",
            actors[1].Fields["Spawner"]);
        var template = Assert.Single(records,
            static record => record.RecordType == OblivionPspRecordSource.TemplateRecordType);
        Assert.Equal(TemplateFields, template.Fields.Keys);
        Assert.Equal(ZoneEntryFields, records[0].Fields.Keys);
        Assert.Equal(TemplateEntryFields, records[1].Fields.Keys);
        Assert.Equal("Template_CEnemyBehaviourLoot_PrisonGuard", records[1].Fields["Template"]);
        Assert.Equal(StringEntryFields, records[2].Fields.Keys);
        Assert.Equal("2 placed spawners, OPAC records: Hub_1_c1f4db5b, Hub_1_0000000a.", records[0].Fields["Actors"]);
    }

    /// <summary>
    ///     T07a, 2007-1-31 (label injected) and a SPAWN_G36 spawner: every sentence of the short up-front block, Rules
    ///     and Basis, and the long details, with CBaseSpawner 4 = 20 and 5 = 1. Controls: "at most 20 times" fails a
    ///     maximum read from CBaseSpawner 5 (retail: 15 spawners with 20, every 5 holding 1, spawner-commands.txt of
    ///     2007-1-31 lines 226 and 227); the slot <c>Listen_A 6</c> says the stored 6 is not used (fails the slot's number
    ///     read as the state); the pair of count 0 and the <c>&lt;None&gt;</c> pair carry the game's rules (fails pairs
    ///     listed as stored only); the death message says Inferred (fails the reading's permission sentence followed
    ///     over its mark). The up-front block holds no rule id, no command index and no key text.
    /// </summary>
    [Fact]
    public void January31_G36_FollowsTheWording()
    {
        var records = BuildDirect("2007-1-31", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(FullG36()));

        var actor = Actors(records).Single();
        Assert.Equal(ReadActorFields, actor.Fields.Keys);
        Assert.Equal("Creates a character from its template when it hears \"ZoneActivate\", at most 20 times.",
            actor.Fields["Spawner"]);
        Assert.Equal("Razoga", actor.Fields["ShownName"]);
        Assert.Equal("Razoga", actor.FullName);
        Assert.Equal("Hub_1, at (1, 2, 3).", actor.Fields["Zone"]);
        Assert.Equal("CEnemyBehaviourLoot.PrisonGuard (record Template_CEnemyBehaviourLoot_PrisonGuard)",
            actor.Fields["Template"]);
        Assert.Equal("Hub1_Razoga_1", actor.Fields["Conversation"]);
        Assert.Equal(ReadHowToRead.Replace("{0}", "2007-1-31", StringComparison.Ordinal), actor.Fields["HowToRead"]);
        Assert.Equal(January31Rules, RuleIds(actor));
        var rules = Lines(actor, "Rules");
        foreach (var quote in January31Quotes)
        {
            Assert.Contains(quote, rules);
        }

        Assert.Contains(Conversation12Quote, rules);
        Assert.Equal(January31Basis, Lines(actor, "Basis"));
        Assert.Equal(
            "\"Start_A\" (CGenericSpawner 16): on this message its character opens its conversation, when its conversation's state allows (rule Q10).",
            actor.Fields["StartMessage"]);
        Assert.Equal(
            "CGenericSpawner 17 \"Listen_A 6\": its character listens for Listen_A; when that message comes, the state number used is the sender's, and the stored 6 is not used (rule Q7).\nThe state it sets is its conversation's current State (conversation rule 12).",
            actor.Fields["ListenerSlots"]);
        Assert.Equal(
            "Acts on \"ZoneActivate\" (CBaseSpawner 2), which a zone sends as it goes live; it hears any zone's, as the trigger is not filtered by zone (rule Q4). Wait CBaseSpawner 6 = 0: none. At most 20 (CBaseSpawner 4, rule Q5). Pause, resume and reset messages (CBaseSpawner 0, 1, 3): empty. Group CBaseSpawner 8 = 7: a group of that number, if one exists, may refuse (rule Q4).",
            actor.Fields["TriggerMessage"]);

        // CBaseSpawner 1 and 3 are empty here: neither the resume nor the reset clause prints.
        Assert.DoesNotContain("A reset also cancels", (string?)actor.Fields["TriggerMessage"], StringComparison.Ordinal);
        Assert.DoesNotContain("Resume acts", (string?)actor.Fields["TriggerMessage"], StringComparison.Ordinal);

        // The second reader read the moments (rule Q4s): the death message says when it is sent and no "Inferred".
        Assert.Equal("\"Dead_A\" (CBaseSpawner 12): its character sends it when it has died (rule Q4s).",
            actor.Fields["DeathMessage"]);
        Assert.DoesNotContain("Inferred", (string?)actor.Fields["DeathMessage"], StringComparison.Ordinal);
        Assert.Equal("\"Other_A\" (CBaseSpawner 11): its character sends it when it begins dying (rule Q4s).",
            actor.Fields["OtherMessage"]);
        Assert.Equal(January31Fixed, Lines(actor, "FixedMessages"));
        Assert.Equal("\"Beh_A\" (CGenericSpawner 25), kept by its character (rule Q10); its use: not read.",
            actor.Fields["BehaviourName"]);
        Assert.Equal("\"Eff_A\" (CGenericSpawner 30), a sound effect name its character keeps (rule Q10).",
            actor.Fields["EffectName"]);
        Assert.Equal("\"Tag_A\" (CLootableSpawner 0).", actor.Fields["LootTag"]);
        Assert.Equal(January31Pairs, Lines(actor, "Pairs"));
        AssertUpFrontIsShort(actor);

        var guard = Assert.Single(records, static record => record.EditorId == "Template_CEnemyBehaviourLoot_PrisonGuard");
        Assert.Equal("Prison Guard", guard.Fields["ShownName"]);
        Assert.Equal("1 spawner names it.", guard.Fields["SpawnedBy"]);
        Assert.Equal("No CLUMP or RWS attachment.", guard.Fields["Model"]);
        Assert.Contains(
            "SpawnedBy: 1 spawner of this build names it in CGenericSpawner 0 (rule Q3).",
            Lines(guard, "Basis"));
        var doll = Assert.Single(records, static record => record.EditorId == "Template_CEnemyBehaviourLoot_PaperDoll");
        Assert.Equal("No placed spawner names it; the paper doll menu loads it.", doll.Fields["SpawnedBy"]);
        Assert.Contains("(rule Q15)", (string?)doll.Fields["Basis"], StringComparison.Ordinal);

        // The doll's entity is a CPaperDollBehaviour: rule Q8 was read in CEnemyBehaviourLoot's reader only.
        Assert.Equal("No name key (by BMT's order of keys; not read for this class).", doll.Fields["ShownName"]);
        Assert.DoesNotContain("(rule Q8)", (string?)doll.Fields["Basis"], StringComparison.Ordinal);
        AssertProductText(records);
    }

    /// <summary>
    ///     T07a controls, 2007-1-31: an empty CLootableSpawner 1 takes the template's key (with rule Q8); a key no string
    ///     holds gives that key, never the template's text (fails revision 3's fallthrough); CLootableSpawner 12 = 1 makes
    ///     the spawner's pairs replace the template's (fails the flag ignored; retail: 35 spawners, r3-2007-1-31.txt line
    ///     500); an empty trigger; an empty template (rule Q3e); neither key gives the text of psp_name_character; a
    ///     failed anchor (no layout) and a SPAWN_G23 spawner labeled 2007-1-31 get no index rule (fails the label alone
    ///     driving sentences). The key of psp_name_character is made with the reader's fold (pinned by its own tests).
    /// </summary>
    [Fact]
    public void January31_Controls()
    {
        var fromTemplate = KeyedSpawner(1, PrisonGuard, string.Empty);
        var noString = KeyedSpawner(2, PrisonGuard, "char_name_ghost");
        var replacing = KeyedSpawner(3, PrisonGuard, RazogaKey);
        replacing.LootValues[12] = U32(1);
        replacing.LootValues[13] = Padded("GOLDCOIN");
        replacing.LootValues[14] = U32(5);
        var untriggered = KeyedSpawner(4, PrisonGuard, RazogaKey);
        untriggered.BaseValues[2] = Padded(string.Empty);
        var empty = KeyedSpawner(5, string.Empty, RazogaKey);
        var neither = KeyedSpawner(6, Blank, string.Empty);
        var noLayout = KeyedSpawner(7, PrisonGuard, RazogaKey);
        noLayout.GenericValues[35] = U32(0x81);
        var g23 = new Spawner
        {
            Guid = SpawnerGuid(8),
            GenericCount = 23
        };
        g23.GenericValues[0] = Padded(PrisonGuard);
        g23.GenericValues[1] = Padded("Conv_B");
        g23.BaseValues[2] = Padded("ZoneActivate");
        var unknown = KeyedSpawner(9, "CEnemyBehaviourLoot.Ghost", RazogaKey);
        var caseOnly = KeyedSpawner(10, "cenemybehaviourloot.prisonguard", RazogaKey);
        var resetting = KeyedSpawner(11, PrisonGuard, RazogaKey);
        resetting.BaseValues[1] = Padded("Resume_A");
        resetting.BaseValues[3] = Padded("Reset_A");
        resetting.BaseValues[9] = U32(0);
        var defaultKey = OblivionPspKeyHash.AddFold31(Encoding.ASCII.GetBytes(OblivionPspActorRecords.DefaultNameKey));
        (string, byte[])[] members =
        [
            ("Hub_1", Zone(fromTemplate, noString, replacing, untriggered, empty, neither, noLayout, g23, unknown,
                caseOnly, resetting)),
            (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (Blank, LootTemplate(null)),
            (UsMember, OblivionPspStringFixtures.Database((RazogaKeyValue, "Razoga"),
                (PrisonGuardKeyValue, "Prison Guard"), (defaultKey, "Someone")))
        ];

        var actors = Actors(BuildDirect("2007-1-31", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            members));

        Assert.Equal(11, actors.Count);

        // Rule Q4: a resume acts on a pending trigger only when CBaseSpawner 9 is not zero (fails a resume that always
        // creates), and a reset also cancels a running wait (printed only when CBaseSpawner 3 names a message: T07a's
        // spawner, with 3 empty, has no such clause).
        var trigger = (string?)actors[10].Fields["TriggerMessage"];
        Assert.Contains(
            " Pause \"\", resume \"Resume_A\", reset \"Reset_A\" (CBaseSpawner 0, 1, 3). Resume acts on a pending trigger only when CBaseSpawner 9 is not zero; it holds 0. A reset also cancels a running wait.",
            trigger, StringComparison.Ordinal);

        // N6: rule Q3 compares exactly; a text no member holds, or one only ignoring case, creates nothing read.
        Assert.Equal(ExactNameSentence, actors[8].Fields["Spawner"]);
        Assert.Equal(ExactNameSentence, actors[9].Fields["Spawner"]);
        Assert.DoesNotContain("created when it hears", (string?)actors[8].Fields["Basis"], StringComparison.Ordinal);
        Assert.DoesNotContain("created when it hears", (string?)actors[9].Fields["Basis"], StringComparison.Ordinal);
        Assert.Equal(
            "Spawner: CGenericSpawner 0 \"CEnemyBehaviourLoot.Ghost\" names no member of this pack under that exact name; whether a character is created then is not read.",
            Lines(actors[8], "Basis")[0]);
        Assert.Equal("Prison Guard", actors[0].Fields["ShownName"]);
        Assert.Contains(
            "ShownName: the template's CEnemyBehaviourLoot 1 \"psp_name_prisonguard\", the name key of its character since CLootableSpawner 1 is empty (rule Q8)",
            (string?)actors[0].Fields["Basis"], StringComparison.Ordinal);
        Assert.Equal("\"char_name_ghost\": no string has this key.", actors[1].Fields["ShownName"]);
        Assert.Equal("char_name_ghost", actors[1].FullName);
        Assert.Equal(
            "Items its character holds: CLootableSpawner 12 = 1, so pair k replaces the template's pair k; the list is then cut to its loot kind's maximum (rule Q6).",
            Lines(actors[2], "Pairs")[0]);
        Assert.Equal("Creates a character from its template when triggered; it names no trigger message.",
            actors[3].Fields["Spawner"]);
        Assert.Equal("Names no template.", actors[4].Fields["Spawner"]);
        Assert.False(actors[4].Fields.ContainsKey("Template"));
        Assert.Contains("(rule Q3e)", (string?)actors[4].Fields["Basis"], StringComparison.Ordinal);
        Assert.Equal("Someone", actors[5].Fields["ShownName"]);
        Assert.Equal("Someone", actors[5].FullName);
        Assert.Equal("Creates a character from a template. Its commands match no known layout.",
            actors[6].Fields["Spawner"]);
        Assert.Equal(OnlyQ1a, RuleIds(actors[6]));
        Assert.Equal("Creates a character from a template.", actors[7].Fields["Spawner"]);
        Assert.Equal(OnlyQ1a, RuleIds(actors[7]));
        Assert.Contains("its commands hold the layout SPAWN_G23", (string?)actors[7].Fields["Basis"],
            StringComparison.Ordinal);
        foreach (var unmatched in new[] { actors[6], actors[7] })
        {
            foreach (var value in unmatched.Fields.Values.OfType<string>())
            {
                Assert.DoesNotContain("(rule Q1b)", value, StringComparison.Ordinal);
                Assert.DoesNotContain("hears", value, StringComparison.Ordinal);
                Assert.DoesNotContain("at most", value, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     T07b, 2007-4-27 and a SPAWN_G40 spawner: rule Q1a and Q1b, the conversation at 7, the despawn listener (rule
    ///     Q5d, its removal Inferred), the start message as a name it listens for, the slot with conversation rule 12 read
    ///     by one reader; no "hears", no "at most", and the shown name by BMT's order. The PaperDoll template is not given
    ///     rule Q15 (read in 2007-1-31 only). Catches rules Q4, Q5 and Q8 applied to every read build, and Q15 applied to
    ///     an unread build.
    /// </summary>
    [Fact]
    public void April27_G40_FollowsTheWording()
    {
        var spawner = new Spawner
        {
            Guid = RazogaGuid,
            GenericCount = 40
        };
        spawner.GenericValues[0] = Padded(PrisonGuard);
        spawner.GenericValues[1] = Padded("Despawn_A");
        spawner.GenericValues[7] = Padded("Conv_C");
        spawner.GenericValues[8] = Padded("Start_C");
        spawner.GenericValues[9] = Padded("Listen_C 2");
        spawner.BaseValues[2] = Padded("Trig_C");
        spawner.BaseValues[12] = Padded("Dead_C");
        spawner.LootValues[1] = Padded(RazogaKey);
        spawner.LootValues[13] = Padded("GOLDCOIN");
        spawner.LootValues[14] = U32(3);

        var records = BuildDirect("2007-4-27", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(spawner));

        var actor = Actors(records).Single();
        Assert.Equal("Creates a character from its template. When and how often: not read for this build.",
            actor.Fields["Spawner"]);
        Assert.Equal("Razoga (by BMT's order of keys; not read for this build)", actor.Fields["ShownName"]);
        Assert.Equal("Conv_C", actor.Fields["Conversation"]);
        Assert.Equal(ReadHowToRead.Replace("{0}", "2007-4-27", StringComparison.Ordinal), actor.Fields["HowToRead"]);
        Assert.Equal(April27Rules, RuleIds(actor));
        var rules = Lines(actor, "Rules");
        Assert.Contains(Conversation12Quote, rules);
        var q1b = Assert.Single(rules, static line => line.StartsWith("rule Q1b (", StringComparison.Ordinal));
        Assert.Contains("in the 2007-4-27 program, 7 as its conversation name: read by one reader", q1b,
            StringComparison.Ordinal);
        var q10 = Assert.Single(rules, static line => line.StartsWith("rule Q10 (", StringComparison.Ordinal));
        Assert.Contains("1, 8, 9 to 16 and 34 are names the character listens for", q10, StringComparison.Ordinal);

        // Rule Q4s (the moments) and the pair cut of rule Q6 were read for 2007-1-31 only: fails either applied to
        // 2007-4-27 by its layout.
        Assert.Equal("\"Dead_C\" at CBaseSpawner 12; not read for this build.", actor.Fields["DeathMessage"]);
        Assert.DoesNotContain("died", (string?)actor.Fields["DeathMessage"], StringComparison.Ordinal);
        Assert.DoesNotContain("cut to its loot kind's maximum", Lines(actor, "Pairs")[0], StringComparison.Ordinal);
        var basis = Lines(actor, "Basis");
        Assert.Equal(
            "Spawner: the character takes this spawner's commands (rule Q1a); its trigger and count (CBaseSpawner 2 and 4): not read for this build.",
            basis[0]);
        Assert.Contains("Conversation: CGenericSpawner 7, its character's conversation name (rule Q1b).", basis);
        Assert.Contains(
            "Template: named by CGenericSpawner 0, which the 2007-4-27 program keeps as the template's name (rule Q3).",
            basis);
        Assert.Equal(
            "\"Start_C\" (CGenericSpawner 8): a name its character listens for (rule Q10); what it does on it: not read for this build.",
            actor.Fields["StartMessage"]);
        Assert.Equal(
            "CGenericSpawner 9 \"Listen_C 2\": one of the 8 names its character listens for (rule Q1b, conversation rule 12); how this build splits the text at its space: not read for this build.",
            actor.Fields["ListenerSlots"]);
        Assert.Equal(
            "\"Despawn_A\" (CGenericSpawner 1): its character listens for it and then asks for its state 5 (rule Q5d); that this removes it is Inferred, not read.",
            actor.Fields["DespawnMessage"]);
        Assert.Equal("\"Trig_C\" at CBaseSpawner 2; not read for this build.", actor.Fields["TriggerMessage"]);
        foreach (var value in actor.Fields.Values.OfType<string>())
        {
            Assert.DoesNotContain("hears", value, StringComparison.Ordinal);
            Assert.DoesNotContain("at most", value, StringComparison.Ordinal);
            Assert.DoesNotContain("rule Q8", value, StringComparison.Ordinal);
        }

        var doll = Assert.Single(records, static record => record.EditorId == "Template_CEnemyBehaviourLoot_PaperDoll");
        Assert.Equal("No placed spawner names it; what else loads it: not read for this build.",
            doll.Fields["SpawnedBy"]);
        Assert.DoesNotContain("rule Q15", (string?)doll.Fields["Basis"], StringComparison.Ordinal);
        Assert.False(doll.Fields.ContainsKey("Rules"));
        AssertProductText(records);
    }

    /// <summary>
    ///     A 2007-4-27 SPAWN_G40 spawner that cites no rule (an empty template, no conversation, no named text): no Rules
    ///     field, and HowToRead says the record states stored values only. Catches the reading sentence written on a
    ///     record that quotes no rule.
    /// </summary>
    [Fact]
    public void April27_RecordWithoutRules_StatesStoredValuesOnly()
    {
        var spawner = new Spawner
        {
            Guid = RazogaGuid,
            GenericCount = 40
        };

        var actor = Actors(BuildDirect("2007-4-27", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(spawner))).Single();

        Assert.Equal("Names no template.", actor.Fields["Spawner"]);
        Assert.False(actor.Fields.ContainsKey("Rules"));
        Assert.Equal(NoRuleHowToRead, actor.Fields["HowToRead"]);
    }

    /// <summary>
    ///     T07c, 2006-11-21 and a SPAWN_G23 spawner holding a conversation at 1 and questconv1 at 2: rules Q1a and Q1b
    ///     (the second reader read index 1 and 2 there, read by one reader): the conversation at 1 carries rule Q1b and the
    ///     start message at 2 is a name its character listens for. Controls: the Spawner says "from a template", never
    ///     "from its template" (fails reading the template index as read there); a SPAWN_G36 spawner labeled 2006-11-21
    ///     gets no Conversation Basis with rule Q1b (fails index 1 read on another layout).
    /// </summary>
    [Fact]
    public void November21_G23_UsesRulesQ1aAndQ1b()
    {
        var spawner = new Spawner
        {
            Guid = RazogaGuid,
            GenericCount = 23
        };
        spawner.GenericValues[0] = Padded(PrisonGuard);
        spawner.GenericValues[1] = Padded("Conv_B");
        spawner.GenericValues[2] = Padded("questconv1");
        spawner.BaseValues[2] = Padded("Trig_B");

        var g36 = new Spawner { Guid = SharedShortA };
        g36.GenericValues[0] = Padded(PrisonGuard);
        g36.GenericValues[15] = Padded("Conv_D");

        var records = BuildDirect("2006-11-21", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            [("Hub_1", Zone(spawner, g36)), .. JanuaryMembers(spawner).Skip(1)]);

        var actors = Actors(records);
        var actor = actors[0];
        Assert.Equal("Creates a character from a template. When and how often: not read for this build.",
            actor.Fields["Spawner"]);
        Assert.DoesNotContain("from its template", (string?)actor.Fields["Spawner"], StringComparison.Ordinal);
        Assert.Equal(Q1aAndQ1b, RuleIds(actor));
        Assert.Contains("read by one reader in the 2006-11-21 program",
            Assert.Single(Lines(actor, "Rules"), static line => line.StartsWith("rule Q1b (", StringComparison.Ordinal)),
            StringComparison.Ordinal);
        Assert.Equal("Conv_B", actor.Fields["Conversation"]);
        var basis = Lines(actor, "Basis");
        Assert.Equal(
            "Spawner: the character takes this spawner's commands (rule Q1a); which command names the template, and when and how often: not read for this build.",
            basis[0]);
        Assert.Contains("Conversation: CGenericSpawner 1, its character's conversation name (rule Q1b).", basis);
        Assert.Contains("Template: named by CGenericSpawner 0; not read for this build.", basis);
        Assert.Equal(
            "\"questconv1\" (CGenericSpawner 2): a name its character listens for (rule Q1b); what it does on it: not read for this build.",
            actor.Fields["StartMessage"]);
        Assert.Equal(ReadHowToRead.Replace("{0}", "2006-11-21", StringComparison.Ordinal), actor.Fields["HowToRead"]);

        var other = actors[1];
        Assert.Equal("Conv_D", other.Fields["Conversation"]);
        Assert.Contains("Conversation: CGenericSpawner 15; not read for this layout.", Lines(other, "Basis"));
        Assert.DoesNotContain("(rule Q1b)", (string?)other.Fields["Basis"], StringComparison.Ordinal);
        AssertProductText(records);
    }

    /// <summary>
    ///     T07d, 2006-6-9 and a SPAWN_G1 spawner of class CGenericSpawner without a CLootableSpawner section: no rule, the
    ///     template's text as the FULL name (no key, no database). Catches a June reading of the creation stated as fact.
    /// </summary>
    [Fact]
    public void June_G1_StatesStoredValuesOnly()
    {
        const string member = "CEnemyBehaviour.PrisonGuard";
        var spawner = new Spawner
        {
            Guid = RazogaGuid,
            ClassName = GenericSection,
            GenericCount = 1,
            WithLootable = false
        };
        spawner.GenericValues[0] = Padded(member);

        var records = BuildDirect("2006-6-9", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            [("Hub_1", Zone(spawner)), (member, TemplateOf("CEnemyBehaviour"))]);

        var actor = Actors(records).Single();
        Assert.Equal("A spawner; this build's program was not read.", actor.Fields["Spawner"]);
        Assert.Equal("No name key (by BMT's order of keys; not read for this build).", actor.Fields["ShownName"]);
        Assert.Equal(member, actor.FullName);
        Assert.Equal("CEnemyBehaviour.PrisonGuard (record Template_CEnemyBehaviour_PrisonGuard)",
            actor.Fields["Template"]);
        Assert.Equal(UnreadHowToRead, actor.Fields["HowToRead"]);
        Assert.False(actor.Fields.ContainsKey("Rules"));
        Assert.False(actor.Fields.ContainsKey("Conversation"));
        AssertNoReadOnlyWords(records);
        AssertProductText(records);
    }

    /// <summary>
    ///     T07e and T07f: the SPAWN_G36 spawner of T07a under the labels 2007-1-11 and 2007-2-1, whose programs nobody
    ///     read, and under no label: no "hears", "at most", "listens for" or rule id in any field, the same field names
    ///     but Rules; for the two 2007-1 and 2007-2 labels HowToRead adds the SPAWN_G36 sentence. Catches a rule read
    ///     only in 2007-1-31 keyed on the layout instead of the label.
    /// </summary>
    /// <param name="label">The injected build label, or empty for none.</param>
    [Theory]
    [InlineData("2007-1-11")]
    [InlineData("2007-2-1")]
    [InlineData("")]
    public void UnreadBuilds_G36_StateStoredValuesOnly(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var buildLabel = label.Length == 0 ? null : label;

        var records = BuildDirect(buildLabel, OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(FullG36()));

        var actor = Actors(records).Single();
        Assert.Equal(UnreadActorFields, actor.Fields.Keys);
        Assert.Equal("A spawner; this build's program was not read.", actor.Fields["Spawner"]);
        Assert.Equal("Razoga (by BMT's order of keys; not read for this build)", actor.Fields["ShownName"]);
        Assert.Equal("Hub1_Razoga_1", actor.Fields["Conversation"]);
        Assert.Equal(buildLabel is null ? UnreadHowToRead : UnreadHowToRead + LayoutSentence,
            actor.Fields["HowToRead"]);
        Assert.Equal("\"Start_A\" at CGenericSpawner 16; not read for this build.", actor.Fields["StartMessage"]);
        Assert.Equal("\"ZoneActivate\" at CBaseSpawner 2; not read for this build.", actor.Fields["TriggerMessage"]);
        Assert.Equal("Their use: not read for this build.", Lines(actor, "FixedMessages")[^1]);
        Assert.Equal(UnreadPairs, Lines(actor, "Pairs"));
        Assert.Contains("Conversation: CGenericSpawner 15; not read for this build.", Lines(actor, "Basis"));
        AssertNoReadOnlyWords(records);
        AssertProductText(records);
    }

    /// <summary>
    ///     T08: a field budget of 1,000 characters (injected, no label): the spawner's 195 commands (141 + 36 + 13 + 2 + 4
    ///     stored, less the matrix) are over it and their field holds the budget sentence, under 200 characters; its
    ///     fixed messages are not; the zone's OPAK Actors names the record and the field. Under the real budget the
    ///     commands are listed. Catches a field cut silently, a sentence without its count or budget, and an over-budget
    ///     record that its member does not name.
    /// </summary>
    [Fact]
    public void FieldOverTheBudget_HoldsTheBudgetSentence_AndTheMemberNamesIt()
    {
        (string, byte[])[] members = [("Hub_1", Zone(new Spawner { Guid = RazogaGuid }))];
        var bounded = new OblivionPspMemberFields();

        var small = Actors(BuildDirect(null, 1000, bounded, members)).Single();
        var real = Actors(BuildDirect(null, OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(), members))
            .Single();

        var commands = Assert.IsType<string>(small.Fields["Commands"]);
        Assert.StartsWith("Commands: ", commands, StringComparison.Ordinal);
        Assert.EndsWith(" characters in 195 entries, over this field's budget of 1,000; not shown", commands,
            StringComparison.Ordinal);
        Assert.True(commands.Length < 200, commands);
        Assert.StartsWith("CGenericSpawner 1 \"MSG_DISABLE_MOVEMENT\"\n", (string?)small.Fields["FixedMessages"],
            StringComparison.Ordinal);
        var added = Assert.Single(bounded.For(0));
        Assert.Equal("Actors", added.Key);
        Assert.Equal(
            "1 placed spawner, OPAC record: Hub_1_c1f4db5b.\nThe record Hub_1_c1f4db5b holds fields over their budget of 1,000 characters: Commands.",
            added.Value);
        Assert.StartsWith("CLootableSpawner 0 = \"\"\n", (string?)real.Fields["Commands"], StringComparison.Ordinal);
    }

    /// <summary>
    ///     T09: the FULL name by WORDING-R4 3.6 (no label): the read database's text of the spawner's key (Razoga, measured
    ///     key 0x4A3EA6C1); with that text empty, of the template's key (Prison Guard, 0x345A3820); a spawner key no
    ///     string holds gives the key text itself, never the template's name; with no key and no string for
    ///     psp_name_character, the template text; with nothing, the zone's name; a key text holding the byte 0xE9 is
    ///     folded from its Latin-1 bytes (made here with the reader's fold over those bytes, pinned by its own tests: the
    ///     point is the route). Catches the template's name taken first, revision 3's fallthrough to the template, the
    ///     string overload (which throws on 0xE9), UTF-8 bytes, and no fallback.
    /// </summary>
    [Fact]
    public void FullName_FollowsTheOrderOfKeys()
    {
        var accentKey = "char_name_caf" + (char)0xE9;
        var accentValue = OblivionPspKeyHash.AddFold31(Encoding.Latin1.GetBytes(accentKey));
        var named = KeyedSpawner(1, PrisonGuard, RazogaKey);
        var fromTemplate = KeyedSpawner(2, PrisonGuard, string.Empty);
        var ghost = KeyedSpawner(3, "CEnemyBehaviourLoot.Ghost", string.Empty);
        var nothing = KeyedSpawner(4, string.Empty, string.Empty);
        var accent = KeyedSpawner(5, PrisonGuard, accentKey);
        var noString = KeyedSpawner(6, PrisonGuard, "char_name_ghost");

        var records = Records(("Hub_1", Zone(named, fromTemplate, ghost, nothing, accent, noString)),
            (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (UsMember, OblivionPspStringFixtures.Database((RazogaKeyValue, "Razoga"),
                (PrisonGuardKeyValue, "Prison Guard"), (accentValue, "Accent"))));

        var actors = Actors(records);
        Assert.Equal(6, actors.Count);
        Assert.Equal("Razoga", actors[0].FullName);
        Assert.Equal("Razoga (by BMT's order of keys; not read for this build)", actors[0].Fields["ShownName"]);
        Assert.Equal("Prison Guard", actors[1].FullName);
        Assert.Equal("CEnemyBehaviourLoot.Ghost", actors[2].FullName);
        Assert.Equal("Hub_1", actors[3].FullName);
        Assert.Equal("Accent", actors[4].FullName);
        Assert.Equal("char_name_ghost", actors[5].FullName);
        Assert.Equal("\"char_name_ghost\": no string has this key (by BMT's order of keys; not read for this build).",
            actors[5].Fields["ShownName"]);
        var template = Assert.Single(records,
            static record => record.RecordType == OblivionPspRecordSource.TemplateRecordType);
        Assert.Equal("Prison Guard", template.FullName);
    }

    /// <summary>
    ///     T10: the member fields keep each entry's fields in add order, give none for an entry without any, and refuse a
    ///     field name added twice for one entry (another entry may use it). Catches a silent overwrite and a refusal
    ///     across entries.
    /// </summary>
    [Fact]
    public void MemberFields_KeepAddOrder_AndRefuseAFieldTwice()
    {
        var fields = new OblivionPspMemberFields();
        fields.Add(3, "Actors", "one");
        fields.Add(3, "Template", "two");
        fields.Add(4, "Actors", "three");

        Assert.Throws<InvalidOperationException>(() => fields.Add(3, "Actors", "again"));
        var three = fields.For(3);
        Assert.Equal(AddedFieldNames, three.Select(static pair => pair.Key));
        Assert.Equal("one", three[0].Value);
        Assert.Equal("two", three[1].Value);
        Assert.Equal("three", Assert.Single(fields.For(4)).Value);
        Assert.Empty(fields.For(9));
    }

    /// <summary>
    ///     T11: every rule quote's parenthesis equals the mark table's rows, pinned whole as literals
    ///     (<see cref="ExpectedParentheses" />, from WORDING-R5 section 1 as the third verification's W1 and the main
    ///     session's W4 amend it), for every rule a record can cite: records of 2007-1-31 (a SPAWN_G36 spawner, one with an
    ///     empty template, the PrisonGuard, PaperDoll and a template with a CLUMP model), 2007-4-27 (a SPAWN_G40 spawner
    ///     with a despawn message, a conversation and a slot) and 2006-11-21 (a SPAWN_G23 spawner with a conversation).
    ///     Each piece is also "&lt;mark&gt; in the &lt;builds&gt; program(s)" or "&lt;part&gt;: &lt;mark&gt;" with one of the two
    ///     constants; no line holds "read once". Catches a row upgraded or dropped, a part mark lost (one mark for a mixed
    ///     rule), and a rule no record cites.
    /// </summary>
    [Fact]
    public void RuleMarks_FollowTheTable()
    {
        var january = BuildDirect("2007-1-31", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
        [
            ("Hub_1", Zone(FullG36(), KeyedSpawner(2, string.Empty, RazogaKey))),
            (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (PaperDoll, Concat(Registry(("CPaperDollBehaviour", 1)),
                Entity("CPaperDollBehaviour", TemplateGuid, 0, Named(string.Empty)))),
            (Modelled, ModelledTemplate()),
            (UsMember, OblivionPspStringFixtures.Database((RazogaKeyValue, "Razoga"),
                (PrisonGuardKeyValue, "Prison Guard")))
        ]);
        var aprilSpawner = new Spawner
        {
            Guid = RazogaGuid,
            GenericCount = 40
        };
        aprilSpawner.GenericValues[0] = Padded(PrisonGuard);
        aprilSpawner.GenericValues[1] = Padded("Despawn_A");
        aprilSpawner.GenericValues[7] = Padded("Conv_C");
        aprilSpawner.GenericValues[8] = Padded("Start_C");
        aprilSpawner.GenericValues[9] = Padded("Listen_C 2");
        var april = BuildDirect("2007-4-27", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(aprilSpawner));
        var novemberSpawner = new Spawner
        {
            Guid = RazogaGuid,
            GenericCount = 23
        };
        novemberSpawner.GenericValues[0] = Padded(PrisonGuard);
        novemberSpawner.GenericValues[1] = Padded("Conv_B");
        var november = BuildDirect("2006-11-21", OblivionPspActorRecords.FieldBudget, new OblivionPspMemberFields(),
            JanuaryMembers(novemberSpawner));

        var cited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in january.Concat(april).Concat(november))
        {
            if (!record.Fields.ContainsKey("Rules"))
            {
                continue;
            }

            foreach (var line in Lines(record, "Rules"))
            {
                var id = line[..line.IndexOf(" (", StringComparison.Ordinal)];
                Assert.True(ExpectedParentheses.TryGetValue(id, out var parenthesis), line);
                Assert.StartsWith(id + " " + parenthesis + ": ", line, StringComparison.Ordinal);
                cited.Add(id);
            }
        }

        Assert.Equal(ExpectedParentheses.Keys.Order(StringComparer.Ordinal), cited.Order(StringComparer.Ordinal));

        foreach (var actor in new[] { january, april })
        {
            foreach (var line in Lines(Actors(actor)[0], "Rules"))
            {
                var open = line.IndexOf(" (", StringComparison.Ordinal);
                var close = line.IndexOf("): ", StringComparison.Ordinal);
                Assert.True(open > 0 && close > open, line);
                foreach (var piece in line[(open + 2)..close].Split("; "))
                {
                    var markFirst = piece.StartsWith(OblivionPspActorRuleMarks.BothReaders + " in the ",
                                        StringComparison.Ordinal) ||
                                    piece.StartsWith(OblivionPspActorRuleMarks.OneReader + " in the ",
                                        StringComparison.Ordinal);
                    var markLast = piece.EndsWith(": " + OblivionPspActorRuleMarks.BothReaders, StringComparison.Ordinal) ||
                                   piece.EndsWith(": " + OblivionPspActorRuleMarks.OneReader, StringComparison.Ordinal);
                    Assert.True(markFirst || markLast, piece);
                }

                Assert.DoesNotContain("read once", line, StringComparison.Ordinal);
            }

            Assert.Contains(Conversation12Quote, Lines(Actors(actor)[0], "Rules"));
        }
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return Assert.IsType<string>(record.Fields[field]).Split('\n');
    }

    private static string[] RuleIds(GenericEsmRecord record)
    {
        return [.. Lines(record, "Rules").Select(static line => line[..line.IndexOf(" (", StringComparison.Ordinal)])];
    }

    /// <summary>No record field holds a lane name or a forbidden word (every text here is the fixture's own).</summary>
    private static void AssertProductText(IEnumerable<GenericEsmRecord> records)
    {
        foreach (var record in records)
        {
            foreach (var value in record.Fields.Values.OfType<string>())
            {
                foreach (var word in ForbiddenText)
                {
                    Assert.DoesNotContain(word, value, StringComparison.Ordinal);
                }
            }
        }
    }

    private static void AssertNoReadOnlyWords(IEnumerable<GenericEsmRecord> records)
    {
        foreach (var record in records)
        {
            foreach (var value in record.Fields.Values.OfType<string>())
            {
                foreach (var word in ReadOnlyWords)
                {
                    Assert.DoesNotContain(word, value, StringComparison.Ordinal);
                }
            }
        }
    }

    /// <summary>The up-front block holds no rule id, no command index and no key text (RULINGS section 8).</summary>
    private static void AssertUpFrontIsShort(GenericEsmRecord actor)
    {
        foreach (var field in new[] { "Spawner", "ShownName", "Zone", "Template", "Conversation" })
        {
            var value = Assert.IsType<string>(actor.Fields[field]);
            Assert.DoesNotContain("rule ", value, StringComparison.Ordinal);
            Assert.DoesNotContain("CBaseSpawner", value, StringComparison.Ordinal);
            Assert.DoesNotContain("CGenericSpawner", value, StringComparison.Ordinal);
            Assert.DoesNotContain(RazogaKey, value, StringComparison.Ordinal);
        }
    }

    private static List<GenericEsmRecord> Actors(IEnumerable<GenericEsmRecord> records)
    {
        return records.Where(static record => record.RecordType == OblivionPspRecordSource.ActorRecordType).ToList();
    }

    /// <summary>The SPAWN_G36 spawner of T07a: every named value, CBaseSpawner 4 = 20 and 5 = 1, three pairs.</summary>
    private static Spawner FullG36()
    {
        var spawner = new Spawner { Guid = RazogaGuid };
        spawner.GenericValues[0] = Padded(PrisonGuard);
        spawner.GenericValues[2] = Padded("MSG_ENABLE_MOVEMENT");
        spawner.GenericValues[15] = Padded("Hub1_Razoga_1");
        spawner.GenericValues[16] = Padded("Start_A");
        spawner.GenericValues[17] = Padded("Listen_A 6");
        spawner.GenericValues[25] = Padded("Beh_A");
        spawner.GenericValues[30] = Padded("Eff_A");
        spawner.BaseValues[2] = Padded("ZoneActivate");
        spawner.BaseValues[4] = U32(20);
        spawner.BaseValues[5] = U32(1);
        spawner.BaseValues[8] = U32(7);
        spawner.BaseValues[11] = Padded("Other_A");
        spawner.BaseValues[12] = Padded("Dead_A");
        spawner.LootValues[0] = Padded("Tag_A");
        spawner.LootValues[1] = Padded(RazogaKey);
        spawner.LootValues[13] = Padded("GOLDCOIN");
        spawner.LootValues[14] = U32(250);
        spawner.LootValues[15] = Padded("TORCH");
        spawner.LootValues[16] = U32(0);
        spawner.LootValues[17] = Padded("<None>");
        spawner.LootValues[18] = U32(1);
        return spawner;
    }

    /// <summary>A SPAWN_G36 spawner with a template text, a shown-name key and the trigger ZoneActivate.</summary>
    private static Spawner KeyedSpawner(int number, string templateText, string key)
    {
        var spawner = new Spawner { Guid = SpawnerGuid(number) };
        spawner.GenericValues[0] = Padded(templateText);
        spawner.LootValues[1] = Padded(key);
        spawner.BaseValues[2] = Padded("ZoneActivate");
        return spawner;
    }

    /// <summary>A zone with the spawner, the PrisonGuard and PaperDoll templates and the two measured strings.</summary>
    private static (string Name, byte[] Data)[] JanuaryMembers(Spawner spawner)
    {
        return
        [
            ("Hub_1", Zone(spawner)),
            (PrisonGuard, LootTemplate(PrisonGuardKey)),
            (PaperDoll, Concat(Registry(("CPaperDollBehaviour", 1)),
                Entity("CPaperDollBehaviour", TemplateGuid, 0, Named(string.Empty)))),
            (UsMember, OblivionPspStringFixtures.Database((RazogaKeyValue, "Razoga"),
                (PrisonGuardKeyValue, "Prison Guard")))
        ];
    }

    private static Guid SpawnerGuid(int number)
    {
        return new Guid(number, 0x5150, 0x0001, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    private List<GenericEsmRecord> Records(params (string Name, byte[] Data)[] members)
    {
        var path = WritePack(members);
        var collection = new RecordCollection();
        OblivionPspRecordSource.Populate(path, collection, TestContext.Current.CancellationToken);
        return collection.GenericRecords;
    }

    private IReadOnlyList<GenericEsmRecord> BuildDirect(string? buildLabel, int budget,
        OblivionPspMemberFields memberFields, (string Name, byte[] Data)[] members)
    {
        var path = WritePack(members);
        var token = TestContext.Current.CancellationToken;
        using var pack = OblivionPspPackSource.OpenFile(path);
        var set = OblivionPspActorSet.Load(pack, token);
        var strings = OblivionPspStringDatabases.Load(pack, token).Read;
        return OblivionPspActorRecords.Build(set, strings, buildLabel, NoEditorIds, memberFields, budget);
    }

    private string WritePack((string Name, byte[] Data)[] members)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".ARC");
        File.WriteAllBytes(path, Pack(members));
        return path;
    }

    /// <summary>A zone member: a registry declaring one CZone and the spawners' classes, the CZone, then the spawners.</summary>
    private static byte[] Zone(params Spawner[] spawners)
    {
        List<(string Name, int Count)> classes = [("CZone", 1)];
        classes.AddRange(spawners.GroupBy(static spawner => spawner.ClassName, StringComparer.Ordinal)
            .Select(static group => (group.Key, group.Count())));
        List<byte[]> parts = [Registry([.. classes]), Entity("CZone", ZoneGuid)];
        parts.AddRange(spawners.Select(static spawner => spawner.Build()));
        return Concat([.. parts]);
    }

    /// <summary>A template member of one CEnemyBehaviourLoot entity with its 140-command section and its key at 1.</summary>
    private static byte[] LootTemplate(string? shownNameKey)
    {
        var loot = new Dictionary<uint, byte[]>();
        if (shownNameKey is not null)
        {
            loot[1] = Padded(shownNameKey);
        }

        var section = Section(TemplateSection, Commands(140, loot, TemplateLootDefault));
        return Concat(Registry((TemplateSection, 1)),
            Entity(TemplateSection, TemplateGuid, 0, section, Named(string.Empty), Place(Placement(Vector3.Zero))));
    }

    /// <summary>
    ///     A template member of one CEnemyBehaviourLoot entity that attaches a CLUMP resource of the member (the model
    ///     rule's case).
    /// </summary>
    private static byte[] ModelledTemplate()
    {
        var section = Section(TemplateSection, Commands(140, new Dictionary<uint, byte[]>(), TemplateLootDefault));
        return Concat(Registry((TemplateSection, 1)),
            Resource("Body", ClumpGuid, "rwID_CLUMP", "body.dff", Opaque),
            Entity(TemplateSection, TemplateGuid, 0, Attach(ClumpGuid), section, Named(string.Empty),
                Place(Placement(Vector3.Zero))));
    }

    /// <summary>A template member of one entity of a class, without a CEnemyBehaviourLoot section.</summary>
    private static byte[] TemplateOf(string className)
    {
        return Concat(Registry((className, 1)),
            Entity(className, TemplateGuid, 0, Named(string.Empty), Place(Placement(Vector3.Zero))));
    }

    private static (uint Index, byte[] Data)[] Commands(int count, Dictionary<uint, byte[]> values,
        Func<uint, byte[]> fallback)
    {
        var commands = new (uint Index, byte[] Data)[count];
        for (var index = 0; index < count; index++)
        {
            var key = (uint)index;
            commands[index] = (key, values.TryGetValue(key, out var value) ? value : fallback(key));
        }

        return commands;
    }

    /// <summary>The default of a CGenericSpawner index: the anchors of the study's table, else an empty text.</summary>
    private static byte[] GenericDefault(int count, uint index)
    {
        return (count, index) switch
        {
            (23, 3) or (36, 1) => Padded(DisableMovement),
            (23, 22) or (36, 35) or (40, 33) => U32(0x80),
            (36, 13) or (40, 5) => F32(5),
            _ => Padded(string.Empty)
        };
    }

    /// <summary>The default of a CLootableSpawner index: an empty text at 0, 1 and the pair texts, else a zero word.</summary>
    private static byte[] LootDefault(uint index)
    {
        return index is 0 or 1 || (index >= 13 && index % 2 == 1) ? Padded(string.Empty) : U32(0);
    }

    /// <summary>
    ///     The default of a CBaseSpawner index: an empty text at 0 to 3, 11 and 12; 1 at 4 and 5 (the value of 477 and
    ///     492 retail spawners, spawner-commands.txt of 2007-1-31 lines 226 and 227); 0xFFFFFFFF at 9 (line 448 of
    ///     r3-2007-1-31.txt); else a zero word.
    /// </summary>
    private static byte[] BaseDefault(uint index)
    {
        return index switch
        {
            <= 3 or 11 or 12 => Padded(string.Empty),
            4 or 5 => U32(1),
            9 => U32(uint.MaxValue),
            _ => U32(0)
        };
    }

    /// <summary>The default of a CEnemyBehaviourLoot index: an empty text at 1 and the pair texts, else a zero word.</summary>
    private static byte[] TemplateLootDefault(uint index)
    {
        return index == 1 || (index >= 12 && index % 2 == 0) ? Padded(string.Empty) : U32(0);
    }

    /// <summary>A placed spawner entity, its sections in the stored order of the retail spawners.</summary>
    private sealed class Spawner
    {
        public required Guid Guid { get; init; }

        public string ClassName { get; init; } = LootableClass;

        public int GenericCount { get; init; } = 36;

        public bool WithLootable { get; init; } = true;

        public Dictionary<uint, byte[]> GenericValues { get; } = new();

        public Dictionary<uint, byte[]> BaseValues { get; } = new();

        public Dictionary<uint, byte[]> LootValues { get; } = new();

        public byte[] Build()
        {
            var count = GenericCount;
            List<byte[]> sections = [];
            if (WithLootable)
            {
                sections.Add(Section(LootableClass, Commands(141, LootValues, LootDefault)));
            }

            sections.Add(Section(GenericSection, Commands(count, GenericValues, index => GenericDefault(count, index))));
            sections.Add(Section(BaseSection, Commands(13, BaseValues, BaseDefault)));
            sections.Add(Named(string.Empty));
            sections.Add(Place(Placement(new Vector3(1, 2, 3))));
            return Entity(ClassName, Guid, 0, [.. sections]);
        }
    }
}
