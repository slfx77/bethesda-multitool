using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A readable listing of a quest program: header, sections, records and actions. Each record is named by
///     <see cref="DaggerfallQbnNames" />: the QBN's symbol table, else a QRC macro whose name hashes to it, else what
///     the install's data names it (quoted after '='), else a synthetic label (I items, P NPCs, L places, C clocks, F
///     foes, S states, then the index). With a <see cref="DaggerfallQuestReferenceIndex" />, the values records and
///     operands point at are named from the install's data too (<see cref="DaggerfallQuestReference" />). Operand slots
///     whose unit the handler fixes (<see cref="DaggerfallQbnOperandUnit" />) are shown with it. Lines end in '\n'.
/// </summary>
internal static class DaggerfallQbnDumpWriter
{
    private const int MessageExcerptLength = 60;

    /// <summary>The record counts in one line, e.g. "7 items, 3 NPCs, 1 place, 3 clocks, 2 foes, 24 states, 71 actions".</summary>
    public static string Summarize(DaggerfallQbnFile program)
    {
        ArgumentNullException.ThrowIfNull(program);

        return string.Join(", ",
            Count(program.Items.Count, "item"),
            Count(program.Npcs.Count, "NPC"),
            Count(program.Places.Count, "place"),
            Count(program.Clocks.Count, "clock"),
            Count(program.Foes.Count, "foe"),
            Count(program.States.Count, "state"),
            Count(program.Actions.Count, "action"));
    }

    /// <summary>
    ///     The listing of one quest (its QBN, named through its QRC), with an optional pairing note and the install's
    ///     reference index; without an index nothing is named from game data.
    /// </summary>
    public static string Write(DaggerfallQuestFile quest, DaggerfallQuestPairingNote? pairing = null,
        DaggerfallQuestReferenceIndex? references = null)
    {
        ArgumentNullException.ThrowIfNull(quest);

        var culture = CultureInfo.InvariantCulture;
        var output = new StringBuilder();
        if (quest.Program is not { } program)
        {
            output.Append(culture, $"QBN {quest.Name}: ")
                .Append(quest.Compiled.Length == 0
                    ? "none"
                    : string.Create(culture, $"{quest.Compiled.Length:N0} bytes, not decoded: {quest.ProgramError}"))
                .Append('\n');
            return output.ToString();
        }

        var resolved = references?.Resolve(program) ?? [];
        var names = DaggerfallQbnNames.Resolve(quest, resolved);
        var context = new DumpContext(program, quest.Text, names, resolved);
        WriteHeader(output, quest, program, pairing, names, references);
        WriteItems(output, context);
        WriteNpcs(output, context);
        WritePlaces(output, context);
        WriteClocks(output, context);
        WriteFoes(output, context);
        WriteStates(output, context);
        WriteSymbols(output, context);
        WriteActions(output, context);
        return output.ToString();
    }

