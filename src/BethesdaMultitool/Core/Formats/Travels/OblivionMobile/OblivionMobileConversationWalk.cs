using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     One start's walk through an Oblivion mobile script (the walk rules of docs/formats/reference/travels-mobile.md,
///     "Oblivion mobile: conversations"): the engine's flow over an explicit frame stack, the slot table, the text
///     entries, the armings, the trigger writes and the defects in walk order. Bounds: the constants of
///     <see cref="OblivionMobileConversations" />.
/// </summary>
internal sealed class OblivionMobileConversationWalk
{
    /// <summary>SAY.</summary>
    internal const byte Say = 3;

    /// <summary>SAYAT.</summary>
    internal const byte SayAt = 53;

    private const byte State0 = 12;
    private const byte BindKey = 14;
    private const byte Spawn = 15;
    private const byte TrigCell = 16;
    private const byte Despawn = 20;
    private const byte TrigCellClear = 27;
    private const byte OnDeath = 32;
    private const byte Message = 39;
    private const byte GenLevel = 47;
    private const byte TrigRect = 50;
    private const byte TrigRectClear = 51;
    private const byte Ending = 61;
    private const byte ScrollText = 66;
    private const byte PleaseWait = 73;
    private const byte UnlockState = 74;
    private const byte Credits = 77;
    private const int LastKeyWithLabel = 4;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private OblivionMobileConversationWalk(byte start, OblivionMobileWalkSlot[] seed, bool levelStart,
        Func<int, string?> text, OblivionMobileInterpreter interpreter, string? playerName)
    {
        Start = start;
        Slots = (OblivionMobileWalkSlot[])seed.Clone();
        LevelStart = levelStart;
        Text = text;
        Interpreter = interpreter;
        PlayerName = playerName;
    }

    public byte Start { get; }

    public OblivionMobileWalkSlot[] Slots { get; }

    private bool LevelStart { get; }

    private Func<int, string?> Text { get; }

    public OblivionMobileInterpreter Interpreter { get; }

    public string? PlayerName { get; }

    public List<OblivionMobileWalkLine> Lines { get; } = [];

    public List<byte> Labels { get; } = [];

    public List<OblivionMobileWalkArming> Armings { get; } = [];

    public List<OblivionMobileCellWrite> Writes { get; } = [];

    public bool WritesOverflow { get; private set; }

    public List<OblivionMobileWalkDefect> Defects { get; } = [];

    public List<OblivionMobileSlotChange> Changes { get; } = [];

    public List<OblivionMobileSpawnEntry> Spawns { get; } = [];

    private Dictionary<int, int> Reaches { get; } = new();

    public int? FirstState0 { get; private set; }

    public byte FirstState0Label { get; private set; }

    public int State0LineIndex { get; private set; }

    public OblivionMobileStartEnd End { get; private set; }

    public string? Detail { get; private set; }

    public string EndText { get; private set; } = string.Empty;

    public int Executed { get; private set; }

    public int? StopOffset { get; private set; }

    /// <summary>The armings, slot changes, SPAWNs and defects recorded so far.</summary>
    public int Records => Armings.Count + Changes.Count + Spawns.Count + Defects.Count;

    private bool Locked { get; set; }

    private (string Mnemonic, int Offset)? AfterPage { get; set; }

    /// <summary>A slot table at the start of a walk with no seed: the player in slot 0, every other slot empty.</summary>
    public static OblivionMobileWalkSlot[] EmptyTable()
    {
        var table = new OblivionMobileWalkSlot[OblivionMobileConversations.SlotCount];
        table[0] = OblivionMobileWalkSlot.ThePlayer;
        for (var slot = 1; slot < OblivionMobileConversations.SlotCount; slot++)
        {
            table[slot] = OblivionMobileWalkSlot.Never;
        }

        return table;
    }

