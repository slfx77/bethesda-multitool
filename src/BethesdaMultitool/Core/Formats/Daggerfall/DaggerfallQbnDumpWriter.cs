using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A readable listing of a quest program: header, sections, records, actions and tasks. Each record is named by
///     <see cref="DaggerfallQbnNames" />: the QBN's symbol table, else a QRC macro whose name hashes to it, else what
///     the install's data or FALL.EXE's tables name it (quoted after '='), else a synthetic label (I items, P NPCs, L
///     places, C clocks, F foes, S states, then the index). With a <see cref="DaggerfallQuestReferenceIndex" />, the
///     values records and operands point at are named from the install's data and FALL.EXE's tables too, after " = "
///     on the record's row (<see cref="DaggerfallQuestReference" />). Operand slots
///     whose unit the handler fixes (<see cref="DaggerfallQbnOperandUnit" />) are shown with it. The actions are listed
///     twice: in file order, then grouped by the state in slot 0 (<see cref="DaggerfallQuestView" />; the grouping is
///     BMT's, the game walks every action in file order). Lines end in '\n'.
/// </summary>
internal static class DaggerfallQbnDumpWriter
{
    /// <summary>The note under the tasks heading: the grouping is BMT's, not the game's order.</summary>
    public const string TasksNote =
        "the game walks every action in file order on each quest tick; this grouping by the state in slot 0 is BMT's";

    /// <summary>The always group's heading words.</summary>
    public const string AlwaysHeading = "always (slot 0 absent: a condition reads it as true, a setter sets nothing)";

    /// <summary>The other group's heading words.</summary>
    public const string OtherHeading = "other (slot 0 holds neither a state nor -1)";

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

