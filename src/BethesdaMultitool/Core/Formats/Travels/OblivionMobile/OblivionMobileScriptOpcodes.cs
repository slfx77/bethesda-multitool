namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     The instruction set of the Oblivion mobile J2ME <c>.scr</c> byte-code: one row per opcode
///     an interpreter has a case for, giving the mnemonic and the exact operand widths. Original
///     RE (2026-09-05) from the 32 English retail scripts, extended 2026-11-11 to the two China
///     builds. The mnemonics are this decoder's (the game carries no names), and each says what
///     the case does: on 2026-11-12 every case was read in the English and China 2007-9-10 javap
///     listings (0 to 78, and 79 in 2007-9-10), and in the China 2007-9-20 listing by case body
///     or call list. Where one build's case does nothing, the name says what the others do and
///     the row's comment says which build ignores it; 48 keeps a placeholder because its builds
///     do opposite things.
///     <para>
///         The table is the union of the staged builds' interpreters, and the decoder does not know
///         a script's build. The English (2006-7-14) and China 2007-9-20 switches run 0 to 78; the
///         China 2007-9-10 switch runs 0 to 79. Every case 0 to 78 reads the same operands in the
///         three interpreters, and the SETATTR (34) keys and the definition blocks are read by the
///         same code (Read in their javap listings), so every width here is the interpreter's in
///         all three builds, with two kinds of conditional second byte that the decoder always
///         reads: 78 and 79 read it only when the slot holds an actor, and 14 only when its first
///         byte is 0 to 4. Tiling (each chunk decoding exactly to the next label marker) is the
///         Measured companion, not the basis: it cannot settle a single-use opcode.
///     </para>
///     <para>
///         Why the table carries opcodes that never occur: 65 of the 80 codes occur in the staged
///         scripts (the English and China 2007-9-20 scripts use 61, the China 2007-9-10 scripts all
///         65), and the other 15 are dead only in these builds. An operand-width table with holes
///         cannot skip an instruction it has never seen, so the first script from another build
///         that used one would desync the decoder for the rest of the chunk and produce
///         plausible-looking garbage rather than an error. Every row therefore has a width, and the
///         rows no staged script reaches are flagged <c>Observed == false</c> (see
///         <see cref="OblivionMobileOpcodeInfo.Observed" />).
///     </para>
///     <para>
///         Opcodes 80 and above are rejected. Every interpreter ignores them (no operands, no
///         error), as the English and China 2007-9-20 ones ignore 79, but a decoder cannot tell "a
///         future opcode" from "we lost sync three instructions ago", and silently continuing is
///         how a desync turns into wrong output instead of a thrown message naming the byte.
///     </para>
/// </summary>
internal static class OblivionMobileScriptOpcodes
{
    /// <summary>
    ///     Highest opcode with a case in any staged build's interpreter. 79 has one only in the China
    ///     2007-9-10 interpreter (the English and China 2007-9-20 switches end at 78 and ignore it);
    ///     80 and up are ignored by every build.
    /// </summary>
    public const byte MaxOpcode = 79;

    /// <summary>Pops the call stack. Every retail chunk's last instruction is this one.</summary>
    public const byte Return = 2;

    /// <summary>Pushes another label onto the call stack (its operand is a label id).</summary>
    public const byte Call = 23;

    /// <summary>Loads a map: a <c>.jtm</c> tile map and then the <c>.cml</c> sprite set beside it.</summary>
    public const byte LoadMap = 8;

    /// <summary>Replaces the running script with another <c>.scr</c>.</summary>
    public const byte LoadScript = 29;

    /// <summary>
    ///     Selects the <c>lang_N.txt</c> overlay; the string operand is read and discarded. The China
    ///     2007-9-10 engine discards both operands (it has one text table and no overlay).
    /// </summary>
    public const byte LoadLang = 56;

    /// <summary>
    ///     Releases every cached image whose name starts with the string operand; nothing is loaded.
    ///     The English engine also empties its second image cache, and the China 2007-9-20 engine
    ///     clears the image and sprite slots that held a released image. The China 2007-9-10
    ///     interpreter reads the string and does nothing. The most common instruction in the
    ///     English scripts (684).
    /// </summary>
    public const byte FreeImages = 72;

    /// <summary>
    ///     Writes one field of a live actor, chosen by a key byte whose value selects the operand
    ///     width that follows.
    /// </summary>
    public const byte SetAttribute = 34;

