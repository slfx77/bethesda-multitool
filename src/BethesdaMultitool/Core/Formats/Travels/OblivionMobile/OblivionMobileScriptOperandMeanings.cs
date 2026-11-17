using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     What one operand of an Oblivion mobile script instruction means, for the listing
///     (<see cref="OblivionMobileScriptListing" />). The role decides how the value prints; the width never comes from
///     here, only from the reader (<see cref="OblivionMobileScriptOpcodes" />).
/// </summary>
internal enum OblivionMobileOperandRole
{
    /// <summary>A plain number, printed in decimal.</summary>
    Plain,

    /// <summary>A switch the engine stores (0 off, 1 on), printed in decimal.</summary>
    Flag,

    /// <summary>A byte the engine reads and drops.</summary>
    Ignored,

    /// <summary>A string the engine reads and drops.</summary>
    IgnoredText,

    /// <summary>A u24 color, printed <c>0xRRGGBB</c>.</summary>
    Rgb,

    /// <summary>An actor slot; slot 0 is the player.</summary>
    Slot,

    /// <summary>A counted list of actor slots.</summary>
    Slots,

    /// <summary>A row of startup.scr's actor template table.</summary>
    Template,

    /// <summary>A label of this script, with no special values.</summary>
    Label,

    /// <summary>BINDKEY's label: read only when the key byte is 0 to 4.</summary>
    KeyLabel,

    /// <summary>A trigger's enter label: 0 and 255 none, 254 shows Leave Area.</summary>
    EnterLabel,

    /// <summary>A trigger's leave label: 0 and 255 none, 254 clears the message.</summary>
    LeaveLabel,

    /// <summary>A trigger's action label: 0 and 255 none, 128 and up never run.</summary>
    ActionLabel,

    /// <summary>A code text reference whose zero word is a zero-length inline string.</summary>
    Text,

    /// <summary>SPAWN's text reference, whose zero word is no name.</summary>
    OptionalText,

    /// <summary>A resource name or prefix, printed as a quoted string.</summary>
    FileName,

    /// <summary>A cell pair: this operand and the next, printed <c>(first,second)</c>.</summary>
    Cell,

    /// <summary>A cell rectangle: this operand and the next three, printed <c>(o1,o2)..(o3,o4)</c>.</summary>
    Rect,

    /// <summary>An operand printed by the one before it (the second of a cell pair, the rest of a rectangle).</summary>
    Consumed,

    /// <summary>SETBLOCK's passability value: 1 solid, 0 open.</summary>
    Solid,

    /// <summary>GIVE and TAKE's item kind: 0 weapon, 1 armor, 2 potion.</summary>
    ItemKind,

    /// <summary>GIVE and TAKE's row of startup.scr's table of the kind before it.</summary>
    ItemRow,

    /// <summary>PLACELOOT's row of this script's kind-6 table.</summary>
    PickupRow,

    /// <summary>HEADICON and SAYAT's icon value.</summary>
    Icon,

    /// <summary>EFFECT and EFFECTLOOP's kind, mapped to an /oh_magic.cml sprite.</summary>
    EffectKind,

    /// <summary>EFFECTLOOP's replay period in seconds.</summary>
    LoopSeconds,

    /// <summary>SPRANIM's animation index.</summary>
    Animation,

    /// <summary>BINDKEY and UNBINDKEY's key byte: action code 3 + k.</summary>
    ActionKey,

    /// <summary>WALKTO's mode: 0 and 1 walk y first, others x first.</summary>
    WalkMode,

    /// <summary>LOADLANG's table: 0 the primary table, others an overlay.</summary>
    TextTable,

    /// <summary>SETATTR's key and its argument.</summary>
    Attribute,

    /// <summary>MSG's color byte.</summary>
    MessageColor,

    /// <summary>MSG's position byte.</summary>
    MessagePosition
}

/// <summary>One operand's name in the listing and its role.</summary>
/// <param name="Name">The name printed before <c>=</c>; empty when the value prints alone (CALL's label, SETATTR's key).</param>
/// <param name="Role">How the value prints.</param>
internal sealed record OblivionMobileOperandMeaning(string Name, OblivionMobileOperandRole Role);

