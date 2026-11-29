using System.Buffers;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The bytes that "equal content" compares for one Conversation or Quest of an Oblivion PSP pack: the ONE equality rule
///     of the conversation and quest sets. Two places hold one conversation (or quest) when their names are equal ordinally
///     and these bytes are equal byte for byte (<see cref="SameBytes" />); no hash of them decides anything. Every stored
///     word is little-endian; this type copies bytes and reads no word.
/// </summary>
/// <remarks>
///     <para>
///         The rule is the one the layout study's identity census counted its classes with (its functions
///         <c>content_of</c> and <c>record_content</c>; Measured: 60, 80, 80, 80 and 87 conversation classes and 6, 18,
///         18, 18 and 22 quest classes in 2006-11-21, 2007-1-11, 2007-1-31, 2007-2-1 and 2007-4-27;
///         docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"). Step by step:
///     </para>
///     <list type="number">
///         <item>The family name in ASCII (<see cref="FamilyName(OblivionPspConversationFamily)" />,
///         <see cref="FamilyName(OblivionPspQuestFamily)" />), then one 0x00.</item>
///         <item>The top record (the Conversation or the Quest), then every record after it in walking order: each State,
///         then (H24) each of its Blocks and that Block's Lines, else its Lines, then each Choice group and its Choices;
///         in H24 the Action records of a Line or a Choice directly after it; for a quest (H14) each Stage list before
///         its Stages, each Stage before its Objectives.</item>
///         <item>Each record as its stored bytes at the family's record length, with the four bytes at every block offset
///         that a fixup pair names (null pairs included) set to 0: for every k from 0 to the length less 4.</item>
///         <item>After each record, one mark per pointer field of its layout in field order: 0x00 for a null pointer (or
///         a field no pair names), 0x01 for a set pointer that names a record or the status bytes, and for a pointer to
///         a pool string 0x02, the string's bytes and 0x00 (the string compared by value).</item>
///         <item>Last, the status bytes the top record names (none in H28, which stores none).</item>
///     </list>
///     <para>
///         So every stored byte counts (the 0xCD fill, the zero runs, element numbers, the State word, the status bytes,
///         the bytes after a name's 0x00), and nothing else does: not the stored addresses, not a record's block offset,
///         not the array order, not an index into the resource (an H24 Choice's owner pointer is a mark), not another
///         record of the resource, not the wrapper. One difference from the census: it reads a pool string up to 256
///         bytes and does not count a resource whose string runs past them; this type reads a string to its 0x00 inside
///         the block, which the quest reader has already required (Inferred: equal on every resource both count).
///     </para>
///     <para>
///         Bound: the bytes of one key are at most <see cref="MaximumBytes" /> (4 MiB); a key that would pass it is not
///         made, and the caller refuses the resource. A record or string mark copies at most the block, and every
///         record is visited once. The keys one conversation or quest set makes are at most
///         <see cref="MaximumSetBytes" /> (64 MiB) in all; a resource whose keys would take the set past it is refused
///         whole (a string mark copies the whole pool string each time a pointer names it, so a key can be far larger
///         than the record bytes it covers).
///     </para>
/// </remarks>
internal sealed class OblivionPspContentKey
{
    /// <summary>The most bytes one key holds: 4 MiB (Measured: the largest retail conversation or quest payload is 13,828 bytes).</summary>
    public const int MaximumBytes = 4 * 1024 * 1024;

    /// <summary>The most key bytes one conversation or quest set makes in all: 64 MiB.</summary>
    public const long MaximumSetBytes = 64L * 1024 * 1024;

    private const byte NullMark = 0x00;
    private const byte SetMark = 0x01;
    private const byte StringMark = 0x02;
    private const byte Terminator = 0x00;

    /// <summary>The first field of a record: the Block's Line pointer, the Choice group's Choice pointer, the Conversation's State pointer.</summary>
    private const int FirstField = 0x00;

    private static readonly PointerField[] NoPointers = [];

    private static readonly PointerField[] FirstFieldOnly = [new(FirstField, false)];

    private static readonly PointerField[] ListPointers =
    [
        new(OblivionPspQuestLayout.ListQuest, false),
        new(OblivionPspQuestLayout.ListStages, false)
    ];

    private static readonly PointerField[] StagePointers =
    [
        new(OblivionPspQuestLayout.StageParent, false),
        new(OblivionPspQuestLayout.StageObjectives, false),
        new(OblivionPspQuestLayout.StageName, true)
    ];

