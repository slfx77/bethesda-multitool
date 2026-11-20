using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     The statement listing: one small script pinned whole (its first lines name the game and the table), a
///     dialogue call's message text by the list rule and only when the rule allows it (never for a script
///     SCRIPTS.LST does not name), the context conditions, and the same bytes under the other game's table.
/// </summary>
public sealed class FalloutScriptListingTests
{
    /// <summary>
    ///     HELLO.INT's listing, WRITTEN BY HAND from the bytes the assembler lays out (not copied from the listing's
    ///     output): N = 2 at 0x2A, so T = 0x2E + 48 = 0x5E; the identifier table holds the fourteen dots (16 bytes) and
    ///     "start" (6 bytes), size 0x1A, so S = 0x5E + 4 + 0x1A = 0x7C and the string table's size word is at 0x80;
    ///     "Hello" is its one entry (length 6, text at 0x86, operand 6), terminator at 0x8C, so the code starts at
    ///     0x90. The init code: 0x90 802C, 0x92 push 0, 0x98 8003, 0x9A push 0xA2, 0xA0 8004 (18 bytes), so start's
    ///     body is at 0xA2: 802B, 0xA4 push string 6, 0xAA 80B8, then the return: 0xAC push 0, 0xB2 800D, 0xB4 8019,
    ///     0xB6 802A, 0xB8 8029, 0xBA 800C, 0xBC 801C; 190 bytes, 15 instructions. Statements: 802C and 8003 (no value,
    ///     no argument), display_msg with the string: 3; the jump and the return are structure lines, the return
    ///     carrying the value 800D moved (0). Names by the Fallout table: 802C O_SET_GLOBAL, 8003 O_CRITICAL_DONE, 8004
    ///     jump, 800D O_D_TO_A and 8029 pop_base from pages (5); 80B8 display_msg from both executables (1); 802B,
    ///     8019, 802A, 800C, 801C ours (5).
    /// </summary>
    private static readonly string[] HelloListing =
    [
        "; HELLO.INT  Fallout (1997)  opcode table: Fallout (FALLOUTW.EXE 1997)",
        "; 190 bytes; 2 procedures; 2 identifiers; 1 strings; 15 instructions; 3 statements",
        "; no install: SCRIPTS.LST and the message texts were not read",
        "; opcode names used here: 1 read in both executables, 0 in one, 5 from documentation pages, 5 ours",
        "; conditions: none",
        "",
        "init                                     ; 0x0090 to 0x00A2",
        "  0090  O_SET_GLOBAL()",
        "  0098  O_CRITICAL_DONE()",
        "  00A0  jump 0x00A2",
        "procedure 0 ..............               ; shares the body of procedure 1 (start)",
        "procedure 1 start                        ; body 0x00A2, 10 instructions, handler",
        "  00AA  display_msg(\"Hello\")",
        "  00BC  return 0"
    ];

    [Fact]
    public void ASmallScriptsListingIsPinnedWhole()
    {
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().String("Hello").Word(0x80B8).Return())
            .Build();
        var file = FalloutScriptFile.Parse(bytes, "HELLO.INT", BethesdaGame.Fallout1);