/// <summary>
///     The meaning of every operand of every Oblivion mobile opcode 0 to 79, in the reader's operand order, and the notes
///     that depend on the build. The names are BethesdaMultitool's; the game carries none. Sources: the interpreter
///     readings summarized in docs/formats/reference/travels-mobile.md ("Oblivion mobile: script opcode names", "what the
///     scripts place at level start", "script listings"). Every gloss holds in the three staged builds (the China cases
///     of opcodes 14, 24, 46, 53, 68 and 69 were read and equal the English ones); two things differ by build and are
///     decided here alone: <see cref="EffectOf" /> (kind 3 is effect 15 only in 2007-9-10) and
///     <see cref="SelectsTextTable" /> (2007-9-10 reads LOADLANG's operands and drops them).
/// </summary>
internal static class OblivionMobileScriptOperandMeanings
{
    /// <summary>The build note of opcode 79 outside 2007-9-10.</summary>
    public const string NoCase79Note =
        "no case 79 in 2006-7-14 and 2007-9-20: they skip the opcode and read no operand; decoded as 2007-9-10 reads it";

    /// <summary>The note of COMBATAI and SETWINGS when the second byte is 0 or 1.</summary>
    public const string EmptySlotInStepNote =
        "the second byte is read only when the slot holds an actor; with an empty slot the engine runs this byte as opcode 0 or 1 and continues in step";

    /// <summary>The start of the note of COMBATAI and SETWINGS when the second byte is 2 or more; the byte follows.</summary>
    public const string EmptySlotOpcodeNote =
        "the second byte is read only when the slot holds an actor; with an empty slot the engine runs this byte as opcode ";

    /// <summary>The build note of LOADLANG in 2007-9-10.</summary>
    public const string LoadLang20070910Note = "2007-9-10 reads both operands and drops them";

    /// <summary>The note of DESPAWN of slot 0.</summary>
    public const string PlayerDespawnNote = "the player's death and Continue path";

    /// <summary>The start of the note of BINDKEY with a key byte above 4; the second byte follows.</summary>
    public const string BindKeyNextNote = "the engine reads no second byte here and runs ";

    private static readonly OblivionMobileOperandMeaning[][] Table = BuildTable();

    /// <summary>One meaning per operand of <see cref="OblivionMobileScriptOpcodes.Find" />'s row, in the same order; empty for 80 and up.</summary>
    /// <param name="opcode">The opcode.</param>
    /// <returns>The meanings.</returns>
    public static IReadOnlyList<OblivionMobileOperandMeaning> Of(byte opcode)
    {
        if (opcode >= Table.Length)
        {
            return [];
        }

        return Table[opcode];
    }

    /// <summary>
    ///     The /oh_magic.cml sprite an EFFECT or EFFECTLOOP kind plays: 0, 1 and 2 are 8, 9 and 10 in every build; 3 is
    ///     15 in 2007-9-10 and 3 in the two other builds; any other value is itself. Null for 3 when the build is not
    ///     known.
    /// </summary>
    /// <param name="kind">The kind operand.</param>
    /// <param name="interpreter">The build.</param>
    /// <returns>The effect, or null.</returns>
    public static int? EffectOf(int kind, OblivionMobileInterpreter interpreter)
    {
        if (kind == 3)
        {
            return interpreter switch
            {
                OblivionMobileInterpreter.China20070910 => 15,
                OblivionMobileInterpreter.Unknown => null,
                _ => 3
            };
        }

        return kind switch
        {
            0 => 8,
            1 => 9,
            2 => 10,
            _ => kind
        };
    }

    /// <summary>Whether LOADLANG's table operand selects a table in this build (every build but 2007-9-10).</summary>
    /// <param name="interpreter">The build.</param>
    /// <returns>True when it does, or when the build is not known.</returns>
    public static bool SelectsTextTable(OblivionMobileInterpreter interpreter)
    {
        return interpreter != OblivionMobileInterpreter.China20070910;
    }

