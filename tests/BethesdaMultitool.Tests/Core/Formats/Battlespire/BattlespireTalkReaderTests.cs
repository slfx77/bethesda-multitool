using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     GAME.EXE's talk text helpers, CHECK grammar and action parser as BS-TALK-VIEW models them
///     (BattlespireTalkText, BattlespireTalkCheck, BattlespireTalkAction; docs/formats/battlespire-game-exe-talk-20261201.md),
///     over one synthetic talk table written as TXT.BSA's spreadsheet exports write them. Every expected value was worked
///     by hand from the read's rules (and agrees with the package's own Python model, measure/talk.py); each test names
///     the near miss it rules out.
/// </summary>
public sealed class BattlespireTalkReaderTests
{
    /// <summary>
    ///     The fixture table, by line: 1 title, 2 header, 3 to 5 SK1A11 and SK1A12 with the replies SK1A1A to SK1A1C, 6 and
    ///     7 SK1A21 whose PC REPLY holds a line break, 8 the reply SK1A2B, 9 empty, 10 SK1A31, 11 SK1A41 (narration).
    /// </summary>
    internal const string Table =
        "\t\tScamp Oathkin\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSK1A11\tDrop it!\tSK1A1A\tTRUE\t\t\tFine.\tEND\tDROPREADYWEAPON\t\t\t\r\n" +
        "\tSK1A12\tDrop it now!\tSK1A1B\t&Mad\t\t\tNo.\tSK1A21\tCommand SK_4\t&Mad AND &Rude\t&Extra\t\r\n" +
        "\t\t\tSK1A1C\tPCFemale\t\t\tMaybe.\t01-50: SK1A21 51-00: SK1A31\tTeleport_0 AND Summon VM_2\t\t\t\r\n" +
        "\tSK1A21\tWhat?\tSK1A2A\tTRUE\t\t\tVerse one\r\n" +
        "verse two\tEND\tKill AND WraithMeltSFX\t\t\t\r\n" +
        "\t\t\tSK1A2B\tTRUE\t\t\tLost.\tEND\t\t\t\r\n" +
        "\r\n" +
        "\tSK1A31\tHang here.\tSK1A3A\tTRUE\t\t\tOops.\tEND\t\t\t\r\n" +
        "\tSK1A41\t[[It hisses.]]\t\t\t\t\t\t\t\t\t\t\r\n";

    private static readonly string[] SharedGroup = ["SK1A1A", "SK1A1B", "SK1A1C"];

    private static readonly string[] Ignored = ["Rude"];

    private static readonly string[] Unread = ["&Extra"];

    private static readonly string[] Bare = ["PCFemale"];

    private static readonly (int Low, int High, int Chances)[] Halves = [(1, 50, 50), (51, 100, 50)];

    /// <summary>
    ///     A column is counted by NULs from the line's start and runs on across a line break inside a cell; the line steps
    ///     stop at the CR. Line 6's PC REPLY is "Verse one", a line break, "verse two"; its GoTo, read from line 6, is
    ///     line 7's END. Near misses: a reader that ends a cell at the line end (PC REPLY "Verse one", GoTo "verse
    ///     two"), a next line that lands after the whole row (line 8).
    /// </summary>
    [Fact]
    public void AColumn_RunsOnAcrossALineBreak_TheLineStepsStopAtIt()
    {
        var text = Load();
        var line6 = text.LineStarts[5];

        Assert.Equal("Verse one\r\nverse two", text.Cell(text.Column(line6, 7, 0)!.Value));
        Assert.Equal("END", text.Cell(text.Column(line6, 8, 0)!.Value));
        Assert.Equal(7, text.LineOf(text.NextLine(line6, 0, 0)!.Value));
        Assert.Equal(6, text.LineOf(text.Column(line6, 7, 0)!.Value));
    }

