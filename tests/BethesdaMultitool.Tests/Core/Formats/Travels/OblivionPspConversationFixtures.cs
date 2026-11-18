using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     A little-endian writer of synthetic Oblivion PSP <c>rwID_CONVERSATION</c> payloads, on
///     <see cref="OblivionPspBlockFixtures.Container" />. Its record sizes and field offsets are its OWN, typed from the
///     layout study (<c>TestOutput/mobile-20261111/PSP-CONV/layout/LAYOUT.md</c> sections 1.5, 1.6, 2, 5, 11.1, 11.2
///     and 13, and <c>layout/QUESTIONS.md</c> lines 48 to 57) and checked by hand against the dumps
///     <c>dumps/2007-4-27/Quests-R13-rwID_CONVERSATION.txt</c> (H24), <c>dumps/2007-1-31/Quests-R12-rwID_CONVERSATION.txt</c>
///     (H1C) and <c>dumps/2006-11-21/RhaltaOb_4-R1-rwID_CONVERSATION.txt</c> (H28); nothing here reads the production
///     layout tables.
/// </summary>
/// <remarks>
///     The block is filled with 0xCD first and every written field is put over it, so every byte the writer does not
///     write is fill, as in the dumps. Element numbers are counted in walking order from 1 (L 1.6: each State, its Block
///     and Lines, its Choice group and Choices). Knobs: one record size changed (a larger record keeps 0xCD at its end, a
///     smaller one loses the fields that no longer fit), another family's header form written over the records, the
///     arrays in another order, the pairs reversed, pairs added. An empty array has a null header pointer (LAYOUT.md 1.5, 11.1).
/// </remarks>
internal static class OblivionPspConversationFixtures
{
    /// <summary>The type word of a conversation resource (LAYOUT.md 1.2).</summary>
    public const uint ConversationWord = 0x1100;

    /// <summary>The fill byte of every unwritten byte (LAYOUT.md 1.4).</summary>
    public const byte FillByte = 0xCD;

    /// <summary>A set pointer's stored word is a fake build-tool address: this base plus the target.</summary>
    private const uint FakeAddressBase = 0x00BA0000;

    private const int TextLength = 32;
    private const int ZeroRunLength = 36;

    /// <summary>The array names in the default placement order (the order of 4-27 R1, LAYOUT.md 1.5).</summary>
    public static readonly string[] DefaultOrder =
        ["Conversation", "State", "Block", "Line", "Action", "Group", "Choice"];

    private static readonly string[] FivePointers = ["Conversation", "State", "Line", "Group", "Choice"];

    private static readonly string[] SevenPointers =
        ["Conversation", "State", "Block", "Line", "Group", "Choice", "Action"];

    private static readonly string[] SixCounts = ["Conversation", "State", "Block", "Line", "Group", "Choice"];

    /// <summary>CONV_H28 (LAYOUT.md 11.1, 11.2, 13): header 0x28, Conversation 44, State 20, Line 140, group 8, Choice 148.</summary>
    public static Tables H28 { get; } = new(OblivionPspConversationFamily.H28, 0x28, 44, 20, 0, 140, 8, 148, 0);

    /// <summary>CONV_H1C (LAYOUT.md 1.5, 5, 13): header 0x1C, Conversation 52, State 20, Line 140, group 8, Choice 140.</summary>
    public static Tables H1C { get; } = new(OblivionPspConversationFamily.H1C, 0x1C, 52, 20, 0, 140, 8, 140, 0);

    /// <summary>CONV_H24 (LAYOUT.md 1.5, 2): header 0x24, Conversation 52, State 24, Block 8, Line 44, group 8, Choice 80, Action 64.</summary>
    public static Tables H24 { get; } = new(OblivionPspConversationFamily.H24, 0x24, 52, 24, 8, 44, 8, 80, 64);

