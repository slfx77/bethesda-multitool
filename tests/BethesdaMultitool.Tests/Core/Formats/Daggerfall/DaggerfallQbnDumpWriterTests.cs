using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The readable listing: names from the symbol table first, then from QRC macros by hash, then synthetic labels;
///     residue slots in braces; messages quoted from the QRC; the actions again, grouped by the state in slot 0.
/// </summary>
public class DaggerfallQbnDumpWriterTests
{
    private static readonly (int Opcode, DaggerfallQuestOwnerRole Role)[] SayIsACondition =
        [(51, DaggerfallQuestOwnerRole.Condition)];

    private static byte[] Qrc()
    {
        return DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Hello there.")),
            (1001, DaggerfallTextFixture.Bytes("Go to _castfort_ and find _prize_.")));
    }

    private static byte[] Qbn()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, Hash("prize")), Item(1, 0x02, -1, -1, Hash("other"))],
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("nobody"))],
            [DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castfort"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0")), State(1, true, 7, Hash("s1"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(29, 4, -1, Absent(9), Reference(9, 0), Reference(9, 1), Immediate(1000)),
                ActionRecord(51, 1, 1000, Reference(9, 0)),
                ActionRecord(7, 2, -1, Reference(9, 0), Reference(9, 1), Reference(9, 0), Absent(9, -2), Immediate(5)),
                ActionRecord(28, 2, -1, Reference(9, 1), Reference(3, 0))
            ]
        };
        return Build(sections, [Symbol("gold", 0, 0)]);
    }

    private static string[] Lines(string listing)
    {
        return listing.TrimEnd('\n').Split('\n');
    }

    [Fact]
    public void Write_NamesFromTheSymbolTable_ThenQrcMacros_ThenSynthetic()
    {
        var quest = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn());
        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest));

        Assert.StartsWith("QBN TEST0001: ", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("560 bytes, header flags 0x01, symbol table at 506 (1 entries)", lines[0], StringComparison.Ordinal);
        Assert.Equal("operand counts: baked 1.07 table (1.07, 88 opcodes)", lines[1]);
        Assert.Equal("text: TEST0001.QRC, 2 message(s)", lines[2]);
        Assert.Contains("names: 1 from the symbol table, 1 from QRC macros, 0 from game data, 4 synthetic", lines);

        // Without a reference index nothing is named from game data, and the header says nothing about it.
        Assert.DoesNotContain(lines, l => l.StartsWith("game data:", StringComparison.Ordinal));

        // Item 0 is "prize" to the QRC but "gold" to the symbol table, which wins; the place takes its macro name.
        Assert.Contains(lines, l => l.StartsWith("  I0:gold ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("prize", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  L0:castfort ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  P0 ", StringComparison.Ordinal) && l.Contains("group 21, remote", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  I1 ", StringComparison.Ordinal) && l.Contains("gold by level", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  S1 ", StringComparison.Ordinal) && l.Contains("global 7", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  gold ", StringComparison.Ordinal) && l.EndsWith("-> I0:gold", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_Actions_ShowOwnersOperandsMessagesAndResidue()
    {
        var quest = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn());
        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest));

        var prompt = Assert.Single(lines, l => l.StartsWith("  #0 ", StringComparison.Ordinal));
        Assert.Contains("op 29 prompt", prompt, StringComparison.Ordinal);
        Assert.Contains("owner - ", prompt, StringComparison.Ordinal);
        Assert.EndsWith(" S0 S1 1000  message 1000 \"Hello there.\"", prompt, StringComparison.Ordinal);

        var say = Assert.Single(lines, l => l.StartsWith("  #1 ", StringComparison.Ordinal));
        Assert.EndsWith("  message 1000 \"Hello there.\"", say, StringComparison.Ordinal);

        // Op 7 stores two operands where COUNT.DAT gives five: the three the game also resolves are in braces.
        var clear = Assert.Single(lines, l => l.StartsWith("  #2 ", StringComparison.Ordinal));
        Assert.EndsWith(" S1 {S0} {~} {5}  [file count 2, table 5]", clear, StringComparison.Ordinal);

        var clicked = Assert.Single(lines, l => l.StartsWith("  #3 ", StringComparison.Ordinal));
        Assert.Contains("op 28 clicked npc [event]", clicked, StringComparison.Ordinal);
        Assert.EndsWith(" P0", clicked, StringComparison.Ordinal);

        Assert.Contains("diagnostics (1):", lines);
        Assert.Contains(lines, l => l.StartsWith("  OperandCountDiffers: #2 (op 7)", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_ACompiledOnlyQuest_SaysTheGameFindsNoText_AndCarriesTheSiblingNote()
    {
        var quest = DaggerfallQuestFile.Create("P0B1XL08", null, Qbn());
        var note = new DaggerfallQuestPairingNote("P0B1XL08", "P0B10L08", 2, 2);

        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest, note));

        Assert.Contains("text: none (the game looks for P0B1XL08.QRC and finds none)", lines);
        Assert.Contains(
            "probable text: P0B10L08.QRC (2 of 2 macros name records here; the game never attaches it)", lines);
        Assert.Contains(lines, l => l.StartsWith("  TextMissing: no P0B1XL08.QRC", StringComparison.Ordinal));
        // Without the QRC there are no macro names: the place keeps its synthetic label.
        Assert.Contains(lines, l => l.StartsWith("  L0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_AnUndecodableQbn_SaysWhy_AndSummarizeCountsRecords()
    {
        var bad = DaggerfallQuestFile.Create("bad", null, new byte[64]);
        Assert.Equal(
            "QBN BAD: 64 bytes, not decoded: BAD.QBN: 4 byte(s) follow the last section, which ends at 60, and there is no symbol table\n",
            DaggerfallQbnDumpWriter.Write(bad));
        Assert.Equal("QBN NONE: none\n", DaggerfallQbnDumpWriter.Write(DaggerfallQuestFile.Create("none", Qrc(), null)));

        var program = DaggerfallQuestFile.Create("test0001", Qrc(), Qbn()).Program;
        Assert.NotNull(program);
        Assert.Equal("2 items, 1 NPC, 1 place, 0 clocks, 0 foes, 2 states, 4 actions",
            DaggerfallQbnDumpWriter.Summarize(program));
    }

    [Fact]
    public void Write_ShowsTheSlotUnitsTheHandlersFix_AndTheFileNamesTheyFormat_WithoutAnIndex()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Foe] = [Foe(0, 0x8C, 1, Hash("priest"))],
            [DaggerfallQbnSection.State] =
                [State(0, false, 0, Hash("s0")), State(1, false, 0, Hash("s1")), State(2, false, 0, Hash("s2"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19)),
                ActionRecord(84, 4, -1, Reference(9, 0), Immediate(386), Immediate(5), Immediate(25)),
                ActionRecord(50, 2, -1, Reference(9, 1), Immediate(7)),
                ActionRecord(8, 3, -1, Reference(9, 1), Immediate(977), Immediate(977)),
                ActionRecord(8, 3, -1, Reference(9, 1), Immediate(10), Immediate(15)),
                ActionRecord(60, 1, -1, Reference(9, 2), Immediate(19)),
                ActionRecord(63, 2, -1, Reference(9, 2), Reference(7, 0))
            ]
        };
        var lines = Lines(DaggerfallQbnDumpWriter.Write(DaggerfallQuestFile.Create("s0000977", null, Build(sections))));

        string ActionLine(int index)
        {
            return Assert.Single(lines,
                l => l.StartsWith("  #" + index.ToString(CultureInfo.InvariantCulture) + " ", StringComparison.Ordinal));
        }

        Assert.Contains("op 60 play sound ", ActionLine(0), StringComparison.Ordinal);
        Assert.EndsWith(" sound 19", ActionLine(0), StringComparison.Ordinal);
        Assert.EndsWith(" sound 386 every 5 min 25 (chance 25%)", ActionLine(1), StringComparison.Ordinal);
        Assert.EndsWith(" movie 7 (ANIM0007.VID)", ActionLine(2), StringComparison.Ordinal);
        Assert.EndsWith(" quest 977 to 977 (S0000977)", ActionLine(3), StringComparison.Ordinal);
        Assert.EndsWith(" quest 10 to 15 (S0000010..S0000015)", ActionLine(4), StringComparison.Ordinal);

        // The near miss: a residue slot (the file stores one operand where COUNT.DAT gives two) is shown as stored.
        Assert.EndsWith(" {19}  [file count 1, table 2]", ActionLine(5), StringComparison.Ordinal);
        Assert.Contains("op 63 add foe face ", ActionLine(6), StringComparison.Ordinal);
        Assert.EndsWith(" F0", ActionLine(6), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_WithAnIndex_NamesTheValues_AndTheRecordsTheDataIdentifies()
    {
        var index = DaggerfallQuestReferenceIndex.Create(
            DaggerfallQuestReferenceIndexTests.Maps(new Dictionary<int, DaggerfallMapsFixture.Location[]>
            {
                [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
            }),
            DaggerfallQuestReferenceIndexTests.Factions(),
            [(19, 11025)],
            ["ANIM0007.VID"],
            ["S0000977"]);
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, -8, 393, Hash("lord")), Npc(1, 0x0001, -1, 77, Hash("guild"))],
            [DaggerfallQbnSection.Place] =
            [
                Place(0, 0, 50026, 1, 0, Hash("castfort")), Place(1, 0, 50026 ^ 0x8000, 2, 0, Hash("crypt")),
                Place(2, 0, 999, 1, 0, Hash("nowhere"))
            ],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19)),
                ActionRecord(50, 2, -1, Reference(9, 0), Immediate(8)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(977), Immediate(977)),
                ActionRecord(28, 2, -1, Reference(9, 0), Reference(3, 0)),
                ActionRecord(19, 2, -1, Reference(9, 0), Reference(4, 1))
            ]
        };
        var quest = DaggerfallQuestFile.Create("test0002",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Go to _castfort_."))), Build(sections));

        var lines = Lines(DaggerfallQbnDumpWriter.Write(quest, references: index));

        // A macro name stays first; the data names the dungeon place and the individual, which are what they select,
        // and the faction person after its faction (the owner's answer of 2026-11-23).
        Assert.Contains("names: 0 from the symbol table, 1 from QRC macros, 3 from game data, 2 synthetic", lines);
        Assert.Contains(lines, l => l.StartsWith("game data: MAPS.BSA (1 locations), FACTION.TXT (3 ids)",
            StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  L0:castfort ", StringComparison.Ordinal) && l.Contains(
            "permanent location 50026 = Daggerfall (exterior, Daggerfall region), sub 0x0001", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  L1=\"Daggerfall\" ", StringComparison.Ordinal) && l.Contains(
            "permanent location 17258 = Daggerfall (dungeon, Daggerfall region)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  L2 ", StringComparison.Ordinal) &&
                                    l.Contains("permanent location 999 (not in MAPS.BSA), sub", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("  P0=\"Lord Kilbar\" ", StringComparison.Ordinal) &&
                                    l.Contains("individual 393 = Lord Kilbar, ", StringComparison.Ordinal));

        // A faction person takes its faction's name, and its row still says it is a faction ("faction 77", not
        // "individual 77"). The near miss: the rule before the owner's answer, which left the row "  P1 ".
        Assert.Contains(lines, l => l.StartsWith("  P1=\"The Guildmaster / The Master of Initiates\" ",
            StringComparison.Ordinal) && l.Contains(
            "faction 77 = The Guildmaster / The Master of Initiates, ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("  P1 ", StringComparison.Ordinal));

        Assert.Contains(lines, l => l.EndsWith(" sound 19 (DAGGER.SND entry 0, 1.00 s)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.EndsWith(" movie 8 (ANIM0008.VID, not in this install)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.EndsWith(" quest 977 to 977 (S0000977)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("op 28 clicked npc [event]", StringComparison.Ordinal) &&
                                    l.EndsWith(" P0=\"Lord Kilbar\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("op 19 reveal place", StringComparison.Ordinal) &&
                                    l.EndsWith(" L1=\"Daggerfall\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_Tasks_ListTheActionsAgainGroupedBySlot0_AfterTheActions()
    {
        var lines = Lines(DaggerfallQbnDumpWriter.Write(DaggerfallQuestViewTests.GroupedQuest()));

        var actions = Array.IndexOf(lines, "actions (9)");
        var tasks = Array.IndexOf(lines, "tasks (3)");
        Assert.InRange(actions, 0, tasks - 1);
        Assert.Equal("  " + DaggerfallQbnDumpWriter.TasksNote, lines[tasks + 1]);

        // The always group, the tasks in the order of their first step, the other group; a scattered task names its
        // runs, a global its variable, a task a timer sets the timer.
        var section = lines.Skip(tasks + 2).ToList();
        const string expected =
            "  " + DaggerfallQbnDumpWriter.AlwaysHeading + ": 1 action, #0\n" +
            "  S2 (timer C0): 2 actions in 2 runs, #1 and #6\n" +
            "  S1 (global 22): 3 actions in 2 runs, #2-#3 and #5\n" +
            "  S3: 2 actions, #7-#8\n" +
            "  " + DaggerfallQbnDumpWriter.OtherHeading + ": 1 action, #4";
        Assert.Equal(expected,
            string.Join("\n", section.Where(l => !l.StartsWith("    ", StringComparison.Ordinal))));

        // Each step is its actions line, two spaces further in: the slot 0 column reads "owner" for every opcode until
        // the handlers are read (DaggerfallQuestRoles).
        var steps = section.Where(l => l.StartsWith("    #", StringComparison.Ordinal)).ToList();
        Assert.Equal("0 1 6 2 3 5 7 8 4", string.Join(" ", steps.Select(l => l[5..].Split(' ')[0])));
        Assert.All(steps, step => Assert.Contains(step[2..], lines));
        Assert.EndsWith(" owner not S2", steps[2].TrimEnd(), StringComparison.Ordinal);
        Assert.EndsWith(" owner ~", steps[8].TrimEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_Tasks_WordSlot0ThroughTheRoleTable_AndLeaveTheActionsListingAsStored()
    {
        var quest = DaggerfallQuestViewTests.GroupedQuest();
        var roles = new DaggerfallQuestRoles(SayIsACondition);

        var lines = Lines(DaggerfallQbnDumpWriter.Write(DaggerfallQuestView.Build(quest, null, roles)));

        var tasks = Array.IndexOf(lines, "tasks (3)");
        var say = Assert.Single(lines.Skip(tasks), l => l.StartsWith("    #2 ", StringComparison.Ordinal));
        Assert.EndsWith(" while S1", say.TrimEnd(), StringComparison.Ordinal);
        Assert.EndsWith(" owner S1",
            Assert.Single(lines, l => l.StartsWith("  #2 ", StringComparison.Ordinal)).TrimEnd(),
            StringComparison.Ordinal);

        // The near miss: today's table words it "owner", as the actions listing does.
        var neutral = Lines(DaggerfallQbnDumpWriter.Write(quest));
        Assert.EndsWith(" owner S1",
            Assert.Single(neutral, l => l.StartsWith("    #2 ", StringComparison.Ordinal)).TrimEnd(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Write_Tasks_AreLeftOutOfAProgramWithoutActions()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))]
        };

        var listing = DaggerfallQbnDumpWriter.Write(DaggerfallQuestFile.Create("test0018", null, Build(sections)));

        Assert.DoesNotContain("tasks (", listing, StringComparison.Ordinal);
        Assert.Contains("states (1)", listing, StringComparison.Ordinal);
    }
}