    /// <summary>
    ///     Walks one start: every instruction but RET, CALL and LOADSCR goes to <see cref="Visit" />.
    ///     Bound: each pass of the loop counts one step or returns, and the walk stops past
    ///     <see cref="OblivionMobileConversations.MaximumSteps" />.
    /// </summary>
    public static OblivionMobileConversationWalk Run(OblivionMobileScript script, OblivionMobileScriptChunk start,
        OblivionMobileWalkSlot[] seed, bool levelStart, Func<int, string?> text, OblivionMobileInterpreter interpreter,
        string? playerName)
    {
        var walk = new OblivionMobileConversationWalk(start.Label, seed, levelStart, text, interpreter, playerName);
        walk.Labels.Add(start.Label);
        var frames = new Stack<(OblivionMobileScriptChunk Chunk, int Next)>();
        frames.Push((start, 0));
        var steps = 0;
        while (true)
        {
            var (chunk, next) = frames.Pop();
            if (next >= chunk.Instructions.Count)
            {
                var reason = string.Create(Invariant, $"label {chunk.Label} ends without RET");
                walk.Stop(reason, "stopped: " + reason, chunk.Offset + chunk.Length);
                walk.Defects.Add(OblivionMobileWalkDefect.Of(reason));
                return walk;
            }

            var instruction = chunk.Instructions[next];
            var at = instruction.Offset;
            steps++;
            if (steps > OblivionMobileConversations.MaximumSteps)
            {
                walk.Stop("more than 100,000 instructions", "stopped: more than 100,000 instructions", at);
                walk.Defects.Add(OblivionMobileWalkDefect.Of("the walk stops: more than 100,000 instructions"));
                return walk;
            }

            if (walk.Records > OblivionMobileConversations.MaximumWalkRecords)
            {
                walk.Stop("more than 4,096 records (armings, slot changes, SPAWNs and defects)",
                    "stopped: more than 4,096 records (armings, slot changes, SPAWNs and defects)", at);
                walk.Defects.Add(OblivionMobileWalkDefect.Of(
                    "the walk stops: more than 4,096 records (armings, slot changes, SPAWNs and defects)"));
                return walk;
            }

            if (instruction.Opcode == OblivionMobileScriptOpcodes.Return)
            {
                if (frames.Count == 0)
                {
                    walk.End = OblivionMobileStartEnd.Return;
                    walk.EndText = string.Create(Invariant, $"returns: RET at {at} (label {chunk.Label})");
                    return walk;
                }

                continue;
            }

            walk.Executed++;
            if (instruction.Opcode == OblivionMobileScriptOpcodes.LoadScript)
            {
                var name = OblivionMobileAtlasPairing.FileNameOf(instruction.Operands[0].Text ?? string.Empty);
                walk.End = OblivionMobileStartEnd.LoadScript;
                walk.Detail = name;
                walk.EndText = "loads " + OblivionMobileScriptListing.Escape(name)
                                        + string.Create(Invariant,
                                            $" (LOADSCR at {at}, label {chunk.Label}); the dialog box and every slot are emptied");
                return walk;
            }

            frames.Push((chunk, next + 1));
            if (instruction.Opcode != OblivionMobileScriptOpcodes.Call)
            {
                if (!Visit(walk, chunk.Label, instruction))
                {
                    return walk;
                }

                continue;
            }

            var target = (byte)instruction.Operands[0].Value;
            if (script.FindChunk(target) is not { } called)
            {
                walk.Stop(string.Create(Invariant, $"CALL to label {target}, which the script lacks"),
                    string.Create(Invariant,
                        $"stopped: CALL at {at} (label {chunk.Label}) to label {target}, which the script lacks"), at);
                walk.Defects.Add(OblivionMobileWalkDefect.Of(string.Create(Invariant,
                    $"CALL at {at} (label {chunk.Label}) to label {target}, which the script lacks: the engine reads offset 0 and runs label 1's code (Inferred); the walk stops here")));
                return walk;
            }

            if (frames.Count >= OblivionMobileConversations.MaximumDepth)
            {
                walk.Defects.Add(OblivionMobileWalkDefect.Of(string.Create(Invariant,
                    $"CALL at {at} (label {chunk.Label}) to label {target} skipped: 8 labels are open, and the engine drops the call")));
                continue;
            }

            frames.Push((called, 0));
            if (!walk.Labels.Contains(target))
            {
                walk.Labels.Add(target);
            }
        }
    }

    /// <summary>A code text operand: a lang id and its text in force (null when none), an inline text, or "".</summary>
    public static (int? LangId, string? Text) TextOf(OblivionMobileScriptOperand operand, Func<int, string?> text)
    {
        return operand.Kind switch
        {
            OblivionMobileOperandKind.LangId => (operand.Value, text(operand.Value)),
            OblivionMobileOperandKind.InlineText => (null, operand.Text ?? string.Empty),
            _ => (null, string.Empty)
        };
    }

    /// <summary>The colon rule: the text before its first colon, or null.</summary>
    public static string? ColonName(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var colon = text.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? null : text[..colon];
    }

    private void Stop(string detail, string endText, int offset)
    {
        End = OblivionMobileStartEnd.Stopped;
        Detail = detail;
        EndText = endText;
        StopOffset = offset;
    }