    private static readonly PointerField[] ObjectivePointers =
    [
        new(OblivionPspQuestLayout.ObjectiveParent, false),
        new(OblivionPspQuestLayout.ObjectiveAt04, true),
        new(OblivionPspQuestLayout.ObjectiveAt08, true),
        new(OblivionPspQuestLayout.ObjectiveAt0C, true),
        new(OblivionPspQuestLayout.ObjectiveAt10, true),
        new(OblivionPspQuestLayout.ObjectiveAt14, true)
    ];

    private readonly byte[] _bytes;

    private OblivionPspContentKey(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>The key's bytes.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>The number of the key's bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>Whether two keys hold the same bytes, compared byte for byte.</summary>
    /// <param name="other">The other key.</param>
    /// <returns>True when the lengths and every byte agree.</returns>
    public bool SameBytes(OblivionPspContentKey other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _bytes.AsSpan().SequenceEqual(other._bytes);
    }

    /// <summary>The census's name of a conversation family: <c>CONV_H28</c>, <c>CONV_H1C</c> or <c>CONV_H24</c>.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The name.</returns>
    public static string FamilyName(OblivionPspConversationFamily family)
    {
        return family switch
        {
            OblivionPspConversationFamily.H28 => "CONV_H28",
            OblivionPspConversationFamily.H1C => "CONV_H1C",
            OblivionPspConversationFamily.H24 => "CONV_H24",
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown conversation family.")
        };
    }

    /// <summary>The census's name of a quest family: <c>QUEST_H10_236</c>, <c>QUEST_H10</c> or <c>QUEST_H14</c>.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The name.</returns>
    public static string FamilyName(OblivionPspQuestFamily family)
    {
        return family switch
        {
            OblivionPspQuestFamily.H10Quest236 => "QUEST_H10_236",
            OblivionPspQuestFamily.H10Quest248 => "QUEST_H10",
            OblivionPspQuestFamily.H14 => "QUEST_H14",
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown quest family.")
        };
    }

    /// <summary>The key of one conversation of a read resource, under <see cref="MaximumBytes" />.</summary>
    /// <param name="resource">The resource the conversation was read from.</param>
    /// <param name="conversation">The conversation.</param>
    /// <param name="error">Why no key is made, or null.</param>
    /// <returns>The key, or null.</returns>
    public static OblivionPspContentKey? TryOf(OblivionPspConversationResource resource,
        OblivionPspConversation conversation, out string? error)
    {
        return TryOf(resource, conversation, MaximumBytes, out error);
    }

    /// <summary>The key of one conversation under a given bound (tests).</summary>
    /// <remarks>
    ///     Each Block's Lines are walked from its first Line to its first Line plus its Line count, with no clamp: the
    ///     conversation reader always gives runs that fit, so an index past the State's Lines throws, and a throw means a
    ///     model that is not a reader's.
    /// </remarks>
    /// <param name="resource">The resource the conversation was read from.</param>
    /// <param name="conversation">The conversation.</param>
    /// <param name="maximumBytes">The most bytes the key may hold.</param>
    /// <param name="error">Why no key is made, or null.</param>
    /// <returns>The key, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A Block's run passes its State's Lines (a model that is not a reader's).</exception>
    internal static OblivionPspContentKey? TryOf(OblivionPspConversationResource resource,
        OblivionPspConversation conversation, int maximumBytes, out string? error)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        var layout = OblivionPspConversationLayout.For(resource.Family);
        var h24 = resource.Family == OblivionPspConversationFamily.H24;
        var conversationPointers = SetPointers(FirstField, layout.ConversationStatusPointer);
        var stateFirst = layout.StateBlockPointer != OblivionPspConversationLayout.None
            ? layout.StateBlockPointer
            : layout.StateLinePointer;
        var statePointers = SetPointers(stateFirst, layout.StateGroupPointer);
        var linePointers = SetPointers(layout.LineActionPointer);
        var choicePointers = SetPointers(layout.ChoiceOwnerPointer, layout.ChoiceActionPointer);

        var builder = new Builder(resource.Container, maximumBytes, "conversation " + conversation.Name);
        builder.AppendName(FamilyName(resource.Family));
        builder.Record("Conversation", conversation.BlockOffset, layout.ConversationLength, conversationPointers);
        foreach (var state in conversation.States)
        {
            builder.Record("State", state.BlockOffset, layout.StateLength, statePointers);
            if (h24)
            {
                foreach (var block in state.Blocks)
                {
                    builder.Record("Block", block.BlockOffset, layout.BlockLength, FirstFieldOnly);
                    var end = block.FirstLine + block.LineCount;
                    for (var index = block.FirstLine; index < end; index++)
                    {
                        AddLine(builder, layout, state.Lines[index], linePointers, h24);
                    }
                }
            }
            else
            {
                foreach (var line in state.Lines)
                {
                    AddLine(builder, layout, line, linePointers, h24);
                }
            }

            foreach (var group in state.Groups)
            {
                builder.Record("Choice group", group.BlockOffset, layout.GroupLength, FirstFieldOnly);
                foreach (var choice in group.Choices)
                {
                    builder.Record("Choice", choice.BlockOffset, layout.ChoiceLength, choicePointers);
                    AddActions(builder, layout, choice.Actions, h24);
                }
            }
        }

        if (conversation.StatusBytes is ReadOnlyMemory<byte> status)
        {
            builder.Append(status.Span);
        }

        return builder.Finish(out error);
    }

