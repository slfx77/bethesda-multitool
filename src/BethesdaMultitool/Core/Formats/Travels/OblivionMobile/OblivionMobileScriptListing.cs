using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>Which interpreter a build runs; chosen by the text-table family its loader opens.</summary>
internal enum OblivionMobileInterpreter
{
    /// <summary>No text table was read, so the build is not known.</summary>
    Unknown,

    /// <summary>The English build of 2006-7-14 (<c>lang_N.txt</c>).</summary>
    English20060714,

    /// <summary>The China build of 2007-9-20 (<c>lang_N.dat</c>).</summary>
    China20070920,

    /// <summary>The China build of 2007-9-10 (the single <c>lang.dat</c>).</summary>
    China20070910
}

/// <summary>What a listing resolves through, besides the script itself.</summary>
/// <param name="Interpreter">The build, for the per-build notes and the effect kind 3.</param>
/// <param name="Text">A lang id to the text in force for this script, or null when no table carries it.</param>
/// <param name="TextTables">One phrase naming the tables, for the header.</param>
/// <param name="Templates">startup.scr's actor templates (<see cref="OblivionMobileActorTemplates.Read" />), or empty.</param>
/// <param name="Startup">startup.scr, for template rows and item names, or null when the install has none.</param>
/// <param name="StartupText">A lang id to the text in force for startup.scr, for item names.</param>
internal sealed record OblivionMobileListingContext(
    OblivionMobileInterpreter Interpreter,
    Func<int, string?> Text,
    string TextTables,
    IReadOnlyList<OblivionMobileActorTemplate> Templates,
    OblivionMobileScript? Startup,
    Func<int, string?> StartupText)
{
    /// <summary>
    ///     The player's name by the new-game rule (docs/formats/reference/travels-mobile.md, "Oblivion mobile:
    ///     conversations"); null when no new-game SPAWN names it in this install.
    /// </summary>
    public string? PlayerName { get; init; }
}

/// <summary>What one listing line is about.</summary>
internal enum OblivionMobileListingLineKind
{
    /// <summary>A comment line before the blocks.</summary>
    Header,

    /// <summary>One definition block, or a line after them: the script's pickup list or its unread bytes.</summary>
    Block,

    /// <summary>One label: its offset, its length and what reaches it.</summary>
    Label,

    /// <summary>One decoded instruction.</summary>
    Instruction
}

/// <summary>One line of a listing.</summary>
/// <param name="Kind">What the line is about.</param>
/// <param name="Offset">The byte offset of the block, label or instruction; null for a header line and the pickup-list line.</param>
/// <param name="Label">The label an instruction or label line belongs to; null otherwise.</param>
/// <param name="Text">The line, without a line break.</param>
internal sealed record OblivionMobileListingLine(OblivionMobileListingLineKind Kind, int? Offset, byte? Label, string Text);

/// <summary>
///     An Oblivion mobile <c>.scr</c> script as a listing in BethesdaMultitool's own notation: a header, one line per
///     definition block, then each label in ascending offset order with its instructions, each with its absolute decimal
///     offset, its mnemonic and its operands named and glossed where a reading of the game settles them
///     (docs/formats/reference/travels-mobile.md, "Oblivion mobile: script listings"). The game ships byte code only; the
///     names are this tool's. Everything comes from the reader's decode (<see cref="OblivionMobileScript" />); nothing is
///     decoded twice and no width is decided here.
///     <para>
///         Bounds: one line per header line (five, six for a script above <see cref="MaximumScriptBytes" />, which is not
///         listed), block, label and instruction, and at most two more after the blocks (the script's pickup list, its
///         unread bytes); a resolved text is cut at <see cref="MaximumTextChars" /> source
///         characters; every printed string is escaped onto one line (<see cref="Escape" />). A SAY or SAYAT line
///         before its label's first RET ends with its speaker note (<see cref="OblivionMobileConversations" />;
///         docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
///     </para>
/// </summary>
internal static class OblivionMobileScriptListing
{
    /// <summary>Largest script listed; a larger one gets the header and one line saying so.</summary>
    public const int MaximumScriptBytes = 1 << 20;

    /// <summary>Characters of one resolved text before it is cut with a marker.</summary>
    public const int MaximumTextChars = 2000;