        return Write(DaggerfallQuestView.Build(quest, references), pairing);
    }

    /// <summary>
    ///     The listing of a quest already read as a view (with the view's reference index, if it has one), with an optional
    ///     pairing note.
    /// </summary>
    public static string Write(DaggerfallQuestView view, DaggerfallQuestPairingNote? pairing = null)
    {
        ArgumentNullException.ThrowIfNull(view);

        var culture = CultureInfo.InvariantCulture;
        var quest = view.Quest;
        if (quest.Program1995 is { } demo)
        {
            return DaggerfallQbn1995Listing.Write(quest, demo);
        }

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

        WriteHeader(output, view, program, pairing);
        WriteItems(output, view, program);
        WriteNpcs(output, view, program);
        WritePlaces(output, view, program);
        WriteClocks(output, view, program);
        WriteFoes(output, view, program);
        WriteStates(output, view, program);
        WriteSymbols(output, view, program);
        WriteActions(output, view);
        WriteTasks(output, view);
        return output.ToString();
    }

    /// <summary>
    ///     A group's heading in the tasks section: <c>S1:name (global 7; timer C0:delay): 3 actions in 2 runs, #3-#4 and
    ///     #7</c>, or the always or other group's words with its count and runs.
    /// </summary>
    public static string GroupHeading(DaggerfallQuestView view, DaggerfallQuestTask group)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(group);

        var culture = CultureInfo.InvariantCulture;
        var name = group.Kind switch
        {
            DaggerfallQuestGroupKind.Always => AlwaysHeading,
            DaggerfallQuestGroupKind.Other => OtherHeading,
            _ => group.Label
        };
        var qualifiers = group.Qualifiers(view);
        if (qualifiers.Count > 0)
        {
            name += " (" + string.Join("; ", qualifiers) + ")";
        }

        var runs = group.Runs.Count > 1 ? string.Create(culture, $" in {group.Runs.Count} runs") : string.Empty;
        return name + ": " + Count(group.Steps.Count, "action") + runs + ", " + DaggerfallQuestRun.Join(group.Runs);
    }

    private static void WriteHeader(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program,
        DaggerfallQuestPairingNote? pairing)
    {
        var culture = CultureInfo.InvariantCulture;
        var quest = view.Quest;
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
        var names = view.Names;
        var fromSymbols = names.Count(DaggerfallQbnNameSource.SymbolTable);
        var fromMacros = names.Count(DaggerfallQbnNameSource.QrcMacro);
        var fromData = names.Count(DaggerfallQbnNameSource.GameData);
        var synthetic = names.Count(DaggerfallQbnNameSource.Synthetic);
        output.Append(culture, $"names: {fromSymbols} from the symbol table, {fromMacros} from QRC macros, ")
            .Append(culture, $"{fromData} from game data, {synthetic} synthetic")
            .Append('\n');
        if (view.ReferenceIndex is { } references)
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

    private static void WriteItems(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "items", program.Items.Count);
        foreach (var item in program.Items)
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

            if (!item.IsGold)
            {
                what += ValueNote(view, DaggerfallQbnSection.Item, item.Index);
            }

            var flags = (item.Flags & ~0x02) != 0 ? string.Create(culture, $", flags 0x{item.Flags:X2}") : string.Empty;
            Row(output, view.Label(DaggerfallQbnSection.Item, item.Index),
                string.Create(culture,
                    $"{what}{flags}{Messages(item.Message1, item.Message2)}, hash 0x{item.Hash:X}"));
        }
    }

    private static void WriteNpcs(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "NPCs", program.Npcs.Count);
        foreach (var npc in program.Npcs)
        {
            var value = ValueNote(view, DaggerfallQbnSection.Npc, npc.Index);
            var kind = npc.KindClass switch
            {
                DaggerfallQbnNpcKind.Group => string.Create(culture, $"group {npc.Kind}") + value,
                DaggerfallQbnNpcKind.Faction => string.Create(culture, $"faction {npc.Value}") + value,
                DaggerfallQbnNpcKind.FactionType => string.Create(culture, $"faction type {npc.Value}") + value,
                DaggerfallQbnNpcKind.Individual => string.Create(culture, $"individual {npc.Value}") + value,
                _ => string.Create(culture, $"kind {npc.Kind} index {npc.Value}") + value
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
            Row(output, view.Label(DaggerfallQbnSection.Npc, npc.Index),
                string.Create(culture,
                    $"{kind}, {scope}, {sex}, flags 0x{npc.Flags:X4}{Messages(npc.Message1, npc.Message2)}, hash 0x{npc.Hash:X}"));
        }
    }

    private static void WritePlaces(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "places", program.Places.Count);
        foreach (var place in program.Places)
        {
            var what = place.Scope switch
            {
                DaggerfallQbnPlaceScope.Permanent => string.Create(culture, $"permanent location {place.LocationId}") +
                                                     ValueNote(view, DaggerfallQbnSection.Place, place.Index) +
                                                     string.Create(culture, $", sub 0x{place.SubId:X4}"),
                DaggerfallQbnPlaceScope.Local or DaggerfallQbnPlaceScope.Remote => string.Create(culture,
                    $"{(place.Scope == DaggerfallQbnPlaceScope.Local ? "local" : "remote")} " +
                    $"{(place.IsDungeon ? "dungeon" : "building")}, type {RandomOr(place.Word6)}") +
                    ValueNote(view, DaggerfallQbnSection.Place, place.Index) +
                    string.Create(culture, $", marker selector {place.Word8} ({MarkerWords(place.Marker)})"),
                _ => string.Create(culture, $"scope byte {place.ScopeByte}")
            };
            Row(output, view.Label(DaggerfallQbnSection.Place, place.Index),
                string.Create(culture,
                    $"{what}{Messages(place.Message1, place.Message2)}, hash 0x{place.Hash:X}"));
        }
    }

    private static void WriteClocks(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "clocks", program.Clocks.Count);
        foreach (var clock in program.Clocks)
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
                endpoints += " (A = " + view.Label(clock.EndpointASection, clock.EndpointAIndex);
                endpoints += clock.UsesEndpointB
                    ? ", B = " + view.Label(clock.EndpointBSection, clock.EndpointBIndex) + ")"
                    : ")";
            }

            var doubled = clock.DoublesDuration ? ", doubled" : string.Empty;
            Row(output, view.Label(DaggerfallQbnSection.Clock, clock.Index),
                string.Create(culture, $"{what}{endpoints}{doubled}, flags 0x{clock.Flags:X4}, hash 0x{clock.Hash:X}"));
        }
    }

    private static void WriteFoes(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "foes", program.Foes.Count);
        foreach (var foe in program.Foes)
        {
            var what = foe.IsClass
                ? string.Create(culture, $"class {foe.ClassIndex}")
                : string.Create(culture, $"creature {foe.MonsterId}");
            what += ValueNote(view, DaggerfallQbnSection.Foe, foe.Index);
            Row(output, view.Label(DaggerfallQbnSection.Foe, foe.Index),
                string.Create(culture, $"{what} x{foe.GroupSize}, hash 0x{foe.Hash:X}"));
        }
    }

    private static void WriteStates(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "states", program.States.Count);
        foreach (var state in program.States)
        {
            var what = state.Value == 0 ? "local" : string.Create(culture, $"local, value {state.Value}");
            if (state.IsGlobal)
            {
                what = string.Create(culture, $"global {state.Value}");
            }

            Row(output, view.Label(DaggerfallQbnSection.State, state.Index),
                string.Create(culture, $"{what}, hash 0x{state.Hash:X}"));
        }
    }

    private static void WriteSymbols(StringBuilder output, DaggerfallQuestView view, DaggerfallQbnFile program)
    {
        if (program.Symbols.Count == 0)
        {
            return;
        }

        StartList(output, "symbols", program.Symbols.Count);
        foreach (var symbol in program.Symbols)
        {
            var target = DaggerfallQbnSections.IsDefined(symbol.SectionByte)
                ? view.Label((DaggerfallQbnSection)symbol.SectionByte, symbol.RecordIndex)
                : string.Create(CultureInfo.InvariantCulture, $"section {symbol.SectionByte} index {symbol.RecordIndex}");
            Row(output, symbol.Name, "-> " + target);
        }
    }

    private static void WriteActions(StringBuilder output, DaggerfallQuestView view)
    {
        var culture = CultureInfo.InvariantCulture;
        StartList(output, "actions", view.Steps.Count);
        foreach (var step in view.Steps)
        {
            output.Append(culture,
                    $"  #{step.Index,-4} op {step.Opcode,2} {step.DisplayName,-34} owner {step.OwnerText,-16} {step.Body}")
                .Append('\n');
        }
    }

    /// <summary>
    ///     The actions again, grouped by the state in slot 0: the always group, each task in the order of its first step,
    ///     the other group. Each step keeps its index and the actions listing's columns, the slot 0 column worded by
    ///     <see cref="DaggerfallQuestRoles" /> ("owner" for every opcode until the handlers are read).
    /// </summary>
    private static void WriteTasks(StringBuilder output, DaggerfallQuestView view)
    {
        if (view.Steps.Count == 0)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        output.Append(culture, $"tasks ({view.Tasks.Count})").Append('\n');
        output.Append("  ").Append(TasksNote).Append('\n');
        foreach (var group in view.Groups)
        {
            output.Append("  ").Append(GroupHeading(view, group)).Append('\n');
            foreach (var step in group.Steps)
            {
                output.Append(culture,
                        $"    #{step.Index,-4} op {step.Opcode,2} {step.DisplayName,-34} {step.RoleText,-22} {step.Body}")
                    .Append('\n');
            }
        }
    }

    /// <summary>
    ///     A record field's value name for its row: " = name" when the data names it, " (reason)" when it does not,
    ///     nothing without a reference or when the data file is absent (the header's "game data" line says so).
    /// </summary>
    private static string ValueNote(DaggerfallQuestView view, DaggerfallQbnSection section, int index)
    {
        if (view.ReferenceAt(section, index) is not { } reference ||
            reference.Status == DaggerfallQuestReferenceStatus.Unavailable)
        {
            return string.Empty;
        }

        return reference.Status == DaggerfallQuestReferenceStatus.Named
            ? " = " + reference.Text
            : " (" + reference.Text + ")";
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

    /// <summary>What a non-permanent place's marker selector names (<see cref="DaggerfallQbnPlaceMarker" />).</summary>
    private static string MarkerWords(DaggerfallQbnPlaceMarker marker)
    {
        return marker switch
        {
            DaggerfallQbnPlaceMarker.Quest => "Quest marker",
            DaggerfallQbnPlaceMarker.QuestItem => "Quest item marker",
            DaggerfallQbnPlaceMarker.Any => "Any quest marker",
            _ => "not -1, 0 or 1"
        };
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
}