    /// <summary>The key of one quest of a read resource, under <see cref="MaximumBytes" />.</summary>
    /// <param name="resource">The resource the quest was read from.</param>
    /// <param name="quest">The quest.</param>
    /// <param name="error">Why no key is made, or null.</param>
    /// <returns>The key, or null.</returns>
    public static OblivionPspContentKey? TryOf(OblivionPspQuestResource resource, OblivionPspQuest quest,
        out string? error)
    {
        return TryOf(resource, quest, MaximumBytes, out error);
    }

    /// <summary>The key of one quest under a given bound (tests).</summary>
    /// <remarks>
    ///     Each Stage list's Stages are walked from its first Stage to its first Stage plus its Stage count, with no clamp:
    ///     the quest reader always gives runs that fit, so an index past the quest's Stages throws, and a throw means a
    ///     model that is not a reader's.
    /// </remarks>
    /// <param name="resource">The resource the quest was read from.</param>
    /// <param name="quest">The quest.</param>
    /// <param name="maximumBytes">The most bytes the key may hold.</param>
    /// <param name="error">Why no key is made, or null.</param>
    /// <returns>The key, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A Stage list's run passes its quest's Stages (a model that is not a reader's).</exception>
    internal static OblivionPspContentKey? TryOf(OblivionPspQuestResource resource, OblivionPspQuest quest,
        int maximumBytes, out string? error)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        var layout = OblivionPspQuestLayout.For(resource.Family);
        PointerField[] questPointers =
        [
            new(layout.QuestChildPointer, false),
            new(OblivionPspQuestLayout.QuestNameAtC0, true),
            new(OblivionPspQuestLayout.QuestNameAtC4, true),
            new(OblivionPspQuestLayout.QuestNameAtC8, true),
            new(layout.QuestStatusPointer, false)
        ];

        var builder = new Builder(resource.Container, maximumBytes, "quest " + quest.Name.Name);
        builder.AppendName(FamilyName(resource.Family));
        builder.Record("Quest", quest.BlockOffset, layout.QuestSize, questPointers);
        if (layout.HasStageLists)
        {
            foreach (var list in quest.Lists)
            {
                builder.Record("Stage list", list.BlockOffset, OblivionPspQuestLayout.StageListSize, ListPointers);
                var end = list.FirstStage + list.StageCount;
                for (var index = list.FirstStage; index < end; index++)
                {
                    AddStage(builder, layout, quest.Stages[index]);
                }
            }
        }
        else
        {
            foreach (var stage in quest.Stages)
            {
                AddStage(builder, layout, stage);
            }
        }