    /// <summary>
    ///     After an empty line, the previous-line step lands on that line's CR and the column read turns it into the line
    ///     it started from: line 10's previous line is line 10 (the reply walk's endless loop, VERIFY 2.1). Line 4's is
    ///     line 3. Near miss: a step that skips the empty line (line 8).
    /// </summary>
    [Fact]
    public void ThePreviousLine_AfterAnEmptyLine_IsTheSameLine()
    {
        var text = Load();
        var line10 = text.Column(text.LineStarts[9], 3, 0)!.Value;
        var line4 = text.Column(text.LineStarts[3], 3, 0)!.Value;

        Assert.Equal((10, "SK1A3A"), (text.LineOf(line10), text.Cell(line10)));
        Assert.Equal(line10, text.PreviousLine(line10, 3, 0));
        var above = text.PreviousLine(line4, 3, 0)!.Value;
        Assert.Equal((3, "SK1A1A"), (text.LineOf(above), text.Cell(above)));
    }

    /// <summary>
    ///     The find compares the word's length only, A to Z folded, from the first line: "sk1a1" finds line 3 (a prefix,
    ///     another case), an empty word finds the title line's column 1, and a word no line holds walks past the file
    ///     (null: no end test). Near misses: a whole-cell compare (no match for "sk1a1"), a case-sensitive one.
    /// </summary>
    [Fact]
    public void TheFind_IsAPrefixCompareWithNoEndTest()
    {
        var text = Load();

        Assert.Equal(3, text.LineOf(text.Find(0, 1, "sk1a1"u8)!.Value));
        Assert.Equal(1, text.Find(0, 1, ReadOnlySpan<byte>.Empty));
        Assert.Null(text.Find(0, 1, "SK1A99"u8));
    }

    /// <summary>
    ///     The flag hash (sub_1bae9) by the values VERIFY quotes for DT3's names (verify/out/v23): the spelling DT3T sets
    ///     and the one DT3M and DT3F test differ by one letter and by hash. ScampMad's 0x77625159 is the review's own
    ///     hash (review/REVIEW.md m6) and this package's (measure/talk.py), any case. FlagAt skips one ampersand and stops
    ///     at a space. Near miss: a case-sensitive hash (the lower-case letters left as they are).
    /// </summary>
    [Fact]
    public void TheFlagHash_IsTheGames()
    {
        Assert.Equal(0xCA171A4Cu, BattlespireTalkText.Hash("TanchelmDone"));
        Assert.Equal(0xCA171A2Cu, BattlespireTalkText.Hash("TalchelmDone"));
        Assert.Equal(0x7CA179B6u, BattlespireTalkText.Hash("TanchelmMad"));
        Assert.Equal(0x7CA179B4u, BattlespireTalkText.Hash("TalchelmMad"));
        Assert.Equal(0x77625159u, BattlespireTalkText.Hash("SCAMPMAD"));

        var text = new BattlespireTalkText("X", "  &ScampMad AND &B\t"u8);
        Assert.Equal(("ScampMad", 0x77625159u), (text.FlagAt(0)!.Value.Name, text.FlagAt(0)!.Value.Hash));
    }

    /// <summary>
    ///     An empty cell and TRUE (any case, past leading spaces) are always true; a bare name is a skipped word, so a
    ///     cell of bare names is always false. Near miss: a bare name read as a flag.
    /// </summary>
    [Fact]
    public void EmptyTrueAndBareNames_AreDecided()
    {
        Assert.True(BattlespireTalkCheck.Parse(string.Empty).IsEmpty);
        Assert.Equal(BattlespireTalkVerdict.Always, BattlespireTalkCheck.Parse(string.Empty).Verdict());
        Assert.Equal(BattlespireTalkVerdict.Always, BattlespireTalkCheck.Parse(" true ").Verdict());
        Assert.Equal(BattlespireTalkVerdict.Always, BattlespireTalkCheck.Parse("&TrueSight").Verdict());
        var bare = BattlespireTalkCheck.Parse("PCFemale");
        Assert.Equal(BattlespireTalkVerdict.Never, bare.Verdict());
        Assert.Equal(Bare, bare.SkippedWords);
        Assert.Empty(bare.Flags);
    }