    /// <summary>The tables of a family, by its name (<c>H28</c>, <c>H1C</c>, <c>H24</c>).</summary>
    public static Tables TablesOf(string family)
    {
        return family switch
        {
            "H28" => H28,
            "H1C" => H1C,
            "H24" => H24,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "No such family.")
        };
    }

    /// <summary>The tables with one record's size changed (<c>Conversation</c>, <c>State</c>, <c>Block</c>, <c>Line</c>, <c>Group</c>, <c>Choice</c>).</summary>
    public static Tables WithSize(Tables tables, string record, int size)
    {
        return record switch
        {
            "Conversation" => tables with { ConversationLength = size },
            "State" => tables with { StateLength = size },
            "Block" => tables with { BlockLength = size },
            "Line" => tables with { LineLength = size },
            "Group" => tables with { GroupLength = size },
            "Choice" => tables with { ChoiceLength = size },
            _ => throw new ArgumentOutOfRangeException(nameof(record), record, "No such record.")
        };
    }

    /// <summary>The fixture's own add fold of a name: h = h x 33 + byte from 0, 32-bit wrap, then the top bit cleared (QUESTIONS.md line 42).</summary>
    public static uint Fold(string name)
    {
        uint value = 0;
        foreach (var character in name)
        {
            value = unchecked((value * 33) + (byte)character);
        }

        return value & 0x7FFFFFFF;
    }

    /// <summary>Writes the payload of one conversation resource.</summary>
    /// <param name="records">The family and sizes of the records.</param>
    /// <param name="conversations">The conversations, in array order.</param>
    /// <param name="options">The knobs; null for none.</param>
    /// <returns>The payload and the block offset of every record by name (<c>state 0.1</c>, <c>line 0.1.0</c>).</returns>
    public static Built Build(Tables records, IReadOnlyList<FixtureConversation> conversations,
        FixtureOptions? options = null)
    {
        options ??= new FixtureOptions();
        var header = options.Header ?? records;
        var family = records.Family;
        var h24 = family == OblivionPspConversationFamily.H24;
        var numbered = family != OblivionPspConversationFamily.H28;
        var walk = new FlatWalk(conversations, h24);

        // Placement: the header, then the arrays in the given order, then each conversation's status bytes.
        var sizes = new Dictionary<string, (int Count, int Length)>(StringComparer.Ordinal)
        {
            ["Conversation"] = (conversations.Count, records.ConversationLength),
            ["State"] = (walk.States.Count, records.StateLength),
            ["Block"] = (walk.Blocks.Count, records.BlockLength),
            ["Line"] = (walk.Lines.Count, records.LineLength),
            ["Action"] = (walk.Actions.Count, records.ActionLength),
            ["Group"] = (walk.Groups.Count, records.GroupLength),
            ["Choice"] = (walk.Choices.Count, records.ChoiceLength)
        };
        var starts = new Dictionary<string, int>(StringComparer.Ordinal);
        var cursor = header.HeaderLength;
        foreach (var name in options.ArrayOrder ?? DefaultOrder)
        {
            var (count, length) = sizes[name];
            if (count == 0 || length == 0)
            {
                continue;
            }

            starts[name] = cursor;
            cursor += count * length;
        }

        var statusStarts = new int[conversations.Count];
        for (var index = 0; index < conversations.Count && numbered; index++)
        {
            statusStarts[index] = cursor;
            cursor += (walk.ElementCounts[index] + 3) / 4;
        }

        var writer = new Writer(cursor);
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        int Offset(string array, int index) => starts[array] + (index * sizes[array].Length);
        int? OffsetOrNull(string array, int index, int count) => count > 0 ? Offset(array, index) : null;

        WriteHeader(writer, header.Family, starts, sizes);

        for (var index = 0; index < conversations.Count; index++)
        {
            var conversation = conversations[index];
            var record = Offset("Conversation", index);
            var length = records.ConversationLength;
            offsets[Key("conversation", index)] = record;
            writer.Pointer(record + 0x00, OffsetOrNull("State", walk.FirstState[index], conversation.States.Count));
            writer.WriteWord(record, length, 0x04, Fold(conversation.Name));
            writer.WriteName(record, length, 0x08, conversation.Name);
            writer.WriteByte(record, length, 0x28, conversation.Start);
            writer.WriteByte(record, length, 0x29, (byte)conversation.States.Count);
            if (!numbered)
            {
                continue;
            }

            var statusLength = (walk.ElementCounts[index] + 3) / 4;
            var status = conversation.Status?.ToArray() ?? new byte[statusLength];
            if (status.Length != statusLength)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Conversation {index} numbers {walk.ElementCounts[index]} elements: its status takes {statusLength} bytes, not {status.Length}."),
                    nameof(conversations));
            }

            writer.Pointer(record + 0x2C, statusLength > 0 ? statusStarts[index] : null);
            writer.WriteByte(record, length, 0x30, (byte)walk.ElementCounts[index]);
            writer.WriteBytes(statusStarts[index], statusLength, 0, status);
            offsets[Key("status", index)] = statusStarts[index];
        }

        for (var index = 0; index < walk.States.Count; index++)
        {
            var place = walk.States[index];
            var state = place.State;
            var record = Offset("State", index);
            var length = records.StateLength;
            offsets["state " + place.Name] = record;
            var lines = OffsetOrNull("Line", place.FirstLine, state.Lines.Count);
            int? group = place.Group >= 0 ? Offset("Group", place.Group) : null;
            var groups = (byte)(place.Group >= 0 ? 1 : 0);
            switch (family)
            {
                case OblivionPspConversationFamily.H28:
                    writer.Pointer(record + 0x00, lines);
                    writer.Pointer(record + 0x04, group);
                    writer.WriteByte(record, length, 0x08, (byte)state.Lines.Count);
                    writer.WriteByte(record, length, 0x09, groups);
                    writer.WriteWord(record, length, 0x0C, state.Word);
                    writer.WriteByte(record, length, 0x10, 0);
                    writer.WriteByte(record, length, 0x11, 0);
                    writer.WriteByte(record, length, 0x12, state.Number);
                    writer.WriteByte(record, length, 0x13, state.Next);
                    break;
                case OblivionPspConversationFamily.H1C:
                    writer.Pointer(record + 0x00, lines);
                    writer.Pointer(record + 0x04, group);
                    writer.WriteByte(record, length, 0x08, state.Number);
                    writer.WriteByte(record, length, 0x09, state.Next);
                    writer.WriteByte(record, length, 0x0A, (byte)state.Lines.Count);
                    writer.WriteByte(record, length, 0x0B, groups);
                    writer.WriteWord(record, length, 0x0C, state.Word);
                    writer.WriteByte(record, length, 0x10, 0);
                    writer.WriteByte(record, length, 0x11, 0);
                    writer.WriteByte(record, length, 0x12, (byte)place.Element);
                    break;
                default:
                    writer.Pointer(record + 0x00, place.Block >= 0 ? Offset("Block", place.Block) : null);
                    writer.Pointer(record + 0x04, group);
                    writer.WriteByte(record, length, 0x08, state.Number);
                    writer.WriteByte(record, length, 0x09, state.Next);
                    writer.WriteByte(record, length, 0x0A, 0xFF);
                    writer.WriteByte(record, length, 0x0B, (byte)(place.Block >= 0 ? 1 : 0));
                    writer.WriteByte(record, length, 0x0C, groups);
                    writer.WriteWord(record, length, 0x10, state.Word);
                    writer.WriteByte(record, length, 0x14, (byte)place.Element);
                    break;
            }
        }

        for (var index = 0; index < walk.Blocks.Count; index++)
        {
            var place = walk.Blocks[index];
            var record = Offset("Block", index);
            var length = records.BlockLength;
            offsets["block " + place.Name] = record;
            writer.Pointer(record + 0x00, Offset("Line", place.FirstLine));
            writer.WriteByte(record, length, 0x04, 0);
            writer.WriteByte(record, length, 0x05, (byte)place.LineCount);
            writer.WriteByte(record, length, 0x07, (byte)place.Element);
        }

        for (var index = 0; index < walk.Lines.Count; index++)
        {
            var place = walk.Lines[index];
            var line = place.Line;
            var record = Offset("Line", index);
            var length = records.LineLength;
            offsets["line " + place.Name] = record;
            writer.WriteWord(record, length, 0x00, Fold(line.IdName));
            writer.WriteName(record, length, 0x04, line.IdName);
            if (h24)
            {
                var lineActions = line.Actions?.Count ?? 0;
                writer.Pointer(record + 0x24, OffsetOrNull("Action", place.FirstAction, lineActions));
                writer.WriteByte(record, length, 0x28, (byte)lineActions);
                writer.WriteByte(record, length, 0x29, line.Target);
                writer.WriteByte(record, length, 0x2A, (byte)place.Element);
                continue;
            }

            WriteInline(writer, record, length, line.Actions);
            if (family == OblivionPspConversationFamily.H28)
            {
                writer.WriteWord(record, length, 0x88, 0);
            }
            else
            {
                writer.WriteByte(record, length, 0x88, line.Target);
                writer.WriteByte(record, length, 0x89, (byte)place.Element);
            }
        }

        for (var index = 0; index < walk.Groups.Count; index++)
        {
            var place = walk.Groups[index];
            var record = Offset("Group", index);
            var length = records.GroupLength;
            offsets["group " + place.Name] = record;
            writer.Pointer(record + 0x00, OffsetOrNull("Choice", place.FirstChoice, place.ChoiceCount));
            writer.WriteByte(record, length, 0x04, 0);
            writer.WriteByte(record, length, 0x05, (byte)place.ChoiceCount);
            if (numbered)
            {
                writer.WriteByte(record, length, 0x06, (byte)place.Element);
            }
        }

        for (var index = 0; index < walk.Choices.Count; index++)
        {
            var place = walk.Choices[index];
            var choice = place.Choice;
            var record = Offset("Choice", index);
            var length = records.ChoiceLength;
            offsets["choice " + place.Name] = record;
            if (family == OblivionPspConversationFamily.H24)
            {
                var choiceActions = choice.Actions?.Count ?? 0;
                writer.Pointer(record + 0x00, Offset("Conversation", place.Conversation));
                writer.WriteWord(record, length, 0x04, Fold(choice.IdName));
                writer.WriteName(record, length, 0x08, choice.IdName);
                writer.Pointer(record + 0x28, OffsetOrNull("Action", place.FirstAction, choiceActions));
                writer.WriteByte(record, length, 0x2C, (byte)choiceActions);
                writer.WriteText(record, length, 0x2D, choice.Tag);
                writer.WriteByte(record, length, 0x4D, choice.Target);
                writer.WriteByte(record, length, 0x4E, (byte)place.Element);
                continue;
            }

            writer.WriteWord(record, length, 0x00, Fold(choice.IdName));
            writer.WriteName(record, length, 0x04, choice.IdName);
            WriteInline(writer, record, length, choice.Actions);
            if (family == OblivionPspConversationFamily.H28)
            {
                writer.WriteWord(record, length, 0x88, 0);
                writer.WriteByte(record, length, 0x8C, choice.Target);
                writer.WriteWord(record, length, 0x90, choice.WordAt90);
            }
            else
            {
                writer.WriteByte(record, length, 0x88, choice.Target);
                writer.WriteByte(record, length, 0x89, (byte)place.Element);
            }
        }

        for (var index = 0; index < walk.Actions.Count; index++)
        {
            var action = walk.Actions[index];
            var record = Offset("Action", index);
            var length = records.ActionLength;
            offsets[Key("action", index)] = record;
            writer.WriteText(record, length, 0x00, action.Text);
            writer.WriteText(record, length, 0x20, action.Second);
        }

        var pairs = writer.Pairs.ToList();
        if (options.ExtraPairs is not null)
        {
            pairs.AddRange(options.ExtraPairs);
        }

        if (options.ReversePairs)
        {
            pairs.Reverse();
        }

        return new Built(OblivionPspBlockFixtures.Container(ConversationWord, writer.Block, pairs), offsets);
    }

    private static string Key(string kind, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{kind} {index}");
    }

    /// <summary>The type header in a family's form: its pointers (null for an empty or absent array) and its counts.</summary>
    private static void WriteHeader(Writer writer, OblivionPspConversationFamily family,
        Dictionary<string, int> starts, Dictionary<string, (int Count, int Length)> sizes)
    {
        var pointers = family == OblivionPspConversationFamily.H24 ? SevenPointers : FivePointers;
        for (var index = 0; index < pointers.Length; index++)
        {
            writer.Pointer(index * 4, starts.TryGetValue(pointers[index], out var start) ? start : null);
        }

        var counts = family == OblivionPspConversationFamily.H24 ? SixCounts : FivePointers;
        for (var index = 0; index < counts.Length; index++)
        {
            var count = sizes[counts[index]].Count;
            switch (family)
            {
                case OblivionPspConversationFamily.H28:
                    writer.WriteWord(0, 0x28, 0x14 + (index * 4), (uint)count);
                    break;
                case OblivionPspConversationFamily.H1C:
                    writer.WriteByte(0, 0x1C, 0x14 + index, (byte)count);
                    break;
                default:
                    writer.WriteByte(0, 0x24, 0x1C + index, (byte)count);
                    break;
            }
        }
    }

    /// <summary>The inline texts of an H28 or H1C Line or Choice: +0x24 36 zero bytes, +0x48 the first Action's text, +0x68 its second text.</summary>
    private static void WriteInline(Writer writer, int record, int length, IReadOnlyList<FixtureAction>? actions)
    {
        var action = actions is { Count: > 0 } ? actions[0] : null;
        writer.WriteBytes(record, length, 0x24, new byte[ZeroRunLength]);
        writer.WriteText(record, length, 0x48, action?.Text ?? string.Empty);
        writer.WriteText(record, length, 0x68, action?.Second ?? string.Empty);
    }

    /// <summary>The family and record sizes a payload is written with.</summary>
    internal sealed record Tables(
        OblivionPspConversationFamily Family,
        int HeaderLength,
        int ConversationLength,
        int StateLength,
        int BlockLength,
        int LineLength,
        int GroupLength,
        int ChoiceLength,
        int ActionLength);

    /// <summary>The knobs of <see cref="Build" />.</summary>
    /// <param name="Header">The tables whose header form is written (another family's: the cross-family controls); null for the records' own.</param>
    /// <param name="ArrayOrder">The array names in placement order; null for <see cref="DefaultOrder" />.</param>
    /// <param name="ReversePairs">Whether the pairs are written in reverse order.</param>
    /// <param name="ExtraPairs">Pairs appended after the written ones (a pair that names no pointer field); null for none.</param>
    internal sealed record FixtureOptions(Tables? Header = null, IReadOnlyList<string>? ArrayOrder = null,
        bool ReversePairs = false, IReadOnlyList<(uint Field, uint Target)>? ExtraPairs = null);

    /// <summary>One Action: in H24 an Action record, in H28 and H1C the inline texts (the first Action only).</summary>
    internal sealed record FixtureAction(string Text, string Second = "");

    /// <summary>One Line: its id name (its key is the name's fold), its target and its Actions.</summary>
    internal sealed record FixtureLine(string IdName, byte Target = 0xFF, IReadOnlyList<FixtureAction>? Actions = null);

    /// <summary>One Choice: its id name, target, tag (H24), Actions and the H28 word at +0x90.</summary>
    internal sealed record FixtureChoice(string IdName, byte Target, string Tag = "",
        IReadOnlyList<FixtureAction>? Actions = null, uint WordAt90 = 1);

    /// <summary>One State: its number, next, Lines (H24: one Block when there are any), Choices (a group when not null) and word.</summary>
    internal sealed record FixtureState(byte Number, byte Next, IReadOnlyList<FixtureLine> Lines,
        IReadOnlyList<FixtureChoice>? Choices = null, uint Word = 0);

    /// <summary>One Conversation: its name, stored start, States and status bytes (H1C, H24; null for zeros).</summary>
    internal sealed record FixtureConversation(string Name, byte Start, IReadOnlyList<FixtureState> States,
        IReadOnlyList<byte>? Status = null);

    /// <summary>A written payload and the block offset of every record.</summary>
    internal sealed record Built(byte[] Payload, IReadOnlyDictionary<string, int> Offsets);

    /// <summary>The records in walking order, with their element numbers and the first index of each child run.</summary>
    private sealed class FlatWalk
    {
        public FlatWalk(IReadOnlyList<FixtureConversation> conversations, bool blocks)
        {
            FirstState = new int[conversations.Count];
            ElementCounts = new int[conversations.Count];
            for (var conversationIndex = 0; conversationIndex < conversations.Count; conversationIndex++)
            {
                FirstState[conversationIndex] = States.Count;
                var counter = 1;
                var states = conversations[conversationIndex].States;
                for (var stateIndex = 0; stateIndex < states.Count; stateIndex++)
                {
                    var state = states[stateIndex];
                    var name = string.Create(CultureInfo.InvariantCulture, $"{conversationIndex}.{stateIndex}");
                    var statePlace = new StatePlace(name, state, counter++);
                    States.Add(statePlace);
                    if (blocks && state.Lines.Count > 0)
                    {
                        statePlace.Block = Blocks.Count;
                        Blocks.Add(new BlockPlace(name, Lines.Count, state.Lines.Count, counter++));
                    }

                    statePlace.FirstLine = Lines.Count;
                    for (var lineIndex = 0; lineIndex < state.Lines.Count; lineIndex++)
                    {
                        var line = state.Lines[lineIndex];
                        Lines.Add(new LinePlace(Child(name, lineIndex), line, counter++, Actions.Count));
                        if (blocks && line.Actions is not null)
                        {
                            Actions.AddRange(line.Actions);
                        }
                    }

                    if (state.Choices is null)
                    {
                        continue;
                    }

                    statePlace.Group = Groups.Count;
                    Groups.Add(new GroupPlace(name, Choices.Count, state.Choices.Count, counter++));
                    for (var choiceIndex = 0; choiceIndex < state.Choices.Count; choiceIndex++)
                    {
                        var choice = state.Choices[choiceIndex];
                        Choices.Add(new ChoicePlace(Child(name, choiceIndex), conversationIndex, choice, counter++,
                            Actions.Count));
                        if (blocks && choice.Actions is not null)
                        {
                            Actions.AddRange(choice.Actions);
                        }
                    }
                }

                ElementCounts[conversationIndex] = counter;
            }
        }

        public int[] FirstState { get; }

        public int[] ElementCounts { get; }

        public List<StatePlace> States { get; } = [];

        public List<BlockPlace> Blocks { get; } = [];

        public List<LinePlace> Lines { get; } = [];

        public List<GroupPlace> Groups { get; } = [];

        public List<ChoicePlace> Choices { get; } = [];

        public List<FixtureAction> Actions { get; } = [];

        private static string Child(string name, int index)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{name}.{index}");
        }
    }

    private sealed class StatePlace(string name, FixtureState state, int element)
    {
        public string Name { get; } = name;

        public FixtureState State { get; } = state;

        public int Element { get; } = element;

        public int Block { get; set; } = -1;

        public int FirstLine { get; set; }

        public int Group { get; set; } = -1;
    }

    private sealed record BlockPlace(string Name, int FirstLine, int LineCount, int Element);

    private sealed record LinePlace(string Name, FixtureLine Line, int Element, int FirstAction);

    private sealed record GroupPlace(string Name, int FirstChoice, int ChoiceCount, int Element);

    private sealed record ChoicePlace(string Name, int Conversation, FixtureChoice Choice, int Element, int FirstAction);

    /// <summary>The block being written (0xCD everywhere first) and its fixup pairs in the order the pointers were written.</summary>
    private sealed class Writer
    {
        public Writer(int length)
        {
            Block = new byte[length];
            Array.Fill(Block, FillByte);
        }

        public byte[] Block { get; }

        public List<(uint Field, uint Target)> Pairs { get; } = [];

        /// <summary>A pointer field at a block offset: its stored word (a fake address, or 0 when null) and its pair.</summary>
        public void Pointer(int field, int? target)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(Block.AsSpan(field),
                target is int stored ? FakeAddressBase + (uint)stored : 0u);
            Pairs.Add(((uint)field, target is int named ? (uint)named : 0xFFFFFFFFu));
        }

        /// <summary>Bytes at a field of a record, written only when they fit in the record's length.</summary>
        public void WriteBytes(int record, int length, int field, byte[] bytes)
        {
            if (field + bytes.Length <= length)
            {
                bytes.CopyTo(Block, record + field);
            }
        }

        public void WriteByte(int record, int length, int field, byte value)
        {
            WriteBytes(record, length, field, new[] { value });
        }

        public void WriteWord(int record, int length, int field, uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            WriteBytes(record, length, field, bytes);
        }

        /// <summary>A name buffer: the text, then 0x00 to its 32 bytes (LAYOUT.md 1.4).</summary>
        public void WriteName(int record, int length, int field, string text)
        {
            var bytes = new byte[TextLength];
            Encoding.Latin1.GetBytes(text, bytes);
            WriteBytes(record, length, field, bytes);
        }

        /// <summary>A text buffer: the text and one 0x00 when it is shorter than 32 bytes; the rest stays 0xCD (LAYOUT.md 1.4).</summary>
        public void WriteText(int record, int length, int field, string text)
        {
            var bytes = new byte[Math.Min(text.Length + 1, TextLength)];
            Encoding.Latin1.GetBytes(text.AsSpan(0, Math.Min(text.Length, TextLength)), bytes);
            WriteBytes(record, length, field, bytes);
        }
    }
}