    /// <summary>
    ///     The note an instruction carries whatever the build: the empty-slot reading of COMBATAI and SETWINGS, the player
    ///     path of DESPAWN 0, BINDKEY's missing second byte. Null for every other instruction.
    /// </summary>
    /// <param name="instruction">The instruction.</param>
    /// <returns>The note, or null.</returns>
    public static string? InstructionNote(OblivionMobileScriptInstruction instruction)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        var operands = instruction.Operands;
        switch (instruction.Opcode)
        {
            case 78:
            case 79:
                var flag = operands[1].Value;
                return flag <= 1
                    ? EmptySlotInStepNote
                    : EmptySlotOpcodeNote + flag.ToString(CultureInfo.InvariantCulture);
            case 20 when operands[0].Value == 0:
                return PlayerDespawnNote;
            case 14 when operands[0].Value > 4:
                return BindKeyNextNote + operands[1].Value.ToString(CultureInfo.InvariantCulture) + " as the next opcode";
            default:
                return null;
        }
    }

    /// <summary>
    ///     The note of an instruction that one build runs differently from the others; null when the build is not known
    ///     or the instruction runs the same in it.
    /// </summary>
    /// <param name="instruction">The instruction.</param>
    /// <param name="interpreter">The build.</param>
    /// <returns>The note, or null.</returns>
    public static string? BuildNote(OblivionMobileScriptInstruction instruction, OblivionMobileInterpreter interpreter)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        if (interpreter == OblivionMobileInterpreter.Unknown)
        {
            return null;
        }

        var china = interpreter != OblivionMobileInterpreter.English20060714;
        var china0910 = interpreter == OblivionMobileInterpreter.China20070910;
        switch (instruction.Opcode)
        {
            case 10:
                var frame = instruction.Operands[0].Value;
                if (!china && frame == 4)
                {
                    return "2006-7-14: frame 4 opens the copyright page instead";
                }

                return china && frame is >= 1 and <= 4 ? "China builds: frames 1 to 4 change no state" : null;
            case 48:
                return china0910
                    ? "2007-9-10 restores a saved map"
                    : "2006-7-14 and 2007-9-20 clear the map's graphic layers";
            case 56:
                return china0910 ? LoadLang20070910Note : null;
            case 72:
                return china0910 ? "2007-9-10 reads the string and does nothing" : null;
            case 79:
                return china0910 ? null : NoCase79Note;
            default:
                return null;
        }
    }

    private static OblivionMobileOperandMeaning M(string name, OblivionMobileOperandRole role)
    {
        return new OblivionMobileOperandMeaning(name, role);
    }

    private static OblivionMobileOperandMeaning[][] BuildTable()
    {
        const OblivionMobileOperandRole plain = OblivionMobileOperandRole.Plain;
        const OblivionMobileOperandRole slot = OblivionMobileOperandRole.Slot;
        const OblivionMobileOperandRole consumed = OblivionMobileOperandRole.Consumed;
        var x = M("x", plain);
        var y = M("y", plain);
        var theSlot = M("slot", slot);
        var ignored = M("ignored", OblivionMobileOperandRole.Ignored);
        var text = M("text", OblivionMobileOperandRole.Text);
        var cell = M("cell", OblivionMobileOperandRole.Cell);
        var second = M("second", consumed);
        var rect = new[]
        {
            M("cells", OblivionMobileOperandRole.Rect), M("o2", consumed), M("o3", consumed), M("o4", consumed)
        };
        var triggers = new[]
        {
            M("enter", OblivionMobileOperandRole.EnterLabel), M("leave", OblivionMobileOperandRole.LeaveLabel),
            M("action", OblivionMobileOperandRole.ActionLabel)
        };
        var item = new[]
        {
            theSlot, M("kind", OblivionMobileOperandRole.ItemKind), M("row", OblivionMobileOperandRole.ItemRow)
        };
        var effect = M("kind", OblivionMobileOperandRole.EffectKind);
        var template = M("template", OblivionMobileOperandRole.Template);

        var table = new OblivionMobileOperandMeaning[OblivionMobileScriptOpcodes.MaxOpcode + 1][];
        for (var code = 0; code < table.Length; code++)
        {
            table[code] = [];
        }

        // Read in the interpreter cases (docs/formats/reference/travels-mobile.md, "Oblivion mobile: script opcode names"
        // and "script listings"); the cell, label and template rules are the level-start reading of the same file.
        table[3] = [text];
        table[4] = [M("width", plain), M("height", plain)];
        table[5] = [ignored];
        table[6] = [ignored];
        table[7] = [M("collide", OblivionMobileOperandRole.Flag)];
        table[8] = [M("map", OblivionMobileOperandRole.FileName), M("sprites", OblivionMobileOperandRole.FileName)];
        table[9] = [M("file", OblivionMobileOperandRole.IgnoredText)];
        table[10] = [M("frame", plain), M("fill", OblivionMobileOperandRole.Rgb)];
        table[11] = [M("ms", plain)];
        table[13] = [ignored];
        table[14] = [M("key", OblivionMobileOperandRole.ActionKey), M(string.Empty, OblivionMobileOperandRole.KeyLabel)];
        table[15] = [M("name", OblivionMobileOperandRole.OptionalText), theSlot, template, x, y];
        table[16] = [cell, second, .. triggers];
        table[17] = [theSlot, x, y];
        table[18] = [cell, second, M("layer", plain), M("tile", plain)];
        table[19] = [M("input", OblivionMobileOperandRole.Flag)];
        table[20] = [theSlot];
        table[21] = [M("slots", OblivionMobileOperandRole.Slots)];
        table[22] = [cell, second, M("solid", OblivionMobileOperandRole.Solid)];
        table[23] = [M(string.Empty, OblivionMobileOperandRole.Label)];
        table[24] = [theSlot, M("animation", OblivionMobileOperandRole.Animation)];
        table[25] = [x, y];
        table[26] = [theSlot];
        table[27] = [cell, second];
        table[28] = [M("key", OblivionMobileOperandRole.ActionKey)];
        table[29] = [M("script", OblivionMobileOperandRole.FileName)];
        table[32] = [theSlot, ignored, M("death", OblivionMobileOperandRole.Label)];
        table[33] = [theSlot, ignored];
        table[34] = [theSlot, M(string.Empty, OblivionMobileOperandRole.Attribute)];
        table[35] = [ignored];
        table[36] = [theSlot, x, y];
        table[37] = item;
        table[38] = item;
        table[39] =
        [
            text, M("seconds", plain), M("color", OblivionMobileOperandRole.MessageColor),
            M("position", OblivionMobileOperandRole.MessagePosition)
        ];
        table[41] = [theSlot, x];
        table[42] = [theSlot, y];
        table[43] = [M("sprites", OblivionMobileOperandRole.FileName)];
        table[46] = [theSlot, M("icon", OblivionMobileOperandRole.Icon)];
        table[47] = [M("row", plain), M("action", OblivionMobileOperandRole.Label), M("enter", OblivionMobileOperandRole.Label)];
        table[49] = [M("pickup", OblivionMobileOperandRole.PickupRow), cell, second];
        table[50] = [.. rect, .. triggers];
        table[51] = rect;
        table[52] = [theSlot, M("mode", OblivionMobileOperandRole.WalkMode), x, y];
        table[53] = [theSlot, M("icon", OblivionMobileOperandRole.Icon), text];
        table[56] = [M("file", OblivionMobileOperandRole.IgnoredText), M("table", OblivionMobileOperandRole.TextTable)];
        table[58] = [template, M("level", plain)];
        table[59] = [theSlot, M("drops", OblivionMobileOperandRole.Flag)];
        table[64] = [M("fill", OblivionMobileOperandRole.Rgb)];
        table[65] = [theSlot, M("level", plain)];
        table[66] = [text];
        table[67] = [template];
        table[68] = [effect, x, y];
        table[69] = [effect, x, y, M("seconds", OblivionMobileOperandRole.LoopSeconds)];
        table[70] = [x, y];
        table[71] = [x, y];
        table[72] = [M("prefix", OblivionMobileOperandRole.FileName)];
        table[75] = [theSlot];
        table[76] = [M("hud", OblivionMobileOperandRole.Flag)];
        table[78] = [theSlot, M("attacks", OblivionMobileOperandRole.Flag)];
        table[79] = [theSlot, M("wings", OblivionMobileOperandRole.Flag)];
        return table;
    }
}