        Assert.Equal(190, bytes.Length);
        Assert.Equal(string.Join('\n', HelloListing) + "\n",
            FalloutScriptListing.Write(file, FalloutScriptListingContext.None));
        var (bodies, init) = FalloutScriptStatementReader.Count(file);
        Assert.Equal(1, bodies);
        Assert.Equal(2, init);
    }

    [Fact]
    public void ADialogueCallNamesItsTextThroughTheListRule()
    {
        // gsay_reply(47, 113): list 47 is SCRIPTS.LST line 46, Killian, so the text is KILLIAN.MSG #113. Near miss:
        // line 47 names Laura, whose file holds another text under 113.
        var listing = FalloutScriptListing.Write(Script("KILLIAN.INT", 47, 113), Killian());

        Assert.Contains("gsay_reply(47, 113)", listing, StringComparison.Ordinal);
        Assert.Contains("; list 47 #113 \"Who are you?\"", listing, StringComparison.Ordinal);
        Assert.DoesNotContain("Not this one.", listing, StringComparison.Ordinal);
        Assert.Contains("; SCRIPTS.LST line 46 Killian.int: message list 47 (Killian.MSG); "
                        + "Killian, law enforcement in Junktown; local_vars=27", listing, StringComparison.Ordinal);
        Assert.Contains("; conditions: none", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherListedScriptsListShowsThatScriptsName()
    {
        // Killian21 names list 634, ModReact's: the text comes from that file, and the line says whose it is.
        var listing = FalloutScriptListing.Write(Script("KILLIAN.INT", 48, 113), Killian());

        Assert.Contains("; list 48 #113 of Laura \"Not this one.\"", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnlistedScriptNeverShowsAText()
    {
        // BARRACUS (Fallout 2) names list 397, which is GCFOLK.MSG: another character's line. An unlisted script's
        // own list is unknown, so its numbers stay numbers (fix pass M3).
        var file = Script("BARRACUS.INT", 47, 113);
        var listing = FalloutScriptListing.Write(file, Killian());

        Assert.Contains("; list 47 #113", listing, StringComparison.Ordinal);
        Assert.DoesNotContain("Who are you?", listing, StringComparison.Ordinal);
        Assert.Contains("; SCRIPTS.LST: no line names this script", listing, StringComparison.Ordinal);
        var condition = Assert.Single(FalloutScriptListing.ContextConditions(file, Killian()));
        Assert.Equal(FalloutScriptConditionKind.UnlistedScript, condition.Kind);
        Assert.Contains("; condition: UnlistedScript: ", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingMessageAndAListWithoutAFileAreConditions()
    {
        var missing = Script("KILLIAN.INT", 47, 999);
        var noFile = Script("KILLIAN.INT", 900, 1);

        var message = Assert.Single(FalloutScriptListing.ContextConditions(missing, Killian()));
        Assert.Equal(FalloutScriptConditionKind.MessageMissing, message.Kind);
        Assert.Contains("! not in Killian.MSG", FalloutScriptListing.Write(missing, Killian()),
            StringComparison.Ordinal);
        var list = Assert.Single(FalloutScriptListing.ContextConditions(noFile, Killian()));
        Assert.Equal(FalloutScriptConditionKind.ListWithoutFile, list.Kind);
    }

    [Fact]
    public void TheSameBytesUnderTheOtherGameAreNamedAsSuch()
    {
        // The silent error made visible: one script, two games; the first line names the table and the header names
        // both games' functions of every game-bound value the script uses.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(1).Int(2).Int(3).Word(0x80E5).Return())
            .Build();
        var fallout = FalloutScriptListing.Write(FalloutScriptFile.Parse(bytes, "B.INT", BethesdaGame.Fallout1),
            FalloutScriptListingContext.None);
        var fallout2 = FalloutScriptListing.Write(FalloutScriptFile.Parse(bytes, "B.INT", BethesdaGame.Fallout2),
            FalloutScriptListingContext.None);
        const string Bound = "; values bound to another function in each game, used here: "
                             + "80E5 barter_offer in Fallout, wm_area_set_pos in Fallout 2 (1)";

        Assert.StartsWith("; B.INT  Fallout (1997)  opcode table: Fallout (FALLOUTW.EXE 1997)\n", fallout,
            StringComparison.Ordinal);
        Assert.StartsWith("; B.INT  Fallout 2 (1998)  opcode table: Fallout 2 (FALLOUT2.EXE 1998)\n", fallout2,
            StringComparison.Ordinal);
        Assert.Contains("barter_offer(1, 2, 3)", fallout, StringComparison.Ordinal);
        Assert.DoesNotContain("wm_area_set_pos(", fallout, StringComparison.Ordinal);
        Assert.Contains("wm_area_set_pos(1, 2, 3)", fallout2, StringComparison.Ordinal);
        Assert.Contains(Bound, fallout, StringComparison.Ordinal);
        Assert.Contains(Bound, fallout2, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOptionsTargetIsWrittenByItsName()
    {
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(4).Int(47).Int(113).Int(2).Int(50).Word(0x8121).Return())
            .Procedure("Node002", body => body.Begin().Return())
            .Build();

        Assert.Contains("giq_option(4, 47, 113, Node002, 50)", FalloutScriptListing.Write(
            FalloutScriptFile.Parse(bytes, "KILLIAN.INT", BethesdaGame.Fallout1), FalloutScriptListingContext.None),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheListRuleReadsLineNMinusOne()
    {
        var list = FalloutScriptList.Parse(Encoding.Latin1.GetBytes(
            "obj_dude.int   ; player script -- was cr_dialg.int  ; Testing   # local_vars=0\r\n"
            + "MVAirloc.ssl    ;  Master's Vault: Airlock door   # map_init   # local_ vars=3\r\n"
            + "elder.int      ; The Elder\r\n"
            + "elder.int      ; The Elder, a second line\r\n"));

        Assert.Equal(4, list.Entries.Count);
        Assert.Equal("player script -- was cr_dialg.int  ; Testing", list.Entries[0].Comment);
        Assert.Equal(0, list.Entries[0].LocalVariables);
        Assert.Equal("MVAirloc", list.Entries[1].Stem); // a .SSL line is matched by stem
        Assert.Equal(3, list.Entries[1].LocalVariables); // "local_ vars=" as two Fallout lines spell it
        Assert.True(list.Entries[1].MapInit);
        Assert.True(list.IsListed("mvairloc"));
        Assert.False(list.IsListed("barracus"));
        Assert.Null(list.Entries[2].LocalVariables);
        Assert.Equal("elder", list.EntryForList(3)!.Stem);
        Assert.Equal(@"TEXT\ENGLISH\DIALOG\obj_dude.MSG", list.MessageFileFor(1));
        Assert.Null(list.EntryForList(0));
        Assert.Null(list.EntryForList(5));
        Assert.Equal(2, Assert.Single(list.LinesOf("mvairloc")).ListNumber);
        Assert.Equal(ElderLists, list.LinesOf("ELDER").Select(l => l.ListNumber)); // every line of a name
    }

    private static readonly int[] ElderLists = [3, 4];

    private static FalloutScriptFile Script(string name, int list, int message)
    {
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(list).Int(message).Word(0x811E).Return())
            .Build();
        return FalloutScriptFile.Parse(bytes, name, BethesdaGame.Fallout1);
    }

    /// <summary>A SCRIPTS.LST of 48 lines (46 fillers, Killian at line 46, Laura at 47) and their two files.</summary>
    private static FalloutScriptListingContext Killian()
    {
        var list = FalloutScriptList.Parse(Encoding.Latin1.GetBytes(string.Concat(
                Enumerable.Range(0, 46).Select(i => $"Filler{i}.int ; filler # local_vars=0\r\n"))
            + "Killian.int    ; Killian, law enforcement in Junktown   # map_init  # local_vars=27\r\n"
            + "Laura.int      ; Laura, the spy   # local_vars=20\r\n"));
        var killian = FalloutMessageFile.Parse("{113}{}{Who are you?}"u8, "KILLIAN.MSG");
        var laura = FalloutMessageFile.Parse("{113}{}{Not this one.}"u8, "LAURA.MSG");
        return new FalloutScriptListingContext
        {
            List = list,
            Messages = number => number switch
            {
                47 => killian,
                48 => laura,
                _ => null
            }
        };
    }
}