    private const OblivionMobileOperandForm U8 = OblivionMobileOperandForm.UInt8;
    private const OblivionMobileOperandForm U16 = OblivionMobileOperandForm.UInt16;
    private const OblivionMobileOperandForm U24 = OblivionMobileOperandForm.UInt24;
    private const OblivionMobileOperandForm S8 = OblivionMobileOperandForm.Text8;
    private const OblivionMobileOperandForm S16 = OblivionMobileOperandForm.Text16;
    private const OblivionMobileOperandForm Txt = OblivionMobileOperandForm.TextRef;
    private const OblivionMobileOperandForm Txt0 = OblivionMobileOperandForm.OptionalTextRef;
    private const OblivionMobileOperandForm Lab = OblivionMobileOperandForm.LabelId;
    private const OblivionMobileOperandForm Oid = OblivionMobileOperandForm.ObjectSlot;
    private const OblivionMobileOperandForm Lst = OblivionMobileOperandForm.ByteList;
    private const OblivionMobileOperandForm Cmd = OblivionMobileOperandForm.SubCommand;

    private static readonly OblivionMobileOpcodeInfo?[] TableByCode = BuildTable();

    private static readonly byte[] SubCommandWidths = BuildSubCommandWidths();

    /// <summary>
    ///     The row for <paramref name="opcode" />, or null when no staged build's interpreter has a
    ///     case for it (80 and above). A caller that gets null must stop rather than assume no
    ///     operands.
    /// </summary>
    public static OblivionMobileOpcodeInfo? Find(byte opcode)
    {
        return opcode < TableByCode.Length ? TableByCode[opcode] : null;
    }

    /// <summary>
    ///     Operand bytes that follow key <paramref name="subCommand" /> of opcode 34 (SETATTR).
    ///     A key names the field of the live actor that the case writes, the same field that
    ///     actor-template key k sets at a spawn; the case then recomputes the actor's derived
    ///     values. Keys 2-6, 8-13 and 18-20 take one byte, 7/14/15 take a big-endian u16, and
    ///     every other key takes nothing, which is why a decoder cannot treat 34 as a fixed-width
    ///     instruction (11 and 12 read their byte and write no field). Retail uses 11 of the keys
    ///     (14 x69, 7 x32, 15 x29).
    /// </summary>
    public static int SubCommandOperandWidth(byte subCommand)
    {
        return SubCommandWidths[subCommand];
    }

    private static byte[] BuildSubCommandWidths()
    {
        var widths = new byte[256];
        foreach (var cmd in new byte[] { 2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 13, 18, 19, 20 })
        {
            widths[cmd] = 1;
        }

        foreach (var cmd in new byte[] { 7, 14, 15 })
        {
            widths[cmd] = 2;
        }

        return widths;
    }

