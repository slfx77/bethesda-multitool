using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for <see cref="OblivionMobileScriptListing" />: scripts built with
///     <see cref="OblivionMobileScriptBytes" />, every expected line worked by hand from those bytes. Layout of a
///     one-label script (the helper's): 1 count byte, one 3-byte table entry, the 3-byte marker, so label 1 sits at byte 7.
///     A line is the offset right-aligned in 7 columns, two spaces, the mnemonic left-aligned in 13 columns, the operands
///     joined by ", ", then "  ; " and the notes; a line without operands carries the bare mnemonic.
/// </summary>
public sealed class OblivionMobileScriptListingTests
{
    /// <summary>
    ///     Worked example 3 of the design. Header 1 + 3 x 3 = 10 bytes, no definitions: label 1 at 13 (TRIGRECT 8 bytes at
    ///     13, CALL 2 at 21, RET at 23: 11 bytes), label 2 at 24 + 3 = 27 (MSG 6 at 27, RET at 33: 7 bytes), label 3 at
    ///     34 + 3 = 37 (SAYAT 7 at 37: word 0x0002 inline "Hi"; WAIT 3 at 44; RET at 47: 11 bytes); 48 bytes. 0xF19E is
    ///     lang 0x19E = 414, "Champion" in the helper's table. Label 2 is named first by the TRIGRECT at 13, then the CALL at
    ///     21 (file order of the naming instruction).
    /// </summary>
    private static readonly string[] DemoBody =
    [
        "label 1 at 13, 11 bytes; entry: the loader calls label 1",
        "     13  TRIGRECT     cells=(10,10)..(10,12), enter=label 2, leave=none (255), action=label 3",
        "     21  CALL         label 2",
        "     23  RET",
        "label 2 at 27, 7 bytes; enter label of TRIGRECT at 13; called by CALL at 21",
        "     27  MSG          text=lang 414 \"Champion\", seconds=3, color=1 (white), position=0 (bottom line, centered)",
        "     33  RET",
        "label 3 at 37, 11 bytes; action label of TRIGRECT at 13",
        "     37  SAYAT        slot=1, icon=0 (none), text=\"Hi\"  ; speaker: none known: nothing on its walk or at level start fills slot 1 (the game would fault here, Inferred)",
        "     44  WAIT         ms=2000",
        "     47  RET"
    ];

    /// <summary>
    ///     SETATTR keys at 7: key 7 (u16 200) 5 bytes, key 3 (9) 4 bytes at 12, key 1 (no argument) 3 bytes at 16, key 11
    ///     (5) 4 bytes at 19, key 14 (u16 0) 5 bytes at 23, key 16 (no argument) 3 bytes at 28, RET at 31.
    /// </summary>
    private static readonly string[] SetAttrBody =
    [
        "label 1 at 7, 25 bytes; entry: the loader calls label 1",
        "      7  SETATTR      slot=2, Speed (key 7)=200",
        "     12  SETATTR      slot=2, Strength (key 3)=9",
        "     16  SETATTR      slot=2, key 1 (no argument)",
        "     19  SETATTR      slot=2, key 11=5 (read and ignored)",
        "     23  SETATTR      slot=2, DetectionRange (key 14)=0 (becomes 300)",
        "     28  SETATTR      slot=2, key 16 (no argument)",
        "     31  RET"
    ];

    /// <summary>
    ///     The dead-byte shape of l04_4b.scr at 7: MSGCLR 7, RET 8, then ERR0 9, SETCOLLIDE 1 at 10 (2 bytes), MSGCLR 12,
    ///     RET 13; the chunk is 7 bytes with 5 dead, so 7 + 7 - 5 = 9 is the first unreachable byte.
    /// </summary>
    private static readonly string[] DeadBody =
    [
        "label 1 at 7, 7 bytes; entry: the loader calls label 1",
        "      7  MSGCLR",
        "      8  RET",
        "      9  ERR0  ; unreachable: after this label's RET",
        "     10  SETCOLLIDE   collide=1  ; unreachable: after this label's RET",
        "     12  MSGCLR  ; unreachable: after this label's RET",
        "     13  RET  ; unreachable: after this label's RET"
    ];

    /// <summary>
    ///     Three labels: label 1 a lone MSGCLR (no RET) at 13, label 2 empty at 17 (its marker at 14 follows label 1's one
    ///     byte), label 3 a lone RET at 20; header 1 + 3 x 3 = 10, 21 bytes.
    /// </summary>
    private static readonly string[] EdgeBody =
    [
        "label 1 at 13, 1 byte; entry: the loader calls label 1; no RET at its end",
        "     13  MSGCLR",
        "label 2 at 17, 0 bytes; not named by any operand of this script; no RET at its end",
        "label 3 at 20, 1 byte; not named by any operand of this script",
        "     20  RET"
    ];

    /// <summary>BINDKEY 4 with label 1 at 7, BINDKEY 5 at 10 (its second byte 2), RET at 13.</summary>
    private static readonly string[] BindKeyBody =
    [
        "label 1 at 7, 7 bytes; entry: the loader calls label 1; key label set by BINDKEY at 7",
        "      7  BINDKEY      key=4 (game action FIRE), label 1",
        "     10  BINDKEY      key=5 (binds nothing), next=2  ; the engine reads no second byte here and runs 2 as the next opcode",
        "     13  RET"
    ];

    /// <summary>
    ///     The three block lines of <c>Blocks_PrintOneLineEach</c>, at 4, 14 and 26: the fields in ascending key order under
    ///     the audited labels in PascalCase (kind 0 key 7 is Speed, a u16 300; kind 1 key 5 is read by no build, 0xFF0080 =
    ///     16,711,808); the shop pairs (1, 2) and (3, 4) by the shop's categories (1 armor; 3 throws on the Buy page), with no
    ///     item name (this context has no startup.scr).
    /// </summary>
    private static readonly string[] BlockLines =
    [
        "block at 4: kind 0 (Actor Template): Slot=3; Level=5; Speed=300 (world units per second)",
        "block at 14: kind 1 (Armor): Row=2; Name=lang 414 \"Champion\"; Key5=16711808 (not read by any build)",
        "block at 26: kind 7 (Shop Stock): PairCount=2; CategoryItem=(1 armor, 2), (3: the Buy page throws, 4)"
    ];