        builder.Append(quest.StatusBytes.Span);
        return builder.Finish(out error);
    }

    private static void AddLine(Builder builder, OblivionPspConversationLayout layout,
        OblivionPspConversationLine line, PointerField[] linePointers, bool h24)
    {
        builder.Record("Line", line.BlockOffset, layout.LineLength, linePointers);
        AddActions(builder, layout, line.Actions, h24);
    }

    /// <summary>The Action records of a Line or Choice (H24 only; an inline Action lies inside its Line or Choice).</summary>
    private static void AddActions(Builder builder, OblivionPspConversationLayout layout,
        IReadOnlyList<OblivionPspConversationAction> actions, bool h24)
    {
        if (!h24)
        {
            return;
        }

        foreach (var action in actions)
        {
            if (!action.Inline)
            {
                builder.Record("Action", action.BlockOffset, layout.ActionLength, NoPointers);
            }
        }
    }

    private static void AddStage(Builder builder, OblivionPspQuestLayout layout, OblivionPspQuestStage stage)
    {
        builder.Record("Stage", stage.BlockOffset, OblivionPspQuestLayout.StageSize, StagePointers);
        foreach (var objective in stage.Objectives)
        {
            builder.Record("Objective", objective.BlockOffset, layout.ObjectiveSize, ObjectivePointers);
        }
    }

    /// <summary>The pointer fields among the offsets given, in the order given; a field the family does not store is left out.</summary>
    private static PointerField[] SetPointers(params int[] offsets)
    {
        var fields = new List<PointerField>(offsets.Length);
        foreach (var offset in offsets)
        {
            if (offset != OblivionPspConversationLayout.None)
            {
                fields.Add(new PointerField(offset, false));
            }
        }

        return [.. fields];
    }

    /// <summary>One pointer field of a record: its offset in the record, and whether it names a pool string.</summary>
    /// <param name="Offset">The field's offset in its record.</param>
    /// <param name="IsString">Whether the field names a pool string (compared by value) rather than a record.</param>
    private readonly record struct PointerField(int Offset, bool IsString);

    /// <summary>The bytes of one key as they are appended, with the bound and the first reason the key cannot be made.</summary>
    private sealed class Builder
    {
        private readonly OblivionPspBlockResource _container;
        private readonly ReadOnlyMemory<byte> _block;
        private readonly int _maximum;
        private readonly string _what;
        private readonly ArrayBufferWriter<byte> _writer = new();
        private string? _error;

        public Builder(OblivionPspBlockResource container, int maximum, string what)
        {
            _container = container;
            _block = container.Block;
            _maximum = maximum;
            _what = what;
        }

        /// <summary>A family name in ASCII and its 0x00.</summary>
        public void AppendName(string ascii)
        {
            Append(Encoding.ASCII.GetBytes(ascii));
            AppendByte(Terminator);
        }

        /// <summary>One record: its bytes with every pair-listed word set to 0, then the marks of its pointer fields.</summary>
        public void Record(string record, int offset, int length, PointerField[] pointers)
        {
            if (_error is not null)
            {
                return;
            }

            if (offset < 0 || length < 0 || (long)offset + length > _block.Length)
            {
                _error = string.Create(CultureInfo.InvariantCulture,
                    $"The {record} of {_what} at block offset 0x{offset:X} ({length} bytes) leaves the {_block.Length}-byte block; no content key is made.");
                return;
            }

            var raw = _block.Slice(offset, length).ToArray();

            // Bound: one lookup per byte offset of the record, at most its length.
            for (var k = 0; k + sizeof(uint) <= length; k++)
            {
                if (_container.TryGetFixup(offset + k, out _))
                {
                    raw.AsSpan(k, sizeof(uint)).Clear();
                }
            }

            Append(raw);
            foreach (var pointer in pointers)
            {
                Mark(record, offset + pointer.Offset, pointer.IsString);
            }
        }

        /// <summary>Bytes appended as they are (the status bytes).</summary>
        public void Append(ReadOnlySpan<byte> bytes)
        {
            if (_error is not null)
            {
                return;
            }

            if ((long)_writer.WrittenCount + bytes.Length > _maximum)
            {
                _error = string.Create(CultureInfo.InvariantCulture,
                    $"The content of {_what} would take more than {_maximum} bytes; it is not compared.");
                return;
            }

            if (bytes.IsEmpty)
            {
                return;
            }

            bytes.CopyTo(_writer.GetSpan(bytes.Length));
            _writer.Advance(bytes.Length);
        }

        /// <summary>The key, or null with the first reason it cannot be made.</summary>
        public OblivionPspContentKey? Finish(out string? error)
        {
            error = _error;
            return _error is null ? new OblivionPspContentKey(_writer.WrittenSpan.ToArray()) : null;
        }

        private void AppendByte(byte value)
        {
            ReadOnlySpan<byte> one = [value];
            Append(one);
        }

        /// <summary>The mark of one pointer field: null, set, or a pool string by value.</summary>
        private void Mark(string record, int field, bool isString)
        {
            if (!_container.TryGetFixup(field, out var fixup) || fixup.TargetOffset is not int target)
            {
                AppendByte(NullMark);
                return;
            }

            if (!isString)
            {
                AppendByte(SetMark);
                return;
            }

            var tail = _block.Span[target..];
            var end = tail.IndexOf(Terminator);
            if (end < 0)
            {
                _error ??= string.Create(CultureInfo.InvariantCulture,
                    $"The string that the {record} field at block offset 0x{field:X} of {_what} names has no 0x00 inside the block; no content key is made.");
                return;
            }

            AppendByte(StringMark);
            Append(tail[..end]);
            AppendByte(Terminator);
        }
    }
}
