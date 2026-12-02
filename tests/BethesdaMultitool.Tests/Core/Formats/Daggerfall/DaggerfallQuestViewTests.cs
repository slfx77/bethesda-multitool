using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The quest view on synthetic programs: actions grouped by the state in slot 0 (in the order of each task's first
///     step), the runs that show where file order breaks, the always and other groups, residue slots, message roles with
///     the engine's fixed ids, macros in the game's lookup order, op 8's range targets, the media and the wording seam.
///     Each test carries the near miss a plausible wrong reading would get.
/// </summary>
public class DaggerfallQuestViewTests
{
    private static readonly string[] InstalledQuests = ["S0000977", "S0000010", "S0000012"];

    // Artificial presentation substitutions, not claims about these opcodes in FALL.EXE.
    private static readonly (int Opcode, DaggerfallQuestOwnerRole Role)[] SyntheticRoles =
        [(51, DaggerfallQuestOwnerRole.Condition), (30, DaggerfallQuestOwnerRole.Sets)];

    private static readonly (int Opcode, DaggerfallQuestOwnerRole Role)[] SyntheticSetter =
        [(28, DaggerfallQuestOwnerRole.Sets)];

    /// <summary>
    ///     Nine actions: #0 slot 0 absent; #1 and #6 (negated) on S2; #2, #3 and #5 on S1 (a global); #4 slot 0 an absent
    ///     list entry (-2), as the 1.0 CD's R0C11Y28 #52 has; #7 and #8 on S3. Clock C0 and states S2 and S4 share a
    ///     hash.
    /// </summary>
    internal static DaggerfallQuestFile GroupedQuest()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("questor"))],
            [DaggerfallQbnSection.Clock] = [Clock(0, 0, 1, Hash("delay"), minutes: (60, 0))],
            [DaggerfallQbnSection.State] =
            [
                State(0, false, 0, Hash("s0")), State(1, true, 22, Hash("s1")), State(2, false, 0, Hash("delay")),
                State(3, false, 0, Hash("s3")), State(4, false, 0, Hash("delay"))
            ],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(30, 3, -1, Absent(9), Reference(3, 0), Absent(4)),
                ActionRecord(51, 1, -1, Reference(9, 2)),
                ActionRecord(51, 1, -1, Reference(9, 1)),
                ActionRecord(51, 1, -1, Reference(9, 1)),
                ActionRecord(6, 1, -1, Absent(9, -2)),
                ActionRecord(51, 1, -1, Reference(9, 1)),
                ActionRecord(51, 1, -1, Reference(9, 2, negated: true)),
                ActionRecord(51, 1, -1, Reference(9, 3)),
                ActionRecord(51, 1, -1, Reference(9, 3))
            ]
        };
        return DaggerfallQuestFile.Create("test0010", null, Build(sections));
    }

    private static string Indices(IEnumerable<DaggerfallQuestStep> steps)
    {
        return string.Join(" ", steps.Select(step => step.Index.ToString(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Build_GroupsTheActionsBySlot0_InTheOrderOfEachTasksFirstStep()
    {
        var view = DaggerfallQuestView.Build(GroupedQuest());

        // S2's first step (#1) comes before S1's (#2). The near miss, state index order, would put S1 first.
        Assert.Equal("S2 S1 S3", string.Join(" ", view.Tasks.Select(task => task.Label)));
        Assert.Equal("1 6", Indices(view.Tasks[0].Steps));
        Assert.Equal("2 3 5", Indices(view.Tasks[1].Steps));
        Assert.Equal("7 8", Indices(view.Tasks[2].Steps));

        // The "not" bit does not split a task (the verifier's metric groups by the state's index): #6 stays with S2.
        Assert.True(view.Steps[6].Owner!.IsNegated);
        Assert.Equal("not S2", view.Steps[6].OwnerText);

        // Slot 0 absent is the always group; slot 0 holding -2 is neither a task nor always.
        var always = Assert.IsType<DaggerfallQuestTask>(view.Always);
        Assert.Equal(DaggerfallQuestGroupKind.Always, always.Kind);
        Assert.Equal("0", Indices(always.Steps));
        var other = Assert.IsType<DaggerfallQuestTask>(view.Other);
        Assert.Equal("4", Indices(other.Steps));
        Assert.Equal("~", other.Steps[0].OwnerText);
        Assert.Equal("always S2 S1 S3 other", string.Join(" ", view.Groups.Select(group => group.Label)));

        // Every action is in exactly one group.
        Assert.Equal(view.Steps.Count, view.Groups.Sum(group => group.Steps.Count));
    }

    [Fact]
    public void Build_RunsShowWhereFileOrderBreaksATask()
    {
        var view = DaggerfallQuestView.Build(GroupedQuest());
        var s2 = view.Tasks[0];
        var s1 = view.Tasks[1];
        var s3 = view.Tasks[2];

        Assert.Equal("#1 and #6", DaggerfallQuestRun.Join(s2.Runs));
        Assert.Equal("#2-#3 and #5", DaggerfallQuestRun.Join(s1.Runs));
        Assert.Equal("#7-#8", DaggerfallQuestRun.Join(s3.Runs));
        Assert.True(s2.IsScattered);
        Assert.True(s1.IsScattered);
        Assert.False(s3.IsScattered);
        Assert.Equal(2, s1.Runs[0].Count);

        // The census the verifier measured: tasks, tasks with 2+ steps, scattered, scattered in exactly 2 runs.
        Assert.Equal((3, 3, 2, 2),
            (view.Tasks.Count, view.Tasks.Count(t => t.Steps.Count >= 2), view.Tasks.Count(t => t.IsScattered),
                view.Tasks.Count(t => t.Runs.Count == 2)));
        Assert.Equal("#1, #3-#5 and #9",
            DaggerfallQuestRun.Join([new DaggerfallQuestRun(1, 1), new DaggerfallQuestRun(3, 5),
                new DaggerfallQuestRun(9, 9)]));
    }

    [Fact]
    public void Build_TheTimerThatSetsATask_IsTheClockWhoseHashItCarriesFirst()
    {
        var view = DaggerfallQuestView.Build(GroupedQuest());

        // C0 shares its hash with S2 and S4: its expiry sets the first, S2. The near miss gives S4 the timer too.
        Assert.Equal(0, Assert.Single(view.Tasks[0].Timers).Index);
        Assert.Equal("timer C0", Assert.Single(view.Tasks[0].Qualifiers(view)));
        Assert.Equal("global 22", Assert.Single(view.Tasks[1].Qualifiers(view)));
        Assert.True(view.Tasks[1].IsGlobal);
        Assert.Empty(view.Tasks[2].Qualifiers(view));
        Assert.Empty(view.Always!.Qualifiers(view));
    }

    [Fact]
    public void Build_TimerOwnershipKeepsClockOrderAndFirstStateAcrossMultipleTasks()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Clock] =
            [
                Clock(0, 0, 1, Hash("shared")), Clock(1, 0, 1, Hash("separate")),
                Clock(2, 0, 1, Hash("shared")), Clock(3, 0, 1, Hash("absent"))
            ],
            [DaggerfallQbnSection.State] =
            [
                State(0, false, 0, Hash("shared")), State(1, false, 0, Hash("separate")),
                State(2, false, 0, Hash("shared"))
            ],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(51, 1, -1, Reference(9, 2)), ActionRecord(51, 1, -1, Reference(9, 1)),
                ActionRecord(51, 1, -1, Reference(9, 0))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0021", null, Build(sections)));

        // Task presentation starts with the later colliding state; clock ownership still follows state file order.
        Assert.Empty(view.Tasks[0].Timers);
        Assert.Equal(1, Assert.Single(view.Tasks[1].Timers).Index);
        Assert.Equal("0 2", string.Join(" ", view.Tasks[2].Timers.Select(clock => clock.Index)));
        Assert.Equal(0, view.FirstStateWithHash(Hash("shared"))!.Index);
        Assert.Null(view.FirstStateWithHash(Hash("absent")));
    }

    [Fact]
    public void Build_TermsUseCountDatsOperandCount_AndShowResidueInBraces()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Foe] = [Foe(0, 0x8C, 1, Hash("priest"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0")), State(1, false, 0, Hash("s1"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(7, 2, -1, Reference(9, 0), Reference(9, 1), Reference(9, 0), Absent(9, -2), Immediate(5)),
                ActionRecord(63, 2, -1, Reference(9, 1), Reference(7, 0))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0012", null, Build(sections)));
        var clear = view.Steps[0];

        // COUNT.DAT gives op 7 five operands where the file stores two: the game resolves slots 2..4 too.
        Assert.Equal("S1 {S0} {~} {5}", clear.OperandsText);
        Assert.Equal("False True True True", string.Join(" ", clear.Terms.Select(term => term.IsResidue)));
        Assert.Equal("  [file count 2, table 5]", clear.CountsText);

        // State references outside slot 0 count the residue slot, as the game resolves it: two here, where the file's
        // count (the near miss) would give one.
        Assert.Equal(2, clear.Terms.Count(term => term.IsStateReference));
        Assert.Equal(1, clear.Terms.Take(clear.Action.FileOperandCount - 1).Count(term => term.IsStateReference));

        // A foe reference in any slot, and the record it names.
        var foe = Assert.Single(view.Steps.SelectMany(step => step.AllTerms), term => term.IsFoeReference);
        Assert.Equal("F0", foe.Text);
        Assert.IsType<DaggerfallQbnFoe>(foe.Record);
    }

    [Fact]
    public void PromptUsesTheStoredLowWordAfterItsOrdinaryMessage()
    {
        var qrc = DaggerfallTextFixture.TextRsc((0, DaggerfallTextFixture.Bytes("Zero.")),
            (5, DaggerfallTextFixture.Bytes("A local decoy.")),
            (1009, DaggerfallTextFixture.Bytes("First.")), (1025, DaggerfallTextFixture.Bytes("What next?")));
        byte[] Prompt(short ordinary, byte[] message) =>
            ActionRecord(29, 4, ordinary, Absent(9), Absent(9), Absent(9), message);
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                Prompt(1009, Immediate(0x10000 + 1025)),
                Prompt(-1, Immediate(0x8005)),
                Prompt(-1, Immediate(0xFFFF)),
                Prompt(-1, Reference(9, 0)),
                Prompt(-1, Immediate(1026)),
                ActionRecord(52, 5, -1, Absent(9), Absent(9), Absent(9), Immediate(1025), Absent(9))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test", qrc, Build(sections)));

        Assert.Equal("  message 1009 \"First.\"  message 1025 \"What next?\"", view.Steps[0].MessageText);
        Assert.Equal("  engine text 5", view.Steps[1].MessageText);
        Assert.Empty(view.Steps[2].MessageText);
        Assert.Equal("  message 0 \"Zero.\"", view.Steps[3].MessageText);
        Assert.Equal("  message 1026 (not in the QRC)", view.Steps[4].MessageText);
        Assert.Empty(view.Steps[5].MessageText);
        var refs = view.Program!.MessageReferences.Where(r => r.Source == DaggerfallQbnMessageSource.Prompt);
        Assert.Equal([(0, 1025), (3, 0), (4, 1026)], refs.Select(r => (r.RecordIndex, r.MessageId)));
        Assert.Empty(Assert.Single(view.Messages, m => m.Id == 5).Uses);

        var shortCount = new DaggerfallQbnAction(0, Prompt(-1, Immediate(1025)), 1);
        Assert.Single(shortCount.Operands);
        Assert.Equal(1025, shortCount.PromptMessage.Id);
    }

    [Fact]
    public void Build_MessagesCarryTheEngineRoleOfTheirId_AndWhereTheProgramUsesThem()
    {
        var qrc = DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Will you help?")),
            (1004, DaggerfallTextFixture.Bytes("Your reward.")),
            (1006, DaggerfallTextFixture.Bytes("Farewell.")),
            (1011, DaggerfallTextFixture.Bytes("Find _qgiver_.")),
            (1012, DaggerfallTextFixture.Bytes("Nobody reads this.")),
            (1020, DaggerfallTextFixture.Bytes("Log entry.")));
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("qgiver"), message2: 1030)],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(51, 1, 1011, Reference(9, 0)),
                ActionRecord(23, 3, -1, Reference(9, 0), Immediate(1020), Absent(9))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0013", qrc, Build(sections)));
        var byId = view.Messages.ToDictionary(message => message.Id);

        // Table order, then the id the program uses that the QRC lacks.
        Assert.Equal("1000 1004 1006 1011 1012 1020 1030",
            string.Join(" ", view.Messages.Select(message => message.Id.ToString(CultureInfo.InvariantCulture))));
        Assert.Equal(DaggerfallQuestEngineMessage.Offer, byId[1000].EngineRole);
        Assert.Equal(DaggerfallQuestEngineMessage.GivePc, byId[1004].EngineRole);
        Assert.Equal(DaggerfallQuestEngineMessage.EndQuest, byId[1006].EngineRole);
        Assert.True(byId[1000].IsUsed);

        var say = Assert.Single(byId[1011].Uses);
        Assert.Equal((DaggerfallQbnMessageSource.Action, "#0", "say"), (say.Source, say.Subject, say.Opcode));
        var log = Assert.Single(byId[1020].Uses);
        Assert.Equal((DaggerfallQbnMessageSource.LogEntry, "#1"), (log.Source, log.Subject));

        // A QRC entry nothing uses, and an id the program uses that the QRC does not hold.
        Assert.False(byId[1012].IsUsed);
        Assert.Null(byId[1030].Record);
        var npc = Assert.Single(byId[1030].Uses);
        Assert.Equal((DaggerfallQbnMessageSource.NpcMessage2, "P0:qgiver"), (npc.Source, npc.Subject));
        Assert.Null(npc.Opcode);

        // The near misses: 1003 and 1008 are no engine id (only 1000, 1001, 1002, 1004, 1005, 1006 and 1007 are).
        Assert.Equal(DaggerfallQuestEngineMessage.None, DaggerfallQuestMessage.EngineRoleOf(1003));
        Assert.Equal(DaggerfallQuestEngineMessage.None, DaggerfallQuestMessage.EngineRoleOf(1008));
        Assert.Equal(DaggerfallQuestEngineMessage.AfterLoad, DaggerfallQuestMessage.EngineRoleOf(1005));
        Assert.Equal(DaggerfallQuestEngineMessage.EndQuest, DaggerfallQuestMessage.EngineRoleOf(1007));

        // The step's message excerpt is the listing's.
        Assert.Equal("  message 1011 \"Find _qgiver_.\"", view.Steps[0].MessageText);
    }

    [Fact]
    public void Build_MacrosResolveInTheGamesLookupOrder_ThePlaceBeforeTheNpc_AndNeverAState()
    {
        var qrc = DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Meet at _shared_ before _onlystate_; =shared_ waits.")));
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("shared"))],
            [DaggerfallQbnSection.Place] = [Place(0, 1, 0, -1, -1, Hash("shared"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("onlystate"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, 1000, Reference(9, 0))]
        };
        var quest = DaggerfallQuestFile.Create("test0014", qrc, Build(sections));
        var view = DaggerfallQuestView.Build(quest);
        var macros = Assert.Single(view.Messages).Macros;

        // qkey searches items, places, NPCs, foes, clocks: the place wins. The near miss, the record sections' own order
        // (items, NPCs, places), would take the NPC, which the macro names too.
        Assert.Equal("_shared_ -> L0:shared (mode 0x00)", macros[0].Text);
        Assert.Equal(DaggerfallQbnSection.Place, macros[0].Target!.Section);
        Assert.Equal("P0:shared", view.Label(DaggerfallQbnSection.Npc, 0));

        // A hash only a state carries resolves to nothing: qkey never searches states (the CD's "_2ndparton_").
        Assert.Null(macros[1].Target);
        Assert.Equal("_onlystate_ -> no item, place, NPC, foe or clock (mode 0x00)", macros[1].Text);
        Assert.Single(quest.Program!.FindStatesByHash(Hash("onlystate")));

        // The '=' form and its mode.
        Assert.Equal("=shared_ -> L0:shared (mode 0x01)", macros[2].Text);
    }

    [Fact]
    public void Build_StartsListTheQuestsOp8sRangeNames_ThatTheInstallHolds()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(977), Immediate(977)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(10), Immediate(15))
            ]
        };
        var quest = DaggerfallQuestFile.Create("test0015", null, Build(sections));
        var index = DaggerfallQuestReferenceIndex.Create(questNames: InstalledQuests);
        var view = DaggerfallQuestView.Build(quest, index);

        Assert.Equal("S0000977", Assert.Single(view.Starts[0].Quests));
        Assert.Equal<(int?, int?)>((977, 977), (view.Starts[0].First, view.Starts[0].Last));

        // The range names the quests in [10, 15] the install holds; the near misses, the whole formatted range or its
        // first name alone, would name S0000011 (absent) or miss S0000012.
        Assert.Equal("S0000010 S0000012", string.Join(" ", view.Starts[1].Quests));

        // Without an index nothing names the targets.
        Assert.Empty(DaggerfallQuestView.Build(quest).Starts[1].Quests);

        // Started by, install-wide: a quest the ranges name, by the quests whose ranges name it.
        var startedBy = DaggerfallQuestView.StartedBy([view]);
        Assert.Equal("TEST0015", Assert.Single(startedBy["S0000012"]));
        Assert.False(startedBy.ContainsKey("S0000011"));
        Assert.Equal(3, startedBy.Count);
    }

    /// <summary>
    ///     The lines <c>classic text</c> prints under a quest's text follow
    ///     <see cref="DaggerfallQuestView.References" /> one for one: a record field's line is led by the record's
    ///     display name (a place its text names by macro, a place MAPS.BSA lacks under its synthetic label with the
    ///     reason, a faction person under its faction's name), an action slot's by the action. Near miss:
    ///     <see cref="DaggerfallQuestReference.Summary" />, which the DQST record's References field keeps, leads every
    ///     line with the bare location (<c>L0 place</c>, <c>P0 faction</c>).
    /// </summary>
    [Fact]
    public void ReferenceLines_LeadEachRecordFieldWithItsDisplayName_AndEachActionSlotWithTheAction()
    {
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Go to _castle_.")));
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, -1, 77, Hash("member"))],
            [DaggerfallQbnSection.Place] =
                [Place(0, 0, 50026, 1, 0, Hash("castle")), Place(1, 0, 999, 1, 0, Hash("nowhere"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19))]
        };
        var quest = DaggerfallQuestFile.Create("test0021", qrc, Build(sections));
        var index = DaggerfallQuestReferenceIndex.Create(
            DaggerfallQuestReferenceIndexTests.Maps(new Dictionary<int, DaggerfallMapsFixture.Location[]>
            {
                [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
            }),
            DaggerfallQuestReferenceIndexTests.Factions(), [(19, 11025)]);

        var view = DaggerfallQuestView.Build(quest, index);

        Assert.Equal<string>(
        [
            "L0:castle place 50026 = Daggerfall (exterior, Daggerfall region)",
            "L1 place 999 (not in MAPS.BSA)",
            "P0=\"The Guildmaster / The Master of Initiates\" faction 77 = The Guildmaster / The Master of Initiates",
            "#0 sound 19 = DAGGER.SND entry 0, 1.00 s"
        ], view.ReferenceLines());
        Assert.Equal(
            "L0 place 50026 = Daggerfall (exterior, Daggerfall region); L1 place 999 (not in MAPS.BSA); " +
            "P0 faction 77 = The Guildmaster / The Master of Initiates; #0 sound 19 = DAGGER.SND entry 0, 1.00 s",
            string.Join("; ", view.References.Select(reference => reference.Summary)));

        // Without an index there is nothing to list.
        Assert.Empty(DaggerfallQuestView.Build(quest).ReferenceLines());
    }

    [Fact]
    public void Build_MediaAreTheSoundsMoviesFacesAndLetters()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 9, 5, Hash("letter"), 0, 1040)],
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("qgiver"))],
            [DaggerfallQbnSection.Foe] = [Foe(0, 0x8C, 1, Hash("priest"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19)),
                ActionRecord(84, 4, -1, Reference(9, 0), Immediate(386), Immediate(5), Immediate(25)),
                ActionRecord(50, 2, -1, Reference(9, 0), Immediate(7)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 0)),
                ActionRecord(63, 2, -1, Reference(9, 0), Reference(7, 0))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0016", null, Build(sections)));
        var media = view.Media;

        Assert.Equal("Sound Sound Movie Face Face Letter", string.Join(" ", media.Select(use => use.Kind)));
        Assert.Equal<int?>(19, media[0].Value);
        Assert.Null(media[0].IntervalMinutes);
        Assert.Null(media[0].Chance);

        // Op 84 every 5 minutes at 25%, slot 3's +7 (its +5 word is 0 here, the near miss op 9 reads).
        Assert.Equal<(int?, int?, int?)>((386, 5, 25), (media[1].Value, media[1].IntervalMinutes, media[1].Chance));
        Assert.Equal<int?>(7, media[2].Value);

        // Op 55 can take KIDS00I0; op 63's foe cannot.
        Assert.Equal("FACE00I0.CIF FACE01I0.CIF FACE10I0.CIF FACE11I0.CIF KIDS00I0.CIF", string.Join(" ", media[3].Sheets));
        Assert.Equal("P0", media[3].Target!.Text);
        Assert.Equal("FACE00I0.CIF FACE01I0.CIF FACE10I0.CIF FACE11I0.CIF", string.Join(" ", media[4].Sheets));
        Assert.Equal("F0", media[4].Target!.Text);

        Assert.Equal<(string, int?)>(("I0", 1040), (media[5].Subject, media[5].MessageId));

        // Without an index no reference names the sound or the movie.
        Assert.Null(media[0].Reference);
    }

    [Fact]
    public void Roles_TheDefaultTableWordsEveryStepOwner_AndAFilledTableChangesOnlyTheWording()
    {
        var quest = GroupedQuest();
        var neutral = DaggerfallQuestView.Build(quest);

        Assert.All(neutral.Steps, step => Assert.Equal(DaggerfallQuestOwnerRole.Unread, step.Role));
        Assert.Equal("owner S1", neutral.Steps[2].RoleText);
        Assert.Equal("owner -", neutral.Steps[0].RoleText);
        Assert.Empty(neutral.Tasks[1].Setters);
        Assert.All(Enumerable.Range(0, 88), opcode =>
            Assert.Equal(DaggerfallQuestOwnerRole.Unread, DaggerfallQuestRoles.Default.RoleOf(opcode)));
        Assert.Equal(DaggerfallQuestOwnerRole.Unread, DaggerfallQuestRoles.Default.RoleOf(999));

        // A synthetic table tests the presentation seam only. Verified roles need a separate, more complete model.
        var roles = new DaggerfallQuestRoles(SyntheticRoles);
        var read = DaggerfallQuestView.Build(quest, null, roles);
        Assert.Equal("while S1", read.Steps[2].RoleText);
        Assert.Equal("sets -", read.Steps[0].RoleText);
        Assert.Equal("S2 S1 S3", string.Join(" ", read.Tasks.Select(task => task.Label)));
        Assert.Equal(neutral.Steps[2].Body, read.Steps[2].Body);

        Assert.Equal("sets S7", DaggerfallQuestRoles.Text(DaggerfallQuestOwnerRole.Sets, "S7"));
        Assert.Equal(DaggerfallQuestRoles.UnreadKey, DaggerfallQuestRoles.ResourceKey(DaggerfallQuestOwnerRole.Unread));
        Assert.Equal(DaggerfallQuestRoles.ConditionKey,
            DaggerfallQuestRoles.ResourceKey(DaggerfallQuestOwnerRole.Condition));
        Assert.Equal(DaggerfallQuestRoles.SetsKey, DaggerfallQuestRoles.ResourceKey(DaggerfallQuestOwnerRole.Sets));
    }

    [Fact]
    public void Roles_ASetterNamesTheTask_AsBmtsDerivedLabel()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("qgiver"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(28, 2, -1, Reference(9, 0), Reference(3, 0)),
                ActionRecord(51, 1, 1000, Reference(9, 0))
            ]
        };
        var quest = DaggerfallQuestFile.Create("test0017", null, Build(sections));
        var roles = new DaggerfallQuestRoles(SyntheticSetter);

        var view = DaggerfallQuestView.Build(quest, null, roles);
        Assert.Equal("set by #0 clicked npc [event]", Assert.Single(view.Tasks[0].Qualifiers(view)));

        // The near miss, today's table, names no setter.
        Assert.Empty(DaggerfallQuestView.Build(quest).Tasks[0].Qualifiers(view));
    }

    [Fact]
    public void Build_RepeatedMessageIdsKeepTheirTextEntriesAndEveryOrderedUse()
    {
        var qrc = DaggerfallTextFixture.TextRsc(
            (1011, DaggerfallTextFixture.Bytes("First wording.")),
            (1012, DaggerfallTextFixture.Bytes("Other message.")),
            (1011, DaggerfallTextFixture.Bytes("Second wording.")));
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(51, 1, 1011, Reference(9, 0)),
                ActionRecord(51, 1, 1030, Reference(9, 0)),
                ActionRecord(51, 1, 1011, Reference(9, 0)),
                ActionRecord(51, 1, 1020, Reference(9, 0))
            ]
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0018", qrc, Build(sections)));

        Assert.Equal("1011 1012 1011 1020 1030", string.Join(" ", view.Messages.Select(message => message.Id)));
        var repeated = view.Messages.Where(message => message.Id == 1011).ToArray();
        Assert.Equal("First wording.", Assert.Single(repeated[0].Variants));
        Assert.Equal("Second wording.", Assert.Single(repeated[1].Variants));
        Assert.All(repeated, message =>
        {
            Assert.True(message.IsRepeated);
            Assert.Equal("#0 #2", string.Join(" ", message.Uses.Select(use => use.Subject)));
        });
        Assert.Empty(view.Messages[1].Uses);
        Assert.False(view.Messages[1].IsRepeated);
        Assert.Equal("#3", Assert.Single(view.Messages[3].Uses).Subject);
        Assert.Equal("#1", Assert.Single(view.Messages[4].Uses).Subject);
        Assert.Null(view.Messages[3].Record);
        Assert.Null(view.Messages[4].Record);
    }

    [Fact]
    public void Build_AQuestWithoutAProgram_HasMessagesAndNoSteps()
    {
        var textOnly = DaggerfallQuestFile.Create("p0b10l08",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Text without a program."))), null);

        var view = DaggerfallQuestView.Build(textOnly);

        Assert.Empty(view.Steps);
        Assert.Empty(view.Tasks);
        Assert.Null(view.Always);
        Assert.Null(view.Other);
        Assert.Empty(view.References);
        Assert.Equal(DaggerfallQuestEngineMessage.Offer, Assert.Single(view.Messages).EngineRole);
        Assert.Empty(view.Messages[0].Macros);
    }
}