    /// <summary>The six PLACELOOT lines of <c>PlaceLoot_SaysWhatEachRowGives</c>, cells (0,0) to (0,5).</summary>
    private static readonly string[] PlaceLootLines =
    [
        "     41  PLACELOOT    pickup=1 (gives 50 Gold), cell=(0,0)",
        "     45  PLACELOOT    pickup=2 (gives Iron Shield), cell=(0,1)",
        "     49  PLACELOOT    pickup=3 (gives Iron Sword), cell=(0,2)",
        "     53  PLACELOOT    pickup=4 (gives potion row 9), cell=(0,3)",
        "     57  PLACELOOT    pickup=5 (its row gives nothing), cell=(0,4)",
        "     61  PLACELOOT    pickup=6 (this script defines no row 6), cell=(0,5)"
    ];

    /// <summary>
    ///     The lines of <c>Glosses_FollowTheReadings</c>. Label 1 is named by the TRIGCELL's action at 65 (its enter 3 names
    ///     a label the script lacks; its leave 254 names none).
    /// </summary>
    private static readonly string[] GlossBody =
    [
        "label 1 at 7, 83 bytes; entry: the loader calls label 1; action label of TRIGCELL at 65",
        "      7  HEADICON     slot=1, icon=1 (sprite 203 over backdrop 202 of the actor's atlas)",
        "     10  HEADICON     slot=1, icon=4 (backdrop 202 only)",
        "     13  HEADICON     slot=1, icon=5 (no change)",
        "     16  SPRANIM      slot=1, animation=0 (no walk, no target)",
        "     19  SPRANIM      slot=1, animation=5",
        "     22  SPRANIM      slot=1, animation=7 (the player's bow shot)",
        "     25  SPRANIM      slot=1, animation=8 (past the 8-entry table)",
        "     28  MSG          text=\"\", seconds=2, color=2 (red), position=1 (bottom line, centered, blinking)",
        "     34  MSG          text=\"\", seconds=0, color=6 (black), position=4 (bottom line, left edge)",
        "     40  WALKTO       slot=1, mode=0 (y first), x=16, y=32",
        "     47  WALKTO       slot=1, mode=2 (x first), x=16, y=32",
        "     54  SETBLOCK     cell=(3,4), solid=1 (solid)",
        "     58  SETBLOCK     cell=(3,4), solid=0 (open)",
        "     62  LOADLANG     file=\"\" (ignored), table=0 (primary)",
        "     65  TRIGCELL     cell=(1,2), enter=label 3 (not in this script), leave=254 (clears the message), action=label 1",
        "     71  MSG          text=\"\", seconds=0, color=3 (blue), position=2 (bottom line, scrolls in from the left)",
        "     77  MSG          text=\"\", seconds=0, color=4 (yellow), position=3 (bottom line, scrolls in from the right)",
        "     83  MSG          text=\"\", seconds=0, color=5 (green), position=0 (bottom line, centered)",
        "     89  RET"
    ];

    private static readonly OblivionMobileActorTemplate[] NoTemplates = [];

    private static readonly string[] NoTables = [];

    private static readonly string[] TextTables = ["lang_0.txt", "lang_3.txt"];

    private static readonly string[] MixedTables = ["lang_0.dat", "lang.dat"];

    private static readonly string[] SingleTable = ["lang.dat"];

    /// <summary>The STATE0, the two SPAWNs and the RET of <c>SpeakerNotes_OnlyOnSayAndSayAt</c>'s script.</summary>
    private static readonly int[] NoteFreeOffsets = [7, 8, 17, 41];

    private static OblivionMobileListingContext Context(
        OblivionMobileInterpreter interpreter = OblivionMobileInterpreter.English20060714,
        Func<int, string?>? text = null,
        OblivionMobileScript? startup = null)
    {
        IReadOnlyList<OblivionMobileActorTemplate> templates = NoTemplates;
        if (startup is not null)
        {
            templates = OblivionMobileActorTemplates.Read(startup);
        }

        Func<int, string?> lookup = text ?? OblivionMobileScriptBytes.Lang;
        return new OblivionMobileListingContext(interpreter, lookup, "test tables", templates, startup, lookup);
    }