    private static OblivionMobileOpcodeInfo?[] BuildTable()
    {
        var table = new OblivionMobileOpcodeInfo?[MaxOpcode + 1];

        // Observed: a staged script decodes to each of these 65 opcodes, dead bytes included
        // (English 61 opcodes over 3,844 instructions; China 2007-9-10 65 over 3,971). Every chunk
        // decodes exactly to the next label marker.
        Add(table, 0, "ERR0", true);
        Add(table, 2, "RET", true);
        Add(table, 3, "SAY", true, Txt);

        // China 2007-9-10 only, once: l12_12.scr byte 237 (05 01). Every build's case reads one
        // byte and does nothing with it.
        Add(table, 5, "NOP5", true, U8);

        // China 2007-9-10 only, in l04_4b.scr's five dead bytes (00 06 01 28 02), where 06 is the
        // label byte of an orphaned marker. Every build's case reads one byte and drops it.
        Add(table, 6, "NOP6", true, U8);

        // The player's wall collision, 0 off and 1 on; it applies when the player is next
        // spawned, and in the English build every LOADSCR turns it back on.
        Add(table, 7, "SETCOLLIDE", true, U8);
        Add(table, 8, "LOADMAP", true, S8, S8);
        Add(table, 9, "NOP9", true, S8);

        // Frame N of the interface sprite set over an RGB fill (state 8); the English interpreter
        // opens the copyright page (state 21) for N = 4 instead, and both China interpreters store
        // 1 to 4 without a state change, so only 5 and up show there.
        Add(table, 10, "SPLASH", true, U8, U24);
        Add(table, 11, "WAIT", true, U16);

        // Game state 0, the map with live actors, unless PLEASEWAIT's lock is held or the game is
        // in state 12.
        Add(table, 12, "STATE0", true);

        // Creates the actor in a slot from an actor template and places it; the optional text
        // is its display name. Slot 0 re-places the existing player. No dialog opens.
        Add(table, 15, "SPAWN", true, Txt0, U8, U8, U16, U16);

        // A cell's three script triggers: labels CALLed as the player crosses into and out of it
        // and on the action key there. No tile changes (SETTILE writes tiles).
        Add(table, 16, "TRIGCELL", true, U8, U8, U8, U8, U8);

        // A walk target: the actor walks there over the following frames (TELEPORT places).
        Add(table, 17, "MOVETO", true, Oid, U16, U16);
        Add(table, 18, "SETTILE", true, U8, U8, U8, U8);
        Add(table, 19, "PLAYERINPUT", true, U8);

        // Removes the actor in a slot. Slot 0 is the player's death path instead: the Continue
        // screen, then the point SETRESPAWN set.
        Add(table, 20, "DESPAWN", true, U8);
        Add(table, 21, "WAITSPR", true, Lst);
        Add(table, 22, "SETBLOCK", true, U8, U8, U8);
        Add(table, 23, "CALL", true, Lab);
        Add(table, 24, "SPRANIM", true, Oid, U8);
        Add(table, 25, "CAMCENTER", true, U16, U16);
        Add(table, 26, "CAMFOLLOW", true, U8);
        Add(table, 27, "TRIGCELLCLR", true, U8, U8);
        Add(table, 29, "LOADSCR", true, S8);
        Add(table, 32, "ONDEATH", true, Oid, U8, U8);
        Add(table, 34, "SETATTR", true, Oid, Cmd);
        Add(table, 35, "NOP35", true, U8);
        Add(table, 36, "TELEPORT", true, Oid, U16, U16);
        Add(table, 37, "GIVE", true, Oid, U8, U8);
        Add(table, 39, "MSG", true, Txt, U8, U8, U8);
        Add(table, 40, "MSGCLR", true);
        Add(table, 41, "MOVEX", true, Oid, U16);
        Add(table, 42, "MOVEY", true, Oid, U16);
        Add(table, 43, "LOADUI", true, S8);
        Add(table, 44, "MAINMENU", true);
        Add(table, 45, "SHOPSAVEMENU", true);
        Add(table, 46, "HEADICON", true, Oid, U8);

        // Generates a random level from a level-parameters row; the shop is SHOPSAVEMENU.
        Add(table, 47, "GENLEVEL", true, U8, U8, U8);
        Add(table, 49, "PLACELOOT", true, U8, U8, U8);
        Add(table, 50, "TRIGRECT", true, U8, U8, U8, U8, U8, U8, U8);
        Add(table, 51, "TRIGRECTCLR", true, U8, U8, U8, U8);
        Add(table, 52, "WALKTO", true, U8, U8, U16, U16);
        Add(table, 53, "SAYAT", true, U8, U8, Txt);

        // Selects the lang_N.txt overlay; the China 2007-9-10 interpreter reads both operands and
        // drops them.
        Add(table, 56, "LOADLANG", true, S8, U8);
        Add(table, 58, "SETLEVEL", true, U8, U8);
        Add(table, 59, "SETLOOTDROP", true, Oid, U8);
        Add(table, 60, "WAITKEY", true);
        Add(table, 61, "ENDING", true);
        Add(table, 64, "SETCOLOR", true, U24);

        // China 2007-9-10 only, once: end_16.scr byte 188 (41 00 18). Raises the actor in the
        // slot one level at a time to the level byte, each level adding 1 to its seven
        // attributes; a level at or below the current one changes nothing.
        Add(table, 65, "LEVELUP", true, Oid, U8);
        Add(table, 66, "SCROLLTEXT", true, Txt);

        // Restores an actor template to its first-loaded row; no live actor changes.
        Add(table, 67, "RESETTMPL", true, U8);

        // An /oh_magic.cml effect at x, y: shown once (68), or replayed every N seconds until
        // EFFECTCLR removes it (69). No build plays a sound here.
        Add(table, 68, "EFFECT", true, U8, U16, U16);
        Add(table, 69, "EFFECTLOOP", true, U8, U16, U16, U8);
        Add(table, 70, "EFFECTCLR", true, U16, U16);
        Add(table, 71, "SETRESPAWN", true, U16, U16);

        // Releases every cached image whose name starts with the string; nothing is loaded. The
        // China 2007-9-10 interpreter reads the string and does nothing.
        Add(table, 72, "FREEIMG", true, S16);

        // The Please Wait screen; it also blocks game-state changes until UNLOCKSTATE.
        Add(table, 73, "PLEASEWAIT", true);
        Add(table, 74, "UNLOCKSTATE", true);
        Add(table, 75, "TOGGLEINVULN", true, Oid);
        Add(table, 76, "SETHUD", true, U8);
        Add(table, 77, "CREDITS", true);
        Add(table, 78, "COMBATAI", true, Oid, U8);

        // China 2007-9-10 interpreter only, once: end_16.scr byte 627 (4F 02 01). A slot byte, then
        // a value byte the engine reads only when the slot holds an actor, as 78; 1 draws
        // /wings.png on the actor. 0, 1 or 2 operand bytes tile; only 2 decodes without the error
        // opcode 1.
        Add(table, 79, "SETWINGS", true, Oid, U8);

        // Unobserved: every interpreter has a case for each, but no staged script reaches them.
        // Widths carried so a script from another build still decodes.
        Add(table, 1, "ERR1", false);
        Add(table, 4, "SCREENSIZE", false, U8, U8);
        Add(table, 13, "NOP13", false, U8);
        Add(table, 14, "BINDKEY", false, U8, Lab);
        Add(table, 28, "UNBINDKEY", false, U8);
        Add(table, 30, "NOP30", false);
        Add(table, 31, "NOP31", false);
        Add(table, 33, "CLRONDEATH", false, U8, U8);
        Add(table, 38, "TAKE", false, Oid, U8, U8);

        // The English and China 2007-9-20 cases clear the map's graphic layers; the China
        // 2007-9-10 case restores a saved map. No one name holds for both.
        Add(table, 48, "OP48", false);
        Add(table, 54, "NOP54", false);
        Add(table, 55, "NOP55", false);
        Add(table, 57, "NOP57", false);
        Add(table, 62, "NOP62", false);
        Add(table, 63, "NOP63", false);

        return table;
    }

