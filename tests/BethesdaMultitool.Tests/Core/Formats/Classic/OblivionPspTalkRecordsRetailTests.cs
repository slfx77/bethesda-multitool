using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP conversation and quest records on the staged builds. Every
///     expected value is measured: the entry counts (<c>TestOutput/mobile-20261111/PSP-CONV/measure/p4-entries.txt</c>,
///     the CONTROL|entries and E lines), the FormIDs (<c>measure/p4-index.txt</c>, the I lines), the stored values
///     (<c>PSP-CONV/checks/checks3-&lt;build&gt;.txt</c>, the K3 lines named at each use, and the dump
///     <c>PSP-CONV/dumps/2007-4-27/Quests-R13-rwID_CONVERSATION.txt</c>) and the texts
///     (<c>PSP-SDB/measure/strings-2007-4-27.txt</c> lines 1338 to 1341 and 1497 to 1500,
///     <c>strings-2006-11-21.txt</c> lines 828 to 831 and 926 to 929).
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once and every entry-shaped member once more (13 to
///     216 MB a build); one record list per build is kept for the class's other cases.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionPspTalkRecordsRetailTests
{
    /// <summary>
    ///     The words of the working notes that no game text holds as a whole token. The game's own names hold some inside a
    ///     longer token (Q2_TASK3 and Demo3_AC1_GK3_CH1 hold "K3"), so each is matched as a token
    ///     (<see cref="HoldsToken" />); the two ordinary words of the default suite's list ("package", "later version") are
    ///     left to that suite, whose game text is its own: the staged builds' dialogue is ordinary language.
    /// </summary>
    private static readonly string[] LaneWords = ["TestOutput", "READ.md", "VERIFY", "LAYOUT", "K3", "C13T"];

    /// <summary>A line of Lines that is a line (not a choice, not a header, not an action) with a printed target.</summary>
    private static readonly Regex LineTarget = new("^  (\"|\\[).*(\"|\\]) target \\d+( \\(no State holds this number\\))?$",
        RegexOptions.CultureInvariant);

    /// <summary>
    ///     One OPCV per distinct conversation and one OPQU per distinct quest: p4-entries.txt lines 5, 16, 27, 38 and 49
    ///     (conversationEntries and questEntries; June 2006 holds no such resource); every FormID of the load distinct
    ///     (p4-index.txt and index.txt: no collision); no OPCV or OPQU EditorID equal, ignoring case, to another record's
    ///     and none with an EditorIdNote (the OPAK and OPST half measured, m3-m7.txt lines 5, 6, 10, 11, 15, 16, 20, 21,
    ///     25 and 26; the OPTM, OPAC, OPIT, OPRU and OPIC half is shown by this run); no field holds a word of the
    ///     working notes as a token; DyingMan's FormID 0x71B54C4B in every build that holds it (p4-index.txt line 4). Catches no merge
    ///     (100, 95, 91 conversations), a merge by name (77, 84), a clash renumbered, a per-build identity.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="conversations">The OPCV records expected.</param>
    /// <param name="quests">The OPQU records expected.</param>
    [Theory]
    [InlineData("2006-6-9", 0, 0)]
    [InlineData("2006-11-21", 60, 6)]
    [InlineData("2007-1-11", 80, 18)]
    [InlineData("2007-1-31", 80, 18)]
    [InlineData("2007-2-1", 80, 18)]
    [InlineData("2007-4-27", 87, 22)]
    public void EachBuild_HasOneRecordPerDistinctConversationAndQuest(string build, int conversations, int quests)
    {
        ArgumentNullException.ThrowIfNull(build);
        var all = Load(build);
        var talk = Of(all, OblivionPspRecordSource.ConversationRecordType);
        var questRecords = Of(all, OblivionPspRecordSource.QuestRecordType);
        TestContext.Current.TestOutputHelper?.WriteLine(build + ": OPCV " + talk.Count + ", OPQU " + questRecords.Count);

        Assert.Equal((conversations, quests), (talk.Count, questRecords.Count));
        Assert.Equal(all.Count, all.Select(static record => record.FormId).Distinct().Count());
        var others = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in all.Except(talk).Except(questRecords))
        {
            if (record.EditorId is { } editorId)
            {
                others.Add(editorId);
            }
        }

        Assert.DoesNotContain(talk.Concat(questRecords), record => others.Contains(record.EditorId ?? string.Empty));
        Assert.DoesNotContain(talk.Concat(questRecords), static record => record.Fields.ContainsKey("EditorIdNote"));
        foreach (var record in talk.Concat(questRecords))
        {
            foreach (var value in record.Fields.Values.OfType<string>())
            {
                foreach (var word in LaneWords)
                {
                    Assert.False(HoldsToken(value, word), "\"" + word + "\" stands as a word in: " + value);
                }
            }
        }

        if (conversations > 0)
        {
            Assert.Equal(0x71B54C4Bu, Assert.Single(talk, static record => record.EditorId == "DyingMan").FormId);

            // Q2_TALK1 (its first content) stores the number 10 at +0x28 in all five builds (the G lines: checks3 of
            // 2006-11-21 line 199, of 2007-1-11, 2007-1-31 and 2007-2-1 line 175, of 2007-4-27 line 236).
            // Where the name is stored with two contents the Basis begins with its Variants line, so the Opens line
            // is looked for among the lines.
            Assert.Contains(Field(Conversation(all, "Q2_TALK1"), "Basis").Split('\n'),
                static line => line.StartsWith("Opens: the stored number 10 ", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     The entry counts of the script request SR-P4-2 (p4-entries.txt, the E lines 64 to 98; definitions H lines 57 to
    ///     63), counted on the records: choices not offered at first (E 1: 4 in 2007-4-27 only, line 92; the sentence is
    ///     printed for 2007-4-27 alone, so 0 elsewhere), a stored start of 255 (E 2, lines 65, 72, 79, 86, 93), a State
    ///     number stored twice (E 3, lines 66, 73, 80, 87, 94), an absent line or choice key (E 4, lines 67, 74, 81, 88,
    ///     95), an action equal to a quest's +0xC8 (E 5, lines 68, 75, 82, 89, 96), quests with +0xC8 set (E 6, lines 69,
    ///     76, 83, 90, 97), a line target other than 255 (E 7, lines 77, 84, 91, 98; 2006-11-21 has no line target, so 0).
    ///     Catches place counts used as record counts, a gate that prints a 2007-4-27 sentence elsewhere, a link by prefix.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="notOffered">E 1.</param>
    /// <param name="start255">E 2.</param>
    /// <param name="twice">E 3.</param>
    /// <param name="absent">E 4.</param>
    /// <param name="startLinks">E 5.</param>
    /// <param name="questStarts">E 6.</param>
    /// <param name="lineTargets">E 7.</param>
    [Theory]
    [InlineData("2006-11-21", 0, 0, 0, 0, 2, 5, 0)]
    [InlineData("2007-1-11", 0, 1, 1, 2, 10, 17, 5)]
    [InlineData("2007-1-31", 0, 1, 1, 2, 10, 17, 5)]
    [InlineData("2007-2-1", 0, 1, 1, 2, 10, 17, 5)]
    [InlineData("2007-4-27", 4, 1, 1, 2, 13, 21, 8)]
    public void EntryCounts_AreTheMeasuredOnes(string build, int notOffered, int start255, int twice, int absent,
        int startLinks, int questStarts, int lineTargets)
    {
        ArgumentNullException.ThrowIfNull(build);
        var all = Load(build);
        var talk = Of(all, OblivionPspRecordSource.ConversationRecordType);
        var questRecords = Of(all, OblivionPspRecordSource.QuestRecordType);

        Assert.Equal(notOffered, talk.Count(static record =>
            Field(record, "Lines").Contains(", not offered at first", StringComparison.Ordinal)));
        Assert.Equal(start255, talk.Count(static record =>
            Field(record, "Opens").StartsWith("None: the stored number is 255", StringComparison.Ordinal) ||
            Field(record, "Opens").StartsWith("255 (", StringComparison.Ordinal)));
        Assert.Equal(twice, talk.Count(static record =>
            Field(record, "Lines").Contains("(second State numbered", StringComparison.Ordinal)));
        Assert.Equal(absent, talk.Count(static record =>
            Field(record, "Lines").Contains("[no text]", StringComparison.Ordinal)));
        Assert.Equal(startLinks, talk.Count(static record =>
            record.Fields.TryGetValue("Actions", out var value) && value is string actions &&
            (actions.Contains("equal text: the start name of quest record", StringComparison.Ordinal) ||
             actions.Contains("equal text: the string at +0xC8 of quest record", StringComparison.Ordinal))));
        Assert.Equal(questStarts, questRecords.Count(static record =>
            !Field(record, "Names").Split('\n')[2].StartsWith("+0xC8 none", StringComparison.Ordinal)));
        Assert.Equal(lineTargets, talk.Count(static record =>
            Field(record, "Lines").Split('\n').Any(static line => LineTarget.IsMatch(line))));
    }

    /// <summary>
    ///     DyingMan in 2007-4-27 (the dump Quests-R13 and the string listing lines 1338 to 1341 and 1497 to 1500; the
    ///     apostrophes are U+2019 as stored): Opens, Lines, Status and Resource as DESIGN-P4.md section 2.4 writes the
    ///     record (the wrapper GUID and payload offset, p4-index.txt line 37). In 2006-11-21 its Lines are the same text
    ///     (the same neutral content hash F6C723B8E524D357, K3 2006-11-21 line 394 and K3 2007-4-27 line 594; the same
    ///     texts at the same keys, strings-2006-11-21.txt lines 828 to 831 and 926 to 929; every choice target there an
    ///     index whose State holds the same number, so no index note). Catches number and next swapped, the status
    ///     packing reversed, a choice target read as an index.
    /// </summary>
    [Fact]
    public void DyingMan_April27_UpFront_AndNovember21Lines()
    {
        var april = Conversation(Load("2007-4-27"), "DyingMan");
        var november = Conversation(Load("2006-11-21"), "DyingMan");
        var apostrophe = ((char)0x2019).ToString();
        var lines =
            "State 0\n" +
            "  \"I am the only one left alive, the slaughter ahead is indescribable. Are you a mercenary? Where are your fellow men?\"\n" +
            "  choice \"By the Nine! I am no mercenary; I am here to save your soul!\" target 1\n" +
            "  choice \"I am not a mercenary, and I entered this place alone!\" target 2\n" +
            "State 1, next 1\n" +
            "  \"My soul is already forsaken, fool, everyone is dead. Leave now if you know what" + apostrophe +
            "s good for you!\"\n" +
            "State 2\n" +
            "  \"Alone you say? What is your purpose here?\"\n" +
            "  choice \"I am here to close the Oblivion gate and save Rhalta!\" target 3\n" +
            "  choice \"That is none of your concern; now leave before you die of this intense heat.\" target 3\n" +
            "State 3, next 3\n" +
            "  \"Well whatever you say I won" + apostrophe + "t help you, and I won" + apostrophe +
            "t be leaving either.\"";

        Assert.Equal("State 0.", Field(april, "Opens"));
        Assert.Equal(lines, Field(april, "Lines"));
        Assert.Equal(lines, Field(november, "Lines"));
        Assert.Equal(
            "04 14 00 50 00: 19 elements; status 1 on elements 1, 5, 6, 14 and 15, 0 on the others. Every move and every talk start rewrites the State status bits (2 on the States of the old number, 1 on those of the new); a talk opens by the stored number, not by these bits (conversation rule 8).",
            Field(april, "Status"));
        Assert.StartsWith(
            "Quests/R13: type word 0x1100, L 1049, B 733, 35 pairs; wrapper GUID bce66fe9-5168-44fe-b004-a913ba149d78, path ",
            Field(april, "Resource"));
        Assert.Contains(", payload at member offset 35940", Field(april, "Resource"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     2007-4-27: Zurul_Intro stores start 255 (K3 2007-4-27 lines 88 and 89); HU1_SQ2_Viska stores State 0 twice and
    ///     one choice of target 255 (lines 86 and 87); Opening_Scene has two contents at Quests/R32[1] and Quests/R33[1],
    ///     then Quests/R34[0] (line 567; FormIDs p4-index.txt lines 10 and 11), and its first line's key is absent (lines
    ///     74 and 639). Catches 255 treated as an index, the first State taken by index, 255 hidden, variants ordered by
    ///     size or name, an absent key shown as empty.
    /// </summary>
    [Fact]
    public void April27_EdgeConversations()
    {
        var all = Load("2007-4-27");

        Assert.Equal("None: the stored number is 255, so no talk opens.", Field(Conversation(all, "Zurul_Intro"), "Opens"));
        var viska = Field(Conversation(all, "HU1_SQ2_Viska"), "Lines");
        Assert.Contains("(second State numbered 0; never taken by number)", viska, StringComparison.Ordinal);
        Assert.Contains(" target 255", viska, StringComparison.Ordinal);
        var opening = Conversation(all, "Opening_Scene");
        var second = Conversation(all, "Opening_Scene__2");
        Assert.Equal(0x716137E1u, opening.FormId);
        Assert.Equal(0x71B01E81u, second.FormId);
        Assert.Equal(
            "One of 2 conversations named Opening_Scene with different contents; numbered by their order in this pack (another build may number them otherwise), this is number 1, at Quests/R32[1] and Quests/R33[1]; number 2 is record Opening_Scene__2.",
            Field(opening, "Variants"));
        Assert.Equal("[Text_1_1_1]", opening.FullName);
    }

    /// <summary>
    ///     2007-1-31: Quest_test_1's action equals the start name of RH1_1 (K3 2007-1-31 lines 278 and 339) and says so
    ///     with rule 14; its FormID is p4-index.txt line 5. Catches links by prefix, rule 14 left out of a read build.
    /// </summary>
    [Fact]
    public void January31_QuestTest1_NamesTheQuestItStarts()
    {
        var record = Conversation(Load("2007-1-31"), "Quest_test_1");

        Assert.Equal(0x718D103Bu, record.FormId);
        Assert.Contains(
            "; equal text: the start name of quest record RH1_1 (a quest of status 0 starts when it hears it, conversation rule 14)",
            Field(record, "Actions"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     2007-4-27: HU1_SQ1 (the dump Quests-R10; FormID p4-index.txt line 19) starts on HU1_SQ1_Start, its goals are of
    ///     types 0 and 5, its +0xC8 is sent by an action of HU1_SQ1_CV1_Serullo and its first goal's trigger by one of
    ///     HU1_SQ1_CV2_Brion (K3 2007-4-27 lines 295, 296, 377 and 380; whether each action sits on a line or a choice is
    ///     not in a measured line, so only "the action of a" is pinned); the Quests member holds 30 conversation resources
    ///     and 20 quest resources (K3 2007-4-27 lines 3 to 52) and 91 conversations and 22 quests (lines 561 and 562).
    ///     Catches places counted as records, the type read from the element byte, a link to the wrong record.
    /// </summary>
    [Fact]
    public void April27_Hu1Sq1_AndTheQuestsMember()
    {
        var all = Load("2007-4-27");
        var quest = Assert.Single(all, static record => record.EditorId == "HU1_SQ1" &&
                                                        record.RecordType == OblivionPspRecordSource.QuestRecordType);

        Assert.Equal(0x7258D721u, quest.FormId);
        Assert.Equal("Starts when it hears \"HU1_SQ1_Start\".", Field(quest, "Start"));
        Assert.Contains("\n  goal 1 of 1: met on its trigger message\n", Field(quest, "Tasks"), StringComparison.Ordinal);
        Assert.EndsWith("\n  goal 1 of 1: met the moment it becomes active", Field(quest, "Tasks"));
        var start = Field(quest, "Names").Split('\n')[2];
        Assert.Contains("; equal text: the action of a ", start, StringComparison.Ordinal);
        Assert.Contains(" of conversation record HU1_SQ1_CV1_Serullo", start, StringComparison.Ordinal);
        var goals = Field(quest, "TasksDetail");
        Assert.Contains("; equal text: the action of a ", goals, StringComparison.Ordinal);
        Assert.Contains(" of conversation record HU1_SQ1_CV2_Brion", goals, StringComparison.Ordinal);
        var member = Assert.Single(all, static record =>
            record.RecordType == OblivionPspRecordSource.PackEntryRecordType && record.FullName == "Quests");
        Assert.StartsWith("30 conversation resources, 91 conversations.\n",
            Field(member, OblivionPspTalkRecords.ConversationsField));
        Assert.StartsWith("20 quest resources, 22 quests.\n", Field(member, OblivionPspTalkRecords.QuestsField));
    }

    /// <summary>The build's records, shared with the other retail classes (<see cref="OblivionPspRetailRecords" />), or a skip naming the build that is not staged.</summary>
    private static List<GenericEsmRecord> Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        return OblivionPspRetailRecords.Load(build);
    }

    private static List<GenericEsmRecord> Of(List<GenericEsmRecord> records, string recordType)
    {
        return records.Where(record => record.RecordType == recordType).ToList();
    }

    private static GenericEsmRecord Conversation(List<GenericEsmRecord> all, string editorId)
    {
        return Assert.Single(all, record => record.EditorId == editorId &&
                                            record.RecordType == OblivionPspRecordSource.ConversationRecordType);
    }

    private static string Field(GenericEsmRecord record, string name)
    {
        Assert.True(record.Fields.ContainsKey(name), "The record " + record.EditorId + " has no field " + name + ".");
        return Assert.IsType<string>(record.Fields[name]);
    }

    /// <summary>
    ///     Whether <paramref name="token" /> stands in <paramref name="value" /> with no letter, digit or underscore on
    ///     either side, so a name that merely contains it (Q2_TASK3 for "K3") does not count.
    /// </summary>
    private static bool HoldsToken(string value, string token)
    {
        for (var at = value.IndexOf(token, StringComparison.Ordinal);
             at >= 0;
             at = value.IndexOf(token, at + 1, StringComparison.Ordinal))
        {
            var end = at + token.Length;
            if ((at == 0 || !IsNamePart(value[at - 1])) && (end == value.Length || !IsNamePart(value[end])))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNamePart(char character)
    {
        return char.IsAsciiLetterOrDigit(character) || character == '_';
    }
}