    /// <summary>
    ///     The fold is strictly left to right with no precedence: "&amp;A OR &amp;B AND &amp;C" with A set and B, C not
    ///     reads false ((A or B) and C); "NOT" binds the next operand; a bare name inside a cell drops out
    ///     ("&amp;Journal AND PCFemale" reads as &amp;Journal); "order" is OR by its two letters. Near misses: AND
    ///     before OR (true), "not" negating the whole cell.
    /// </summary>
    [Fact]
    public void TheFold_IsLeftToRightWithNoPrecedence()
    {
        var a = BattlespireTalkText.Hash("A");
        var b = BattlespireTalkText.Hash("B");
        Assert.False(BattlespireTalkCheck.Parse("&A OR &B AND &C").Evaluate(hash => hash == a));
        Assert.True(BattlespireTalkCheck.Parse("NOT &A AND &B").Evaluate(hash => hash == b));
        Assert.False(BattlespireTalkCheck.Parse("NOT &A AND &B").Evaluate(static _ => true));
        var journal = BattlespireTalkCheck.Parse("&Journal AND PCFemale");
        Assert.True(journal.Evaluate(static _ => true));
        Assert.False(journal.Evaluate(static _ => false));
        Assert.Equal(BattlespireTalkTokenKind.Or, BattlespireTalkCheck.Parse("order &A").Tokens[0].Kind);
    }

    /// <summary>
    ///     SkelServe reads 0 at every refresh, so a test of it alone with AND is never true once that is known, and
    ///     depends on flags when it is not. Near miss: SkelServe treated as a settable flag (DependsOnFlags).
    /// </summary>
    [Fact]
    public void ACheckOfSkelServe_IsNeverTrue()
    {
        var check = BattlespireTalkCheck.Parse("&ReadBook AND &SkelServe");
        var forced = new Dictionary<uint, bool> { [BattlespireTalkText.Hash("SkelServe")] = false };

        Assert.Equal(BattlespireTalkVerdict.Never, check.Verdict(forced));
        Assert.Equal(BattlespireTalkVerdict.DependsOnFlags, check.Verdict());
    }

    /// <summary>
    ///     A click on SK1A1B: SET1 sets Mad only ("&amp;Rude" is never set), SET2 is never read, COMMAND takes SK as its
    ///     first argument and 4 as its second, the GoTo is SK1A21. Near misses: both names set, the second argument
    ///     missed (the code's character passed), SET2 read.
    /// </summary>
    [Fact]
    public void AClick_SetsTheFirstFlagAndRunsTheCommandWithItsArguments()
    {
        var reply = Reply(4);

        Assert.Equal("Mad", reply.Set!.Flag);
        Assert.Equal(Ignored, reply.Set.Ignored);
        Assert.Equal(Unread, reply.Unread);
        var call = Assert.Single(reply.Action.Calls);
        Assert.Equal(BattlespireTalkVerb.Command, call.Verb);
        Assert.Equal((BattlespireTalkArgumentKind.KindCode, 0), (call.First.Kind, call.First.Value));
        Assert.Equal((BattlespireTalkArgumentKind.Number, 4), (call.Second.Kind, call.Second.Value));
        Assert.Equal(BattlespireTalkGoToKind.Step, reply.GoTo.Kind);
        Assert.Equal("SK1A21", reply.GoTo.Cell);
    }

