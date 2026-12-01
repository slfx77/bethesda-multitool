using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A conversation as GAME.EXE starts and steps it (BattlespireTalkConversation, BattlespireTalkStep,
///     BattlespireTalkFiles, BattlespireTalkInstall), over the reader tests' table (BattlespireTalkReaderTests.Table)
///     and a talkcheck file written as TXT.BSA's are. Every expected value was worked by hand from the read's rules and
///     agrees with the package's Python model (measure/m8_fixture.py).
/// </summary>
public sealed class BattlespireTalkConversationTests
{
    /// <summary>
    ///     The talkcheck file: two talkcheck lines (a bare name; "&amp;Mad AND NOT &amp;Calm"), the talktable rows First
    ///     SK1A11, Second SK1A41 (a status line), Third SK1A99 (no such line), Fourth + GotoRandom, and two range rows.
    /// </summary>
    private const string Check =
        "\tRandom Talk Tables\t\t\r\n\t\t\t\r\n\ttalkcheck\t\t\r\n" +
        "Scamp\tSKNoTalk\tSK1A31\tlocal\r\n\t&Mad AND NOT &Calm\tSK1A21\t\r\n\t\t\t\r\n" +
        "\ttalktable\t\t\r\n\tFirst\tSK1A11\tglobal\r\n\tSecond\tSK1A41\t\r\n\tThird\tSK1A99\t\r\n" +
        "\tFourth +\tGotoRandom\t\r\n\t\t\t\r\n\tRandom\tMale PC\t\r\n\t\tTalkGroup\tNotes\r\n" +
        "\t01-40\tSK1A12\t\r\n\t41-00\tSK1A21\t\r\n";

    private static readonly string[] Declared = ["SKNoTalk", "Mad", "NOT", "Calm"];

    private static readonly string[] StartCodes = ["SK1A31", "SK1A21", "SK1A11", "SK1A41", "SK1A99", "SK1A12", "SK1A21"];

    private static readonly BattlespireTalkStartOutcome[] Outcomes =
    [
        BattlespireTalkStartOutcome.Conversation, BattlespireTalkStartOutcome.Conversation,
        BattlespireTalkStartOutcome.Conversation, BattlespireTalkStartOutcome.StatusLine,
        BattlespireTalkStartOutcome.Missing, BattlespireTalkStartOutcome.Conversation,
        BattlespireTalkStartOutcome.Conversation
    ];

    private static readonly string[] StepCodes = ["SK1A31", "SK1A21", "SK1A11", "SK1A12"];

    private static readonly string[] Names =
        ["ZN1F.TXT", "SK1T.TXT", "ZN1M.TXT", "ZN1B.TXT", "ZN1T.TXT", "DM1M.TXT", "DM1F.TXT", "DM1T.TXT", "MG2_SPC.TXT"];

    /// <summary>
    ///     The declare walk takes the word after an and/or/not word whatever it is, so "&amp;Mad AND NOT &amp;Calm"
    ///     declares NOT as a name (sub_58b17); the title is the text after the table's second NUL, read as the game reads
    ///     a cell: to the next NUL (a tab), a line break included. The fixture's title line has no tab before its CR LF,
    ///     so the title runs to the next line's first tab and keeps the CR LF; every retail title line puts a tab after
    ///     the title (76 of 76; BattlespireTalkRetailTests pins SK1M's "Scamp Oathkin"). Near misses: NOT skipped as an
    ///     operator, the title from the header, a title cut at the line end.
    /// </summary>
    [Fact]
    public void TheDeclareWalk_TakesTheWordAfterAnOperator()
    {
        var conversation = Read();

        Assert.Equal(Declared, conversation.Declared);
        Assert.Equal("Scamp Oathkin\r\n", conversation.Title);
        Assert.False(conversation.TalkcheckMissing);
    }

    /// <summary>
    ///     The starts in the game's order: the talkcheck lines (the bare name's line can never be chosen), the talktable
    ///     rows by the kind's counter, then for Fourth + the range rows found from the GotoRandom cell (40 and 60 chances
    ///     out of 100). Second's line opens with "[[": a status message with the brackets cut, no conversation; Third's
    ///     code is on no line. Near misses: the "Random Talk Tables" title line taken for the "random" line (a find
    ///     from the file's start), the range rows shadowing (01-40 and 41-00 overlapping), Third's start walked as a step.
    /// </summary>
    [Fact]
    public void TheStarts_AreTheGamesInOrderWithTheirOutcomes()
    {
        var conversation = Read();

        Assert.Equal(StartCodes, conversation.Starts.Select(static start => start.Code));
        Assert.Equal(Outcomes, conversation.Starts.Select(static start => start.Outcome));
        Assert.Equal(BattlespireTalkVerdict.Never, conversation.Starts[0].Condition!.Verdict());
        Assert.Equal(BattlespireTalkVerdict.DependsOnFlags, conversation.Starts[1].Condition!.Verdict());
        Assert.Equal("It hisses.", conversation.Starts[3].Status);
        Assert.Equal((BattlespireTalkStartKind.Random, 3, 40), (conversation.Starts[5].Kind, conversation.Starts[5].Order,
            conversation.Starts[5].Range!.Chances));
        Assert.Equal(("41-00", 60), (conversation.Starts[6].Label, conversation.Starts[6].Range!.Chances));
    }

    /// <summary>
    ///     The steps a breadth-first walk from the starts meets: SK1A31 hangs (the line above it is empty), SK1A21 offers
    ///     only SK1A2A (its PC REPLY's line break ends the walk before SK1A2B), SK1A11 and SK1A12 share SK1A1A to SK1A1C
    ///     (characters 3 and 4). Voices: each code's WAV. Near misses: SK1A2B offered (the spreadsheet's rows), a group
    ///     by the whole code (SK1A12 with none), a walk without the hang (one reply for SK1A31).
    /// </summary>
    [Fact]
    public void TheSteps_AreDrawnAsTheGameWalksThem()
    {
        var conversation = Read();

        Assert.Equal(StepCodes, conversation.Steps.Select(static step => step.Code));
        Assert.Equal(BattlespireTalkStepEnd.Hang, conversation.Steps[0].End);
        Assert.Empty(conversation.Steps[0].Replies);
        Assert.Equal("SK1A2A", Assert.Single(conversation.Steps[1].Replies).Replycode);
        Assert.Equal(BattlespireTalkReaderTests.SharedReplies,
            conversation.Steps[2].Replies.Select(static reply => reply.Replycode));
        Assert.Equal(BattlespireTalkReaderTests.SharedReplies,
            conversation.Steps[3].Replies.Select(static reply => reply.Replycode));
        Assert.Equal("SK1A11.WAV", conversation.Steps[2].Voice);
        Assert.Equal(3, conversation.Steps[2].Line);
    }

    /// <summary>
    ///     A narration line ("[[") and the codes jm1a11 and jm1a21 (any case) are drawn without a voice. Near miss: JM1A12
    ///     silenced by a 5-letter compare.
    /// </summary>
    [Fact]
    public void NarrationAndTwoCodes_HaveNoVoice()
    {
        var table = new BattlespireTalkText("JM1T.TXT", BattlespireTalkText.Bytes(
            "\t\tJemen\r\n\tSaycode\tNPC SAY\r\n\tJM1A11\tHello.\t\r\n\tJM1A12\tHi.\t\r\n\tJM1A13\t[[Silence.]]\t\r\n"));
        var codes = new BattlespireTalkText("C", BattlespireTalkText.Bytes("jm1a11 JM1A12 JM1A13 "));

        Assert.Null(BattlespireTalkStep.Read(table, codes, 0).Voice);
        Assert.Equal("JM1A12.WAV", BattlespireTalkStep.Read(table, codes, 7).Voice);
        var narration = BattlespireTalkStep.Read(table, codes, 14);
        Assert.True(narration.Narration);
        Assert.Null(narration.Voice);
    }

    /// <summary>
    ///     The file choice: the directory in order, the 4th character deciding, the last match winning, so ZN1B (after
    ///     ZN1F and ZN1M) serves both sexes and DM1 has one file per sex; the prefix is matched in any case; a prefix with
    ///     no file gets none; the empty prefix of the static table's rows 9 on matches every .TXT. Near misses: the first
    ///     match (ZN1F for a female player, ZN1M for a male one), an empty prefix matching nothing.
    /// </summary>
    [Fact]
    public void TheFileChoice_TakesTheLastMatchByTheFourthCharacter()
    {
        Assert.Equal(new BattlespireTalkFiles("ZN1B.TXT", "ZN1T.TXT"), BattlespireTalkFiles.Choose(Names, "ZN1", 'M'));
        Assert.Equal(new BattlespireTalkFiles("ZN1B.TXT", "ZN1T.TXT"), BattlespireTalkFiles.Choose(Names, "zn1", 'F'));
        Assert.Equal("DM1F.TXT", BattlespireTalkFiles.Choose(Names, "DM1", 'F').Check);
        Assert.Equal("DM1M.TXT", BattlespireTalkFiles.Choose(Names, "DM1", 'M').Check);
        Assert.Equal(new BattlespireTalkFiles(null, null), BattlespireTalkFiles.Choose(Names, "031", 'M'));
        Assert.Equal(new BattlespireTalkFiles("DM1M.TXT", "DM1T.TXT"), BattlespireTalkFiles.Choose(Names, "", 'M'));
    }

    /// <summary>
    ///     An install: a level's FLAD naming sk1 (STRU 0x6C) and OBJD setting cogpage (STRU 0x77); the prefixes asked for
    ///     are the static table's 28, SK1 among them; one conversation per sex here (SK1M, SK1F); the census: Mad written
    ///     by SK1A1B's SET1, Calm tested with no writer, cogpage written by the object, SKNoTalk declared by both files.
    ///     Near misses: one conversation (the files keyed by prefix only), Rude counted (SET1's second name), the bare
    ///     PCFemale counted as tested.
    /// </summary>
    [Fact]
    public void AnInstall_ListsItsTalkersConversationsAndFlagWriters()
    {
        var level = new Bs6TestLevelBuilder();
        level.AddMesh("block");
        level.AddObjectWithStruct(450, 0, (0, 0, 0), (0, 0, 0), BattlespireTalkInstall.FlagKind, "&cogpage\0"u8.ToArray())
            .AddFlatWithStruct(579, "scamp", (1, 2, 3), BattlespireTalkInstall.TalkerKind, "sk1\0"u8.ToArray());
        var bytes = BattlespireTalkText.Bytes(Check);
        var install = BattlespireTalkInstall.Build(
            [("SK1M.TXT", bytes), ("SK1F.TXT", bytes), ("SK1T.TXT", BattlespireTalkText.Bytes(BattlespireTalkReaderTests.Table))],
            [Bs6File.Parse(level.Build(), "L1.BS6")], TestContext.Current.CancellationToken);

        var talker = Assert.Single(install.Talkers);
        Assert.Equal(new BattlespireTalker("L1.BS6", "FLAD", 579, "sk1", "scamp"), talker);
        var flag = Assert.Single(install.ObjectFlags);
        Assert.Equal(("OBJD", 450, "cogpage"), (flag.Owner, flag.Id, flag.Flag));
        Assert.Equal(28, install.Prefixes.Count);
        Assert.Equal(2, install.Conversations.Count);
        Assert.Equal("SK1F.TXT", install.ConversationOf("sk1", 'F')!.CheckName);
        Assert.Null(install.ConversationOf("VM1", 'M'));

        var mad = install.Flags[BattlespireTalkText.Hash("Mad")];
        Assert.Contains(new BattlespireTalkFlagSource(BattlespireTalkFlagSourceKind.Reply, "SK1T.TXT", "SK1A1B"),
            mad.Sources);
        var calm = install.Flags[BattlespireTalkText.Hash("Calm")];
        Assert.True(calm.Tested > 0);
        Assert.Empty(calm.Sources);
        Assert.Equal(BattlespireTalkFlagSourceKind.LevelObject,
            Assert.Single(install.Flags[BattlespireTalkText.Hash("cogpage")].Sources).Kind);
        Assert.Equal(2, install.Flags[BattlespireTalkText.Hash("SKNoTalk")].DeclaredBy.Count);
        Assert.False(install.Flags.ContainsKey(BattlespireTalkText.Hash("Rude")));
        Assert.False(install.Flags.ContainsKey(BattlespireTalkText.Hash("PCFemale")));
    }

    private static BattlespireTalkConversation Read()
    {
        return BattlespireTalkConversation.Read(
            new BattlespireTalkText("SK1M.TXT", BattlespireTalkText.Bytes(Check)), BattlespireTalkReaderTests.Load());
    }
}