    /// <summary>The note of an instruction after its label's first RET.</summary>
    public const string UnreachableNote = "unreachable: after this label's RET";

    /// <summary>What a lang reference prints when no table in force carries its id.</summary>
    public const string NoTextInForce = "(no text in force; the game shows an empty string)";

    /// <summary>The label header part of label 1.</summary>
    public const string EntryReach = "entry: the loader calls label 1";

    /// <summary>The label header part of a label no operand names.</summary>
    public const string NotNamed = "not named by any operand of this script";

    /// <summary>The label header part of a chunk whose last instruction is not RET.</summary>
    public const string NoReturn = "no RET at its end";

    private const int OffsetColumns = 7;

    private const int MnemonicColumns = 13;

    private const int LastKeyWithLabel = 4;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] Colors = ["black", "white", "red", "blue", "yellow", "green"];

    private static readonly string[] Positions =
    [
        "bottom line, centered", "bottom line, centered, blinking", "bottom line, scrolls in from the left",
        "bottom line, scrolls in from the right"
    ];

    private static readonly string[] Icons =
    [
        "none", "sprite 203 over backdrop 202 of the actor's atlas", "sprite 204 over backdrop 202 of the actor's atlas",
        "sprite 205 over backdrop 202 of the actor's atlas", "backdrop 202 only"
    ];

    private static readonly string?[] Animations =
    [
        "no walk, no target", "walking", "escort walk, first leg", "escort walk, second leg", "attacking", null, "dead",
        "the player's bow shot"
    ];

    private static readonly string[] ActionKeys =
    [
        "game action UP", "game action DOWN", "game action LEFT", "game action RIGHT", "game action FIRE"
    ];

    private static readonly string[] ItemKinds = ["weapon", "armor", "potion"];

    /// <summary>A kind-6 row's item keys after gold (key 2), in the order the level start tries them.</summary>
    private static readonly (byte Key, OblivionMobileBlockKind Kind, string Word)[] PickupItems =
    [
        (4, OblivionMobileBlockKind.Armor, "armor"),
        (3, OblivionMobileBlockKind.Weapon, "weapon"),
        (5, OblivionMobileBlockKind.Potion, "potion")
    ];

    /// <summary>The listing's lines, each SAY and SAYAT with its speaker note.</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="context">What the listing resolves through.</param>
    /// <returns>The lines, in order.</returns>
    public static IReadOnlyList<OblivionMobileListingLine> Lines(OblivionMobileScript script,
        OblivionMobileListingContext context)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        return Lines(script, context, OblivionMobileConversations.Read(script, context));
    }

    /// <summary>The listing's lines, with the speaker notes of the script's conversations already read.</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="context">What the listing resolves through.</param>
    /// <param name="conversations">What <see cref="OblivionMobileConversations.Read" /> gives for this script and context.</param>
    /// <returns>The lines, in order.</returns>
    public static IReadOnlyList<OblivionMobileListingLine> Lines(OblivionMobileScript script,
        OblivionMobileListingContext context, OblivionMobileScriptConversations conversations)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(conversations);

        var lines = new List<OblivionMobileListingLine>();
        AddHeader(lines, script, context);
        if (script.Size > MaximumScriptBytes)
        {
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Header, null, null,
                string.Create(Invariant,
                    $"; not listed: {script.Size} bytes, above the {MaximumScriptBytes}-byte limit.")));
            return lines;
        }

        foreach (var block in script.Blocks)
        {
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Block, block.Offset, null,
                BlockText(block, script, context)));
        }

        // The script's one kind-9 key-20 list, then the definition bytes the game's loader never reads.
        if (OblivionMobileBlockFields.ScriptPickupListText(script, context) is { } pickups)
        {
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Block, null, null,
                "; script pickup list (kind 9 key 20; one list for the whole script): " + Escape(pickups)));
        }

        if (script.UnreadBlockKind is { } unreadKind)
        {
            var from = script.CodeStart - OblivionMobileScript.MarkerLength - script.UnreadDefinitionBytes;
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Block, from, null,
                string.Create(Invariant,
                    $"unread from {from}: {script.UnreadDefinitionBytes} bytes from a block of kind {unreadKind}, which no reader of the game handles; the game's loader stops reading blocks here")));
        }

        var labels = script.Labels.Select(static label => label.Id).ToHashSet();
        var reach = Reach(script);
        foreach (var chunk in script.Chunks)
        {
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Label, chunk.Offset, chunk.Label,
                LabelText(chunk, reach)));
            var deadFrom = DeadFrom(chunk);
            foreach (var instruction in chunk.Instructions)
            {
                lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Instruction, instruction.Offset,
                    chunk.Label, InstructionText(script, instruction, instruction.Offset >= deadFrom, labels, context,
                        conversations.SpeakerNotes.GetValueOrDefault(instruction.Offset))));
            }
        }

        return lines;
    }

    /// <summary>The lines' text joined by "\n", with a final "\n".</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="context">What the listing resolves through.</param>
    /// <returns>The listing.</returns>
    public static string Format(OblivionMobileScript script, OblivionMobileListingContext context)
    {
        return string.Join("\n", Lines(script, context).Select(static line => line.Text)) + "\n";
    }

    /// <summary>The lines' text joined by "\n", with a final "\n", from conversations already read.</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="context">What the listing resolves through.</param>
    /// <param name="conversations">What <see cref="OblivionMobileConversations.Read" /> gives for this script and context.</param>
    /// <returns>The listing.</returns>
    public static string Format(OblivionMobileScript script, OblivionMobileListingContext context,
        OblivionMobileScriptConversations conversations)
    {
        return string.Join("\n", Lines(script, context, conversations).Select(static line => line.Text)) + "\n";
    }

    /// <summary>
    ///     The build of an install from the names of the text tables its record source read (one family by
    ///     construction): any <c>lang_N.txt</c> is 2006-7-14, else any <c>lang_N.dat</c> 2007-9-20, else <c>lang.dat</c>
    ///     2007-9-10, the order the record source reads them in; no table is <see cref="OblivionMobileInterpreter.Unknown" />.
    /// </summary>
    /// <param name="textTableNames">The tables' file names.</param>
    /// <returns>The build.</returns>
    public static OblivionMobileInterpreter InterpreterOf(IEnumerable<string> textTableNames)
    {
        ArgumentNullException.ThrowIfNull(textTableNames);
        var names = textTableNames.ToList();
        if (names.Exists(static name => IsNumbered(name, ".txt")))
        {
            return OblivionMobileInterpreter.English20060714;
        }

        if (names.Exists(static name => IsNumbered(name, ".dat")))
        {
            return OblivionMobileInterpreter.China20070920;
        }

        return names.Exists(static name =>
            string.Equals(name, OblivionMobileLang.SingleTableFileName, StringComparison.OrdinalIgnoreCase))
            ? OblivionMobileInterpreter.China20070910
            : OblivionMobileInterpreter.Unknown;
    }

    /// <summary>
    ///     A string on one line: <c>"</c> and <c>\</c> take a backslash, every character below U+0020 and U+007F prints as
    ///     a backslash, x and two hex digits, a lone surrogate as a backslash, u and four hex digits; every other
    ///     character, a surrogate pair included, prints as it is.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text, without quotes.</returns>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                builder.Append('\\').Append('u').Append(((int)c).ToString("X4", Invariant));
            }
            else if (c is '"' or '\\')
            {
                builder.Append('\\').Append(c);
            }
            else if (c < (char)0x20 || c == (char)0x7F)
            {
                builder.Append('\\').Append('x').Append(((int)c).ToString("X2", Invariant));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>MSG's color operand in the listing's words: 0 to 5 black, white, red, blue, yellow, green; any other value black.</summary>
    /// <param name="value">The color operand.</param>
    /// <returns>The word.</returns>
    public static string MessageColorWord(int value)
    {
        return value >= 0 && value < Colors.Length ? Colors[value] : "black";
    }

    /// <summary>MSG's position operand in the listing's words; any value past the four is the left edge.</summary>
    /// <param name="value">The position operand.</param>
    /// <returns>The words.</returns>
    public static string MessagePositionWord(int value)
    {
        return value >= 0 && value < Positions.Length ? Positions[value] : "bottom line, left edge";
    }

    /// <summary>BINDKEY's key 0 to 4 as the MIDP game action the listing names; any other key as its number.</summary>
    /// <param name="key">The key byte.</param>
    /// <returns>The words.</returns>
    public static string ActionKeyWord(int key)
    {
        return key is >= 0 and <= LastKeyWithLabel ? ActionKeys[key] : key.ToString(Invariant);
    }

    private static void AddHeader(List<OblivionMobileListingLine> lines, OblivionMobileScript script,
        OblivionMobileListingContext context)
    {
        string[] header =
        [
            "; " + Escape(script.Name) + ": Oblivion mobile byte code, listed by BethesdaMultitool in its own notation.",
            "; The game ships this script as byte code only; no source text exists. Mnemonics and operand names are "
            + "BethesdaMultitool's (docs/formats/reference/travels-mobile.md).",
            "; Build: " + BuildText(context.Interpreter) + ".",
            "; Text: " + Escape(context.TextTables)
                       + "; a lang id resolves as the record's Lang fields resolve it, one rule for the whole script.",
            "; " + Count(script.Size, "byte") + ": " + Count(script.Labels.Count, "label") + ", "
            + Count(script.Blocks.Count, "definition block") + ", " + Count(script.InstructionCount, "instruction")
            + ", " + Count(script.DeadByteCount, "dead byte") + "."
        ];
        foreach (var text in header)
        {
            lines.Add(new OblivionMobileListingLine(OblivionMobileListingLineKind.Header, null, null, text));
        }
    }

    private static string BuildText(OblivionMobileInterpreter interpreter)
    {
        return interpreter switch
        {
            OblivionMobileInterpreter.English20060714 => "2006-7-14 (English)",
            OblivionMobileInterpreter.China20070920 => "2007-9-20 (China)",
            OblivionMobileInterpreter.China20070910 => "2007-9-10 (China)",
            _ => "not recognized (no text table)"
        };
    }

    private static bool IsNumbered(string name, string extension)
    {
        return name.StartsWith("lang_", StringComparison.OrdinalIgnoreCase)
               && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The first offset of a chunk's unreachable bytes; past its end when it has none.</summary>
    private static int DeadFrom(OblivionMobileScriptChunk chunk)
    {
        return chunk.DeadByteCount > 0 ? chunk.Offset + chunk.Length - chunk.DeadByteCount : int.MaxValue;
    }

    /// <summary>For each label id, who names it, in file order of the naming instruction (unreachable ones skipped).</summary>
    private static Dictionary<byte, List<string>> Reach(OblivionMobileScript script)
    {
        var reach = new Dictionary<byte, List<string>>();
        foreach (var chunk in script.Chunks)
        {
            var deadFrom = DeadFrom(chunk);
            foreach (var instruction in chunk.Instructions)
            {
                if (instruction.Offset >= deadFrom)
                {
                    continue;
                }

                var operands = instruction.Operands;
                var at = instruction.Offset.ToString(Invariant);
                switch (instruction.Opcode)
                {
                    case OblivionMobileScriptOpcodes.Call:
                        Add(reach, operands[0].Value, "called by CALL at " + at);
                        break;
                    case 14 when operands[0].Value <= LastKeyWithLabel:
                        Add(reach, operands[1].Value, "key label set by BINDKEY at " + at);
                        break;
                    case 16:
                        AddTrigger(reach, operands, 2, "TRIGCELL at " + at);
                        break;
                    case 50:
                        AddTrigger(reach, operands, 4, "TRIGRECT at " + at);
                        break;
                    case 32:
                        Add(reach, operands[2].Value, "death label set by ONDEATH at " + at);
                        break;
                    case 47:
                        Add(reach, operands[1].Value, "GENLEVEL action label at " + at);
                        Add(reach, operands[2].Value, "GENLEVEL enter label at " + at);
                        break;
                }
            }
        }

        return reach;
    }

    /// <summary>A trigger's enter, leave and action labels from <paramref name="first" /> on; values that call nothing are skipped.</summary>
    private static void AddTrigger(Dictionary<byte, List<string>> reach,
        IReadOnlyList<OblivionMobileScriptOperand> operands, int first, string where)
    {
        var enter = operands[first].Value;
        var leave = operands[first + 1].Value;
        var action = operands[first + 2].Value;
        if (!IsNoLabel(enter) && enter != 254)
        {
            Add(reach, enter, "enter label of " + where);
        }

        if (!IsNoLabel(leave) && leave != 254)
        {
            Add(reach, leave, "leave label of " + where);
        }

        if (!IsNoLabel(action) && action < 128)
        {
            Add(reach, action, "action label of " + where);
        }
    }

    private static void Add(Dictionary<byte, List<string>> reach, int label, string text)
    {
        var id = (byte)label;
        if (!reach.TryGetValue(id, out var list))
        {
            list = [];
            reach[id] = list;
        }

        list.Add(text);
    }

    private static bool IsNoLabel(int value)
    {
        return value is 0 or 255;
    }

    private static string LabelText(OblivionMobileScriptChunk chunk, Dictionary<byte, List<string>> reach)
    {
        var parts = new List<string>();
        if (chunk.Label == 1)
        {
            parts.Add(EntryReach);
        }

        if (reach.TryGetValue(chunk.Label, out var named))
        {
            parts.AddRange(named);
        }

        if (parts.Count == 0)
        {
            parts.Add(NotNamed);
        }

        var instructions = chunk.Instructions;
        if (instructions.Count == 0 || instructions[^1].Opcode != OblivionMobileScriptOpcodes.Return)
        {
            parts.Add(NoReturn);
        }

        return string.Create(Invariant, $"label {chunk.Label} at {chunk.Offset}, ") + Count(chunk.Length, "byte")
               + "; " + string.Join("; ", parts);
    }

    private static string InstructionText(OblivionMobileScript script, OblivionMobileScriptInstruction instruction,
        bool unreachable, HashSet<byte> labels, OblivionMobileListingContext context, string? speakerNote)
    {
        var meanings = OblivionMobileScriptOperandMeanings.Of(instruction.Opcode);
        var parts = new List<string>();
        for (var i = 0; i < instruction.Operands.Count; i++)
        {
            var meaning = i < meanings.Count
                ? meanings[i]
                : new OblivionMobileOperandMeaning(string.Create(Invariant, $"arg{i + 1}"), OblivionMobileOperandRole.Plain);
            if (OperandText(script, instruction, i, meaning, labels, context) is { } text)
            {
                parts.Add(text);
            }
        }

        var notes = new List<string>();
        if (OblivionMobileScriptOperandMeanings.InstructionNote(instruction) is { } note)
        {
            notes.Add(note);
        }

        if (OblivionMobileScriptOperandMeanings.BuildNote(instruction, context.Interpreter) is { } buildNote)
        {
            notes.Add(buildNote);
        }

        if (speakerNote is not null)
        {
            notes.Add(speakerNote);
        }

        if (unreachable)
        {
            notes.Add(UnreachableNote);
        }

        var line = new StringBuilder();
        line.Append(instruction.Offset.ToString(Invariant).PadLeft(OffsetColumns)).Append("  ");
        if (parts.Count == 0)
        {
            line.Append(instruction.Mnemonic);
        }
        else
        {
            line.Append(instruction.Mnemonic.PadRight(MnemonicColumns)).Append(string.Join(", ", parts));
        }

        if (notes.Count > 0)
        {
            line.Append("  ; ").Append(string.Join("; ", notes));
        }

        return line.ToString();
    }

    private static string? OperandText(OblivionMobileScript script, OblivionMobileScriptInstruction instruction,
        int index, OblivionMobileOperandMeaning meaning, HashSet<byte> labels, OblivionMobileListingContext context)
    {
        var operands = instruction.Operands;
        var operand = operands[index];
        var value = operand.Value;
        var text = meaning.Role switch
        {
            OblivionMobileOperandRole.Consumed => null,
            OblivionMobileOperandRole.IgnoredText => Quote(operand.Text ?? string.Empty) + " (ignored)",
            OblivionMobileOperandRole.Rgb => string.Create(Invariant, $"0x{value:X6}"),
            OblivionMobileOperandRole.Slot => value == 0 ? "0 (player)" : Number(value),
            OblivionMobileOperandRole.Slots => SlotsText(operand.Bytes),
            OblivionMobileOperandRole.Template => TemplateText(value, context),
            OblivionMobileOperandRole.Label => LabelValue(value, labels),
            OblivionMobileOperandRole.KeyLabel => KeyLabelText(operands[0].Value, value, labels),
            OblivionMobileOperandRole.EnterLabel => TriggerLabel(value, labels, "254 (shows Leave Area)"),
            OblivionMobileOperandRole.LeaveLabel => TriggerLabel(value, labels, "254 (clears the message)"),
            OblivionMobileOperandRole.ActionLabel => ActionLabel(value, labels),
            OblivionMobileOperandRole.Text => TextOf(operand, context),
            OblivionMobileOperandRole.OptionalText => operand.Kind == OblivionMobileOperandKind.NoText
                ? "(none)"
                : TextOf(operand, context),
            OblivionMobileOperandRole.FileName => Quote(operand.Text ?? string.Empty),
            OblivionMobileOperandRole.Cell => string.Create(Invariant, $"({value},{operands[index + 1].Value})"),
            OblivionMobileOperandRole.Rect => string.Create(Invariant,
                $"({value},{operands[index + 1].Value})..({operands[index + 2].Value},{operands[index + 3].Value})"),
            OblivionMobileOperandRole.Solid => SolidText(value),
            OblivionMobileOperandRole.ItemKind => Gloss(value, ItemKinds),
            OblivionMobileOperandRole.ItemRow => ItemRowText(operands[index - 1].Value, value, context),
            OblivionMobileOperandRole.PickupRow => PickupText(script, value, context),
            OblivionMobileOperandRole.Icon => value < Icons.Length ? Glossed(value, Icons[value]) : Glossed(value, "no change"),
            OblivionMobileOperandRole.EffectKind => EffectText(value, context.Interpreter),
            OblivionMobileOperandRole.LoopSeconds => LoopSecondsText(value),
            OblivionMobileOperandRole.Animation => AnimationText(value),
            OblivionMobileOperandRole.ActionKey => ActionKeyText(instruction.Opcode, value),
            OblivionMobileOperandRole.WalkMode => Glossed(value, value <= 1 ? "y first" : "x first"),
            OblivionMobileOperandRole.TextTable => TextTableText(value, context.Interpreter),
            OblivionMobileOperandRole.Attribute => AttributeText(operand, context),
            OblivionMobileOperandRole.MessageColor => Glossed(value, value < Colors.Length ? Colors[value] : "black"),
            OblivionMobileOperandRole.MessagePosition => Glossed(value,
                value < Positions.Length ? Positions[value] : "bottom line, left edge"),
            _ => Number(value)
        };

        if (text is null)
        {
            return null;
        }

        return meaning.Name.Length == 0 ? text : meaning.Name + "=" + text;
    }

    private static string Number(int value)
    {
        return value.ToString(Invariant);
    }

    private static string SlotsText(IReadOnlyList<byte>? slots)
    {
        var items = new List<string>();
        foreach (var slot in slots ?? Array.Empty<byte>())
        {
            items.Add(Number(slot));
        }

        return "[" + string.Join(", ", items) + "]";
    }

    private static string Glossed(int value, string gloss)
    {
        return string.Create(Invariant, $"{value} ({gloss})");
    }

    private static string Gloss(int value, string[] glosses)
    {
        return value < glosses.Length ? Glossed(value, glosses[value]) : Number(value);
    }

    private static string Count(int count, string noun)
    {
        return string.Create(Invariant, $"{count} {noun}") + (count == 1 ? string.Empty : "s");
    }

    private static string Quote(string text)
    {
        return "\"" + Escape(text) + "\"";
    }

    /// <summary>A resolved text: quoted and escaped, cut after <see cref="MaximumTextChars" /> source characters.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The quoted text, with the cut marker when it was cut.</returns>
    public static string QuoteResolved(string text)
    {
        if (text.Length <= MaximumTextChars)
        {
            return Quote(text);
        }

        return Quote(text[..MaximumTextChars])
               + string.Create(Invariant, $" ... ({text.Length - MaximumTextChars} more characters; see OMTX)");
    }

    private static string LangText(int id, OblivionMobileListingContext context)
    {
        var text = context.Text(id);
        return text is null
            ? string.Create(Invariant, $"lang {id} ") + NoTextInForce
            : string.Create(Invariant, $"lang {id} ") + QuoteResolved(text);
    }

    /// <summary>A code text reference: a lang id, an inline string, or a zero word read as a zero-length string.</summary>
    private static string TextOf(OblivionMobileScriptOperand operand, OblivionMobileListingContext context)
    {
        return operand.Kind switch
        {
            OblivionMobileOperandKind.LangId => LangText(operand.Value, context),
            OblivionMobileOperandKind.NoText => "\"\"",
            _ => Quote(operand.Text ?? string.Empty)
        };
    }

    private static string LabelValue(int value, HashSet<byte> labels)
    {
        return labels.Contains((byte)value)
            ? string.Create(Invariant, $"label {value}")
            : string.Create(Invariant, $"label {value} (not in this script)");
    }

    private static string KeyLabelText(int key, int value, HashSet<byte> labels)
    {
        return key <= LastKeyWithLabel ? LabelValue(value, labels) : "next=" + Number(value);
    }

    private static string TriggerLabel(int value, HashSet<byte> labels, string at254)
    {
        if (IsNoLabel(value))
        {
            return "none (" + Number(value) + ")";
        }

        return value == 254 ? at254 : LabelValue(value, labels);
    }

    private static string ActionLabel(int value, HashSet<byte> labels)
    {
        if (IsNoLabel(value))
        {
            return "none (" + Number(value) + ")";
        }

        return value >= 128 ? Glossed(value, "never runs: above 127") : LabelValue(value, labels);
    }

    private static string TemplateText(int row, OblivionMobileListingContext context)
    {
        if (context.Startup is null)
        {
            return Glossed(row, "no startup.scr in this install");
        }

        foreach (var template in context.Templates)
        {
            if (template.Row == row)
            {
                return Glossed(row, Escape(template.SpriteSetText));
            }
        }

        return Glossed(row, "no row in startup.scr");
    }

    private static string? ItemName(OblivionMobileBlockKind kind, int row, OblivionMobileListingContext context)
    {
        return context.Startup is { } startup
            ? OblivionMobileActorTemplates.ItemName(startup, kind, row, context.StartupText)
            : null;
    }

    private static string ItemRowText(int kind, int row, OblivionMobileListingContext context)
    {
        OblivionMobileBlockKind? table = kind switch
        {
            0 => OblivionMobileBlockKind.Weapon,
            1 => OblivionMobileBlockKind.Armor,
            2 => OblivionMobileBlockKind.Potion,
            _ => null
        };
        var name = table is { } known ? ItemName(known, row, context) : null;
        return name is null ? Number(row) : Glossed(row, Escape(name));
    }

    /// <summary>
    ///     What a PLACELOOT row gives, by the level-start rule: this script's kind-6 block of that slot; key 2 gold, else
    ///     key 4 an armor row, key 3 a weapon row, key 5 a potion row of startup.scr.
    /// </summary>
    private static string PickupText(OblivionMobileScript script, int row, OblivionMobileListingContext context)
    {
        var block = script.Blocks.LastOrDefault(candidate =>
            candidate.Kind == OblivionMobileBlockKind.Pickup && candidate.Slot == row);
        if (block is null)
        {
            return Glossed(row, "this script defines no row " + Number(row));
        }

        var gold = FieldValue(block, 2);
        if (gold > 0)
        {
            var word = context.Text(OblivionMobileLevelStart.GoldLangId) ?? "Gold";
            return Glossed(row, "gives " + Number(gold) + " " + Escape(word));
        }

        foreach (var (key, kind, word) in PickupItems)
        {
            var item = FieldValue(block, key);
            if (item > 0)
            {
                var name = ItemName(kind, item, context);
                return Glossed(row, name is null ? "gives " + word + " row " + Number(item) : "gives " + Escape(name));
            }
        }

        return Glossed(row, "its row gives nothing");
    }

    private static int FieldValue(OblivionMobileScriptBlock block, byte key)
    {
        return block.Fields.LastOrDefault(field => field.Key == key)?.Value ?? 0;
    }

    private static string SolidText(int value)
    {
        return value switch
        {
            0 => "0 (open)",
            1 => "1 (solid)",
            _ => Number(value)
        };
    }

    private static string EffectText(int kind, OblivionMobileInterpreter interpreter)
    {
        if (OblivionMobileScriptOperandMeanings.EffectOf(kind, interpreter) is not { } effect)
        {
            return Number(kind);
        }

        return effect != kind
            ? Glossed(kind, string.Create(Invariant, $"effect {effect}: /oh_magic.cml sprite {effect}"))
            : Glossed(kind, string.Create(Invariant, $"effect {effect}"));
    }

    private static string LoopSecondsText(int seconds)
    {
        if (seconds == 0)
        {
            return "0 (plays once)";
        }

        return seconds <= 32
            ? Glossed(seconds, string.Create(Invariant, $"replays every {seconds} s until EFFECTCLR"))
            : Number(seconds);
    }

    private static string AnimationText(int value)
    {
        if (value >= Animations.Length)
        {
            return Glossed(value, "past the 8-entry table");
        }

        return Animations[value] is { } gloss ? Glossed(value, gloss) : Number(value);
    }

    private static string ActionKeyText(byte opcode, int key)
    {
        if (key <= LastKeyWithLabel)
        {
            return Glossed(key, ActionKeys[key]);
        }

        return opcode == 14 ? Glossed(key, "binds nothing") : Number(key);
    }

    private static string TextTableText(int table, OblivionMobileInterpreter interpreter)
    {
        if (!OblivionMobileScriptOperandMeanings.SelectsTextTable(interpreter))
        {
            return Number(table);
        }

        return Glossed(table, table == 0 ? "primary" : "overlay");
    }

    /// <summary>
    ///     SETATTR: the key's template name, then the value; keys 11 and 12 are read and ignored, a key without an
    ///     argument (16, 17 and any key outside 2 to 20) says so; key 10 and 19 name the row they select.
    /// </summary>
    private static string AttributeText(OblivionMobileScriptOperand operand, OblivionMobileListingContext context)
    {
        var key = operand.Value;
        if (operand.SubArgument is not { } value)
        {
            return string.Create(Invariant, $"key {key} (no argument)");
        }

        if (key is 11 or 12)
        {
            return string.Create(Invariant, $"key {key}={value} (read and ignored)");
        }

        var text = KeyName(key) + string.Create(Invariant, $" (key {key})={value}");
        switch (key)
        {
            case 10:
                const string weaponNote = "sets the wielded weapon number only; gives no item";
                var weapon = ItemName(OblivionMobileBlockKind.Weapon, value, context);
                return text + " (" + (weapon is null ? weaponNote : Escape(weapon) + "; " + weaponNote) + ")";
            case 19:
                var spell = ItemName(OblivionMobileBlockKind.Spell, value, context);
                return spell is null ? text : text + " (" + Escape(spell) + ")";
            case 14 when value == 0:
                return text + " (becomes 300)";
            case 15 when value == 0:
                return text + " (becomes 200)";
            default:
                return text;
        }
    }

    private static string KeyName(int key)
    {
        foreach (var (candidate, name) in OblivionMobileActorTemplates.KeyNames)
        {
            if (candidate == key)
            {
                return name;
            }
        }

        return string.Create(Invariant, $"key {key}");
    }

    /// <summary>
    ///     One definition block: its offset, kind and display name, then its fields as the block records name and show
    ///     them (<see cref="OblivionMobileBlockFields.Describe" />), each <c>FieldKey=value</c>, joined by "; ".
    /// </summary>
    private static string BlockText(OblivionMobileScriptBlock block, OblivionMobileScript script,
        OblivionMobileListingContext context)
    {
        var head = string.Create(Invariant,
            $"block at {block.Offset}: kind {(int)block.Kind} ({OblivionMobileBlockSchema.DisplayName(block.Kind)}): ");
        var fields = new List<string>();
        foreach (var field in OblivionMobileBlockFields.Describe(block, script, context))
        {
            fields.Add(field.Name + "=" + FieldText(field, context));
        }

        return head + string.Join("; ", fields);
    }

    /// <summary>A block field: a lang reference as <c>lang N "text"</c>, text the block stores quoted, anything else escaped.</summary>
    private static string FieldText(OblivionMobileBlockField field, OblivionMobileListingContext context)
    {
        if (field.LangId is { } id)
        {
            return LangText(id, context);
        }

        if (field.IsGameText)
        {
            return Quote(field.Value as string ?? string.Empty);
        }

        return field.Value is int number ? Number(number) : Escape(field.Value as string ?? string.Empty);
    }
}
