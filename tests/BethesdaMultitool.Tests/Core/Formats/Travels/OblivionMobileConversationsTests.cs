using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for <see cref="OblivionMobileConversations" />: scripts built with
///     <see cref="OblivionMobileScriptBytes" />, every expected text worked by hand from those bytes. N chunks give a
///     header of 1 + 3N bytes, then each chunk's 3-byte marker before its code, so the first label's code sits at
///     1 + 3N + 3 (7 for one label, 10 for two, 13 for three, 16 for four). Widths: RET, STATE0, PLEASEWAIT, UNLOCKSTATE, ENDING and
///     CREDITS 1; SAY and SCROLLTEXT 3; SAYAT 5; SPAWN 9 plus its inline name; MSG 6 plus its inline text; CALL and
///     DESPAWN 2; BINDKEY and TRIGCELLCLR 3; ONDEATH and GENLEVEL 4; TRIGRECTCLR 5; TRIGCELL 6; TRIGRECT 8; LOADSCR 2
///     plus its name. The test text table: 1 "First", 2 "Guard: Halt!", 4 "Wesley: Hi", 5 "Bye", 7 "Second", 10
///     "Martin", 11 "Jauffre", 414 "Champion"; the player's name is "Champion" unless a test says otherwise. Every
///     dialog line of a level start follows a STATE0 unless the test is about that rule, so that no line carries the
///     "not drawn" words it does not test.
/// </summary>
public sealed class OblivionMobileConversationsTests
{
    private const byte Ret = 0x02;
    private const byte State0 = 0x0C;
    private const byte PleaseWait = 0x49;
    private const byte UnlockState = 0x4A;
    private const byte Ending = 0x3D;
    private const byte Credits = 0x4D;

    private const string LevelStartLine =
        "level start: the loader CALLs label 1; always, once each time the script is loaded";

    private const string NeverRuns =
        "; never runs: no STATE0 runs on the level start's walk, and this start runs only in state 0 (Inferred)";

    private static readonly OblivionMobileActorTemplate[] NoTemplates = [];

    private static readonly byte[] JustReturn = [Ret];

    private static readonly string[] RangeDefects =
    [
        "ONDEATH at 16 (label 1) names label 0, which the engine CALLs and the script lacks (Inferred)",
        "GENLEVEL at 20 (label 1) names 200: the range of its labels was not read",
        "leave value 200 of TRIGCELL at 24 (label 1) is not a label: the game faults when the player leaves cell (0,0)"
    ];

    /// <summary>The 2007-9-10 name in place of Akatosh, from its code points U+963F U+5361 U+6258 U+4EC0 U+795E.</summary>
    private static readonly char[] AkatoshChars = [(char)0x963F, (char)0x5361, (char)0x6258, (char)0x4EC0, (char)0x795E];

    private static readonly string Akatosh0910 = new(AkatoshChars);

    private static string? Lang(int id)
    {
        return id switch
        {
            1 => "First",
            2 => "Guard: Halt!",
            4 => "Wesley: Hi",
            5 => "Bye",
            7 => "Second",
            10 => "Martin",
            11 => "Jauffre",
            414 => "Champion",
            _ => null
        };
    }

    private static OblivionMobileListingContext Context(
        OblivionMobileInterpreter interpreter = OblivionMobileInterpreter.English20060714,
        string? playerName = "Champion")
    {
        return new OblivionMobileListingContext(interpreter, Lang, "test tables", NoTemplates, null, Lang)
        {
            PlayerName = playerName
        };
    }

    private static (byte Id, byte[] Code) Chunk(byte id, params byte[] code)
    {
        return OblivionMobileScriptBytes.Chunk(id, code);
    }