    private static OblivionMobileScript OneLabel(params byte[] code)
    {
        return OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, code)]), "test.scr");
    }

    /// <summary>The label and instruction lines, header and block lines dropped.</summary>
    private static string[] Body(OblivionMobileScript script, OblivionMobileListingContext context)
    {
        return
        [
            .. OblivionMobileScriptListing.Lines(script, context)
                .Where(static line => line.Kind is OblivionMobileListingLineKind.Label
                    or OblivionMobileListingLineKind.Instruction)
                .Select(static line => line.Text)
        ];
    }

    /// <summary>The one instruction line at <paramref name="offset" />.</summary>
    private static string At(OblivionMobileScript script, OblivionMobileListingContext context, int offset)
    {
        return OblivionMobileScriptListing.Lines(script, context)
            .Single(line => line.Kind == OblivionMobileListingLineKind.Instruction && line.Offset == offset).Text;
    }

    private static OblivionMobileScript Demo()
    {
        return OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1, 0x32, 10, 10, 10, 12, 2, 0xFF, 3, 0x17, 2, 0x02),
            OblivionMobileScriptBytes.Chunk(2, 0x27, 0xF1, 0x9E, 3, 1, 0, 0x02),
            OblivionMobileScriptBytes.Chunk(3, 0x35, 1, 0, 0x00, 0x02, 0x48, 0x69, 0x0B, 0x07, 0xD0, 0x02)
        ]), "demo.scr");
    }

    /// <summary>
    ///     Labels in ascending offset with every instruction, operand and cross-reference of the worked example. Near
    ///     misses: walking <c>script.Labels</c> (stored 3, 2, 1) opens with label 3; a WAIT read as one byte prints ms=7
    ///     and the next offset 46; the 255 leave printed as a label; MSG's last two operands swapped (color=0).
    /// </summary>
    [Fact]
    public void Demo_ListsEveryLabelInOffsetOrder()
    {
        var script = Demo();

        Assert.Equal(3, script.Labels[0].Id);
        Assert.Equal(DemoBody, Body(script, Context()));
    }

    /// <summary>
    ///     The header: what the text is (no source exists; the names are this tool's), the build, the tables and the
    ///     counts (3 labels, 0 blocks, 3 + 2 + 3 = 8 instructions, 48 bytes). Near miss: a header that claims a source.
    /// </summary>
    [Fact]
    public void Header_SaysItIsADisassembly_AndNamesTheBuild()
    {
        var lines = OblivionMobileScriptListing.Lines(Demo(), Context());
        var header = lines.Where(static line => line.Kind == OblivionMobileListingLineKind.Header)
            .Select(static line => line.Text).ToList();

        Assert.Equal(5, header.Count);
        Assert.Equal(
            "; demo.scr: Oblivion mobile byte code, listed by BethesdaMultitool in its own notation.", header[0]);
        Assert.Contains("no source text exists", header[1], StringComparison.Ordinal);
        Assert.Contains("BethesdaMultitool's", header[1], StringComparison.Ordinal);
        Assert.Equal("; Build: 2006-7-14 (English).", header[2]);
        Assert.StartsWith("; Text: test tables; ", header[3], StringComparison.Ordinal);
        Assert.Equal("; 48 bytes: 3 labels, 0 definition blocks, 8 instructions, 0 dead bytes.", header[4]);

        var unknown = OblivionMobileScriptListing.Lines(Demo(), Context(OblivionMobileInterpreter.Unknown));
        Assert.Equal("; Build: not recognized (no text table).", unknown[2].Text);
    }

    /// <summary>
    ///     The build is the family of the tables read, in the record source's order: any lang_N.txt, else any lang_N.dat,
    ///     else lang.dat; nothing read is Unknown. Near miss: testing lang.dat before lang_N.dat classes a mixed list as
    ///     2007-9-10.
    /// </summary>
    [Fact]
    public void InterpreterOf_FollowsTheTableFamily()
    {
        Assert.Equal(OblivionMobileInterpreter.Unknown, OblivionMobileScriptListing.InterpreterOf(NoTables));
        Assert.Equal(OblivionMobileInterpreter.English20060714, OblivionMobileScriptListing.InterpreterOf(TextTables));
        Assert.Equal(OblivionMobileInterpreter.China20070920, OblivionMobileScriptListing.InterpreterOf(MixedTables));
        Assert.Equal(OblivionMobileInterpreter.China20070910, OblivionMobileScriptListing.InterpreterOf(SingleTable));
    }

    /// <summary>
    ///     SETATTR's key byte decides the width and the name: the offsets 7, 12, 16, 19, 23, 28, 31 are the reader's widths
    ///     (5, 4, 3, 4, 5, 3); key 11 is read and ignored and names no item; key 14 of 0 becomes 300 in the game. Near
    ///     misses: key 11 named Armor; key 1 printed with an argument; the default of key 14 left out.
    /// </summary>
    [Fact]
    public void SetAttr_KeyDecidesTheWidthAndTheName()
    {
        var script = OneLabel(
            0x22, 0x02, 0x07, 0x00, 0xC8,
            0x22, 0x02, 0x03, 0x09,
            0x22, 0x02, 0x01,
            0x22, 0x02, 0x0B, 0x05,
            0x22, 0x02, 0x0E, 0x00, 0x00,
            0x22, 0x02, 0x10,
            0x02);

        var body = Body(script, Context());

        Assert.Equal(SetAttrBody, body);
        Assert.DoesNotContain("Armor", body[4], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Item names come from startup.scr's tables through startup.scr's text: weapon row 1 is the inline "Iron Sword"
    ///     (kind 4: 1E 04 00 01 01 0A "Iron Sword" 1F), spell row 2 is lang 414 "Champion" (kind 8: 1E 08 00 02 01 F1 9E 1F).
    ///     Code at 7: SETATTR key 10 = 1 (4 bytes), SETATTR key 19 = 2 at 11, GIVE slot 0 kind 0 row 1 at 15, RET at 19.
    ///     Near misses: the weapon read from the armor table (no name); the key-10 note left out; the spell resolved through
    ///     the listed script's text instead of startup.scr's (the script's lookup here answers nothing).
    /// </summary>
    [Fact]
    public void ItemNames_ComeFromStartupsTables()
    {
        byte[] definitions =
        [
            0x1E, 0x04, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron Sword"), 0x1F,
            0x1E, 0x08, 0x00, 0x02, 0x01, 0xF1, 0x9E, 0x1F
        ];
        var startup = OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], definitions), "startup.scr");
        var script = OneLabel(0x22, 0x02, 0x0A, 0x01, 0x22, 0x02, 0x13, 0x02, 0x25, 0x00, 0x00, 0x01, 0x02);
        var context = new OblivionMobileListingContext(OblivionMobileInterpreter.English20060714, static _ => null,
            "test tables", OblivionMobileActorTemplates.Read(startup), startup, OblivionMobileScriptBytes.Lang);

        Assert.Equal(
            "      7  SETATTR      slot=2, Weapon (key 10)=1 (Iron Sword; sets the wielded weapon number only; gives no item)",
            At(script, context, 7));
        Assert.Equal("     11  SETATTR      slot=2, Spell (key 19)=2 (Champion)", At(script, context, 11));
        Assert.Equal("     15  GIVE         slot=0 (player), kind=0 (weapon), row=1 (Iron Sword)", At(script, context, 15));
    }

    /// <summary>
    ///     A zero text word: SAY (03 00 00 at 7) reads a zero-length inline string, SPAWN (word 0 at 10, 9 bytes) has no
    ///     name. Template 1 is startup.scr's /oh_pc.cml. Near miss: the reader's NoText printed the same for both.
    /// </summary>
    [Fact]
    public void ZeroWord_IsEmptyTextForSayAndNoNameForSpawn()
    {
        var script = OneLabel([0x03, 0x00, 0x00, .. OblivionMobileScriptBytes.Spawn(0, 0, 1, 0, 0), 0x02]);
        var context = Context(startup: OblivionMobileScriptBytes.Startup());

        Assert.Equal("      7  SAY          text=\"\"  ; speaker: none (SAY, and the text has no colon)", At(script, context, 7));
        Assert.Equal("     10  SPAWN        name=(none), slot=0 (player), template=1 (/oh_pc.cml), x=0, y=0",
            At(script, context, 10));
        Assert.DoesNotContain("(none)", At(script, context, 7), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A SAYAT line reached by two starts that see two occupants. Header 1 + 3 x 4 = 13, so label 1 at 16: SPAWN lang 10
    ///     slot 1 at 16 (9 bytes), TRIGCELL (0,0) enter 2 at 25, TRIGCELL (0,1) enter 3 at 31, STATE0 37, RET 38; label 2 at
    ///     42: SPAWN lang 11 slot 1 at 42, CALL 4 at 51, RET 53; label 3 at 57: CALL 4 at 57, RET 59; label 4 at 63 (reached
    ///     by CALL only): SAYAT 1 icon 0 lang 1 at 63, RET 68. Start 2 places Jauffre on its own walk; start 3 sees label
    ///     1's Martin, a slot start 2 also changes (and fills with Jauffre). Near misses: one note for both starts (the
    ///     seed's Martin everywhere, or start 2's Jauffre applied to start 3); start 2's change of the slot left unsaid.
    /// </summary>
    [Fact]
    public void SpeakerByStart_NamesEachStartsOccupant()
    {
        var script = OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1,
            [
                .. OblivionMobileScriptBytes.Spawn(0xF00A, 1, 1, 0, 0), 0x10, 0x00, 0x00, 0x02, 0x00, 0x00,
                0x10, 0x00, 0x01, 0x03, 0x00, 0x00, 0x0C, 0x02
            ]),
            OblivionMobileScriptBytes.Chunk(2, [.. OblivionMobileScriptBytes.Spawn(0xF00B, 1, 1, 0, 0), 0x17, 0x04, 0x02]),
            OblivionMobileScriptBytes.Chunk(3, 0x17, 0x04, 0x02),
            OblivionMobileScriptBytes.Chunk(4, 0x35, 0x01, 0x00, 0xF0, 0x01, 0x02)
        ]), "starts.scr");

        Assert.Equal(
            "     63  SAYAT        slot=1, icon=0 (none), text=lang 1 \"First\"  ; speaker by start: start label 2: Jauffre "
            + "(SPAWN at 42); start label 3: Martin (SPAWN at 16, as placed at level start; start label 2 also changes slot 1: "
            + "depends on play; or Jauffre (placed by start label 2): depends on play)",
            At(script, Context(text: DialogText), 63));
    }

    /// <summary>
    ///     The note is on SAY and SAYAT lines only, with the exact prefix. One label at 7: STATE0 7, SPAWN lang 10 slot 1 at
    ///     8, SPAWN word 0 slot 2 at 17, SAYAT 1 lang 2 at 26, SAYAT 2 lang 2 at 31, SAYAT 2 lang 1 at 36, RET 41 (lang 2 is
    ///     "Guard: Halt!"): the named slot keeps its name, the unnamed one takes the colon rule or none. Then a SAYAT of
    ///     slot 0 (35 00 04 F1 9E at 7) in a context with no player name. Near misses: a note on a SPAWN line; the colon
    ///     rule on the named slot; a stale "Champion" when no new-game SPAWN names the player.
    /// </summary>
    [Fact]
    public void SpeakerNotes_OnlyOnSayAndSayAt()
    {
        var script = OneLabel(
        [
            0x0C, .. OblivionMobileScriptBytes.Spawn(0xF00A, 1, 1, 0, 0), .. OblivionMobileScriptBytes.Spawn(0, 2, 1, 0, 0),
            0x35, 0x01, 0x00, 0xF0, 0x02, 0x35, 0x02, 0x00, 0xF0, 0x02, 0x35, 0x02, 0x00, 0xF0, 0x01, 0x02
        ]);
        var context = Context(text: DialogText);

        Assert.Equal("     26  SAYAT        slot=1, icon=0 (none), text=lang 2 \"Guard: Halt!\"  ; speaker: Martin (SPAWN at 8)",
            At(script, context, 26));
        Assert.EndsWith("  ; speaker: Guard (slot 2 holds an unnamed actor; the text before its first colon)",
            At(script, context, 31), StringComparison.Ordinal);
        Assert.EndsWith("  ; speaker: none (slot 2 holds an unnamed actor; the text has no colon)", At(script, context, 36),
            StringComparison.Ordinal);
        foreach (var offset in NoteFreeOffsets)
        {
            Assert.DoesNotContain("  ; speaker", At(script, context, offset), StringComparison.Ordinal);
        }

        Assert.Equal(3, OblivionMobileScriptListing.Lines(script, context)
            .Count(static line => line.Text.Contains("  ; speaker: ", StringComparison.Ordinal)));

        var player = OneLabel(0x35, 0x00, 0x04, 0xF1, 0x9E, 0x02);
        Assert.Equal(
            "      7  SAYAT        slot=0 (player), icon=4 (backdrop 202 only), text=lang 414 \"Champion\"  ; speaker: the "
            + "player (no new-game SPAWN names it in this install)",
            At(player, Context(), 7));
    }

    /// <summary>The speaker tests' text table: 1 "First", 2 "Guard: Halt!", 10 "Martin", 11 "Jauffre", 414 "Champion".</summary>
    private static string? DialogText(int id)
    {
        return id switch
        {
            1 => "First",
            2 => "Guard: Halt!",
            10 => "Martin",
            11 => "Jauffre",
            414 => "Champion",
            _ => null
        };
    }

    /// <summary>
    ///     TRIGCELL at 7 (10 0A 14 FE 00 C8): enter 254, leave 0, action 200 (above 127 and not in the script: "never
    ///     runs" wins); CALL 9 at 13 to a label the script lacks; the action boundary on both sides: TRIGCELL action 127
    ///     at 15 (10 0A 14 00 00 7F, a label that may run, missing here) and action 128 at 21 (... 80, never runs); RET at
    ///     27. Near misses: 254 printed as a label; 200 printed as "label 200 (not in this script)"; the limit at 127 or
    ///     at 129 instead of 128.
    /// </summary>
    [Fact]
    public void Labels_SpecialValuesAndMissingLabels()
    {
        var script = OneLabel(
            0x10, 0x0A, 0x14, 0xFE, 0x00, 0xC8,
            0x17, 0x09,
            0x10, 0x0A, 0x14, 0x00, 0x00, 0x7F,
            0x10, 0x0A, 0x14, 0x00, 0x00, 0x80,
            0x02);
        var context = Context();

        Assert.Equal(
            "      7  TRIGCELL     cell=(10,20), enter=254 (shows Leave Area), leave=none (0), action=200 (never runs: above 127)",
            At(script, context, 7));
        Assert.Equal("     13  CALL         label 9 (not in this script)", At(script, context, 13));
        Assert.Equal(
            "     15  TRIGCELL     cell=(10,20), enter=none (0), leave=none (0), action=label 127 (not in this script)",
            At(script, context, 15));
        Assert.Equal(
            "     21  TRIGCELL     cell=(10,20), enter=none (0), leave=none (0), action=128 (never runs: above 127)",
            At(script, context, 21));
    }

    /// <summary>
    ///     BINDKEY at 7 (0E 04 01: key 4, label 1) and at 10 (0E 05 02: key 5, then the byte the decoder reads although the
    ///     engine does not), RET at 13: a 7-byte label 1 that the first BINDKEY names. Near misses: key 5 glossed as a
    ///     game action; its second byte printed as a label; the BINDKEY of key 5 named as a label namer.
    /// </summary>
    [Fact]
    public void BindKey_BindsKeysZeroToFour_AndStatesTheByteAfterKeyFive()
    {
        var script = OneLabel(0x0E, 0x04, 0x01, 0x0E, 0x05, 0x02, 0x02);

        Assert.Equal(BindKeyBody, Body(script, Context()));
    }

    /// <summary>
    ///     Definition blocks after the 4 header bytes: kind 0 at 4 (1E 00, key 0 = 3, key 2 = 5, key 7 = u16 300, 1F: 10
    ///     bytes), armor at 14 (1E 01, key 0 = 2, key 5 = u24 0xFF0080, key 1 = lang 414, 1F: 12 bytes), raw list at 26
    ///     (1E 07 01 02 03 04 1F: 7 bytes); label 1 at 33 + 3 = 36, a lone RET. Near misses: keys by number; the fields
    ///     in file order (key 5 before key 1); the u24 in hex; the lang id unresolved; kind 7 printed as key 0 fields.
    /// </summary>
    [Fact]
    public void Blocks_PrintOneLineEach()
    {
        byte[] definitions =
        [
            0x1E, 0x00, 0x00, 0x03, 0x02, 0x05, 0x07, 0x01, 0x2C, 0x1F,
            0x1E, 0x01, 0x00, 0x02, 0x05, 0xFF, 0x00, 0x80, 0x01, 0xF1, 0x9E, 0x1F,
            0x1E, 0x07, 0x01, 0x02, 0x03, 0x04, 0x1F
        ];
        var script = OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], definitions), "blocks.scr");

        var blocks = OblivionMobileScriptListing.Lines(script, Context())
            .Where(static line => line.Kind == OblivionMobileListingLineKind.Block)
            .Select(static line => line.Text);

        Assert.Equal(BlockLines, blocks);
    }

    /// <summary>
    ///     PLACELOOT at 41, 45, 49, 53, 57, 61 (4 bytes each), RET at 65, over five kind-6 rows of the script itself (row
    ///     1 key 2 = u16 50 gold, 8 bytes; row 2 key 4 = armor row 1; row 3 key 3 = weapon row 1; row 4 key 5 = potion row
    ///     9; row 5 nothing; 7, 7, 7 and 5 bytes: 34 in all, label 1 at 4 + 34 + 3 = 41) and startup.scr's armor row 1
    ///     "Iron Shield" and weapon row 1 "Iron Sword" (inline names); gold is lang 38, "Gold" in the helper's table.
    ///     Near misses: the armor and weapon keys swapped; gold read as one byte; a missing row printed as nothing.
    /// </summary>
    [Fact]
    public void PlaceLoot_SaysWhatEachRowGives()
    {
        byte[] startupDefinitions =
        [
            0x1E, 0x01, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron Shield"), 0x1F,
            0x1E, 0x04, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron Sword"), 0x1F
        ];
        var startup = OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], startupDefinitions),
            "startup.scr");
        byte[] definitions =
        [
            0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x32, 0x1F,
            0x1E, 0x06, 0x00, 0x02, 0x04, 0x01, 0x1F,
            0x1E, 0x06, 0x00, 0x03, 0x03, 0x01, 0x1F,
            0x1E, 0x06, 0x00, 0x04, 0x05, 0x09, 0x1F,
            0x1E, 0x06, 0x00, 0x05, 0x1F
        ];
        var script = OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1,
                0x31, 0x01, 0x00, 0x00, 0x31, 0x02, 0x00, 0x01, 0x31, 0x03, 0x00, 0x02,
                0x31, 0x04, 0x00, 0x03, 0x31, 0x05, 0x00, 0x04, 0x31, 0x06, 0x00, 0x05, 0x02)
        ], definitions), "loot.scr");

        var lines = Body(script, Context(startup: startup));

        Assert.Equal(PlaceLootLines, lines.Skip(1).Take(6));
    }

    /// <summary>
    ///     One label of glossed operands, offsets by the reader's widths: HEADICON x3 at 7, 10, 13 (3 bytes); SPRANIM x4 at
    ///     16 to 25 (3); MSG at 28 and 34 (6: a zero word, seconds, color, position); WALKTO at 40 and 47 (7); SETBLOCK at
    ///     54 and 58 (4); LOADLANG at 62 (3: an empty name, table 0); TRIGCELL at 65 (6: cell 1,2, enter 3, leave 254,
    ///     action 1); MSG at 71, 77, 83; RET at 89: 83 bytes. Near misses: each gloss table shifted by one (icon 4 as 203,
    ///     animation 5 glossed, color 6 as an error, position 4 centered); WALKTO's mode 1 and 2 taken alike; the leave
    ///     254 printed as Leave Area.
    /// </summary>
    [Fact]
    public void Glosses_FollowTheReadings()
    {
        var script = OneLabel(
            0x2E, 0x01, 0x01, 0x2E, 0x01, 0x04, 0x2E, 0x01, 0x05,
            0x18, 0x01, 0x00, 0x18, 0x01, 0x05, 0x18, 0x01, 0x07, 0x18, 0x01, 0x08,
            0x27, 0x00, 0x00, 0x02, 0x02, 0x01, 0x27, 0x00, 0x00, 0x00, 0x06, 0x04,
            0x34, 0x01, 0x00, 0x00, 0x10, 0x00, 0x20, 0x34, 0x01, 0x02, 0x00, 0x10, 0x00, 0x20,
            0x16, 0x03, 0x04, 0x01, 0x16, 0x03, 0x04, 0x00,
            0x38, 0x00, 0x00,
            0x10, 0x01, 0x02, 0x03, 0xFE, 0x01,
            0x27, 0x00, 0x00, 0x00, 0x03, 0x02, 0x27, 0x00, 0x00, 0x00, 0x04, 0x03, 0x27, 0x00, 0x00, 0x00, 0x05, 0x00,
            0x02);

        Assert.Equal(GlossBody, Body(script, Context()));
    }

    /// <summary>
    ///     Per-build and per-instruction notes: SPLASH frame 2 at 7, frame 4 at 12, frame 5 at 17 (5 bytes each); OP48 at
    ///     22; FREEIMG "/" at 23 (48 00 01 2F); DESPAWN 0 at 27 and 3 at 29; RET at 31. English: frame 4's copyright note,
    ///     OP48's layer note; 2007-9-20: the China frames note on 2 and 4, OP48 the same; 2007-9-10: OP48 restores a map,
    ///     FREEIMG does nothing; DESPAWN 0 everywhere. Near misses: the China note on frame 5; OP48 worded alike in all
    ///     builds; DESPAWN 3 with the player note.
    /// </summary>
    [Fact]
    public void BuildNotes_FollowTheBuild()
    {
        var script = OneLabel(
            0x0A, 0x02, 0x00, 0x00, 0x00, 0x0A, 0x04, 0xFF, 0xFF, 0xFF, 0x0A, 0x05, 0x00, 0x00, 0x00,
            0x30, 0x48, 0x00, 0x01, 0x2F, 0x14, 0x00, 0x14, 0x03, 0x02);
        var english = Context();
        var china0920 = Context(OblivionMobileInterpreter.China20070920);
        var china0910 = Context(OblivionMobileInterpreter.China20070910);

        Assert.Equal("      7  SPLASH       frame=2, fill=0x000000", At(script, english, 7));
        Assert.Equal("     12  SPLASH       frame=4, fill=0xFFFFFF  ; 2006-7-14: frame 4 opens the copyright page instead",
            At(script, english, 12));
        Assert.Equal("     17  SPLASH       frame=5, fill=0x000000", At(script, english, 17));
        Assert.Equal("     22  OP48  ; 2006-7-14 and 2007-9-20 clear the map's graphic layers", At(script, english, 22));
        Assert.Equal("     23  FREEIMG      prefix=\"/\"", At(script, english, 23));
        Assert.Equal("     27  DESPAWN      slot=0 (player)  ; the player's death and Continue path", At(script, english, 27));
        Assert.Equal("     29  DESPAWN      slot=3", At(script, english, 29));

        Assert.Equal("      7  SPLASH       frame=2, fill=0x000000  ; China builds: frames 1 to 4 change no state",
            At(script, china0920, 7));
        Assert.Equal("     12  SPLASH       frame=4, fill=0xFFFFFF  ; China builds: frames 1 to 4 change no state",
            At(script, china0920, 12));
        Assert.Equal("     17  SPLASH       frame=5, fill=0x000000", At(script, china0920, 17));
        Assert.Equal("     22  OP48  ; 2006-7-14 and 2007-9-20 clear the map's graphic layers", At(script, china0920, 22));
        Assert.Equal("     23  FREEIMG      prefix=\"/\"", At(script, china0920, 23));

        Assert.Equal("     22  OP48  ; 2007-9-10 restores a saved map", At(script, china0910, 22));
        Assert.Equal("     23  FREEIMG      prefix=\"/\"  ; 2007-9-10 reads the string and does nothing",
            At(script, china0910, 23));
    }

    /// <summary>
    ///     SPAWN template 1 at 7 (lang 414, slot 3, x 3792 = 0x0ED0, y 4018 = 0x0FB2), SPAWN template 7 at 16 (no row),
    ///     then the same script without startup.scr. Near miss: a missing row and a missing startup.scr worded alike.
    /// </summary>
    [Fact]
    public void Template_ShowsStartupsSpriteSet()
    {
        var script = OneLabel(
        [
            .. OblivionMobileScriptBytes.Spawn(0xF19E, 3, 1, 3792, 4018),
            .. OblivionMobileScriptBytes.Spawn(0, 4, 7, 0, 0),
            0x02
        ]);
        var withStartup = Context(startup: OblivionMobileScriptBytes.Startup());

        Assert.Equal(
            "      7  SPAWN        name=lang 414 \"Champion\", slot=3, template=1 (/oh_pc.cml), x=3792, y=4018",
            At(script, withStartup, 7));
        Assert.Equal("     16  SPAWN        name=(none), slot=4, template=7 (no row in startup.scr), x=0, y=0",
            At(script, withStartup, 16));
        Assert.Contains("template=1 (no startup.scr in this install)", At(script, Context(), 7),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The retail bytes of 2007-9-10 end_16.scr at 627 (4F 02 01, then SETATTR 22 02 07 00 C8 at 10, RET at 15): in the
    ///     English listing SETWINGS carries the empty-slot note and the build note; in the 2007-9-10 listing only the
    ///     empty-slot note; for an unknown build no build note. Near miss: the build note printed in every build.
    /// </summary>
    [Fact]
    public void Opcode79_IsMarkedOutsideTheBuildThatHasIt()
    {
        var script = OneLabel(0x4F, 0x02, 0x01, 0x22, 0x02, 0x07, 0x00, 0xC8, 0x02);
        const string china = "      7  SETWINGS     slot=2, wings=1  ; the second byte is read only when the slot holds an "
                             + "actor; with an empty slot the engine runs this byte as opcode 0 or 1 and continues in step";

        Assert.Equal(china + "; " + OblivionMobileScriptOperandMeanings.NoCase79Note,
            At(script, Context(OblivionMobileInterpreter.English20060714), 7));
        Assert.Equal(china, At(script, Context(OblivionMobileInterpreter.China20070910), 7));
        Assert.Equal(china, At(script, Context(OblivionMobileInterpreter.Unknown), 7));
        Assert.Equal("     10  SETATTR      slot=2, Speed (key 7)=200",
            At(script, Context(OblivionMobileInterpreter.English20060714), 10));
    }

    /// <summary>
    ///     COMBATAI with flag 1 at 7 and flag 2 at 10: the engine runs a flag 0 or 1 as an opcode that reads nothing and
    ///     stays in step; it runs 2 as RET. Near miss: one note for every flag.
    /// </summary>
    [Fact]
    public void CombatAi_EmptySlotNoteDependsOnTheFlag()
    {
        var script = OneLabel(0x4E, 0x01, 0x01, 0x4E, 0x01, 0x02, 0x02);
        var context = Context();

        Assert.Equal(
            "      7  COMBATAI     slot=1, attacks=1  ; " + OblivionMobileScriptOperandMeanings.EmptySlotInStepNote,
            At(script, context, 7));
        Assert.Equal(
            "     10  COMBATAI     slot=1, attacks=2  ; the second byte is read only when the slot holds an actor; "
            + "with an empty slot the engine runs this byte as opcode 2",
            At(script, context, 10));
    }

    /// <summary>
    ///     The four instructions after the first RET are marked unreachable, the RET itself is not. Near miss: marking
    ///     from the RET on (5 marked) or by the reader's dead count alone (no offsets).
    /// </summary>
    [Fact]
    public void DeadBytes_AreMarkedUnreachable()
    {
        var script = OneLabel(0x28, 0x02, 0x00, 0x07, 0x01, 0x28, 0x02);

        Assert.Equal(DeadBody, Body(script, Context()));
    }

    /// <summary>
    ///     A label with no RET says so, and a label of 0 bytes lists no instruction. Near miss: the empty label dropped,
    ///     or the RET test reading past an empty chunk.
    /// </summary>
    [Fact]
    public void EmptyLabelAndMissingReturn_AreStated()
    {
        var script = OblivionMobileScript.Parse(OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1, 0x28),
            OblivionMobileScriptBytes.Chunk(2),
            OblivionMobileScriptBytes.Chunk(3, 0x02)
        ]), "edge.scr");

        Assert.Equal(21, script.Size);
        Assert.Equal(EdgeBody, Body(script, Context()));
    }

    /// <summary>
    ///     Effects at 7 (EFFECT kind 3, x 16, y 32: 6 bytes), 13, 20 and 27 (EFFECTLOOP kinds 0, 1, 2 with seconds 0, 2 and
    ///     33: 7 bytes each). Kind 3 is effect 15 only in 2007-9-10, effect 3 in the English build, unglossed for an
    ///     unknown build; seconds 0 plays once, 33 gets no gloss. Near misses: kind 3 mapped to 15 everywhere; 33 glossed
    ///     as a replay.
    /// </summary>
    [Fact]
    public void Effects_FollowTheBuildsKindMapping()
    {
        var script = OneLabel(
            0x44, 0x03, 0x00, 0x10, 0x00, 0x20,
            0x45, 0x00, 0x00, 0x10, 0x00, 0x20, 0x00,
            0x45, 0x01, 0x00, 0x10, 0x00, 0x20, 0x02,
            0x45, 0x02, 0x00, 0x10, 0x00, 0x20, 0x21,
            0x02);
        var english = Context();

        Assert.Equal("      7  EFFECT       kind=3 (effect 3), x=16, y=32", At(script, english, 7));
        Assert.Equal(
            "     13  EFFECTLOOP   kind=0 (effect 8: /oh_magic.cml sprite 8), x=16, y=32, seconds=0 (plays once)",
            At(script, english, 13));
        Assert.Equal(
            "     20  EFFECTLOOP   kind=1 (effect 9: /oh_magic.cml sprite 9), x=16, y=32, seconds=2 (replays every 2 s until EFFECTCLR)",
            At(script, english, 20));
        Assert.Equal("     27  EFFECTLOOP   kind=2 (effect 10: /oh_magic.cml sprite 10), x=16, y=32, seconds=33",
            At(script, english, 27));
        Assert.Equal("      7  EFFECT       kind=3 (effect 15: /oh_magic.cml sprite 15), x=16, y=32",
            At(script, Context(OblivionMobileInterpreter.China20070910), 7));
        Assert.Equal("      7  EFFECT       kind=3, x=16, y=32",
            At(script, Context(OblivionMobileInterpreter.Unknown), 7));
    }

    /// <summary>
    ///     LOADLANG at 7 (38 01 78 03: file "x", table 3): the table is an overlay in the English build and in an unknown
    ///     one; 2007-9-10 prints it bare with its build note. Near miss: the overlay gloss on 2007-9-10.
    /// </summary>
    [Fact]
    public void LoadLang_TableGlossFollowsTheBuild()
    {
        var script = OneLabel(0x38, 0x01, 0x78, 0x03, 0x02);

        Assert.Equal("      7  LOADLANG     file=\"x\" (ignored), table=3 (overlay)", At(script, Context(), 7));
        Assert.Equal("      7  LOADLANG     file=\"x\" (ignored), table=3 (overlay)",
            At(script, Context(OblivionMobileInterpreter.Unknown), 7));
        Assert.Equal("      7  LOADLANG     file=\"x\" (ignored), table=3  ; 2007-9-10 reads both operands and drops them",
            At(script, Context(OblivionMobileInterpreter.China20070910), 7));
    }

    /// <summary>
    ///     MSG lang 999 (27 F3 E7 00 00 00): the helper's table has no 999. Near miss: an empty quoted text, which would
    ///     claim the text was found.
    /// </summary>
    [Fact]
    public void LangIdNoTableCarries_SaysTheGameShowsAnEmptyString()
    {
        var script = OneLabel(0x27, 0xF3, 0xE7, 0x00, 0x00, 0x00, 0x02);

        Assert.Equal(
            "      7  MSG          text=lang 999 (no text in force; the game shows an empty string), seconds=0, color=0 (black), position=0 (bottom line, centered)",
            At(script, Context(), 7));
    }

    /// <summary>
    ///     Escaping: lang 1 is "a", LF, "b", a quote, "c"; lang 2 is "x", the lone surrogate U+D800, "y"; lang 3 is "p", a
    ///     backslash, "q", U+007F. Each prints on one line: the LF as a backslash, x, 0A; the quote and the backslash with a
    ///     backslash; the surrogate as a backslash, u, D800; U+007F as a backslash, x, 7F. MSG lang 1 at 7, lang 2 at 13,
    ///     lang 3 at 19, RET at 25. Near misses: a raw LF, which would put a line break inside one line's text; the
    ///     backslash or U+007F left as they are.
    /// </summary>
    [Fact]
    public void ResolvedText_IsEscapedOntoOneLine()
    {
        var script = OneLabel(
            0x27, 0xF0, 0x01, 0x00, 0x00, 0x00,
            0x27, 0xF0, 0x02, 0x00, 0x00, 0x00,
            0x27, 0xF0, 0x03, 0x00, 0x00, 0x00,
            0x02);
        var surrogate = "x" + (char)0xD800 + "y";
        var delete = "p\\q" + (char)0x7F;
        var context = Context(text: id => id switch
        {
            1 => "a\nb\"c",
            2 => surrogate,
            3 => delete,
            _ => null
        });
        const string tail = ", seconds=0, color=0 (black), position=0 (bottom line, centered)";
        var escapedSurrogate = "\"x" + "\\" + "u" + "D800y\"";

        Assert.Equal("      7  MSG          text=lang 1 \"a\\x0Ab\\\"c\"" + tail, At(script, context, 7));
        Assert.Equal("     13  MSG          text=lang 2 " + escapedSurrogate + tail, At(script, context, 13));
        Assert.Equal("     19  MSG          text=lang 3 \"p\\\\q\\x7F\"" + tail, At(script, context, 19));

        // 5 header lines, 1 label line, 4 instruction lines; none holds a line break.
        var lines = OblivionMobileScriptListing.Lines(script, context);
        Assert.Equal(10, lines.Count);
        Assert.All(lines, static line => Assert.DoesNotContain("\n", line.Text, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The cut on both sides of the limit, and before escaping: lang 1 of 2,500 "a" prints its first 2,000 and "(500
    ///     more characters"; lang 2 of exactly 2,000 "a" prints whole with no marker; lang 3 of 2,001 quotes prints 2,000
    ///     escaped quotes (4,000 characters) and "(1 more characters". MSG at 7, 13, 19, RET at 25. Near misses: the
    ///     limit off by one (lang 2 cut, or lang 3 whole); escaping before the cut (lang 3 would keep 1,000 quotes).
    /// </summary>
    [Fact]
    public void LongText_IsCutAtTheLimit_BeforeEscaping()
    {
        var script = OneLabel(
            0x27, 0xF0, 0x01, 0x00, 0x00, 0x00,
            0x27, 0xF0, 0x02, 0x00, 0x00, 0x00,
            0x27, 0xF0, 0x03, 0x00, 0x00, 0x00,
            0x02);
        var context = Context(text: id => id switch
        {
            1 => new string('a', 2500),
            2 => new string('a', 2000),
            3 => new string('"', 2001),
            _ => null
        });
        const string tail = ", seconds=0, color=0 (black), position=0 (bottom line, centered)";

        Assert.Equal(
            "      7  MSG          text=lang 1 \"" + new string('a', 2000) + "\" ... (500 more characters; see OMTX)" + tail,
            At(script, context, 7));
        Assert.Equal("     13  MSG          text=lang 2 \"" + new string('a', 2000) + "\"" + tail, At(script, context, 13));
        Assert.Equal(
            "     19  MSG          text=lang 3 \"" + string.Concat(Enumerable.Repeat("\\\"", 2000))
            + "\" ... (1 more characters; see OMTX)" + tail,
            At(script, context, 19));
    }

    /// <summary>
    ///     The size limit on both sides with real scripts: label 1 at 7, then <paramref name="freeImages" /> FREEIMG, all of
    ///     65,535 bytes but the last, of <paramref name="lastLength" /> (an instruction is 1 + 2 + the length), and a RET.
    ///     15 x 65,538 + 3 + 65,495 = 1,048,568, so 7 + 1,048,568 + 1 = 1,048,576 bytes (exactly 1 &lt;&lt; 20: listed,
    ///     5 header + 1 label + 17 instruction lines = 23); one byte more, 1,048,577: the header and one line; 17 x 65,538 =
    ///     1,114,146, so 1,114,154 bytes: the same. Near misses: the limit tested with &gt;= (the first case not listed); a
    ///     listing that throws, which would stop the whole install from loading.
    /// </summary>
    [Theory]
    [InlineData(16, 65495, 1_048_576, true)]
    [InlineData(16, 65496, 1_048_577, false)]
    [InlineData(17, 65535, 1_114_154, false)]
    public void ScriptSize_IsListedUpToTheLimit(int freeImages, int lastLength, int size, bool listed)
    {
        var code = new List<byte>();
        for (var i = 0; i < freeImages; i++)
        {
            var length = i == freeImages - 1 ? lastLength : 65535;
            code.Add(0x48);
            code.Add((byte)(length >> 8));
            code.Add((byte)(length & 0xFF));
            code.AddRange(Enumerable.Repeat((byte)0x61, length));
        }

        code.Add(0x02);
        var script = OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, code.ToArray())]), "big.scr");

        var lines = OblivionMobileScriptListing.Lines(script, Context());

        Assert.Equal(size, script.Size);
        if (listed)
        {
            Assert.Equal(23, lines.Count);
            Assert.Equal(17, lines.Count(static line => line.Kind == OblivionMobileListingLineKind.Instruction));
        }
        else
        {
            Assert.Equal(6, lines.Count);
            Assert.All(lines, static line => Assert.Equal(OblivionMobileListingLineKind.Header, line.Kind));
            Assert.Equal($"; not listed: {size} bytes, above the 1048576-byte limit.", lines[^1].Text);
        }
    }

    /// <summary>
    ///     The meaning table has exactly one meaning per operand the reader decodes, for every opcode 0 to 79, and none for
    ///     80. Near miss: a row that drifts from the widths (SETATTR's two forms, TRIGRECT's seven).
    /// </summary>
    [Fact]
    public void MeaningTable_HasOneMeaningPerOperand()
    {
        for (var code = 0; code <= OblivionMobileScriptOpcodes.MaxOpcode; code++)
        {
            var row = OblivionMobileScriptOpcodes.Find((byte)code);
            Assert.NotNull(row);
            Assert.Equal(row.Operands.Count, OblivionMobileScriptOperandMeanings.Of((byte)code).Count);
        }

        Assert.Equal(2, OblivionMobileScriptOperandMeanings.Of(34).Count);
        Assert.Equal(7, OblivionMobileScriptOperandMeanings.Of(50).Count);
        Assert.Empty(OblivionMobileScriptOperandMeanings.Of(80));
    }
}