    /// <summary>
    ///     Records a trigger write; past <see cref="OblivionMobileConversations.MaximumCellWrites" /> none is kept. Its
    ///     index, or null.
    /// </summary>
    private int? AddWrite(OblivionMobileCellWrite write)
    {
        if (Writes.Count >= OblivionMobileConversations.MaximumCellWrites)
        {
            WritesOverflow = true;
            return null;
        }

        Writes.Add(write);
        return Writes.Count - 1;
    }

    /// <summary>One instruction that is not RET, CALL or LOADSCR; false when the walk stops (the text entry bound).</summary>
    private static bool Visit(OblivionMobileConversationWalk walk, byte label, OblivionMobileScriptInstruction instruction)
    {
        var o = instruction.Operands;
        var at = instruction.Offset;
        switch (instruction.Opcode)
        {
            case PleaseWait:
                walk.Locked = true;
                return true;
            case UnlockState:
                walk.Locked = false;
                return true;
            case State0:
                if (!walk.Locked)
                {
                    walk.AfterPage = null;
                    if (walk.FirstState0 is null)
                    {
                        walk.FirstState0 = at;
                        walk.FirstState0Label = label;
                        walk.State0LineIndex = walk.Lines.Count;
                    }
                }

                return true;
            case Spawn:
                SpawnSlot(walk, instruction);
                return true;
            case Despawn:
                DespawnSlot(walk, label, instruction);
                return true;
            case GenLevel:
                Generate(walk, label, instruction);
                return true;
            case OblivionMobileScriptOpcodes.LoadMap:
                walk.AddWrite(OblivionMobileCellWrite.All(at, instruction.Mnemonic));
                return true;
            case TrigCell:
                Trigger(walk, label, instruction,
                    new OblivionMobileCellSpan(o[0].Value, o[1].Value, o[0].Value, o[1].Value), 2);
                return true;
            case TrigRect:
                Trigger(walk, label, instruction,
                    new OblivionMobileCellSpan(o[0].Value, o[1].Value, o[2].Value, o[3].Value), 4);
                return true;
            case TrigCellClear:
                walk.AddWrite(OblivionMobileCellWrite.Clear(at, instruction.Mnemonic,
                    new OblivionMobileCellSpan(o[0].Value, o[1].Value, o[0].Value, o[1].Value)));
                return true;
            case TrigRectClear:
                walk.AddWrite(OblivionMobileCellWrite.Clear(at, instruction.Mnemonic,
                    new OblivionMobileCellSpan(o[0].Value, o[1].Value, o[2].Value, o[3].Value)));
                return true;
            case OnDeath:
                Death(walk, label, instruction);
                return true;
            case BindKey:
                if (o[0].Value <= LastKeyWithLabel)
                {
                    walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.BoundKey, o[1].Value, at,
                        instruction.Mnemonic, label, walk.Executed, null, null, null, o[0].Value));
                }