    /// <summary>
    ///     "Teleport_0 AND Summon VM_2": a verb's one-word first argument (here "_0") leaves the pointer on the argument,
    ///     so the second-argument scan reads "AND" as the second number and skips it, the chain meets "Summon", no "and",
    ///     and SUMMON never runs (ZN1T's seven such replies). The random GoTo holds two entries, 50 chances each. Near
    ///     misses: two calls (a word-by-word split on AND), the second entry missed (a GoTo list read as one code).
    /// </summary>
    [Fact]
    public void AOneWordArgumentBeforeAnd_SwallowsTheNextVerb()
    {
        var reply = Reply(5);

        var call = Assert.Single(reply.Action.Calls);
        Assert.Equal(BattlespireTalkVerb.Teleport, call.Verb);
        Assert.Equal((BattlespireTalkArgumentKind.Number, 0), (call.First.Kind, call.First.Value));
        Assert.Equal(BattlespireTalkVerdict.Never, reply.Checks[0].Verdict());
        Assert.Equal(BattlespireTalkGoToKind.Random, reply.GoTo.Kind);
        Assert.Equal(Halves, reply.GoTo.Entries.Select(static entry => (entry.Low, entry.High, entry.Chances)));
        Assert.Empty(reply.GoTo.Uncovered);
    }

    /// <summary>
    ///     A reply whose PC REPLY holds a line break: its GoTo is read right (END), but its action is column 9 counted from
    ///     the SET1 cell's line (line 7), which is line 8's CHECK1, "TRUE", no verb (WR1A2D's case, VERIFY 2.2). Near
    ///     miss: "Kill AND WraithMeltSFX" run.
    /// </summary>
    [Fact]
    public void ALineBreakBeforeTheAction_MovesTheActionToTheNextRow()
    {
        var reply = Reply(6);

        Assert.Equal(BattlespireTalkGoToKind.End, reply.GoTo.Kind);
        Assert.Equal("TRUE", reply.Action.Cell);
        Assert.Equal(8, reply.Action.CellLine);
        var call = Assert.Single(reply.Action.Calls);
        Assert.Null(call.Verb);
        Assert.Equal("TRUE", call.Word);
    }

    /// <summary>
    ///     The dispatch by tested letters: HealthHalf with a trailing comma is HEALTHHALF, PCTeamAll is PCTEAM (4 letters
    ///     first), MonsteraAttack matches nothing, and DROP would be taken for DROPREADYWEAPON if the buffer still held
    ///     its letters (the copy writes no terminator). Near misses: PCTEAMALL reached, DROP's stale verb missed.
    /// </summary>
    [Fact]
    public void TheDispatch_TakesTheFirstVerbByItsTestedLetters()
    {
        Assert.Equal(BattlespireTalkVerb.HealthHalf, BattlespireTalkVerbs.Match("HealthHalf,"u8));
        Assert.Equal(BattlespireTalkVerb.PcTeam, BattlespireTalkVerbs.Match("PCTeamAll"u8));
        Assert.Null(BattlespireTalkVerbs.Match("MonsteraAttack"u8));
        Assert.Equal(BattlespireTalkVerb.DropReadyWeapon, BattlespireTalkVerbs.StaleMatch("Drop"u8));
        Assert.Null(BattlespireTalkVerbs.StaleMatch("Kill"u8));
        Assert.True(BattlespireTalkVerbs.DoesNothing(BattlespireTalkVerb.PainSfx));
        Assert.False(BattlespireTalkVerbs.DoesNothing(BattlespireTalkVerb.Kill));
    }

    /// <summary>The fixture as the game loads it.</summary>
    internal static BattlespireTalkText Load()
    {
        return new BattlespireTalkText("SK1T.TXT", BattlespireTalkText.Bytes(Table));
    }

    /// <summary>The reply whose Replycode stands on <paramref name="line" />, read as the walk points at it.</summary>
    private static BattlespireTalkReply Reply(int line)
    {
        var text = Load();
        return BattlespireTalkReply.Read(text, text.Column(text.LineStarts[line - 1], 3, 0)!.Value, 0)!;
    }

    /// <summary>The three replies SK1A11 and SK1A12 share (the walk compares the code's characters 3 and 4).</summary>
    internal static IReadOnlyList<string> SharedReplies => SharedGroup;
}