    private static void WriteHeader(StringBuilder output, DaggerfallQuestFile quest, DaggerfallQbnFile program,
        DaggerfallQuestPairingNote? pairing, DaggerfallQbnNames names, DaggerfallQuestReferenceIndex? references)
    {
        var culture = CultureInfo.InvariantCulture;
        var table = program.SymbolTableOffset == 0
            ? "no symbol table"
            : string.Create(culture, $"symbol table at {program.SymbolTableOffset} ({program.Symbols.Count} entries)");
        output.Append(culture,
                $"QBN {quest.Name}: {program.Bytes.Length:N0} bytes, header flags 0x{program.HeaderFlags:X2}, {table}")
            .Append('\n');
        output.Append(culture,
                $"operand counts: {program.Opcodes.Source} ({DaggerfallQbnOpcodes.BuildLabel(program.Opcodes.Build)}, {program.Opcodes.OpcodeCount} opcodes)")
            .Append('\n');
        foreach (var note in program.Opcodes.Diagnostics)
        {
            output.Append("  ").Append(note.Message).Append('\n');
        }

        output.Append(quest.Text is null
                ? string.Create(culture, $"text: none (the game looks for {quest.Name}.QRC and finds none)")
                : string.Create(culture, $"text: {quest.Name}.QRC, {quest.Text.Records.Count} message(s)"))
            .Append('\n');
        if (pairing?.ProbableSibling is { } sibling)
        {
            output.Append(culture,
                    $"probable text: {sibling}.QRC ({pairing.SiblingMacroHits} of {pairing.SiblingMacroCount} macros name records here; the game never attaches it)")
                .Append('\n');
        }

        var sections = new List<string>();
        foreach (var section in DaggerfallQbnSections.WriterOrder)
        {
            var count = program.Counts[(int)section];
            if (count > 0)
            {
                sections.Add(string.Create(culture, $"{SectionName(section)} {count} @{program.Offsets[(int)section]}"));
            }
        }

        if (program.Counts[(int)DaggerfallQbnSection.Unused2] > 0)
        {
            sections.Add(string.Create(culture,
                $"section 2 {program.Counts[(int)DaggerfallQbnSection.Unused2]} @{program.Offsets[(int)DaggerfallQbnSection.Unused2]}"));
        }

        output.Append("sections: ").Append(sections.Count == 0 ? "none" : string.Join(", ", sections)).Append('\n');
        var fromSymbols = names.Count(DaggerfallQbnNameSource.SymbolTable);
        var fromMacros = names.Count(DaggerfallQbnNameSource.QrcMacro);
        var fromData = names.Count(DaggerfallQbnNameSource.GameData);
        var synthetic = names.Count(DaggerfallQbnNameSource.Synthetic);
        output.Append(culture, $"names: {fromSymbols} from the symbol table, {fromMacros} from QRC macros, ")
            .Append(culture, $"{fromData} from game data, {synthetic} synthetic")
            .Append('\n');
        if (references is not null)
        {
            output.Append("game data: ").Append(references.Describe()).Append('\n');
        }

        if (quest.Diagnostics.Count == 0)
        {
            output.Append("diagnostics: none\n");
            return;
        }

        output.Append(culture, $"diagnostics ({quest.Diagnostics.Count}):").Append('\n');
        foreach (var diagnostic in quest.Diagnostics)
        {
            output.Append("  ").Append(diagnostic.Kind.ToString()).Append(": ").Append(diagnostic.Message).Append('\n');
        }
    }