                return true;
            case Say:
            case SayAt:
            case Message:
            case ScrollText:
            case Ending:
            case Credits:
                return AddEntry(walk, label, instruction);
            default:
                return true;
        }
    }

    /// <summary>A SPAWN: slot 0 re-seats the player; 1 to 24 take the actor and its name; 25 and up change nothing.</summary>
    private static void SpawnSlot(OblivionMobileConversationWalk walk, OblivionMobileScriptInstruction instruction)
    {
        var o = instruction.Operands;
        var slot = o[1].Value;
        var at = instruction.Offset;
        walk.Spawns.Add(new OblivionMobileSpawnEntry(walk.Executed, slot, at, o[0]));
        if (slot == 0)
        {
            walk.Slots[0] = new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Player, null, instruction.Mnemonic,
                at, false);
            return;
        }

        if (slot >= OblivionMobileConversations.SlotCount)
        {
            return;
        }

        var name = o[0].Kind switch
        {
            OblivionMobileOperandKind.LangId => walk.Text(o[0].Value) ?? string.Empty,
            OblivionMobileOperandKind.InlineText => o[0].Text ?? string.Empty,
            _ => null
        };
        walk.Slots[slot] = name is null
            ? new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Unnamed, null, instruction.Mnemonic, at, false)
            : new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Named, name, instruction.Mnemonic, at, false);
        walk.Changes.Add(new OblivionMobileSlotChange(slot, instruction.Mnemonic, at, true, name,
            walk.FirstState0 is not null));
    }

    /// <summary>A DESPAWN: 1 to 24 empty the slot; 0 changes nothing (the player stays); 25 and up are a defect.</summary>
    private static void DespawnSlot(OblivionMobileConversationWalk walk, byte label,
        OblivionMobileScriptInstruction instruction)
    {
        var slot = instruction.Operands[0].Value;
        var at = instruction.Offset;
        if (slot >= OblivionMobileConversations.SlotCount)
        {
            walk.Defects.Add(OblivionMobileWalkDefect.Of(string.Create(Invariant,
                $"DESPAWN at {at} (label {label}) of slot {slot}, past the 25 slots (not read)")));
            return;
        }

        if (slot == 0)
        {
            return;
        }

        walk.Slots[slot] = new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Empty, null, instruction.Mnemonic, at,
            false);
        walk.Changes.Add(new OblivionMobileSlotChange(slot, instruction.Mnemonic, at, false, null,
            walk.FirstState0 is not null));
    }

    /// <summary>A GENLEVEL: every cell cleared, slot 1 emptied, slots 2 to 24 generated; its two labels armed.</summary>
    private static void Generate(OblivionMobileConversationWalk walk, byte label,
        OblivionMobileScriptInstruction instruction)
    {
        var o = instruction.Operands;
        var at = instruction.Offset;
        walk.AddWrite(OblivionMobileCellWrite.All(at, instruction.Mnemonic));
        var afterState0 = walk.FirstState0 is not null;
        walk.Slots[1] = new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Empty, null, instruction.Mnemonic, at,
            false);
        walk.Changes.Add(new OblivionMobileSlotChange(1, instruction.Mnemonic, at, false, null, afterState0));
        for (var slot = 2; slot < OblivionMobileConversations.SlotCount; slot++)
        {
            walk.Slots[slot] = new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Generated, null,
                instruction.Mnemonic, at, false);
            walk.Changes.Add(new OblivionMobileSlotChange(slot, instruction.Mnemonic, at, false, null, afterState0));
        }

        walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.GeneratedAction, o[1].Value, at,
            instruction.Mnemonic, label, walk.Executed, null, null, null, null));
        walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.GeneratedEnter, o[2].Value, at,
            instruction.Mnemonic, label, walk.Executed, null, null, null, null));
    }

    /// <summary>A TRIGCELL or TRIGRECT: one cell write, and its enter, leave and action values as armings.</summary>
    private static void Trigger(OblivionMobileConversationWalk walk, byte label,
        OblivionMobileScriptInstruction instruction, OblivionMobileCellSpan span, int first)
    {
        var o = instruction.Operands;
        var at = instruction.Offset;
        var index = walk.AddWrite(new OblivionMobileCellWrite(at, instruction.Mnemonic, false, span, o[first].Value,
            o[first + 1].Value, o[first + 2].Value));
        walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.Enter, o[first].Value, at,
            instruction.Mnemonic, label, walk.Executed, index, span, null, null));
        walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.Leave, o[first + 1].Value, at,
            instruction.Mnemonic, label, walk.Executed, index, span, null, null));
        walk.Armings.Add(new OblivionMobileWalkArming(OblivionMobileStartKind.Action, o[first + 2].Value, at,
            instruction.Mnemonic, label, walk.Executed, index, span, null, null));
    }

    /// <summary>An ONDEATH: its death label armed; on a slot that holds no actor as this walk fills them, a defect.</summary>
    private static void Death(OblivionMobileConversationWalk walk, byte label, OblivionMobileScriptInstruction instruction)
    {
        var o = instruction.Operands;
        var slot = o[0].Value;
        var arming = new OblivionMobileWalkArming(OblivionMobileStartKind.Death, o[2].Value, instruction.Offset,
            instruction.Mnemonic, label, walk.Executed, null, null, slot, null);
        walk.Armings.Add(arming);
        if (slot >= OblivionMobileConversations.SlotCount
            || (slot >= 1 && walk.Slots[slot].Kind == OblivionMobileWalkOccupancy.Empty))
        {
            walk.Defects.Add(new OblivionMobileWalkDefect(null, -1, arming));
        }
    }

    /// <summary>A text entry (rule R6), with its speaker's state, its China note and why it is not drawn.</summary>
    private static bool AddEntry(OblivionMobileConversationWalk walk, byte label,
        OblivionMobileScriptInstruction instruction)
    {
        var o = instruction.Operands;
        var at = instruction.Offset;
        if (walk.Lines.Count >= OblivionMobileConversations.MaximumLines)
        {
            walk.Stop("more than 1,000 text entries", "stopped: more than 1,000 text entries", at);
            walk.Defects.Add(OblivionMobileWalkDefect.Of("the walk stops: more than 1,000 text entries"));
            return false;
        }

        var reach = walk.Reaches.GetValueOrDefault(at) + 1;
        walk.Reaches[at] = reach;
        var mnemonic = instruction.Mnemonic;
        switch (instruction.Opcode)
        {
            case Say:
            case SayAt:
                var dialog = instruction.Opcode == SayAt;
                var textOperand = dialog ? o[2] : o[0];
                var (langId, text) = TextOf(textOperand, walk.Text);
                int? slot = dialog ? o[0].Value : null;
                int? icon = dialog ? o[1].Value : null;
                OblivionMobileWalkSlot? state = slot is { } s && s < OblivionMobileConversations.SlotCount
                    ? walk.Slots[s]
                    : null;
                string? notDrawn = null;
                if (walk.AfterPage is { } page)
                {
                    notDrawn = string.Create(Invariant,
                        $"not drawn: state 4 after {page.Mnemonic} at {page.Offset}; the game waits for FIRE with nothing shown");
                }
                else if (walk.LevelStart && walk.FirstState0 is null)
                {
                    notDrawn =
                        "not drawn: no STATE0 has run on this walk; the game would wait here with nothing shown (Inferred)";
                }

                walk.Lines.Add(new OblivionMobileWalkLine(OblivionMobileTextChannel.Dialog, label, at, mnemonic, langId,
                    text, slot, icon, state, null, null, notDrawn, reach));
                if (dialog)
                {
                    walk.Defects.Add(new OblivionMobileWalkDefect(null, walk.Lines.Count - 1, null));
                }

                if (notDrawn is not null && walk.AfterPage is null)
                {
                    walk.Defects.Add(OblivionMobileWalkDefect.Of(string.Create(Invariant,
                        $"{mnemonic} at {at} (label {label}) before any STATE0 on the level start's walk: the dialog box is not drawn, and the game would wait here (Inferred)")));
                }

                return true;
            case Message:
                var (messageId, message) = TextOf(o[0], walk.Text);
                var detail = string.Create(Invariant, $"{o[1].Value} s, ")
                             + OblivionMobileScriptListing.MessageColorWord(o[2].Value) + ", "
                             + OblivionMobileScriptListing.MessagePositionWord(o[3].Value);
                walk.Lines.Add(new OblivionMobileWalkLine(OblivionMobileTextChannel.Prompt, label, at, mnemonic,
                    messageId, message, null, null, null, detail, ChinaNote(message, walk.Interpreter), null, reach));
                return true;
            case ScrollText:
                var (pageId, pageText) = TextOf(o[0], walk.Text);
                walk.Lines.Add(new OblivionMobileWalkLine(OblivionMobileTextChannel.Page, label, at, mnemonic, pageId,
                    pageText, null, null, null, "a scrolling page; the script waits until it has scrolled out", null,
                    null, reach));
                return true;
            case Ending:
                walk.Lines.Add(new OblivionMobileWalkLine(OblivionMobileTextChannel.Page, label, at, mnemonic,
                    OblivionMobileConversations.EndingLangId, walk.Text(OblivionMobileConversations.EndingLangId), null,
                    null, null, "the ending page; the script does not run while it shows; then every slot is emptied",
                    null, null, reach));
                for (var each = 0; each < OblivionMobileConversations.SlotCount; each++)
                {
                    walk.Slots[each] = new OblivionMobileWalkSlot(OblivionMobileWalkOccupancy.Empty, null, mnemonic, at,
                        false);
                }

                walk.AfterPage = (mnemonic, at);
                return true;
            default:
                walk.Lines.Add(new OblivionMobileWalkLine(OblivionMobileTextChannel.Page, label, at, mnemonic,
                    OblivionMobileConversations.CreditsLangId, walk.Text(OblivionMobileConversations.CreditsLangId),
                    null, null, null, "the credits page; the script goes on while it scrolls (Inferred)", null, null,
                    reach));
                walk.AfterPage = (mnemonic, at);
                return true;
        }
    }

    private static string? ChinaNote(string? text, OblivionMobileInterpreter interpreter)
    {
        if (text is null)
        {
            return null;
        }

        var eight = OblivionMobileConversations.ChinaReplacedMessages.Contains(text, StringComparer.Ordinal);
        var two = OblivionMobileConversations.China20070910OnlyReplacedMessages.Contains(text, StringComparer.Ordinal);
        return interpreter switch
        {
            OblivionMobileInterpreter.China20070920 when eight =>
                "2007-9-20 replaces this text in the game by a fixed Chinese text (not decoded)",
            OblivionMobileInterpreter.China20070910 when eight || two =>
                "2007-9-10 replaces this text in the game by a fixed Chinese text (not decoded)",
            _ => null
        };
    }
}
