using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The dialogue model of DESIGN-F12 section 4 over scripts built from bytes (F12-SCRIPT-READ's assembler): moments
///     and alternatives, a called node's line, a step with options and no line, a step with nothing, a run-time call
///     and its candidates, who says a float, the reach, an unlisted script, and the words of a guard. Each test names
///     the near miss it fails on.
/// </summary>
public sealed class FalloutConversationReaderTests
{
    private const string Messages =
        "{101}{}{Who are you?}{102}{}{Hello.}{103}{}{Goodbye.}{104}{}{Again.}{105}{}{Floating.}{106}{}{Sixth.}";

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] Sequence = ["1", "2"];

    private static readonly string[] Alternatives = ["1a", "1b"];

    private static readonly string[] ThenTwoElseOne = ["1a", "2", "1b"];

    private static readonly string[] AlternativesThenOne = ["1a", "1b", "2"];

    private static readonly string[] StoresBySide =
    [
        "message = script variable 2: #102 \"Hello.\" on this path",
        "message = script variable 2: #103 \"Goodbye.\" on this path",
        "message = script variable 2: #102 \"Hello.\" when local 1 is 1 or #103 \"Goodbye.\" when local 1 is not 1"
        + " on this path"
    ];

    private static readonly string[] HelloGoodbye = ["\"Hello.\"", "\"Goodbye.\""];

    private static readonly string[] CalledNode =
        ["  Node start", "    1   \"Hello.\"", "    2   \"Goodbye.\"   [Node005]"];

    private static readonly string[] NoNewLineTargets = ["Node999", "start"];

    private static readonly string[] StartWithOptions =
    [
        "  Node start", "    1   \"Hello.\"",
        "          Option \"Who are you?\" -> Beth35   Intelligence 4+",
        "          Option \"Goodbye.\" -> Node999   Intelligence 3 or less"
    ];

    private static readonly FalloutStepRowKind?[] Outcomes =
    [
        FalloutStepRowKind.NoNewLine, FalloutStepRowKind.NoReply, FalloutStepRowKind.NoReply,
        FalloutStepRowKind.Line
    ];

    private static readonly int[] TwoCandidates = [2, 3];

    private static readonly string[] CandidateNames = ["Node001", "Node002"];

    private static readonly FalloutFloatSpeaker[] ThreeSpeakers =
        [FalloutFloatSpeaker.Speaker, FalloutFloatSpeaker.Player, FalloutFloatSpeaker.OtherObject];

    private static readonly string[] OrphanOnly = ["Orphan"];

    private static readonly string[] GenderAndIntelligence = ["Gender is male", "Intelligence < 4"];

    [Fact]
    public void TwoOwnLinesOnOnePathAreTwoMoments()
    {
        // AMBER.Amber6's shape: two lines on one path follow each other. Near miss: a reader calling every two
        // lines of a step alternatives labels them 1a and 1b.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Word(0x80BF).Word(0x8137).Reply(103).Return()));

        var step = Assert.Single(conversation.Steps);
        Assert.Equal(Sequence, step.Rows.Select(row => row.Label));
        Assert.Equal(HelloGoodbye, step.Rows.Select(row => row.Message!.Words));
        Assert.Equal(2, FalloutConversationReader.CountMoments([.. step.Lines]));
    }

    [Fact]
    public void OppositeSidesOfOneIfAreAlternativesButAnIfWithoutElseIsNot()
    {
        // Alternatives only where ONE if holds two lines on opposite sides. Near miss: an if with no else, whose
        // line a reader takes for an alternative of the line after it (1a, 1b instead of 1, 2).
        var withElse = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Int(1).Word(0x80C1).Int(1).Word(0x8033).Word(0x802F)
                .Reply(102)
                .Target("end").Word(0x8004)
                .Label("else").Reply(103)
                .Label("end").Return()));
        var withoutElse = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("after").Int(1).Word(0x80C1).Int(1).Word(0x8033).Word(0x802F)
                .Reply(102)
                .Label("after").Reply(103)
                .Return()));

        Assert.Equal(Alternatives, Assert.Single(withElse.Steps).Rows.Select(row => row.Label));
        Assert.Equal(Sequence, Assert.Single(withoutElse.Steps).Rows.Select(row => row.Label));
        var rows = Assert.Single(withElse.Steps).Rows;
        Assert.Equal("local 1 is 1", Assert.Single(rows[0].Guards).Condition.Text);
        Assert.Equal("local 1 is not 1", Assert.Single(rows[1].Guards).Condition.Text);
    }

    [Fact]
    public void AnElsePathsLineIsNotNumberedAfterTheThenPathsLines()
    {
        // BOSLORI.boslori18's shape: if (...) { message 102; message 103 } else { call Node001 (message 104) }. A row's
        // moment is 1 + the highest moment of the earlier rows that are not its alternatives. Near miss: the design's
        // "join the current moment, else start the next" numbers the else path's only line 2b, as if it followed
        // 102, which that path never says (1, 2a, 2b).
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Int(1).Word(0x80C1).Int(1).Word(0x8033).Word(0x802F)
                .Reply(102).Reply(103)
                .Target("end").Word(0x8004)
                .Label("else").Call(2, 0)
                .Label("end").Return())
            .Procedure("Node001", body => body.Begin().Reply(104).Return()));

        var start = conversation.Steps.Single(step => step.Name == "start");
        Assert.Equal(ThenTwoElseOne, start.Rows.Select(row => row.Label));
        Assert.Equal(2, FalloutConversationReader.CountMoments([.. start.Lines]));
    }

    [Fact]
    public void OnThisPathNamesOnlyTheStoresThePathCanMake()
    {
        // S1: a store on each side of one if; a row on one side names only its side's store, a row after the if
        // names both, each with the condition it stands under. Near miss: both stores named "on this path" for a row
        // that only one of them can precede.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Int(1).Word(0x80C1).Int(1).Word(0x8033).Word(0x802F)
                .Int(102).Int(2).Word(0x8013).Int(1).Int(2).Word(0x8012).Word(0x811E)
                .Target("end").Word(0x8004)
                .Label("else").Int(103).Int(2).Word(0x8013).Int(1).Int(2).Word(0x8012).Word(0x811E)
                .Label("end").Int(1).Int(2).Word(0x8012).Word(0x811E)
                .Return()));

        var rows = Assert.Single(conversation.Steps).Rows;
        Assert.Equal(StoresBySide, rows.Select(row => row.Message!.Words));
        Assert.Equal(AlternativesThenOne, rows.Select(row => row.Label));
    }

    [Fact]
    public void ACalledNodesLineFollowsTheCallersLine()
    {
        // ALLNONE.Merchant01's shape: the caller's line, then the called node's. Near miss: a step that keeps only
        // its own lines and drops the callee's.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Call(2, 0).Return())
            .Procedure("Node005", body => body.Begin().Reply(103).Return()));

        var start = conversation.Steps.Single(step => step.Name == "start");
        Assert.Equal(Sequence, start.Rows.Select(row => row.Label));
        Assert.Equal("Node005", start.Rows[1].ProcedureName);
        Assert.Equal(CalledNode, FalloutDialogueText.WriteStep(start, false, Strings));
    }

    [Fact]
    public void OptionsWithNoLineBeforeThemAreOneNoNewLineRowAndNothingIsNoReply()
    {
        // HBETH.Beth35's shape and Node999's: a target with options and no line is ONE "No new line" row carrying
        // them; a target with nothing is "No reply follows.". Near miss: options dropped for want of a line.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Option(4, 101, 2).Option(-3, 103, 3).Return())
            .Procedure("Beth35", body => body.Begin().Option(4, 104, 3).Option(0, 106, 1).Return())
            .Procedure("Node999", body => body.Begin().Return()));

        var beth35 = Assert.Single(conversation.Steps, step => step.Name == "Beth35");
        var row = Assert.Single(beth35.Rows);
        Assert.Equal(FalloutStepRowKind.NoNewLine, row.Kind);
        Assert.Equal(NoNewLineTargets, row.Options.Select(option => option.TargetName));
        var node999 = Assert.Single(conversation.ChoiceSteps);
        Assert.Equal(FalloutStepRowKind.NoReply, Assert.Single(node999.Rows).Kind);
        Assert.Equal(StartWithOptions,
            FalloutDialogueText.WriteStep(conversation.Steps.Single(step => step.Name == "start"), false, Strings));
        Assert.Equal(Outcomes, conversation.OptionOutcomes);
    }

    [Fact]
    public void ARunTimeCallOffersTheProceduresStoredByName()
    {
        // NCJIMMYJ.Node984's shape: lookup_string_proc(script variable 34) with two names stored into variable 34.
        // Near miss: a run-time call read as no call at all, its two candidates unreached.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Option(4, 101, 4).Return())
            .Procedure("Node001", body => body.Begin().String("Node001").Int(34).Word(0x8013).Reply(103).Return())
            .Procedure("Node002", body => body.Begin().String("node002").Int(34).Word(0x8013).Reply(104).Return())
            .Procedure("Node984", body => body.Begin().RunTimeCall(34).Return()));

        var node984 = Assert.Single(conversation.ChoiceSteps);
        var row = Assert.Single(node984.Rows);
        Assert.Equal(FalloutStepRowKind.RunTimeCall, row.Kind);
        Assert.Equal(TwoCandidates, row.Candidates);
        Assert.Equal(CandidateNames, row.CandidateNames);
        Assert.True(conversation.Reach.ReachesRunTimeCall);
        Assert.Contains(2, conversation.Reach.Reached);
        Assert.Contains(3, conversation.Reach.Reached);
        Assert.Equal(
            "    1   Goes to a procedure chosen at run time: lookup_string_proc(script variable 34)",
            FalloutDialogueText.WriteStep(node984, false, Strings)[1]);
    }

    [Fact]
    public void AFloatIsSaidByTheObjectItsFirstArgumentNames()
    {
        // M7: self_obj is the speaker, dude_obj the player, anything else another object. Near miss: every float
        // labeled the script's speech. A float in a procedure no step walks is outside the steps.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102)
                .FloatMessage(b => b.Word(0x80BC))
                .FloatMessage(b => b.Word(0x80BF))
                .FloatMessage(b => b.Int(3).Word(0x80C1))
                .Return())
            .Procedure("timed_event_p_proc",
                body => body.Begin().FloatMessage(b => b.Int(3).Word(0x80C1)).Return()));

        var floats = conversation.Steps.Single().Rows.Where(row => row.Kind == FalloutStepRowKind.Float).ToList();
        Assert.Equal(ThreeSpeakers, floats.Select(row => row.Speaker!.Value));
        Assert.Equal("local 3", floats[2].SpeakerObject);
        Assert.Equal("floats over another object (local 3): \"Floating.\"",
            FalloutDialogueText.WriteStep(conversation.Steps.Single(), false, Strings)[4].Trim()[4..]);
        Assert.Equal(1, conversation.FloatsOutsideSteps);
        Assert.Equal(4, conversation.Floats.Count);
    }

    [Fact]
    public void OnlyAReachedReplyOrOptionMakesAConversation()
    {
        // M4: a procedure nothing reaches is no step; its line is counted, not drawn. Near miss: every procedure
        // with a line taken for a step ("started by another script").
        var reached = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Return())
            .Procedure("Orphan", body => body.Begin().Reply(103).Return()));
        var unreached = Converse(new FalloutScriptAssembler()
            .Procedure("Helper", body => body.Begin().Reply(103).Return()));

        Assert.True(reached.HasConversation);
        Assert.Equal(OrphanOnly, reached.NotReached);
        Assert.DoesNotContain(reached.Steps, step => step.Name == "Orphan");
        Assert.True(unreached.HasReplyOrOption);
        Assert.False(unreached.HasConversation);
        Assert.Empty(unreached.Steps);
    }

    [Fact]
    public void AnUnlistedScriptGetsNoTextThoughItsPairResolves()
    {
        // M5: list 1 resolves to a file holding message 102, but SCRIPTS.LST does not name the script, so its list
        // numbers name another character's file. Control: the same bytes, listed, get the text.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Return())
            .Build();
        var unlisted = Converse(bytes, "OTHER");
        var listed = Converse(bytes);

        var row = Assert.Single(Assert.Single(unlisted.Steps).Rows);
        Assert.Equal(FalloutMessageRefKind.Unlisted, row.Message!.Kind);
        Assert.Equal("list 1, message 102", row.Message.Words);
        Assert.All(row.Message.Texts, text => Assert.Null(text));
        Assert.False(unlisted.Listed);
        Assert.Equal("\"Hello.\"", Assert.Single(Assert.Single(listed.Steps).Rows).Message!.Words);
    }

    [Fact]
    public void GiqOptionReadWithFourValuesMustFail()
    {
        // Near miss (VERIFY.md V8a): giq_option taking 4 values reads list as iq, the message as the list and the
        // reaction as the target. The pinned text and target hold with 5 values and fail with 4.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Option(4, 101, 2).Return())
            .Procedure("Node001", body => body.Begin().Reply(103).Return())
            .Build();
        var table = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);
        var rows = table.Opcodes.Select(o => o.Value == 0x8121 ? o with { Pops = 4 } : o).ToList();
        var nearMiss = new FalloutScriptOpcodeTable(BethesdaGame.Fallout2, "near miss: giq_option pops 4", rows,
            table.HandlerNames, table.HandlerSource);
        Assert.True(FalloutScriptFile.TryParse(bytes, "TEST.INT", nearMiss, out var wrongFile, out _));

        var right = OptionOf(Converse(bytes));
        var wrong = OptionOf(FalloutConversationReader.Read(wrongFile, "TEST", Context("TEST")));

        Assert.Equal(("\"Who are you?\"", "Node001", (int?)4),
            (right.Message.Words, right.TargetName, right.Intelligence));
        Assert.NotEqual(right.Message.Words, wrong.Message.Words);
        Assert.NotEqual(right.TargetName, wrong.TargetName);
    }

    [Fact]
    public void TargetAndReactionSwappedMustFail()
    {
        // The argument order is invisible to a stack check (VERIFY.md V7): the target is the 4th of giq_option's
        // five values, the reaction the 5th. Near miss: the swapped reading takes 50 for the target, which names
        // no procedure, and 2 for the reaction.
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Option(4, 101, 2).Return())
            .Procedure("Node001", body => body.Begin().Reply(103).Return()));
        var option = OptionOf(conversation);

        Assert.Equal(2, option.Target);
        Assert.Equal("Node001", option.TargetName);
        Assert.Equal("50", option.Reaction);
        Assert.True(conversation.ProcedureCount <= 50); // the swapped reading's target names no procedure
    }

    [Fact]
    public void AGuardReadsInTheGamesOwnNames()
    {
        // S4: get_critter_stat(dude_obj, 34) == 0 is "Gender is male" with STAT.MSG 134 and EDITOR.MSG 645;
        // get_critter_stat(dude_obj, 4) < 4 is "Intelligence < 4". Near miss: "stat 34 is 0" (no names read).
        var conversation = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Word(0x80BF).Int(34).Word(0x80CA).Int(0).Word(0x8033).Word(0x802F)
                .Target("inner").Word(0x80BF).Int(4).Word(0x80CA).Int(4).Word(0x8037).Word(0x802F)
                .Reply(102)
                .Label("inner")
                .Target("end").Word(0x8004)
                .Label("else").Reply(103)
                .Label("end").Return()), names: Names());
        var bare = Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Word(0x80BF).Int(34).Word(0x80CA).Int(0).Word(0x8033).Word(0x802F)
                .Reply(102)
                .Label("else").Return()));

        var rows = Assert.Single(conversation.Steps).Rows;
        Assert.Equal(GenderAndIntelligence, rows[0].Guards.Select(guard => guard.Condition.Text));
        Assert.Equal("   when Intelligence < 4 +1", FalloutDialogueText.When(rows[0].Guards, Strings));
        Assert.Equal("   when Gender is not male", FalloutDialogueText.When(rows[1].Guards, Strings));
        Assert.Equal("stat 34 is 0",
            Assert.Single(Assert.Single(Assert.Single(bare.Steps).Rows).Guards).Condition.Text);
    }

    [Fact]
    public void TheStatisticsCountTheModelsWords()
    {
        // R1 to R5 over two scripts: one with a reached conversation, one with floats only.
        var statistics = new FalloutDialogueStatistics();
        statistics.Add(Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Reply(103).Option(4, 101, 2).Return())
            .Procedure("Node999", body => body.Begin().Return())));
        statistics.Add(Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().FloatMessage(b => b.Word(0x80BC)).Return())));

        Assert.Equal((2, 1, 1, 1), (statistics.Scripts, statistics.WithReplyOrOption, statistics.WithConversation,
            statistics.FloatsWithoutConversation));
        Assert.Equal((1, 0, 0, 1), (statistics.StepsWithLine, statistics.OneLine, statistics.Alternatives,
            statistics.Sequences));
        Assert.Equal((1, 1), (statistics.ReachedOptions, statistics.ToNothing));
    }

    internal static FalloutConversation Converse(
        FalloutScriptAssembler assembler, string listedStem = "TEST", FalloutScriptNames? names = null)
    {
        ArgumentNullException.ThrowIfNull(assembler);
        return Converse(assembler.Build(), listedStem, names);
    }

    private static FalloutConversation Converse(byte[] bytes, string listedStem = "TEST",
        FalloutScriptNames? names = null)
    {
        var file = FalloutScriptFile.Parse(bytes, "TEST.INT", BethesdaGame.Fallout2);
        return FalloutConversationReader.Read(file, "TEST", Context(listedStem, names));
    }

    private static FalloutConversationContext Context(string listedStem, FalloutScriptNames? names = null)
    {
        var messages = FalloutMessageFile.Parse(Encoding.Latin1.GetBytes(Messages), "TEST.MSG");
        return new FalloutConversationContext
        {
            List = FalloutScriptList.Parse(
                Encoding.Latin1.GetBytes(listedStem + ".int ; a tester # local_vars=0\r\n")),
            Messages = list => list == 1 ? messages : null,
            Names = names ?? FalloutScriptNames.None,
            Strings = Strings
        };
    }

    private static FalloutScriptNames Names()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutScriptNames.StatPath] = Encoding.Latin1.GetBytes("{104}{}{Intelligence}\r\n{134}{}{Gender}"),
            [FalloutScriptNames.EditorPath] = Encoding.Latin1.GetBytes("{645}{}{Male}\r\n{646}{}{Female}")
        };
        return FalloutScriptNames.Read(path => files.GetValueOrDefault(path));
    }

    private static FalloutStepOption OptionOf(FalloutConversation conversation)
    {
        return Assert.Single(conversation.Steps.Single(step => step.Name == "start").Rows[0].Options);
    }
}