    private static OblivionMobileScript Script(params (byte Id, byte[] Code)[] chunks)
    {
        return OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(chunks), "test.scr");
    }

    private static OblivionMobileScriptConversations Read(OblivionMobileScript script)
    {
        return OblivionMobileConversations.Read(script, Context());
    }

    private static OblivionMobileConversation Conversation(OblivionMobileScriptConversations read, byte label)
    {
        return Assert.Single(read.Conversations, conversation => conversation.StartLabel == label);
    }

    private static byte[] Say(int lang)
    {
        return [0x03, (byte)(0xF0 | (lang >> 8)), (byte)(lang & 0xFF)];
    }

    private static byte[] SayAt(byte slot, byte icon, int lang)
    {
        return [0x35, slot, icon, (byte)(0xF0 | (lang >> 8)), (byte)(lang & 0xFF)];
    }

    private static byte[] ScrollText(int lang)
    {
        return [0x42, (byte)(0xF0 | (lang >> 8)), (byte)(lang & 0xFF)];
    }

    private static byte[] Call(byte label)
    {
        return [0x17, label];
    }

    private static byte[] Spawn(int lang, byte slot)
    {
        return OblivionMobileScriptBytes.Spawn(0xF000 | lang, slot, 1, 0, 0);
    }

    private static byte[] SpawnInline(string name, byte slot)
    {
        return OblivionMobileScriptBytes.Spawn(name.Length, slot, 1, 0, 0, name);
    }

    private static byte[] TrigCell(byte first, byte second, byte enter, byte leave, byte action)
    {
        return [0x10, first, second, enter, leave, action];
    }

    private static byte[] TrigRect(byte a, byte b, byte c, byte d, byte enter, byte leave, byte action)
    {
        return [0x32, a, b, c, d, enter, leave, action];
    }

    private static byte[] TrigCellClear(byte first, byte second)
    {
        return [0x1B, first, second];
    }

    private static byte[] TrigRectClear(byte a, byte b, byte c, byte d)
    {
        return [0x33, a, b, c, d];
    }

    private static byte[] Despawn(byte slot)
    {
        return [0x14, slot];
    }

    private static byte[] OnDeath(byte slot, byte label)
    {
        return [0x20, slot, 0x00, label];
    }

    private static byte[] GenLevel(byte row, byte action, byte enter)
    {
        return [0x2F, row, action, enter];
    }

    private static byte[] BindKey(byte key, byte label)
    {
        return [0x0E, key, label];
    }

    private static byte[] MessageInline(string text)
    {
        return [0x27, 0x00, (byte)text.Length, .. Encoding.ASCII.GetBytes(text), 0x00, 0x00, 0x00];
    }

    private static byte[] LoadScript(string name)
    {
        return [0x1D, .. OblivionMobileScriptBytes.Text8(name)];
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     T1. Label 1 at 10: STATE0 10, SPAWN lang 10 slot 1 at 11, CALL 2 at 20, SAYAT 1 icon 0 lang 7 at 22, RET 27 (18
    ///     bytes); label 2 at 31: SAYAT 1 lang 1 at 31, RET 36. The CALL runs label 2's line first. Catches: a CALL not
    ///     followed (one line); file order ("Second" first).
    /// </summary>
    [Fact]
    public void Call_IsFollowedAtOnce_LinesInPlayOrder()
    {
        var read = Read(CallScript());

        var level = Assert.Single(read.Conversations);
        Assert.Equal(1, level.StartLabel);
        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 31, label 2, lang 1; slot 1 (SPAWN at 11)]\n"
            + "2. Martin: \"Second\"  [SAYAT at 22, label 1, lang 7; slot 1 (SPAWN at 11)]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal("1, 2", OblivionMobileConversations.LabelsText(level));
        Assert.Equal("returns: RET at 27 (label 1)", level.End);
        Assert.Equal(LevelStartLine, OblivionMobileConversations.StartsText(level));
        Assert.Equal("once each time the script is loaded", OblivionMobileConversations.RepeatableText(level));
        Assert.Equal("nothing: this script sets no other start", level.BetweenLines);
        Assert.Empty(level.Defects);
        Assert.Equal("Martin: First", OblivionMobileConversations.ShownFirstLine(level));
        Assert.Equal("speaker: Martin (SPAWN at 11)", read.SpeakerNotes[31]);
    }

    private static OblivionMobileScript CallScript()
    {
        return Script(
            Chunk(1, [State0, .. Spawn(10, 1), .. Call(2), .. SayAt(1, 0, 7), Ret]),
            Chunk(2, [.. SayAt(1, 0, 1), Ret]));
    }

    /// <summary>
    ///     T2. One label at 7: STATE0 7, SPAWN lang 10 slot 1 at 8, SAYAT 1 lang 1 at 17, SPAWN lang 11 slot 1 at 22, SAYAT
    ///     1 lang 7 at 31, RET 36. Catches: the slot's later SPAWN (Jauffre on line 1); its first SPAWN (Martin on line 2).
    /// </summary>
    [Fact]
    public void Speaker_IsTheLastSpawnBeforeTheLine()
    {
        var read = Read(Script(Chunk(1,
            [State0, .. Spawn(10, 1), .. SayAt(1, 0, 1), .. Spawn(11, 1), .. SayAt(1, 0, 7), Ret])));

        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 17, label 1, lang 1; slot 1 (SPAWN at 8)]\n"
            + "2. Jauffre: \"Second\"  [SAYAT at 31, label 1, lang 7; slot 1 (SPAWN at 22)]",
            OblivionMobileConversations.LinesText(Conversation(read, 1)));
        Assert.Equal("Martin; Jauffre", OblivionMobileConversations.SpeakersText(Conversation(read, 1)));
    }

    /// <summary>
    ///     T3. Label 1 at 10: SPAWN lang 10 slot 1 at 10, TRIGRECT (2,3)..(4,5) 0 0 2 at 19, SPAWN lang 11 slot 1 at 27,
    ///     STATE0 36, SAYAT 1 lang 1 at 37, RET 42; label 2 at 46: SAYAT 1 lang 7 at 46, RET 51; 52 bytes. The span is 3 x 3
    ///     = 9 cells and label 2 writes none. Label 2 is seeded from label 1's END (Jauffre at 27), not from the arming
    ///     (Martin). Catches: an event's line in label 1's record; no seed (an empty slot); the seed taken at the arming.
    /// </summary>
    [Fact]
    public void EventLines_StayInTheirOwnConversation_SeededAtTheEnd()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. TrigRect(2, 3, 4, 5, 0, 0, 2), .. Spawn(11, 1), State0, .. SayAt(1, 0, 1), Ret]),
            Chunk(2, [.. SayAt(1, 0, 7), Ret])));

        var level = Conversation(read, 1);
        Assert.Equal(
            "   (STATE0 at 36, label 1: from here on another start of this script can run whole between two lines)\n"
            + "1. Jauffre: \"First\"  [SAYAT at 37, label 1, lang 1; slot 1 (SPAWN at 27)]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal(
            "before STATE0 at 36 (label 1) nothing; after it, another start of this script can run whole between two lines (depends on play)",
            level.BetweenLines);

        var action = Conversation(read, 2);
        Assert.Equal(
            "the action key on cells (2,3)..(4,5): action label of TRIGRECT at 19 (label 1), set on the level start's walk; "
            + "each time the player presses the action key while on these cells; repeatable: its walk leaves its 9 cells set "
            + "(another start may clear them: depends on play)",
            OblivionMobileConversations.StartsText(action));
        Assert.Equal(
            "1. Jauffre: \"Second\"  [SAYAT at 46, label 2, lang 7; slot 1 as placed at level start (SPAWN at 27)]",
            OblivionMobileConversations.LinesText(action));
        Assert.Equal("yes", OblivionMobileConversations.RepeatableText(action));
        Assert.Equal(OblivionMobileRepeat.Yes, action.Repeat);
        Assert.Equal("nothing: this script sets no other event start", action.BetweenLines);
    }

    /// <summary>
    ///     T3b. Label 1 at 10: SPAWN lang 10 slot 1 at 10, TRIGRECT (2,3)..(4,5) 0 0 2 at 19, STATE0 27, SPAWN lang 11 slot
    ///     1 at 28, RET 37; label 2 at 41: SAYAT 1 lang 7 at 41, RET 46. Label 1 has no dialog line, so no record. Catches:
    ///     the level start's change after its STATE0 left unsaid (an event can run before it).
    /// </summary>
    [Fact]
    public void LevelStartsLaterChange_DependsOnPlay()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. TrigRect(2, 3, 4, 5, 0, 0, 2), State0, .. Spawn(11, 1), Ret]),
            Chunk(2, [.. SayAt(1, 0, 7), Ret])));

        var only = Assert.Single(read.Conversations);
        Assert.Equal(2, only.StartLabel);
        Assert.Equal(
            "1. Jauffre: \"Second\"  [SAYAT at 41, label 2, lang 7; slot 1 as placed at level start (SPAWN at 28); "
            + "the level start changes slot 1 after STATE0 at 27 (depends on play)]",
            OblivionMobileConversations.LinesText(only));
        Assert.Equal(
            "speaker: Jauffre (SPAWN at 28, as placed at level start; the level start changes slot 1 after STATE0 at 27: depends on play)",
            read.SpeakerNotes[41]);
    }

    /// <summary>
    ///     T4. Label 1 at 13: TRIGRECT (6,8)..(7,10) 0 0 2 at 13, TRIGRECT (1,1)..(1,1) 0 0 3 at 21, STATE0 29, RET 30;
    ///     label 2 at 34: TRIGRECTCLR (6,9)..(7,10) at 34, SAY lang 4 at 39, RET 42; label 3 at 46: TRIGCELLCLR (1,1) at
    ///     46, TRIGRECTCLR (6,8)..(7,8) at 49, SAY lang 5 at 54, RET 57; 58 bytes. Label 2's own walk clears 4 of its 6
    ///     cells, (6,8) and (7,8) stay; label 3 clears its one cell. Catches: a partly repeatable start left unmarked; a
    ///     clear by rectangle missed; any clear of the script taken as this start's (label 3's clear of (6,8)..(7,8) would
    ///     make label 2 "once").
    /// </summary>
    [Fact]
    public void Repeat_FollowsTheCellsItsOwnWalkClears()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigRect(6, 8, 7, 10, 0, 0, 2), .. TrigRect(1, 1, 1, 1, 0, 0, 3), State0, Ret]),
            Chunk(2, [.. TrigRectClear(6, 9, 7, 10), .. Say(4), Ret]),
            Chunk(3, [.. TrigCellClear(1, 1), .. TrigRectClear(6, 8, 7, 8), .. Say(5), Ret])));

        var two = Conversation(read, 2);
        Assert.Equal(
            "the action key on cells (6,8)..(7,10): action label of TRIGRECT at 13 (label 1), set on the level start's walk; "
            + "each time the player presses the action key while on these cells; repeatable on 2 of 6 cells, (6,8), (7,8): "
            + "its walk clears the others (TRIGRECTCLR at 34)",
            OblivionMobileConversations.StartsText(two));
        Assert.Equal("yes, on 2 of 6 cells", OblivionMobileConversations.RepeatableText(two));
        Assert.Equal(OblivionMobileRepeat.YesOnSomeCells, two.Repeat);
        Assert.Equal("1. Wesley: \"Wesley: Hi\"  [SAY at 39, label 2, lang 4; the text before its first colon]",
            OblivionMobileConversations.LinesText(two));
        Assert.Equal("Wesley: Hi", OblivionMobileConversations.ShownFirstLine(two));

        var three = Conversation(read, 3);
        Assert.Equal(
            "the action key on cell (1,1): action label of TRIGRECT at 21 (label 1), set on the level start's walk; each "
            + "time the player presses the action key while on this cell; once per load of the script: its walk clears its "
            + "cell (TRIGCELLCLR at 46)",
            OblivionMobileConversations.StartsText(three));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(three));
        Assert.Equal("1. (no name): \"Bye\"  [SAY at 54, label 3, lang 5; SAY with no colon in the text]",
            OblivionMobileConversations.LinesText(three));
        Assert.Equal("(none)", OblivionMobileConversations.SpeakersText(three));
    }

    /// <summary>
    ///     T5. One label at 7: STATE0 7, SPAWN lang 10 slot 1 at 8, SPAWN word 0 slot 2 at 17, SAYAT 1 lang 2 at 26, SAYAT 2
    ///     lang 2 at 31, SAYAT 2 lang 1 at 36, RET 41. Catches: the colon rule applied to a named slot ("Guard" on line 1).
    /// </summary>
    [Fact]
    public void ColonRule_OnlyForUnnamedSlots()
    {
        var read = Read(ColonScript());

        Assert.Equal(
            "1. Martin: \"Guard: Halt!\"  [SAYAT at 26, label 1, lang 2; slot 1 (SPAWN at 8)]\n"
            + "2. Guard: \"Guard: Halt!\"  [SAYAT at 31, label 1, lang 2; slot 2 holds an unnamed actor (SPAWN at 17); the text before its first colon]\n"
            + "3. (no name): \"First\"  [SAYAT at 36, label 1, lang 1; slot 2 holds an unnamed actor (SPAWN at 17); no colon in the text]",
            OblivionMobileConversations.LinesText(Conversation(read, 1)));
        Assert.Equal("speaker: Martin (SPAWN at 8)", read.SpeakerNotes[26]);
        Assert.Equal("speaker: Guard (slot 2 holds an unnamed actor; the text before its first colon)",
            read.SpeakerNotes[31]);
        Assert.Equal("speaker: none (slot 2 holds an unnamed actor; the text has no colon)", read.SpeakerNotes[36]);
        Assert.Equal(3, read.SpeakerNotes.Count);
    }

    private static OblivionMobileScript ColonScript()
    {
        return Script(Chunk(1,
        [
            State0, .. Spawn(10, 1), .. OblivionMobileScriptBytes.Spawn(0, 2, 1, 0, 0), .. SayAt(1, 0, 2),
            .. SayAt(2, 0, 2), .. SayAt(2, 0, 1), Ret
        ]));
    }

    /// <summary>
    ///     T6. One label at 7: STATE0 7, SPAWN lang 10 slot 1 at 8, DESPAWN 1 at 17, SAYAT 1 icon 0 lang 1 at 19, SAYAT 3
    ///     icon 5 lang 1 at 24, RET 29. Catches: Martin kept after the DESPAWN; a throw; icon 5 worded as a fault.
    /// </summary>
    [Fact]
    public void EmptySlot_IsADefectNotAStaleSpeaker()
    {
        var level = Conversation(Read(Script(Chunk(1,
            [State0, .. Spawn(10, 1), .. Despawn(1), .. SayAt(1, 0, 1), .. SayAt(3, 5, 1), Ret]))), 1);

        Assert.Equal(
            "1. (not known): \"First\"  [SAYAT at 19, label 1, lang 1; slot 1: emptied by DESPAWN at 17, nothing fills it again on this walk (the game would fault here, Inferred)]\n"
            + "2. (not known): \"First\"  [SAYAT at 24, label 1, lang 1; slot 3: nothing on this walk fills it (with icon 5 the game keeps the name and camera of before, Inferred)]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal(
            "SAYAT at 19 (label 1) on slot 1, which DESPAWN at 17 emptied and nothing on this walk fills again\n"
            + "SAYAT at 24 (label 1) on slot 3, which nothing on this walk fills, and no other start fills",
            string.Join("\n", level.Defects));
    }

    /// <summary>
    ///     T7. Nine labels; label k (1 to 7) at 31 + 6(k - 1): CALL k + 1, RET; label 8 at 73: CALL 9 at 73, STATE0 75, SAY
    ///     lang 7 at 76, RET 79; label 9 at 83: SAY lang 1 at 83, RET 86. Label 8's CALL is made with 8 labels open, so it
    ///     is skipped and the walk goes on. Catches: a bound of 9 (label 9's line reached); a bound of 7 (label 8 never
    ///     entered).
    /// </summary>
    [Fact]
    public void CallPastDepthEight_IsSkippedAndReported()
    {
        var read = Read(DepthScript());

        var level = Conversation(read, 1);
        Assert.Equal("1. (no name): \"Second\"  [SAY at 76, label 8, lang 7; SAY with no colon in the text]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal("CALL at 73 (label 8) to label 9 skipped: 8 labels are open, and the engine drops the call",
            Assert.Single(level.Defects));
        Assert.Equal("1, 2, 3, 4, 5, 6, 7, 8", OblivionMobileConversations.LabelsText(level));
        Assert.Equal("label 9: SAY at 83", Assert.Single(read.UnreachedDialogLines));
        Assert.Equal("speaker: none (SAY, and the text has no colon); no start of this script reaches this line",
            read.SpeakerNotes[83]);
    }

    private static OblivionMobileScript DepthScript()
    {
        var chunks = new List<(byte Id, byte[] Code)>();
        for (byte label = 1; label <= 7; label++)
        {
            chunks.Add(Chunk(label, [.. Call((byte)(label + 1)), Ret]));
        }

        chunks.Add(Chunk(8, [.. Call(9), State0, .. Say(7), Ret]));
        chunks.Add(Chunk(9, [.. Say(1), Ret]));
        return Script([.. chunks]);
    }

    /// <summary>
    ///     T8. One label at 7: STATE0 7, SAY lang 7 at 8, CALL 5 at 11, SAY lang 1 at 13, RET 16. Catches: following the
    ///     missing CALL into label 1's code (a second line); going on after it (the line at 13); a throw.
    /// </summary>
    [Fact]
    public void MissingCall_StopsTheWalk()
    {
        var read = Read(MissingCallScript());

        var level = Conversation(read, 1);
        Assert.Equal("1. (no name): \"Second\"  [SAY at 8, label 1, lang 7; SAY with no colon in the text]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal("stopped: CALL at 11 (label 1) to label 5, which the script lacks", level.End);
        Assert.Equal(
            "CALL at 11 (label 1) to label 5, which the script lacks: the engine reads offset 0 and runs label 1's code (Inferred); the walk stops here",
            Assert.Single(level.Defects));
        Assert.Equal("label 1: SAY at 13", Assert.Single(read.UnreachedDialogLines));
    }

    private static OblivionMobileScript MissingCallScript()
    {
        return Script(Chunk(1, [State0, .. Say(7), .. Call(5), .. Say(1), Ret]));
    }

    /// <summary>
    ///     T8b. One label at 7: CALL 5 at 7, RET 9. No dialog line, so no record; its defect goes to the script's. Catches:
    ///     the defect dropped with the record.
    /// </summary>
    [Fact]
    public void DefectsOfAWalkWithoutDialog_GoToTheScript()
    {
        var read = Read(Script(Chunk(1, [.. Call(5), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal(
            "start label 1 (level start): CALL at 7 (label 1) to label 5, which the script lacks: the engine reads offset 0 and runs label 1's code (Inferred); the walk stops here",
            Assert.Single(read.ScriptDefects));
    }

    /// <summary>
    ///     T9. Label 1 at 13: SPAWN lang 10 slot 1 at 13, ONDEATH 1 0 2 at 22, TRIGCELL (0,0) enter 3 at 26, STATE0 32, RET
    ///     33; label 2 at 37: SAYAT 1 lang 1 at 37, RET 42; label 3 at 46: SPAWN lang 11 slot 1 at 46, RET 55. Catches:
    ///     Jauffre alone (another start's SPAWN applied); the change by start 3 left unnamed.
    /// </summary>
    [Fact]
    public void DeathStart_SeedsAndNamesAnotherStartsChange()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. OnDeath(1, 2), .. TrigCell(0, 0, 3, 0, 0), State0, Ret]),
            Chunk(2, [.. SayAt(1, 0, 1), Ret]),
            Chunk(3, [.. Spawn(11, 1), Ret])));

        var death = Assert.Single(read.Conversations);
        Assert.Equal(2, death.StartLabel);
        Assert.Equal(
            "the death of slot 1: death label set by ONDEATH at 22 (label 1), set on the level start's walk; when the actor "
            + "in slot 1 dies in combat (hit rolls are random), at most once for that actor (Inferred)",
            OblivionMobileConversations.StartsText(death));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(death));
        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 37, label 2, lang 1; slot 1 as placed at level start (SPAWN at 13); start label "
            + "3 (entering cell (0,0)) also changes slot 1 (depends on play); or Jauffre (placed by start label 3; depends on "
            + "play)]",
            OblivionMobileConversations.LinesText(death));
    }

    /// <summary>
    ///     T10. T3 without its STATE0: label 1 at 10: SPAWN at 10, TRIGRECT at 19, SPAWN lang 11 at 27, SAYAT 1 lang 1 at
    ///     36, RET 41; label 2 at 45: SAYAT lang 7 at 45, RET 50. Catches: an event start run although the game never
    ///     reaches state 0; the line before STATE0 drawn.
    /// </summary>
    [Fact]
    public void NoState0_EventStartsNeverRun()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. TrigRect(2, 3, 4, 5, 0, 0, 2), .. Spawn(11, 1), .. SayAt(1, 0, 1), Ret]),
            Chunk(2, [.. SayAt(1, 0, 7), Ret])));

        var action = Conversation(read, 2);
        Assert.EndsWith("(another start may clear them: depends on play)" + NeverRuns,
            OblivionMobileConversations.StartsText(action), StringComparison.Ordinal);
        Assert.Equal("never runs", OblivionMobileConversations.RepeatableText(action));

        var level = Conversation(read, 1);
        Assert.Equal(
            "1. Jauffre: \"First\"  [SAYAT at 36, label 1, lang 1; slot 1 (SPAWN at 27); not drawn: no STATE0 has run on "
            + "this walk; the game would wait here with nothing shown (Inferred)]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal(
            "SAYAT at 36 (label 1) before any STATE0 on the level start's walk: the dialog box is not drawn, and the game would wait here (Inferred)",
            Assert.Single(level.Defects));
        Assert.Equal("nothing: no STATE0 runs on this walk, and the other starts run only in state 0 (Inferred)",
            level.BetweenLines);
    }

    /// <summary>
    ///     T10b. Label 1 at 10: PLEASEWAIT 10, TRIGRECT (2,3)..(4,5) action 2 at 11, STATE0 19, UNLOCKSTATE 20, RET 21; label
    ///     2 at 25: SAY lang 1 at 25, RET 28. The STATE0 comes while the lock is held, so it does not count. Catches: a
    ///     STATE0 under the lock counted.
    /// </summary>
    [Fact]
    public void LockedState0_DoesNotCount()
    {
        var read = Read(Script(
            Chunk(1, [PleaseWait, .. TrigRect(2, 3, 4, 5, 0, 0, 2), State0, UnlockState, Ret]),
            Chunk(2, [.. Say(1), Ret])));

        var action = Conversation(read, 2);
        Assert.EndsWith(NeverRuns, OblivionMobileConversations.StartsText(action), StringComparison.Ordinal);
        Assert.Equal(OblivionMobileRepeat.NeverRuns, action.Repeat);
    }

    /// <summary>
    ///     T11. One label at 7: STATE0 7, SPAWN inline "Akatosh" slot 2 at 8 (16 bytes), SAYAT 2 lang 1 at 24, MSG inline
    ///     "Pull Lever" at 29 (16 bytes), MSG inline "BUY" at 45 (9 bytes), RET 54. 2007-9-10 swaps the name and both
    ///     prompts; 2007-9-20 the "Pull Lever" prompt only; 2006-7-14 nothing. Catches: the name swap outside 2007-9-10;
    ///     "BUY" swapped in 2007-9-20; any swap in English.
    /// </summary>
    [Fact]
    public void China_NameAndMessageSwaps_FollowTheBuild()
    {
        var script = Script(Chunk(1,
        [
            State0, .. SpawnInline("Akatosh", 2), .. SayAt(2, 0, 1), .. MessageInline("Pull Lever"),
            .. MessageInline("BUY"), Ret
        ]));
        const string prompts = "0 s, black, bottom line, centered";

        var china0910 = OblivionMobileConversations.Read(script, Context(OblivionMobileInterpreter.China20070910));
        Assert.Equal(
            "1. Akatosh: \"First\"  [SAYAT at 24, label 1, lang 1; slot 2 (SPAWN at 8); 2007-9-10 shows " + Akatosh0910
            + " in place of Akatosh (Inferred)]\n"
            + "2. (prompt) \"Pull Lever\"  [MSG at 29, label 1; " + prompts
            + "; 2007-9-10 replaces this text in the game by a fixed Chinese text (not decoded)]\n"
            + "3. (prompt) \"BUY\"  [MSG at 45, label 1; " + prompts
            + "; 2007-9-10 replaces this text in the game by a fixed Chinese text (not decoded)]",
            OblivionMobileConversations.LinesText(Conversation(china0910, 1)));
        Assert.Equal("speaker: Akatosh (SPAWN at 8; 2007-9-10 shows " + Akatosh0910 + " in its place, Inferred)",
            china0910.SpeakerNotes[24]);

        var china0920 = OblivionMobileConversations.Read(script, Context(OblivionMobileInterpreter.China20070920));
        Assert.Equal(
            "1. Akatosh: \"First\"  [SAYAT at 24, label 1, lang 1; slot 2 (SPAWN at 8)]\n"
            + "2. (prompt) \"Pull Lever\"  [MSG at 29, label 1; " + prompts
            + "; 2007-9-20 replaces this text in the game by a fixed Chinese text (not decoded)]\n"
            + "3. (prompt) \"BUY\"  [MSG at 45, label 1; " + prompts + "]",
            OblivionMobileConversations.LinesText(Conversation(china0920, 1)));

        var english = OblivionMobileConversations.Read(script, Context());
        Assert.Equal(
            "1. Akatosh: \"First\"  [SAYAT at 24, label 1, lang 1; slot 2 (SPAWN at 8)]\n"
            + "2. (prompt) \"Pull Lever\"  [MSG at 29, label 1; " + prompts + "]\n"
            + "3. (prompt) \"BUY\"  [MSG at 45, label 1; " + prompts + "]",
            OblivionMobileConversations.LinesText(Conversation(english, 1)));
        Assert.Equal(5, OblivionMobileConversations.AkatoshReplacement.Length);
        Assert.Equal(Akatosh0910, OblivionMobileConversations.AkatoshReplacement);
    }

    /// <summary>
    ///     T12. Label 1 at 10: STATE0 10, GENLEVEL row 1 action 2 enter 2 at 11, SAYAT 3 lang 1 at 15, SAYAT 1 lang 1 at
    ///     20, RET 25; label 2 at 29: RET. GENLEVEL empties slot 1 and leaves 2 to 24 to the random level; label 2 is a
    ///     start, so the STATE0 marker leads. Catches: slot 1 taken as generated (no defect).
    /// </summary>
    [Fact]
    public void Generated_And_GenLevelEmptiesSlotOne()
    {
        var level = Conversation(Read(Script(
            Chunk(1, [State0, .. GenLevel(1, 2, 2), .. SayAt(3, 0, 1), .. SayAt(1, 0, 1), Ret]),
            Chunk(2, Ret))), 1);

        Assert.Equal(
            "   (STATE0 at 10, label 1: from here on another start of this script can run whole between two lines)\n"
            + "1. (not known): \"First\"  [SAYAT at 15, label 1, lang 1; slot 3: whatever the random level of GENLEVEL at 11 placed there (unnamed), or nothing]\n"
            + "2. (not known): \"First\"  [SAYAT at 20, label 1, lang 1; slot 1: emptied by GENLEVEL at 11, nothing fills it again on this walk (the game would fault here, Inferred)]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal("SAYAT at 20 (label 1) on slot 1, which GENLEVEL at 11 emptied and nothing on this walk fills again",
            Assert.Single(level.Defects));
    }

    /// <summary>
    ///     T13. Chunks in the order 1, 3, 2: label 1 at 13: CALL 2, RET 15; label 3 at 19 (named by nothing): SPAWN lang 10
    ///     slot 0, RET 28; label 2 at 32: SPAWN lang 414 slot 0 at 32, SPAWN lang 10 slot 0 at 41, RET 50. The first slot-0
    ///     SPAWN the walk executes is lang 414. Variants: label 2 without its first SPAWN gives Martin; without both, null.
    ///     Catches: the last slot-0 SPAWN (Martin); the first in file order (label 3's Martin).
    /// </summary>
    [Fact]
    public void NewGamePlayerName_IsTheFirstSlotZeroSpawnOnTheWalk()
    {
        Assert.Equal("Champion", OblivionMobileConversations.NewGamePlayerName(
            NewGame([.. Spawn(414, 0), .. Spawn(10, 0), Ret]), Lang));
        Assert.Equal("Martin", OblivionMobileConversations.NewGamePlayerName(NewGame([.. Spawn(10, 0), Ret]), Lang));
        Assert.Null(OblivionMobileConversations.NewGamePlayerName(NewGame(JustReturn), Lang));
        Assert.Null(OblivionMobileConversations.NewGamePlayerName(Script(Chunk(2, Ret)), Lang));
    }

    private static OblivionMobileScript NewGame(byte[] labelTwo)
    {
        return Script(Chunk(1, [.. Call(2), Ret]), Chunk(3, [.. Spawn(10, 0), Ret]), Chunk(2, labelTwo));
    }

    /// <summary>
    ///     T14. One label at 7: STATE0 7, then <paramref name="says" /> SAY lang 1 (3 bytes each from 8), RET. 1,000 entries
    ///     return at 8 + 3,000 = 3008; the 1,001st stops the walk with 1,000 entries kept. Catches: no bound; a bound off by
    ///     one.
    /// </summary>
    [Theory]
    [InlineData(1000)]
    [InlineData(1001)]
    public void Bounds_TextEntries(int says)
    {
        var code = new List<byte> { State0 };
        for (var i = 0; i < says; i++)
        {
            code.AddRange(Say(1));
        }

        code.Add(Ret);
        var level = Conversation(Read(Script(Chunk(1, [.. code]))), 1);

        Assert.Equal(OblivionMobileConversations.MaximumLines, level.Lines.Count);
        if (says == 1000)
        {
            Assert.Equal("returns: RET at 3008 (label 1)", level.End);
            Assert.Empty(level.Defects);
        }
        else
        {
            Assert.Equal("stopped: more than 1,000 text entries", level.End);
            Assert.Equal("the walk stops: more than 1,000 text entries", Assert.Single(level.Defects));
        }
    }

    /// <summary>
    ///     T15. Label 1 at 13: TRIGCELL (0,0) action 2 at 13, TRIGCELL (0,1) action 3 at 19, STATE0 25, RET 26; label 2 at
    ///     30: SPAWN lang 10 slot 1 at 30, RET 39; label 3 at 43: SAYAT 1 lang 1 at 43, RET 48. Slot 1 is empty at level
    ///     start and start 2 places Martin there. Catches: the Empty speaker and its defect.
    /// </summary>
    [Fact]
    public void PlacedByAnotherStart_IsNotADefect()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), .. TrigCell(0, 1, 0, 0, 3), State0, Ret]),
            Chunk(2, [.. Spawn(10, 1), Ret]),
            Chunk(3, [.. SayAt(1, 0, 1), Ret])));

        var three = Conversation(read, 3);
        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 43, label 3, lang 1; slot 1, empty at level start: placed by start label 2 (the "
            + "action key on cell (0,0)), SPAWN at 30 (depends on play)]",
            OblivionMobileConversations.LinesText(three));
        Assert.Empty(three.Defects);
        Assert.Equal("speaker: Martin (placed by start label 2; depends on play)", read.SpeakerNotes[43]);
        Assert.Equal("Martin: First", OblivionMobileConversations.ShownFirstLine(three));
    }

    /// <summary>
    ///     T16. Label 1 at 13: TRIGCELL (0,0) action 2 at 13, STATE0 19, RET 20; label 2 at 24: TRIGCELL (1,1) action 3 at
    ///     24, RET 30; label 3 at 34: TRIGCELLCLR (1,1) at 34, SAY lang 5 at 37, RET 40. Label 2 never clears (0,0), so it
    ///     can run again and arm label 3 again. Catches: "once per load" without the re-arming words.
    /// </summary>
    [Fact]
    public void ReArming_ByARepeatableStart()
    {
        var three = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. TrigCell(1, 1, 0, 0, 3), Ret]),
            Chunk(3, [.. TrigCellClear(1, 1), .. Say(5), Ret]))), 3);

        Assert.Equal(
            "the action key on cell (1,1): action label of TRIGCELL at 24 (label 2), set on the walk of start label 2 (the "
            + "action key on cell (0,0)); each time the player presses the action key while on this cell; once per load of "
            + "the script: its walk clears its cell (TRIGCELLCLR at 34); armed again each time start label 2 (the action key "
            + "on cell (0,0)) runs (depends on play)",
            OblivionMobileConversations.StartsText(three));
        Assert.Equal("once each time it is armed: start label 2 can run again (depends on play)",
            OblivionMobileConversations.RepeatableText(three));
        Assert.Equal(OblivionMobileRepeat.OnceEachTimeArmed, three.Repeat);
    }

    /// <summary>
    ///     T16b (two armings by the level start are two lines and stay once per load). Label 1 at
    ///     10: TRIGCELL (0,0) action 2 at 10, TRIGCELL (0,1) action 2 at 16, STATE0 22, RET 23; label 2 at 27: TRIGRECTCLR
    ///     (0,0)..(0,1) at 27, SAY lang 1 at 32, RET 35. Catches: one arming line kept; "yes" for two armings.
    /// </summary>
    [Fact]
    public void TwoArmingInstructions_EachOnce_StayOncePerLoad()
    {
        var two = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), .. TrigCell(0, 1, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. TrigRectClear(0, 0, 0, 1), .. Say(1), Ret]))), 2);

        Assert.Equal(
            "the action key on cell (0,0): action label of TRIGCELL at 10 (label 1), set on the level start's walk; each "
            + "time the player presses the action key while on this cell; once per load of the script: its walk clears its "
            + "cell (TRIGRECTCLR at 27)\n"
            + "the action key on cell (0,1): action label of TRIGCELL at 16 (label 1), set on the level start's walk; each "
            + "time the player presses the action key while on this cell; once per load of the script: its walk clears its "
            + "cell (TRIGRECTCLR at 27)",
            OblivionMobileConversations.StartsText(two));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(two));
    }

    /// <summary>
    ///     One Starts line per arming INSTRUCTION. Label 1 at 16: CALL 3 at 16, ONDEATH slot 0
    ///     label 2 at 18, STATE0 22, RET 23; label 3 at 27: TRIGCELL (0,0) action 4 at 27, RET 33; label 2 at 37: CALL 3 at
    ///     37, RET 39; label 4 at 43: TRIGCELLCLR (0,0) at 43, SAY lang 1 at 46, RET 49. Chunks in the order 1, 3, 2, 4
    ///     (four chunks: header 13 bytes). The TRIGCELL at 27 runs on the level start's walk and on the walk of start 2
    ///     (the player's death): one line naming both. Catches: two lines for one instruction; "armed on the walks of 1
    ///     starts".
    /// </summary>
    [Fact]
    public void OneArmingInstruction_OnTwoWalks_IsOneLine()
    {
        var four = Conversation(Read(Script(
            Chunk(1, [.. Call(3), .. OnDeath(0, 2), State0, Ret]),
            Chunk(3, [.. TrigCell(0, 0, 0, 0, 4), Ret]),
            Chunk(2, [.. Call(3), Ret]),
            Chunk(4, [.. TrigCellClear(0, 0), .. Say(1), Ret]))), 4);

        Assert.Equal(
            "the action key on cell (0,0): action label of TRIGCELL at 27 (label 3), set on the level start's walk and on "
            + "the walk of start label 2 (the death of the player); each time the player presses the action key while on "
            + "this cell; once per load of the script: its walk clears its cell (TRIGCELLCLR at 43); armed again each time "
            + "start label 2 (the death of the player) runs (depends on play)",
            OblivionMobileConversations.StartsText(four));
        Assert.Equal("once each time it is armed: armed on the walks of 2 starts (depends on play)",
            OblivionMobileConversations.RepeatableText(four));
    }

    /// <summary>
    ///     T17. Label 1 at 10: TRIGCELL (0,0) action 2 at 10, TRIGCELLCLR (0,0) at 16, STATE0 19, RET 20; label 2 at 24: SAY
    ///     lang 1 at 24, RET 27. The same walk undoes the arming. Catches: a record for label 2.
    /// </summary>
    [Fact]
    public void ArmingUndoneOnItsOwnWalk_StartsNothing()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), .. TrigCellClear(0, 0), State0, Ret]),
            Chunk(2, [.. Say(1), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal("TRIGCELL at 10 (label 1) arms label 2, and the same walk undoes it at 16: no start",
            Assert.Single(read.ScriptDefects));
        Assert.Equal("label 2: SAY at 24", Assert.Single(read.UnreachedDialogLines));
    }

    /// <summary>
    ///     A span whose first corner lies past its second writes no cell (Inferred: the spans are inclusive ranges). Label 1 at 10: TRIGRECT (3,0)..(1,0) action 2 at 10, STATE0 18, RET 19; label 2 at 23: SAY lang
    ///     1 at 23, RET 26. Catches: a backwards span taken as a start.
    /// </summary>
    [Fact]
    public void BackwardsSpan_StartsNothing()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigRect(3, 0, 1, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. Say(1), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal("label 2: SAY at 23", Assert.Single(read.UnreachedDialogLines));
        Assert.Equal(
            "TRIGRECT at 10 (label 1) arms label 2 over no cell: its span runs backwards (Inferred: the spans are inclusive ranges, first o1..o3 and second o2..o4); no start",
            Assert.Single(read.ScriptDefects));
    }

    /// <summary>
    ///     T18. Label 1 at 13: STATE0 13, RET 14; label 2 at 18 (named by nothing): TRIGCELL (0,0) action 3 at 18, RET 24;
    ///     label 3 at 28: SAY lang 1 at 28, RET 31. No walk executes the TRIGCELL. Catches: a naming the listing shows
    ///     taken as a start.
    /// </summary>
    [Fact]
    public void LabelNamedOffTheWalk_IsNoStart()
    {
        var read = Read(Script(
            Chunk(1, State0, Ret),
            Chunk(2, [.. TrigCell(0, 0, 0, 0, 3), Ret]),
            Chunk(3, [.. Say(1), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal("label 3: SAY at 28", Assert.Single(read.UnreachedDialogLines));
    }

    /// <summary>
    ///     T19. Chunks 1, 127, 128. Label 1 at 13: TRIGCELL (0,0) action 127 at 13, TRIGCELL (0,1) action 128 at 19,
    ///     TRIGCELL (0,2) enter 200 at 25, STATE0 31, RET 32; label 127 at 36: SAY lang 1, RET 39; label 128 at 43: SAY
    ///     lang 7, RET 46. Catches: 128 taken as a start; the limit at 126 or 128; 200 taken as a label.
    /// </summary>
    [Fact]
    public void TriggerValueRanges()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 127), .. TrigCell(0, 1, 0, 0, 128), .. TrigCell(0, 2, 200, 0, 0), State0, Ret]),
            Chunk(127, [.. Say(1), Ret]),
            Chunk(128, [.. Say(7), Ret])));

        Assert.Equal(127, Assert.Single(read.Conversations).StartLabel);
        Assert.Equal("label 128: SAY at 43", Assert.Single(read.UnreachedDialogLines));
        Assert.Equal(
            "enter value 200 of TRIGCELL at 25 (label 1) is not a label: the game faults when the player enters cell (0,2)",
            Assert.Single(read.ScriptDefects));
    }

    /// <summary>
    ///     T20. Label 1 at 10: TRIGCELL (0,0) action 2 at 10, STATE0 16, RET 17; label 2 at 21: SAY lang 1 at 21, LOADSCR
    ///     "/x.scr" at 24 (8 bytes), RET 32. Catches: "repeatable" for a start whose walk leaves the script.
    /// </summary>
    [Fact]
    public void TriggerStartEndingInLoadscr()
    {
        var two = Conversation(Read(LoadingScript()), 2);

        Assert.EndsWith("; once per load of the script: its walk loads x.scr", OblivionMobileConversations.StartsText(two),
            StringComparison.Ordinal);
        Assert.Equal("loads x.scr (LOADSCR at 24, label 2); the dialog box and every slot are emptied", two.End);
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(two));
    }

    private static OblivionMobileScript LoadingScript()
    {
        return Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. Say(1), .. LoadScript("/x.scr"), Ret]));
    }

    /// <summary>
    ///     T21. One label at 7: SPAWN lang 10 slot 1 at 7, STATE0 16, SCROLLTEXT lang 1 at 17, SAY lang 7 at 20, ENDING 23,
    ///     SAYAT 1 lang 1 at 24, CREDITS 29, SAY lang 7 at 30, RET 33. Lang 547 and 548 have no text in this table.
    ///     Catches: pages dropped; the ENDING's emptying of the slots missed (Martin on line 4); the lines after a page
    ///     drawn.
    /// </summary>
    [Fact]
    public void Pages_AndLinesAfterThem()
    {
        var level = Conversation(Read(Script(Chunk(1,
        [
            .. Spawn(10, 1), State0, .. ScrollText(1), .. Say(7), Ending, .. SayAt(1, 0, 1), Credits, .. Say(7), Ret
        ]))), 1);
        const string none = "(no text in force; the game shows an empty string)";

        Assert.Equal(
            "1. (page) \"First\"  [SCROLLTEXT at 17, label 1, lang 1; a scrolling page; the script waits until it has scrolled out]\n"
            + "2. (no name): \"Second\"  [SAY at 20, label 1, lang 7; SAY with no colon in the text]\n"
            + "3. (page) " + none
            + "  [ENDING at 23, label 1, lang 547; the ending page; the script does not run while it shows; then every slot is emptied]\n"
            + "4. (not known): \"First\"  [SAYAT at 24, label 1, lang 1; slot 1: emptied by ENDING at 23, nothing fills it again on this walk (the game would fault here, Inferred); not drawn: state 4 after ENDING at 23; the game waits for FIRE with nothing shown]\n"
            + "5. (page) " + none
            + "  [CREDITS at 29, label 1, lang 548; the credits page; the script goes on while it scrolls (Inferred)]\n"
            + "6. (no name): \"Second\"  [SAY at 30, label 1, lang 7; SAY with no colon in the text; not drawn: state 4 after CREDITS at 29; the game waits for FIRE with nothing shown]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal(3, level.DialogLineCount);
        Assert.Equal(3, level.PageCount);
        Assert.Equal(0, level.PromptCount);
    }

    /// <summary>
    ///     T22. One label at 7: STATE0 7, SPAWN lang 10 slot 25 at 8, DESPAWN 25 at 17, SAYAT 25 lang 1 at 19, RET 24.
    ///     Catches: slot 25 taken as filled (Martin); a throw.
    /// </summary>
    [Fact]
    public void PastSlot24()
    {
        var level = Conversation(Read(Script(Chunk(1,
            [State0, .. Spawn(10, 25), .. Despawn(25), .. SayAt(25, 0, 1), Ret]))), 1);

        Assert.Equal(
            "1. (not known): \"First\"  [SAYAT at 19, label 1, lang 1; slot 25: the game faults: slot 25 is past its 25 slots]",
            OblivionMobileConversations.LinesText(level));
        Assert.Equal(
            "DESPAWN at 17 (label 1) of slot 25, past the 25 slots (not read)\n"
            + "SAYAT at 19 (label 1) on slot 25: the game faults: slot 25 is past its 25 slots",
            string.Join("\n", level.Defects));
    }

    /// <summary>T23. One chunk, label 2 at 7: SAY lang 1 at 7, RET 10. Catches: a throw on a missing label 1.</summary>
    [Fact]
    public void NoLabelOne_SeedsEmpty_NothingStarts()
    {
        var read = Read(Script(Chunk(2, [.. Say(1), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal("label 2: SAY at 7", Assert.Single(read.UnreachedDialogLines));
    }

    /// <summary>
    ///     T24. Label 1 at 13: BINDKEY 4 label 2 at 13, GENLEVEL row 1 action 3 enter 3 at 16, STATE0 20, RET 21; label 2
    ///     at 25: SAY lang 1, RET; label 3 at 32: SAY lang 7, RET. Catches: a key arming dropped; a generated start called
    ///     once.
    /// </summary>
    [Fact]
    public void BoundKey_AndGeneratedWords()
    {
        var read = Read(Script(
            Chunk(1, [.. BindKey(4, 2), .. GenLevel(1, 3, 3), State0, Ret]),
            Chunk(2, [.. Say(1), Ret]),
            Chunk(3, [.. Say(7), Ret])));

        var key = Conversation(read, 2);
        Assert.Equal(
            "the key 4 (game action FIRE): key label set by BINDKEY at 13 (label 1), set on the level start's walk; the "
            + "first press of that key after it, in any game state; once: the press unbinds it",
            OblivionMobileConversations.StartsText(key));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(key));

        var generated = Conversation(read, 3);
        Assert.Equal(
            "the action key at a random level's entrance: GENLEVEL action label at 16 (label 1), set on the level start's "
            + "walk; each time the player presses the action key at the entrance the generator places; whether it repeats "
            + "is not known (the generated cells are not readable)\n"
            + "entering a random level's marked cell: GENLEVEL enter label at 16 (label 1), set on the level start's walk; "
            + "each time the player steps onto the one cell the generator marks; whether it repeats is not known (the "
            + "generated cells are not readable)",
            OblivionMobileConversations.StartsText(generated));
        Assert.Equal("not known", OblivionMobileConversations.RepeatableText(generated));
    }

    /// <summary>
    ///     T25. Label 1 at 10: STATE0 10, SAY lang 1 at 11, no RET; label 2 at 17: RET. Catches: running on into label 2.
    /// </summary>
    [Fact]
    public void LabelWithoutRet()
    {
        var level = Conversation(Read(NoReturnScript()), 1);

        Assert.Equal("stopped: label 1 ends without RET", level.End);
        Assert.Equal("label 1 ends without RET", Assert.Single(level.Defects));
        Assert.Single(level.Lines);
    }

    private static OblivionMobileScript NoReturnScript()
    {
        return Script(Chunk(1, [State0, .. Say(1)]), Chunk(2, Ret));
    }

    /// <summary>T26. One label at 7: TRIGCELL (0,0) action 9 at 7, STATE0 13, RET 14. Catches: a throw.</summary>
    [Fact]
    public void StartOperandNamingAMissingLabel()
    {
        var read = Read(Script(Chunk(1, [.. TrigCell(0, 0, 0, 0, 9), State0, Ret])));

        Assert.Equal("label 9 named by TRIGCELL at 7 (label 1) is not in the script", Assert.Single(read.ScriptDefects));
    }

    /// <summary>
    ///     T27. Label 1 at 10: STATE0 10, SPAWN lang 10 slot 1 at 11, CALL 2 at 20, SPAWN lang 11 slot 1 at 22, CALL 2 at
    ///     31, RET 33; label 2 at 37: SAYAT 1 lang 1 at 37, RET 42. One start reaches the line twice with two occupants.
    ///     Catches: one note per start (the second reach lost).
    /// </summary>
    [Fact]
    public void OneStartReachingALineTwice()
    {
        var read = Read(Script(
            Chunk(1, [State0, .. Spawn(10, 1), .. Call(2), .. Spawn(11, 1), .. Call(2), Ret]),
            Chunk(2, [.. SayAt(1, 0, 1), Ret])));

        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 37, label 2, lang 1, reach 1; slot 1 (SPAWN at 11)]\n"
            + "2. Jauffre: \"First\"  [SAYAT at 37, label 2, lang 1, reach 2; slot 1 (SPAWN at 22)]",
            OblivionMobileConversations.LinesText(Conversation(read, 1)));
        Assert.Equal(
            "speaker by start: start label 1, reach 1: Martin (SPAWN at 11); start label 1, reach 2: Jauffre (SPAWN at 22)",
            read.SpeakerNotes[37]);
    }

    /// <summary>
    ///     T28. The two walkers agree on every label of five scripts (T1, T7, T8, T20, T25): the instruction count, the end
    ///     and the detail of <see cref="OblivionMobileConversations.WalkSummary" /> are what
    ///     <see cref="OblivionMobileLevelStart.DescribeLabel" /> prints. Pinned by hand as well: T7's label 1 executes 7
    ///     CALLs, label 8's skipped CALL, its STATE0 and SAY: 10, and returns. Catches: the walkers drifting in depth, in the
    ///     counting of a skipped CALL, or in the stop rule.
    /// </summary>
    [Fact]
    public void Walkers_AgreeOnEveryLabel()
    {
        OblivionMobileScript[] scripts =
            [CallScript(), DepthScript(), MissingCallScript(), LoadingScript(), NoReturnScript()];
        foreach (var script in scripts)
        {
            foreach (var chunk in script.Chunks)
            {
                var (executed, end, detail) = OblivionMobileConversations.WalkSummary(script, chunk.Label);
                var summary = OblivionMobileLevelStart.DescribeLabel(script, chunk.Label, Lang);
                var tail = executed == 1 ? "1 instruction" : Text(executed) + " instructions";
                if (end == OblivionMobileStartEnd.Stopped)
                {
                    tail += "; then " + detail;
                }

                Assert.True(summary.Text == tail || summary.Text.EndsWith("; " + tail, StringComparison.Ordinal),
                    "label " + Text(chunk.Label) + ": '" + summary.Text + "' does not end with '" + tail + "'");
                Assert.Equal(end == OblivionMobileStartEnd.LoadScript ? detail : null, summary.LoadsScript);
            }
        }

        var (count, how, _) = OblivionMobileConversations.WalkSummary(DepthScript(), 1);
        Assert.Equal(10, count);
        Assert.Equal(OblivionMobileStartEnd.Return, how);
        Assert.Equal((2, OblivionMobileStartEnd.LoadScript, "x.scr"),
            OblivionMobileConversations.WalkSummary(LoadingScript(), 2));
        Assert.Equal((3, OblivionMobileStartEnd.Stopped, "CALL to label 5, which the script lacks"),
            OblivionMobileConversations.WalkSummary(MissingCallScript(), 1));
    }

    /// <summary>
    ///     ONDEATH on both sides of the last slot. Label 1 at 10: SPAWN lang 10 slot 24 at 10, ONDEATH slot
    ///     <paramref name="slot" /> label 2 at 19, STATE0 23, RET 24; label 2 at 28: SAY lang 1 at 28, RET 31. Slot 24
    ///     holds Martin, so label 2 is a death start; slot 25 does not exist: the game faults at the ONDEATH and sets
    ///     no label. Catches: a start for a slot past the table; the limit at 24 or 26.
    /// </summary>
    [Theory]
    [InlineData(24, true)]
    [InlineData(25, false)]
    public void OnDeath_PastTheLastSlot_StartsNothing(int slot, bool starts)
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 24), .. OnDeath((byte)slot, 2), State0, Ret]),
            Chunk(2, [.. Say(1), Ret])));

        if (starts)
        {
            Assert.Equal(2, Assert.Single(read.Conversations).StartLabel);
            Assert.Empty(read.ScriptDefects);
        }
        else
        {
            Assert.Empty(read.Conversations);
            Assert.Equal(
                "start label 1 (level start): ONDEATH at 19 (label 1) on slot 25, past the 25 slots: the game faults there",
                Assert.Single(read.ScriptDefects));
            Assert.Equal("label 2: SAY at 28", Assert.Single(read.UnreachedDialogLines));
        }
    }

    /// <summary>
    ///     One label at 7: STATE0 7, CREDITS 8, SAY lang 7 at 9, STATE0 12, SAY lang 1 at 13, RET 16. The second STATE0
    ///     puts the game back in state 0 (Inferred), so the line after it is drawn. Catches: "not drawn" kept after a
    ///     later STATE0.
    /// </summary>
    [Fact]
    public void State0AfterAPage_DrawsAgain()
    {
        var level = Conversation(Read(Script(Chunk(1, [State0, Credits, .. Say(7), State0, .. Say(1), Ret]))), 1);

        Assert.Equal(
            "1. (page) (no text in force; the game shows an empty string)  [CREDITS at 8, label 1, lang 548; the credits page; the script goes on while it scrolls (Inferred)]\n"
            + "2. (no name): \"Second\"  [SAY at 9, label 1, lang 7; SAY with no colon in the text; not drawn: state 4 after CREDITS at 8; the game waits for FIRE with nothing shown]\n"
            + "3. (no name): \"First\"  [SAY at 13, label 1, lang 1; SAY with no colon in the text]",
            OblivionMobileConversations.LinesText(level));
    }

    /// <summary>
    ///     A slot nothing on the level start's own walk fills, which another start fills. Label 1 at 10: TRIGCELL (0,0)
    ///     action 2 at 10, STATE0 16, SAYAT 1 icon 0 lang 1 at 17, RET 22; label 2 at 26: SPAWN lang 10 slot 1 at 26, RET
    ///     35. Start 2 can run after the STATE0 and before the line. Catches: "and no other start fills" for a slot
    ///     another start fills.
    /// </summary>
    [Fact]
    public void EmptyOnTheLevelStart_FilledByAnotherStart_SaysSo()
    {
        var level = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, .. SayAt(1, 0, 1), Ret]),
            Chunk(2, [.. Spawn(10, 1), Ret]))), 1);

        Assert.Equal(
            "SAYAT at 17 (label 1) on slot 1, which nothing on this walk fills; another start places an actor there (depends on play)",
            Assert.Single(level.Defects));
    }

    /// <summary>
    ///     A seeded slot the level start empties after its STATE0. Label 1 at 10: SPAWN lang 10 slot 1 at 10, TRIGCELL
    ///     (0,0) action 2 at 19, STATE0 25, DESPAWN 1 at 26, RET 28; label 2 at 32: SAYAT 1 icon 0 lang 1 at 32, RET 37.
    ///     Start 2 can run before the DESPAWN, and then Martin speaks. Catches: the empty slot without "depends on play".
    /// </summary>
    [Fact]
    public void EmptiedAfterState0_DependsOnPlay()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. TrigCell(0, 0, 0, 0, 2), State0, .. Despawn(1), Ret]),
            Chunk(2, [.. SayAt(1, 0, 1), Ret])));

        Assert.Equal(
            "speaker: none known: DESPAWN at 26 emptied slot 1 (the game would fault here, Inferred; the level start "
            + "changes slot 1 after STATE0 at 25: depends on play)",
            read.SpeakerNotes[32]);
    }

    /// <summary>
    ///     T15 with a quote in the placed name. Label 1 at 13: TRIGCELL (0,0) action 2 at 13, TRIGCELL (0,1) action 3 at
    ///     19, STATE0 25, RET 26; label 2 at 30: SPAWN inline a"b slot 1 at 30 (12 bytes), RET 42; label 3 at 46: SAYAT 1
    ///     lang 1 at 46, RET 51. Catches: a placed name escaped twice.
    /// </summary>
    [Fact]
    public void PlacedName_IsEscapedOnce()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), .. TrigCell(0, 1, 0, 0, 3), State0, Ret]),
            Chunk(2, [.. SpawnInline("a\"b", 1), Ret]),
            Chunk(3, [.. SayAt(1, 0, 1), Ret])));

        Assert.Equal(
            "1. a\\\"b: \"First\"  [SAYAT at 46, label 3, lang 1; slot 1, empty at level start: placed by start label 2 (the "
            + "action key on cell (0,0)), SPAWN at 30 (depends on play)]",
            OblivionMobileConversations.LinesText(Conversation(read, 3)));
        Assert.Equal("speaker: a\\\"b (placed by start label 2; depends on play)", read.SpeakerNotes[46]);
    }

    /// <summary>
    ///     An ONDEATH on a slot that holds no actor. Label 1 at 13: ONDEATH slot 5 label 2 at 13, TRIGCELL (0,0) action 3 at 17, STATE0 23, RET 24; label 2 at
    ///     28: SAY lang 1 at 28, RET 31; label 3 at 35: SPAWN lang 10 slot 5 at 35, RET 44. Slot 5 is empty when the
    ///     ONDEATH runs and start 3 fills it. Label 1 has no dialog line, so its defect goes to the script's. Catches:
    ///     the defect dropped; the filling start unnamed; the death start dropped with the defect.
    /// </summary>
    [Fact]
    public void OnDeath_OnAnEmptySlot_IsADefectNamingTheFillingStart()
    {
        var read = Read(Script(
            Chunk(1, [.. OnDeath(5, 2), .. TrigCell(0, 0, 0, 0, 3), State0, Ret]),
            Chunk(2, [.. Say(1), Ret]),
            Chunk(3, [.. Spawn(10, 5), Ret])));

        Assert.Equal(
            "start label 1 (level start): ONDEATH at 13 (label 1) on slot 5, which holds no actor as this walk fills the "
            + "slots: the game faults there; start label 3 (the action key on cell (0,0)) fills it (depends on play)",
            Assert.Single(read.ScriptDefects));
        Assert.Equal(
            "the death of slot 5: death label set by ONDEATH at 13 (label 1), set on the level start's walk; when the actor "
            + "in slot 5 dies in combat (hit rolls are random), at most once for that actor (Inferred)",
            OblivionMobileConversations.StartsText(Assert.Single(read.Conversations)));
    }

    /// <summary>
    ///     An event start seeded from a level start that stopped. Label 1 at 10: SPAWN lang 10 slot 1 at 10, TRIGCELL (0,0) action 2 at 19, STATE0 25, CALL 9 (missing) at
    ///     26, RET 28; label 2 at 32: SAYAT 1 lang 1 at 32, RET 37. The level start stops at 26; the event start is
    ///     seeded from the stop and says so. Catches: the stop left unsaid; no seed after a stop.
    /// </summary>
    [Fact]
    public void StoppedLevelStart_SeedsFromItsStop_AndSaysSo()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. TrigCell(0, 0, 0, 0, 2), State0, .. Call(9), Ret]),
            Chunk(2, [.. SayAt(1, 0, 1), Ret])));

        Assert.Equal(
            "1. Martin: \"First\"  [SAYAT at 32, label 2, lang 1; slot 1 as placed at level start (SPAWN at 10); the level "
            + "start's walk stopped at 26]",
            OblivionMobileConversations.LinesText(Conversation(read, 2)));
        Assert.Equal("speaker: Martin (SPAWN at 10, as placed at level start; the level start's walk stopped at 26)",
            read.SpeakerNotes[32]);
    }

    /// <summary>
    ///     One label at 7: TRIGCELL (0,0) action 1 at 7, STATE0 13, SAY lang 1 at 14, RET 17. Label 1 is named by its
    ///     own trigger: one walk, the arming listed after the level start line, and a defect. Catches: a second walk of
    ///     label 1; the arming dropped; no defect.
    /// </summary>
    [Fact]
    public void LabelOneNamedByAnEventOperand_KeepsOneWalk()
    {
        var level = Assert.Single(
            Read(Script(Chunk(1, [.. TrigCell(0, 0, 0, 0, 1), State0, .. Say(1), Ret]))).Conversations);

        Assert.Equal(
            LevelStartLine + "\n"
            + "the action key on cell (0,0): action label of TRIGCELL at 7 (label 1), set on the level start's walk; each "
            + "time the player presses the action key while on this cell; repeatable: its walk leaves its cell set (another "
            + "start may clear it: depends on play)",
            OblivionMobileConversations.StartsText(level));
        Assert.Equal(
            "label 1 also runs as the action key on cell (0,0) (TRIGCELL at 7); its lines are listed as the level start "
            + "sees them, an event run sees the slots as label 1 left them",
            Assert.Single(level.Defects));
        Assert.Equal("once each time the script is loaded", OblivionMobileConversations.RepeatableText(level));
    }

    /// <summary>
    ///     The undo test for a death label. Label 1 at 10: SPAWN lang 10 slot 1 at 10, ONDEATH slot 1 label 2 at 19, SPAWN lang 11
    ///     slot 1 at 23, STATE0 32, RET 33; label 2 at 37: SAY lang 1 at 37, RET 40. The second SPAWN builds a new actor
    ///     with no death label. Catches: a start for the dropped death label.
    /// </summary>
    [Fact]
    public void DeathArmingUndoneByALaterSpawn_StartsNothing()
    {
        var read = Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. OnDeath(1, 2), .. Spawn(11, 1), State0, Ret]),
            Chunk(2, [.. Say(1), Ret])));

        Assert.Empty(read.Conversations);
        Assert.Equal("ONDEATH at 19 (label 1) arms label 2, and the same walk undoes it at 23: no start",
            Assert.Single(read.ScriptDefects));
        Assert.Equal("label 2: SAY at 37", Assert.Single(read.UnreachedDialogLines));
    }

    /// <summary>
    ///     The other ranges of a start operand. One label at 7: SPAWN lang 10 slot 1 at 7, ONDEATH slot 1 label 0 at 16, GENLEVEL row 1
    ///     action 200 enter 0 at 20, TRIGCELL (0,0) enter 0 leave 200 action 0 at 24, STATE0 30, RET 31. Catches: a
    ///     death label 0 or a GENLEVEL value above 127 taken silently; "enters" printed for a leave value.
    /// </summary>
    [Fact]
    public void DeathGenLevelAndLeaveValues_OutOfRange_AreScriptDefects()
    {
        var read = Read(Script(Chunk(1,
        [
            .. Spawn(10, 1), .. OnDeath(1, 0), .. GenLevel(1, 200, 0), .. TrigCell(0, 0, 0, 200, 0), State0, Ret
        ])));

        Assert.Empty(read.Conversations);
        Assert.Equal(RangeDefects, read.ScriptDefects);
    }

    /// <summary>
    ///     "Can run again" is a fixed point. Four labels, header 13. Label 1 at 16:
    ///     TRIGCELL (0,0) action 2 at 16, TRIGCELL (0,1) action 4 at 22, STATE0 28, RET 29; label 2 (A) at 33:
    ///     TRIGCELLCLR (0,0) at 33, TRIGCELL (1,1) action 3 at 36, SAY lang 1 at 42, RET 45; label 3 (B) at 49:
    ///     TRIGCELLCLR (1,1) at 49, SAY lang 7 at 52, RET 55; label 4 (C) at 59: TRIGCELL (0,0) action 2 at 59, RET 65.
    ///     A clears its own cell but is armed on the walks of two starts (1 and C), so A can run again; B clears its own
    ///     cell and is armed by A only. Control: with the one-level rule (a start counts only by its own lines) B reads
    ///     "once per load of the script", since A's own line is "once". Catches: the one-level rule.
    /// </summary>
    [Fact]
    public void CanRunAgain_IsAFixedPoint()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), .. TrigCell(0, 1, 0, 0, 4), State0, Ret]),
            Chunk(2, [.. TrigCellClear(0, 0), .. TrigCell(1, 1, 0, 0, 3), .. Say(1), Ret]),
            Chunk(3, [.. TrigCellClear(1, 1), .. Say(7), Ret]),
            Chunk(4, [.. TrigCell(0, 0, 0, 0, 2), Ret])));

        Assert.Equal("once each time it is armed: armed on the walks of 2 starts (depends on play)",
            OblivionMobileConversations.RepeatableText(Conversation(read, 2)));
        var b = Conversation(read, 3);
        Assert.Equal("once each time it is armed: start label 2 can run again (depends on play)",
            OblivionMobileConversations.RepeatableText(b));
        Assert.EndsWith("; armed again each time start label 2 (the action key on cell (0,0)) runs (depends on play)",
            OblivionMobileConversations.StartsText(b), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The fixed point needs a second pass when a start's only armer has a higher label. Four labels, header 13.
    ///     Label 1 at 16: TRIGCELL (0,0) action 3 at 16, TRIGCELL (0,1) action 4 at 22, STATE0 28, RET 29; label 2 (B) at
    ///     33: TRIGCELLCLR (1,1) at 33, SAY lang 7 at 36, RET 39; label 3 (A) at 43: TRIGCELLCLR (0,0) at 43, TRIGCELL
    ///     (1,1) action 2 at 46, SAY lang 1 at 52, RET 55; label 4 (C) at 59: TRIGCELL (0,0) action 3 at 59, RET 65. A
    ///     enters the set in the first pass, after B was looked at; B enters in the second. Catches: one pass only.
    /// </summary>
    [Fact]
    public void CanRunAgain_FixedPoint_TakesASecondPass()
    {
        var read = Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 3), .. TrigCell(0, 1, 0, 0, 4), State0, Ret]),
            Chunk(2, [.. TrigCellClear(1, 1), .. Say(7), Ret]),
            Chunk(3, [.. TrigCellClear(0, 0), .. TrigCell(1, 1, 0, 0, 2), .. Say(1), Ret]),
            Chunk(4, [.. TrigCell(0, 0, 0, 0, 3), Ret])));

        Assert.Equal("once each time it is armed: armed on the walks of 2 starts (depends on play)",
            OblivionMobileConversations.RepeatableText(Conversation(read, 3)));
        var b = Conversation(read, 2);
        Assert.Equal("once each time it is armed: start label 3 can run again (depends on play)",
            OblivionMobileConversations.RepeatableText(b));
        Assert.EndsWith("; armed again each time start label 3 (the action key on cell (0,0)) runs (depends on play)",
            OblivionMobileConversations.StartsText(b), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A death start armed by a start that can run again. Label 1 at 13: TRIGCELL (0,0) action 2 at 13, STATE0 19,
    ///     RET 20; label 2 at 24: SPAWN lang 10 slot 1 at 24, ONDEATH slot 1 label 3 at 33, RET 37; label 3 at 41: SAY
    ///     lang 1 at 41, RET 44. Label 2 never clears (0,0), so each run places a new Martin and arms his death again.
    ///     Catches: "once per load of the script" for a death start its arming start re-arms; the re-arming words
    ///     left off a line that is not a trigger's.
    /// </summary>
    [Fact]
    public void DeathStart_ArmedByARepeatableStart_IsOnceEachTimeArmed()
    {
        var death = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. Spawn(10, 1), .. OnDeath(1, 3), Ret]),
            Chunk(3, [.. Say(1), Ret]))), 3);

        Assert.Equal(
            "the death of slot 1: death label set by ONDEATH at 33 (label 2), set on the walk of start label 2 (the "
            + "action key on cell (0,0)); when the actor in slot 1 dies in combat (hit rolls are random), at most once "
            + "for that actor (Inferred); armed again each time start label 2 (the action key on cell (0,0)) runs "
            + "(depends on play)",
            OblivionMobileConversations.StartsText(death));
        Assert.Equal("once each time it is armed: start label 2 can run again (depends on play)",
            OblivionMobileConversations.RepeatableText(death));
    }

    /// <summary>
    ///     A generated start whose walk ends at LOADSCR. Label 1 at 10: GENLEVEL row 1 action 2 enter 0 at 10, STATE0 14,
    ///     RET 15; label 2 at 19: SAY lang 1 at 19, LOADSCR "/x.scr" at 22 (8 bytes), RET 30. Every run of label 2
    ///     reaches the LOADSCR, which replaces the script. Control: with "not known" tested before the LOADSCR end, this
    ///     start reads "not known". Catches: "whether it repeats is not known" on the Starts line of a start that leaves
    ///     the script.
    /// </summary>
    [Fact]
    public void GeneratedStartEndingInLoadscr_IsOncePerLoad()
    {
        var two = Conversation(Read(Script(
            Chunk(1, [.. GenLevel(1, 2, 0), State0, Ret]),
            Chunk(2, [.. Say(1), .. LoadScript("/x.scr"), Ret]))), 2);

        Assert.Equal(
            "the action key at a random level's entrance: GENLEVEL action label at 10 (label 1), set on the level "
            + "start's walk; each time the player presses the action key at the entrance the generator places; once "
            + "per load of the script: its walk loads x.scr",
            OblivionMobileConversations.StartsText(two));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(two));
        Assert.Equal(OblivionMobileRepeat.No, two.Repeat);
    }

    /// <summary>
    ///     A death start whose own walk ends at LOADSCR, armed by a start that can run again. Label 1 at 13: TRIGCELL
    ///     (0,0) action 2 at 13, STATE0 19, RET 20; label 2 at 24: SPAWN lang 10 slot 1 at 24, ONDEATH slot 1 label 3
    ///     at 33, RET 37; label 3 at 41: SAY lang 1 at 41, LOADSCR "/x.scr" at 44 (8 bytes), RET 52. Start 3 leaves
    ///     the script the first time it runs, so its line gets no re-arming words. Catches: the re-arming words on a
    ///     line that is not a trigger's when its start loads another script.
    /// </summary>
    [Fact]
    public void DeathStartEndingInLoadscr_GetsNoReArmingWords()
    {
        var death = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. Spawn(10, 1), .. OnDeath(1, 3), Ret]),
            Chunk(3, [.. Say(1), .. LoadScript("/x.scr"), Ret]))), 3);

        Assert.Equal(
            "the death of slot 1: death label set by ONDEATH at 33 (label 2), set on the walk of start label 2 (the "
            + "action key on cell (0,0)); when the actor in slot 1 dies in combat (hit rolls are random), at most once "
            + "for that actor (Inferred)",
            OblivionMobileConversations.StartsText(death));
        Assert.Equal("once per load of the script", OblivionMobileConversations.RepeatableText(death));
    }

    /// <summary>
    ///     An event start whose walk stops. Label 1 at 10: TRIGCELL (0,0) action 2 at 10, STATE0 16, RET 17; label 2 at
    ///     21: TRIGCELLCLR (0,0) at 21, SAY lang 1 at 24, CALL 9 (missing) at 27, RET 29. What the game does after the
    ///     stop is not walked. Control: without the stopped-walk test the start reads "once per load of the script" (its
    ///     walk clears its one cell). Catches: a value taken from the part of a walk before its stop.
    /// </summary>
    [Fact]
    public void EventStartWhoseWalkStops_IsNotKnown()
    {
        var two = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. TrigCellClear(0, 0), .. Say(1), .. Call(9), Ret]))), 2);

        Assert.Equal("stopped: CALL at 27 (label 2) to label 9, which the script lacks", two.End);
        Assert.Equal("not known", OblivionMobileConversations.RepeatableText(two));
        Assert.EndsWith("; not known: its walk stops at 27", OblivionMobileConversations.StartsText(two),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A start armed by a start whose walk stops. Label 1 at 13: TRIGCELL (0,0) action 2 at 13, STATE0 19, RET
    ///     20; label 2 at 24: TRIGCELLCLR (0,0) at 24, TRIGCELL (1,1) action 3 at 27, CALL 9 (missing) at 33, RET
    ///     35; label 3 at 39: TRIGCELLCLR (1,1) at 39, SAY lang 1 at 42, RET 45. Whether start 2 can run again is
    ///     not known, so it counts as one that can. Control: counted by the part walked (its cell cleared), start 3
    ///     reads "once per load of the script".
    /// </summary>
    [Fact]
    public void StartArmedByAStoppedStart_IsOnceEachTimeArmed()
    {
        var three = Conversation(Read(Script(
            Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. TrigCellClear(0, 0), .. TrigCell(1, 1, 0, 0, 3), .. Call(9), Ret]),
            Chunk(3, [.. TrigCellClear(1, 1), .. Say(1), Ret]))), 3);

        Assert.Equal("once each time it is armed: start label 2 can run again (depends on play)",
            OblivionMobileConversations.RepeatableText(three));
        Assert.EndsWith(
            "; armed again each time start label 2 (the action key on cell (0,0)) runs (depends on play)",
            OblivionMobileConversations.StartsText(three), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A death label set on two actors. Label 1 at 10: SPAWN lang 10 slot 1 at 10, SPAWN lang 11 slot 2 at 19,
    ///     ONDEATH slot 1 label 2 at 28, ONDEATH slot 2 label 2 at 32, STATE0 36, RET 37; label 2 at 41: SAY lang 1 at 41,
    ///     RET 44. Label 2 runs once for each actor's death. Control: with one ONDEATH it reads "once per load of the
    ///     script". Catches: a death start counted by its arming starts only.
    /// </summary>
    [Fact]
    public void DeathLabelOnTwoActors_IsOnceEachTimeArmed()
    {
        var death = Conversation(Read(Script(
            Chunk(1, [.. Spawn(10, 1), .. Spawn(11, 2), .. OnDeath(1, 2), .. OnDeath(2, 2), State0, Ret]),
            Chunk(2, [.. Say(1), Ret]))), 2);

        Assert.Equal(2, death.Starts.Count);
        Assert.Equal(
            "the death of slot 2: death label set by ONDEATH at 32 (label 1), set on the level start's walk; when the "
            + "actor in slot 2 dies in combat (hit rolls are random), at most once for that actor (Inferred)",
            death.Starts[1].Text);
        Assert.Equal("once each time it is armed: set on the deaths of 2 actors (depends on play)",
            OblivionMobileConversations.RepeatableText(death));
    }

    /// <summary>
    ///     B11. One label at 7: STATE0 7, SAY lang 1 at 8, then <paramref name="despawns" /> DESPAWN 25 (2 bytes each
    ///     from 11), RET. Each DESPAWN of slot 25 records one defect. With 4,096 the RET at 11 + 8,192 = 8203 ends the
    ///     walk; with 4,097 the walk holds more than 4,096 records when it reaches the RET and stops there. Catches: no
    ///     bound; a bound off by one.
    /// </summary>
    [Theory]
    [InlineData(4096)]
    [InlineData(4097)]
    public void Bound_WalkRecords(int despawns)
    {
        var code = new List<byte> { State0 };
        code.AddRange(Say(1));
        for (var i = 0; i < despawns; i++)
        {
            code.AddRange(Despawn(25));
        }

        code.Add(Ret);
        var level = Conversation(Read(Script(Chunk(1, [.. code]))), 1);

        Assert.Equal(
            despawns == OblivionMobileConversations.MaximumWalkRecords
                ? "returns: RET at 8203 (label 1)"
                : "stopped: more than 4,096 records (armings, slot changes, SPAWNs and defects)",
            level.End);
    }

    /// <summary>
    ///     B0. One label at 7: <paramref name="states" /> STATE0, then RET. Every popped instruction is a step, the RET
    ///     included: 99,999 STATE0 and the RET are 100,000 steps and the walk returns at 7 + 99,999 = 100006; with 100,000
    ///     STATE0 the RET is step 100,001 and the walk stops. The walk has no dialog line, so its defect goes to the script.
    ///     Catches: no step bound; a bound off by one; the RET not counted as a step (the level start's walk counts it).
    /// </summary>
    [Theory]
    [InlineData(99_999)]
    [InlineData(100_000)]
    public void Bound_Steps(int states)
    {
        var code = new List<byte>(states + 1);
        for (var i = 0; i < states; i++)
        {
            code.Add(State0);
        }

        code.Add(Ret);
        var script = Script(Chunk(1, [.. code]));

        var read = Read(script);
        var (_, end, detail) = OblivionMobileConversations.WalkSummary(script, 1);

        Assert.Empty(read.Conversations);
        if (states < OblivionMobileConversations.MaximumSteps)
        {
            Assert.Empty(read.ScriptDefects);
            Assert.Equal(OblivionMobileStartEnd.Return, end);
        }
        else
        {
            Assert.Equal("start label 1 (level start): the walk stops: more than 100,000 instructions",
                Assert.Single(read.ScriptDefects));
            Assert.Equal("more than 100,000 instructions", detail);
        }
    }

    /// <summary>
    ///     B1. Label 1 at 10: TRIGCELL (0,0) action 2 at 10, STATE0 16, RET 17; label 2 at 21: <paramref name="clears" />
    ///     TRIGCELLCLR (5,5), SAY lang 1, RET. 10,000 writes are recorded and leave (0,0) set; 10,001 are past the bound.
    ///     Catches: no bound; a bound off by one.
    /// </summary>
    [Theory]
    [InlineData(10_000)]
    [InlineData(10_001)]
    public void Bound_CellWrites(int clears)
    {
        var code = new List<byte>();
        for (var i = 0; i < clears; i++)
        {
            code.AddRange(TrigCellClear(5, 5));
        }

        code.AddRange(Say(1));
        code.Add(Ret);
        var two = Conversation(Read(Script(Chunk(1, [.. TrigCell(0, 0, 0, 0, 2), State0, Ret]), Chunk(2, [.. code]))), 2);

        var expected = clears == OblivionMobileConversations.MaximumCellWrites
            ? "; repeatable: its walk leaves its cell set (another start may clear it: depends on play)"
            : "; not computed: its walk writes more than 10,000 cells";
        Assert.EndsWith(expected, OblivionMobileConversations.StartsText(two), StringComparison.Ordinal);
    }

    /// <summary>
    ///     B2. Label 1 at 10: TRIGRECT action 2 over (0,0)..(15,255), 16 x 256 = 4,096 cells, or (0,0)..(16,240), 17 x 241
    ///     = 4,097, at 10; STATE0 18, RET 19; label 2 at 23: SAY lang 1, RET. Catches: a bound off by one.
    /// </summary>
    [Theory]
    [InlineData(15, 255, true)]
    [InlineData(16, 240, false)]
    public void Bound_SpanCells(int firstTo, int secondTo, bool computed)
    {
        var two = Conversation(Read(Script(
            Chunk(1, [.. TrigRect(0, 0, (byte)firstTo, (byte)secondTo, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. Say(1), Ret]))), 2);

        var expected = computed
            ? "; repeatable: its walk leaves its 4096 cells set (another start may clear them: depends on play)"
            : "; not computed: the span holds more than 4,096 cells";
        Assert.EndsWith(expected, OblivionMobileConversations.StartsText(two), StringComparison.Ordinal);
        Assert.Equal(computed ? "yes" : "not known", OblivionMobileConversations.RepeatableText(two));
    }

    /// <summary>
    ///     B3. Label 1: TRIGRECT (0,0)..(15,255) action 2 (4,096 cells), STATE0, RET; label 2: <paramref name="clears" />
    ///     TRIGCELLCLR (200,200), SAY lang 1, RET. 4,096 x 244 = 999,424 cell tests fit the budget of 1,000,000; 4,096 x 245
    ///     = 1,003,520 do not. The undo test of label 1's walk costs nothing (no write follows the arming). Catches: no
    ///     budget; a budget charged per write instead of per cell.
    /// </summary>
    [Theory]
    [InlineData(244, true)]
    [InlineData(245, false)]
    public void Bound_RepeatCellTests(int clears, bool computed)
    {
        var code = new List<byte>();
        for (var i = 0; i < clears; i++)
        {
            code.AddRange(TrigCellClear(200, 200));
        }

        code.AddRange(Say(1));
        code.Add(Ret);
        var two = Conversation(Read(Script(
            Chunk(1, [.. TrigRect(0, 0, 15, 255, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. code]))), 2);

        var expected = computed
            ? "; repeatable: its walk leaves its 4096 cells set (another start may clear them: depends on play)"
            : "; not computed: the script's trigger writes exceed the budget";
        Assert.EndsWith(expected, OblivionMobileConversations.StartsText(two), StringComparison.Ordinal);
    }

    /// <summary>
    ///     B4. Label 1 at 10: TRIGRECT (0,0)..(0,19) action 2 (20 cells) at 10, STATE0 18, RET 19; label 2 at 23:
    ///     TRIGRECTCLR (0,<paramref name="clearFrom" />)..(0,19) at 23, SAY lang 1 at 28, RET 31. Clearing from 16 leaves
    ///     16 cells, (0,0) to (0,15), all named; from 17, 17 cells: 16 named, then ", and 1 more". Catches: no cut; a cut
    ///     off by one.
    /// </summary>
    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    public void Bound_ListedCells(int clearFrom)
    {
        var two = Conversation(Read(Script(
            Chunk(1, [.. TrigRect(0, 0, 0, 19, 0, 0, 2), State0, Ret]),
            Chunk(2, [.. TrigRectClear(0, (byte)clearFrom, 0, 19), .. Say(1), Ret]))), 2);

        var cells = string.Join(", ", Enumerable.Range(0, 16).Select(static j => "(0," + Text(j) + ")"));
        var more = clearFrom == 17 ? ", and 1 more" : string.Empty;
        Assert.EndsWith(
            "; repeatable on " + Text(clearFrom) + " of 20 cells, " + cells + more
            + ": its walk clears the others (TRIGRECTCLR at 23)",
            OblivionMobileConversations.StartsText(two), StringComparison.Ordinal);
    }

    /// <summary>
    ///     B5. Label 1: <paramref name="armings" /> TRIGCELL (0,k) action 2, STATE0, RET; label 2: SAY lang 1, RET. 32 lines
    ///     print whole; 33 print 32 and "and 1 more armings". Catches: no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    public void Bound_ArmingsListed(int armings)
    {
        var code = new List<byte>();
        for (var k = 0; k < armings; k++)
        {
            code.AddRange(TrigCell(0, (byte)k, 0, 0, 2));
        }

        code.Add(State0);
        code.Add(Ret);
        var two = Conversation(Read(Script(Chunk(1, [.. code]), Chunk(2, [.. Say(1), Ret]))), 2);

        var lines = OblivionMobileConversations.StartsText(two).Split('\n');
        Assert.Equal(armings, two.Starts.Count);
        if (armings == OblivionMobileConversations.MaximumArmingsListed)
        {
            Assert.Equal(32, lines.Length);
        }
        else
        {
            Assert.Equal(33, lines.Length);
            Assert.Equal("and 1 more armings", lines[^1]);
        }
    }

    /// <summary>
    ///     B6. Label 1: TRIGCELL (0,k) action k + 2 for k from 0 to <paramref name="placers" /> (the last one arms the
    ///     speaking label Z = placers + 2), STATE0, RET; labels 2 to placers + 1: SPAWN inline "A" + label, slot 1, RET;
    ///     label Z: SAYAT 1 lang 1, RET. Slot 1 is empty at level start and every other start places someone there: 8
    ///     placements print whole, 9 print 8 and ", and 1 more starts". Catches: no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void Bound_Changers(int placers)
    {
        var speaking = (byte)(placers + 2);
        var level = new List<byte>();
        for (var k = 0; k <= placers; k++)
        {
            level.AddRange(TrigCell(0, (byte)k, 0, 0, (byte)(k + 2)));
        }

        level.Add(State0);
        level.Add(Ret);
        var chunks = new List<(byte Id, byte[] Code)> { Chunk(1, [.. level]) };
        for (var label = 2; label <= placers + 1; label++)
        {
            chunks.Add(Chunk((byte)label, [.. SpawnInline("A" + Text(label), 1), Ret]));
        }

        chunks.Add(Chunk(speaking, [.. SayAt(1, 0, 1), Ret]));
        var line = OblivionMobileConversations.LinesText(Conversation(Read(Script([.. chunks])), speaking));

        var named = Math.Min(placers, OblivionMobileConversations.MaximumChangers);
        Assert.Equal(named, line.Split("SPAWN at ").Length - 1);
        Assert.Equal(placers > 8, line.Contains(", and 1 more starts (depends on play)", StringComparison.Ordinal));
        Assert.EndsWith(" (depends on play)]", line, StringComparison.Ordinal);
    }

    /// <summary>
    ///     B7. One label: STATE0, <paramref name="lines" /> SAYAT 3 lang 1, RET: each line is a defect. 100 print whole; 101
    ///     print 100 and "and 1 more defects". Catches: no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public void Bound_Defects(int lines)
    {
        var code = new List<byte> { State0 };
        for (var i = 0; i < lines; i++)
        {
            code.AddRange(SayAt(3, 0, 1));
        }

        code.Add(Ret);
        var level = Conversation(Read(Script(Chunk(1, [.. code]))), 1);

        if (lines == OblivionMobileConversations.MaximumDefects)
        {
            Assert.Equal(100, level.Defects.Count);
        }
        else
        {
            Assert.Equal(101, level.Defects.Count);
            Assert.Equal("and 1 more defects", level.Defects[^1]);
        }
    }

    /// <summary>
    ///     B8. One label: <paramref name="values" /> TRIGCELL (0,k) enter 200, STATE0, RET: each a range defect of its own
    ///     offset. 100 print whole; 101 print 100 and "and 1 more defects". Catches: no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    public void Bound_ScriptDefects(int values)
    {
        var code = new List<byte>();
        for (var k = 0; k < values; k++)
        {
            code.AddRange(TrigCell(0, (byte)k, 200, 0, 0));
        }

        code.Add(State0);
        code.Add(Ret);
        var read = Read(Script(Chunk(1, [.. code])));

        if (values == OblivionMobileConversations.MaximumScriptDefects)
        {
            Assert.Equal(100, read.ScriptDefects.Count);
        }
        else
        {
            Assert.Equal(101, read.ScriptDefects.Count);
            Assert.Equal("and 1 more defects", read.ScriptDefects[^1]);
        }
    }

    /// <summary>
    ///     B9. Label 1: STATE0, RET; label 2 (named by nothing): <paramref name="says" /> SAY lang 1, RET. 64 name every
    ///     line; 65 name 64 and ", and 1 more". Catches: no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(64)]
    [InlineData(65)]
    public void Bound_UnreachedLines(int says)
    {
        var code = new List<byte>();
        for (var i = 0; i < says; i++)
        {
            code.AddRange(Say(1));
        }

        code.Add(Ret);
        var unreached = Assert.Single(Read(Script(Chunk(1, State0, Ret), Chunk(2, [.. code]))).UnreachedDialogLines);

        Assert.Equal(Math.Min(says, OblivionMobileConversations.MaximumUnreachedLines),
            unreached.Split("SAY at ").Length - 1);
        Assert.Equal(says > 64, unreached.EndsWith(", and 1 more", StringComparison.Ordinal));
    }

    /// <summary>
    ///     B10. Label 1: TRIGCELL (0,k) enter k + 2 for k below <paramref name="starts" />, STATE0, RET; labels 2 to starts +
    ///     1: SPAWN inline "B" + label slot 1, CALL Z, RET; label Z = starts + 2 (reached only by CALL): SAYAT 1 lang 1, RET.
    ///     Each start reaches Z's line with its own speaker: 4 entries print whole, 5 print 4 and "; and 1 more". Catches:
    ///     no cut; a cut off by one.
    /// </summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void Bound_SpeakerEntries(int starts)
    {
        var z = (byte)(starts + 2);
        var level = new List<byte>();
        for (var k = 0; k < starts; k++)
        {
            level.AddRange(TrigCell(0, (byte)k, (byte)(k + 2), 0, 0));
        }

        level.Add(State0);
        level.Add(Ret);
        var chunks = new List<(byte Id, byte[] Code)> { Chunk(1, [.. level]) };
        for (var label = 2; label <= starts + 1; label++)
        {
            chunks.Add(Chunk((byte)label, [.. SpawnInline("B" + Text(label), 1), .. Call(z), Ret]));
        }

        chunks.Add(Chunk(z, [.. SayAt(1, 0, 1), Ret]));
        var script = Script([.. chunks]);
        var sayAt = script.FindChunk(z)!.Offset;

        var note = Read(script).SpeakerNotes[sayAt];

        Assert.StartsWith("speaker by start: start label 2: B2 (SPAWN at ", note, StringComparison.Ordinal);
        Assert.Equal(Math.Min(starts, OblivionMobileConversations.MaximumSpeakerEntries),
            note.Split("start label ").Length - 1);
        Assert.Equal(starts > 4, note.EndsWith("; and 1 more", StringComparison.Ordinal));
    }
}