    private static void WriteItems(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "items", context.Program.Items.Count);
        foreach (var item in context.Program.Items)
        {
            string what;
            if (item.IsGold)
            {
                what = item.IsLevelGold ? "gold by level" : string.Create(culture, $"gold {item.Word5}..{item.Word3}");
            }
            else if (item.IsLetter)
            {
                what = "letter (template group 9, subgroup 5)";
            }
            else
            {
                what = string.Create(culture,
                    $"template group {RandomOr(item.Word3)}, subgroup {RandomOr(item.Word5)}");
            }

            var flags = (item.Flags & ~0x02) != 0 ? string.Create(culture, $", flags 0x{item.Flags:X2}") : string.Empty;
            Row(output, context.Label(DaggerfallQbnSection.Item, item.Index),
                string.Create(culture,
                    $"{what}{flags}{Messages(item.Message1, item.Message2)}, hash 0x{item.Hash:X}"));
        }
    }

    private static void WriteNpcs(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "NPCs", context.Program.Npcs.Count);
        foreach (var npc in context.Program.Npcs)
        {
            var value = context.ValueNote(DaggerfallQbnSection.Npc, npc.Index);
            var kind = npc.KindClass switch
            {
                DaggerfallQbnNpcKind.Group => string.Create(culture, $"group {npc.Kind}"),
                DaggerfallQbnNpcKind.Faction => string.Create(culture, $"faction {npc.Value}") + value,
                DaggerfallQbnNpcKind.FactionType => string.Create(culture, $"faction type {npc.Value}"),
                DaggerfallQbnNpcKind.Individual => string.Create(culture, $"individual {npc.Value}") + value,
                _ => string.Create(culture, $"kind {npc.Kind} index {npc.Value}")
            };
            var scope = npc.Scope switch
            {
                DaggerfallQbnNpcScope.Local => "local",
                DaggerfallQbnNpcScope.Random => "random scope",
                _ => npc.ScopeByte == 1 ? "remote" : string.Create(culture, $"remote (scope byte 0x{npc.ScopeByte:X2})")
            };
            var sex = npc.Sex switch
            {
                DaggerfallQbnSex.Female => (npc.Flags & 0x400) != 0 ? "female (both sex bits)" : "female",
                DaggerfallQbnSex.Male => "male",
                _ => "any sex"
            };
            Row(output, context.Label(DaggerfallQbnSection.Npc, npc.Index),
                string.Create(culture,
                    $"{kind}, {scope}, {sex}, flags 0x{npc.Flags:X4}{Messages(npc.Message1, npc.Message2)}, hash 0x{npc.Hash:X}"));
        }
    }

    private static void WritePlaces(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "places", context.Program.Places.Count);
        foreach (var place in context.Program.Places)
        {
            var what = place.Scope switch
            {
                DaggerfallQbnPlaceScope.Permanent => string.Create(culture, $"permanent location {place.LocationId}") +
                                                     context.ValueNote(DaggerfallQbnSection.Place, place.Index) +
                                                     string.Create(culture, $", sub 0x{place.SubId:X4}"),
                DaggerfallQbnPlaceScope.Local or DaggerfallQbnPlaceScope.Remote => string.Create(culture,
                    $"{(place.Scope == DaggerfallQbnPlaceScope.Local ? "local" : "remote")} {(place.IsDungeon ? "dungeon" : "building")}, type {RandomOr(place.Word6)}, filter {place.Word8}"),
                _ => string.Create(culture, $"scope byte {place.ScopeByte}")
            };
            Row(output, context.Label(DaggerfallQbnSection.Place, place.Index),
                string.Create(culture,
                    $"{what}{Messages(place.Message1, place.Message2)}, hash 0x{place.Hash:X}"));
        }
    }

    private static void WriteClocks(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "clocks", context.Program.Clocks.Count);
        foreach (var clock in context.Program.Clocks)
        {
            var what = clock.Kind switch
            {
                0 => string.Create(culture, $"random {clock.Minutes1}..{clock.Minutes2} min"),
                1 => string.Create(culture, $"fixed {clock.Minutes1} min"),
                2 => "travel to A",
                3 => "travel A to B",
                4 => "travel to A (kind 4)",
                5 => "travel to A, then A to B",
                _ => string.Create(culture, $"kind {clock.Kind}")
            };
            var endpoints = string.Empty;
            if (clock.UsesEndpointA)
            {
                endpoints += " (A = " + context.Label(clock.EndpointASection, clock.EndpointAIndex);
                endpoints += clock.UsesEndpointB
                    ? ", B = " + context.Label(clock.EndpointBSection, clock.EndpointBIndex) + ")"
                    : ")";
            }

            var doubled = clock.DoublesDuration ? ", doubled" : string.Empty;
            Row(output, context.Label(DaggerfallQbnSection.Clock, clock.Index),
                string.Create(culture, $"{what}{endpoints}{doubled}, flags 0x{clock.Flags:X4}, hash 0x{clock.Hash:X}"));
        }
    }

    private static void WriteFoes(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "foes", context.Program.Foes.Count);
        foreach (var foe in context.Program.Foes)
        {
            var what = foe.IsClass
                ? string.Create(culture, $"class {foe.ClassIndex}")
                : string.Create(culture, $"creature {foe.MonsterId}");
            Row(output, context.Label(DaggerfallQbnSection.Foe, foe.Index),
                string.Create(culture, $"{what} x{foe.GroupSize}, hash 0x{foe.Hash:X}"));
        }
    }

    private static void WriteStates(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "states", context.Program.States.Count);
        foreach (var state in context.Program.States)
        {
            var what = state.Value == 0 ? "local" : string.Create(culture, $"local, value {state.Value}");
            if (state.IsGlobal)
            {
                what = string.Create(culture, $"global {state.Value}");
            }

            Row(output, context.Label(DaggerfallQbnSection.State, state.Index),
                string.Create(culture, $"{what}, hash 0x{state.Hash:X}"));
        }
    }

    private static void WriteSymbols(StringBuilder output, DumpContext context)
    {
        if (context.Program.Symbols.Count == 0)
        {
            return;
        }

        StartList(output, "symbols", context.Program.Symbols.Count);
        foreach (var symbol in context.Program.Symbols)
        {
            var target = DaggerfallQbnSections.IsDefined(symbol.SectionByte)
                ? context.Label((DaggerfallQbnSection)symbol.SectionByte, symbol.RecordIndex)
                : string.Create(CultureInfo.InvariantCulture, $"section {symbol.SectionByte} index {symbol.RecordIndex}");
            Row(output, symbol.Name, "-> " + target);
        }
    }

    private static void WriteActions(StringBuilder output, DumpContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "actions", context.Program.Actions.Count);
        foreach (var action in context.Program.Actions)
        {
            var dispatch = context.Program.Opcodes.DispatchOf(action.Opcode) switch
            {
                DaggerfallQbnDispatch.Event => " [event]",
                DaggerfallQbnDispatch.None => " [no handler]",
                _ => string.Empty
            };
            var name = DaggerfallQbnOpcodes.NameOf(action.Opcode) + dispatch;
            var owner = action.Owner is { } first ? context.Operand(first) : "-";
            var operands = string.Join(" ",
                action.Operands.Skip(1).Select(operand => context.Operand(action, operand)));
            var chance = action.TryGetChance(out var percent)
                ? string.Create(culture, $" (chance {percent}%)")
                : string.Empty;
            var counts = action.FileOperandCount != action.EffectiveOperandCount
                ? string.Create(culture,
                    $"  [file count {action.FileOperandCount}, table {action.EffectiveOperandCount}]")
                : string.Empty;
            output.Append(culture,
                    $"  #{action.Index,-4} op {action.Opcode,2} {name,-34} owner {owner,-16} {operands}{chance}{context.Message(action)}{counts}")
                .Append('\n');
        }
    }

    private static void StartList(StringBuilder output, string title, int count)
    {
        if (count > 0)
        {
            output.Append(CultureInfo.InvariantCulture, $"{title} ({count})").Append('\n');
        }
    }

    private static void Row(StringBuilder output, string label, string text)
    {
        output.Append("  ").Append(label.PadRight(24)).Append(' ').Append(text).Append('\n');
    }

    private static string Count(int count, string noun)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
    }

    private static string RandomOr(short value)
    {
        return value == -1 ? "random" : value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Messages(ushort first, ushort second)
    {
        return first == 0 && second == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $", messages {first}/{second}");
    }

    private static string SectionName(DaggerfallQbnSection section)
    {
        return section switch
        {
            DaggerfallQbnSection.Npc => "NPC",
            DaggerfallQbnSection.Unused1 => "section 1",
            DaggerfallQbnSection.Unused5 => "section 5",
            _ => section.ToString().ToLowerInvariant()
        };
    }

    /// <summary>
    ///     What the record and operand renderers need: the program, the text, the names and the references.
    /// </summary>
    private sealed class DumpContext
    {
        private readonly DaggerfallQbnNames _names;
        private readonly Dictionary<(DaggerfallQbnSection, int, int), DaggerfallQuestReference> _references;
        private readonly DaggerfallTextFile? _text;

        public DumpContext(DaggerfallQbnFile program, DaggerfallTextFile? text, DaggerfallQbnNames names,
            IReadOnlyList<DaggerfallQuestReference> references)
        {
            Program = program;
            _text = text;
            _names = names;
            _references = new Dictionary<(DaggerfallQbnSection, int, int), DaggerfallQuestReference>();
            foreach (var reference in references)
            {
                _references.TryAdd((reference.Section, reference.RecordIndex, reference.Slot), reference);
            }
        }

        public DaggerfallQbnFile Program { get; }

        public string Label(DaggerfallQbnSection section, int index)
        {
            return _names.Of(section, index).Display;
        }

        /// <summary>
        ///     A record field's value name for its row: " = name" when the data names it, " (reason)" when it does not,
        ///     nothing without a reference or when the data file is absent (the header's "game data" line says so).
        /// </summary>
        public string ValueNote(DaggerfallQbnSection section, int index)
        {
            if (!_references.TryGetValue((section, index, -1), out var reference) ||
                reference.Status == DaggerfallQuestReferenceStatus.Unavailable)
            {
                return string.Empty;
            }

            return reference.Status == DaggerfallQuestReferenceStatus.Named
                ? " = " + reference.Text
                : " (" + reference.Text + ")";
        }

        public string Operand(DaggerfallQbnOperand operand)
        {
            var culture = CultureInfo.InvariantCulture;
            var rendered = operand.Kind switch
            {
                DaggerfallQbnOperandKind.Immediate => operand.StoredValue.ToString(culture),
                DaggerfallQbnOperandKind.Absent => "-",
                DaggerfallQbnOperandKind.AbsentListEntry => "~",
                _ => Reference(operand)
            };
            return operand.IsResidue ? "{" + rendered + "}" : rendered;
        }

        /// <summary>
        ///     An operand of an action: with its unit where the handler fixes one and the slot holds an immediate that
        ///     is not residue (<see cref="DaggerfallQbnOpcodes.UnitOf" />), else as stored.
        /// </summary>
        public string Operand(DaggerfallQbnAction action, DaggerfallQbnOperand operand)
        {
            var unit = DaggerfallQbnOpcodes.UnitOf(action.Opcode, operand.Slot);
            if (unit == DaggerfallQbnOperandUnit.None || operand.Kind != DaggerfallQbnOperandKind.Immediate ||
                operand.IsResidue)
            {
                return Operand(operand);
            }

            var culture = CultureInfo.InvariantCulture;
            var value = operand.StoredValue;
            return unit switch
            {
                DaggerfallQbnOperandUnit.SoundId =>
                    string.Create(culture, $"sound {value}") + OperandNote(action.Index, operand.Slot, null),
                DaggerfallQbnOperandUnit.IntervalMinutes => string.Create(culture, $"every {value} min"),
                DaggerfallQbnOperandUnit.MovieNumber => string.Create(culture, $"movie {value}") +
                                                        OperandNote(action.Index, operand.Slot,
                                                            DaggerfallQuestReferenceIndex.MovieFileName(value)),
                DaggerfallQbnOperandUnit.QuestFirst => string.Create(culture, $"quest {value}"),
                DaggerfallQbnOperandUnit.QuestLast => string.Create(culture, $"to {value}") + QuestNote(action, value),
                _ => Operand(operand)
            };
        }

        public string Message(DaggerfallQbnAction action)
        {
            var culture = CultureInfo.InvariantCulture;
            if (action.MessageKind == DaggerfallQbnMessageKind.EngineText)
            {
                return string.Create(culture, $"  engine text {action.MessageId}");
            }

            if (action.MessageKind != DaggerfallQbnMessageKind.Quest)
            {
                return string.Empty;
            }

            if (_text is null)
            {
                return string.Create(culture, $"  message {action.MessageId}");
            }

            return _text.FindById(action.MessageId) is { } message
                ? string.Create(culture, $"  message {action.MessageId} \"{Excerpt(message.Text)}\"")
                : string.Create(culture, $"  message {action.MessageId} (not in the QRC)");
        }

        /// <summary>
        ///     The parenthesized name of a unit slot's value: the reference's text when the index resolved it, else
        ///     <paramref name="fallback" /> (the file name the handler formats, which needs no index), else nothing.
        /// </summary>
        private string OperandNote(int action, int slot, string? fallback)
        {
            if (_references.TryGetValue((DaggerfallQbnSection.Action, action, slot), out var reference) &&
                reference.Status != DaggerfallQuestReferenceStatus.Unavailable)
            {
                return " (" + reference.Text + ")";
            }

            return fallback is null ? string.Empty : " (" + fallback + ")";
        }

        /// <summary>
        ///     Op 8's quests, after its last number: the reference of its first slot, else the formatted names.
        /// </summary>
        private string QuestNote(DaggerfallQbnAction action, int last)
        {
            var first = action.Operands[1];
            if (first.Kind != DaggerfallQbnOperandKind.Immediate || first.IsResidue)
            {
                return string.Empty;
            }

            return OperandNote(action.Index, first.Slot,
                DaggerfallQuestReferenceIndex.QuestRange(first.StoredValue, last));
        }

        private string Reference(DaggerfallQbnOperand operand)
        {
            var negation = operand.IsNegated ? "not " : string.Empty;
            var section = operand.Section;
            if (DaggerfallQbnSections.IsDefined(section) &&
                Program.Record((DaggerfallQbnSection)section, operand.RecordIndex) is not null)
            {
                return negation + Label((DaggerfallQbnSection)section, operand.RecordIndex);
            }

            return negation + string.Create(CultureInfo.InvariantCulture, $"?{section}:{operand.RecordIndex}");
        }

        private static string Excerpt(string value)
        {
            var line = value.Replace('\n', ' ').Replace('\r', ' ').Trim();
            return line.Length <= MessageExcerptLength ? line : line[..(MessageExcerptLength - 3)] + "...";
        }
    }
}