    private static void Add(
        OblivionMobileOpcodeInfo?[] table,
        byte code,
        string mnemonic,
        bool observed,
        params OblivionMobileOperandForm[] operands)
    {
        table[code] = new OblivionMobileOpcodeInfo(code, mnemonic, observed, operands);
    }
}

/// <summary>
///     How one operand is laid out. <c>Text8</c>/<c>Text16</c> are length-prefixed byte strings
///     (u8 and big-endian u16 length respectively, ISO-8859-1 bytes). <c>TextRef</c> is the
///     engine's "lang id or inline string" word — see <see cref="OblivionMobileScript" /> for the
///     trap that the code form is two bytes wide while the definition-block form is one.
/// </summary>
internal enum OblivionMobileOperandForm
{
    /// <summary>One unsigned byte.</summary>
    UInt8,

    /// <summary>Two bytes, big-endian.</summary>
    UInt16,

    /// <summary>Three bytes, big-endian — only ever an RGB colour in the corpus.</summary>
    UInt24,

    /// <summary>u8 length followed by that many ISO-8859-1 bytes.</summary>
    Text8,

    /// <summary>Big-endian u16 length followed by that many ISO-8859-1 bytes.</summary>
    Text16,

    /// <summary>Big-endian u16: <c>0xFxxx</c> is lang id <c>xxx</c>, otherwise an inline length.</summary>
    TextRef,

    /// <summary>As <see cref="TextRef" />, but a zero word means "no text" rather than an empty one.</summary>
    OptionalTextRef,

    /// <summary>One byte naming a label in this script's own table.</summary>
    LabelId,

    /// <summary>One byte naming a live object/actor slot.</summary>
    ObjectSlot,

    /// <summary>u8 count followed by that many bytes.</summary>
    ByteList,

    /// <summary>Opcode 34's sub-command byte, whose value picks the width that follows it.</summary>
    SubCommand
}

/// <summary>One interpreter case: the opcode, this spec's mnemonic, and its operand widths.</summary>
/// <param name="Code">The opcode byte.</param>
/// <param name="Mnemonic">This decoder's name for it, saying what the case does; the game carries no names.</param>
/// <param name="Observed">
///     True when a script of a staged build decodes to this opcode, dead bytes included (65 rows:
///     the English and China 2007-9-20 scripts use 61, the China 2007-9-10 scripts all 65). It says
///     the opcode occurs, not that tiling proves its width: 79 tiles with 0, 1 or 2 operand bytes, 5
///     with any width from 0 to 4, and 6 occurs only as a marker byte. Every width, flagged or not,
///     is the interpreter's in all three builds. The engine reads the second byte of 78 and 79 only
///     when the slot holds an actor, and the second byte of 14 only when the first is 0 to 4; the
///     decoder always reads two.
/// </param>
/// <param name="Operands">Operand forms, in the order the bytes follow the opcode.</param>
internal sealed record OblivionMobileOpcodeInfo(
    byte Code,
    string Mnemonic,
    bool Observed,
    IReadOnlyList<OblivionMobileOperandForm> Operands);
