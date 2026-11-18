using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the payload of an Oblivion PSP <c>rwID_CONVERSATION</c> resource strictly, on top of its block container
///     (<see cref="OblivionPspBlockResource" />), into an <see cref="OblivionPspConversationResource" />: the
///     Conversations with their States, Blocks, Lines, Choice groups, Choices and Actions, every stored value kept, and
///     the reader's findings. Every word is LITTLE-endian (the PSP is little-endian, unlike the big-endian J2ME titles).
/// </summary>
/// <remarks>
///     <para>
///         The steps, in this order; any refusal returns null with its reason and nothing partial:
///         (1) the container (its own refusals, returned as they are); a type word other than 0x1100 is refused (Measured:
///         0x1100 on every conversation resource); (2) the family, by the target of the fixup pair at block offset 0
///         (0x28 <see cref="OblivionPspConversationFamily.H28" />, 0x1C H1C, 0x24 H24; anything else, a missing pair or a
///         null pair is refused), never by a date; every header pointer must have a pair and no pair may name a field
///         among the header's counts; (3) the header counts, u32 in H28 and bytes elsewhere, each refused before anything
///         is allocated when its array would not fit in the block, and at most <see cref="MaximumRecords" /> records in
///         all; (4) the arrays by their header pointers and counts, the H24 Action array's count being the sum of every
///         Line's and Choice's Action count; (5) the walk: each Conversation's States from its pointer at +0x00, each
///         State's Block (H24) and Lines, its Choice group and Choices, the H24 Actions of each Line and Choice and the
///         owner of each H24 Choice; every child pointer must name a record start of its array, a run must stay inside
///         the array, no record may be named by two runs and every record of a child array must be named by one (the
///         layout study's check C7); a null pointer with a count above 0 is refused (C8); (6) the claims
///         (<see cref="OblivionPspBlockClaims" />): the header, the arrays and every status array tile the block exactly,
///         and the pointer fields of the layout are exactly the fixup pairs' fields (C5, C6).
///     </para>
///     <para>
///         Findings (read, never refused; <see cref="OblivionPspFinding.Check" /> names the study's check): a set pointer
///         with a count of 0, a State with two or more Blocks or Choice groups (C8); a fill byte that is not 0xCD (C9); an
///         element number that is not the walking order's, an element count that is not the walk's total (C10); a status
///         outside 0 and 1, or not 1 exactly on the States numbered as the stored start, a Block, Line or group status
///         that is not 0, an untagged H24 Choice whose status is not 1 (C11a), an H1C Choice whose status is not 0 (C11b)
///         (C11); a hash or key that is not the add fold of its name (C12); a start, next or target that is neither 255
///         nor a State number (an H28 Choice target: neither 255 nor below the State count) (C14); an H24 Choice owner
///         that is null or another conversation (C15); a word or byte outside its measured value, an unterminated text
///         (C16). Content notes (authored, Measured in retail, shown as stored and counted; C14): a State number stored
///         more than once, a stored start of 255, a Choice target of 255, an H28 Choice target whose State holds another
///         number. The reader's counts are its own and never the layout study's "silently mis-valued" number.
///     </para>
///     <para>
///         Measured (the conversation layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///         conversation and quest resources"): the study's two numbers are 0 desynchronised and 0 silently mis-valued on
///         all 153 conversation resources of the five builds that hold them, and every scripted wrong layout was
///         refused. Read (the program reading of the 2007-1-31 boot file, confirmed by its second reader): the loader
///         applies the fixup pairs in place and checks nothing; that this reader refuses every form it cannot prove is
///         its own decision, not the game's behavior.
///     </para>
/// </remarks>
internal static class OblivionPspConversationReader
{
    /// <summary>The type word of every conversation resource.</summary>
    public const uint ConversationTypeWord = 0x1100;

    /// <summary>The most records one resource may hold (the largest retail one holds a few hundred).</summary>
    public const int MaximumRecords = 100_000;

    private const int None = OblivionPspConversationLayout.None;
    private const int TextLength = OblivionPspConversationLayout.TextLength;
    private const byte FillByte = 0xCD;

    // Conversation fields shared by every family (offsets inside the record).
    private const int ConversationStatesPointer = 0x00;
    private const int ConversationHash = 0x04;
    private const int ConversationName = 0x08;
    private const int ConversationStart = 0x28;
    private const int ConversationStateCount = 0x29;

    // Block fields (H24).
    private const int BlockLinesPointer = 0x00;
    private const int BlockByteAt04 = 0x04;
    private const int BlockLineCount = 0x05;
    private const int BlockElement = 0x07;

    // Line and Choice group fields shared by every family.
    private const int LineKey = 0x00;
    private const int LineIdName = 0x04;
    private const int GroupChoicesPointer = 0x00;
    private const int GroupByteAt04 = 0x04;
    private const int GroupChoiceCount = 0x05;

    // Action fields (H24).
    private const int ActionText = 0x00;
    private const int ActionSecondText = 0x20;

    private static readonly (int Offset, int Length)[] BlockFill = [(0x06, 1)];

    /// <summary>Reads a conversation resource's payload (see the type remarks).</summary>
    /// <param name="payload">Exactly the wrapper's payload, its slack stripped.</param>
    /// <param name="error">Why the payload is refused, or null.</param>
    /// <returns>The resource, or null.</returns>
    public static OblivionPspConversationResource? TryRead(ReadOnlyMemory<byte> payload, out string? error)
    {
        var container = OblivionPspBlockResource.TryRead(payload.Span, out error);
        if (container is null)
        {
            return null;
        }

        if (container.TypeWord != ConversationTypeWord)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The type word is 0x{container.TypeWord:X}; a conversation resource holds 0x{ConversationTypeWord:X}.");
            return null;
        }

        var layout = FamilyOf(container, out error);
        if (layout is null)
        {
            return null;
        }

        var walk = new Walk(container, layout);
        var resource = walk.Run();
        error = walk.Refusal;
        return resource;
    }

    /// <summary>The family whose type header length the pair at block offset 0 names, or null with the reason.</summary>
    private static OblivionPspConversationLayout? FamilyOf(OblivionPspBlockResource container, out string? error)
    {
        if (!container.TryGetFixup(0, out var first))
        {
            error = "The block has no fixup pair at block offset 0, where a conversation type header holds its first pointer.";
            return null;
        }

        if (first.TargetOffset is not int headerLength)
        {
            error = "The fixup pair at block offset 0 is null; a conversation type header's first pointer names the Conversation array.";
            return null;
        }

        var layout = OblivionPspConversationLayout.ForHeaderLength(headerLength);
        error = layout is null
            ? string.Create(CultureInfo.InvariantCulture,
                $"The first pointer names block offset 0x{headerLength:X}, which is no conversation type header length (0x28, 0x1C or 0x24).")
            : null;
        return layout;
    }

    /// <summary>The bytes of a fixed text buffer before its first 0x00 (all of them when there is none).</summary>
    private static ReadOnlySpan<byte> TextBytes(ReadOnlySpan<byte> buffer)
    {
        var end = buffer.IndexOf((byte)0);
        return end < 0 ? buffer : buffer[..end];
    }

    /// <summary>The two status bits of an element, or null where the family has none or the element is past the count.</summary>
    private static byte? StatusOf(ConversationContext context, byte? element)
    {
        if (context.Status is not ReadOnlyMemory<byte> bytes || element is not byte number
            || context.ElementCount is not byte count || number >= count)
        {
            return null;
        }

        return OblivionPspStatusBits.Get(bytes.Span, number);
    }

    /// <summary>What a walk keeps of the Conversation it is in.</summary>
    /// <param name="Index">The Conversation's index.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="ElementCount">Its element count (H1C, H24).</param>
    /// <param name="Status">Its status bytes (H1C, H24).</param>
    private readonly record struct ConversationContext(int Index, string Name, byte? ElementCount,
        ReadOnlyMemory<byte>? Status);

    /// <summary>One record array of the block: its place, its record length, and which records a run has named.</summary>
    private sealed class RecordArray
    {
        private readonly bool[] _owned;

        public RecordArray(string what, int start, int count, int length)
        {
            What = what;
            Start = start;
            Count = count;
            Length = length;
            _owned = new bool[count];
        }

        public string What { get; }

        public int Start { get; }

        public int Count { get; }

        public int Length { get; }

        public static RecordArray Empty(string what)
        {
            return new RecordArray(what, 0, 0, 1);
        }

        public int OffsetOf(int index)
        {
            return Start + (index * Length);
        }

        /// <summary>The index of the record that starts at a block offset, or -1.</summary>
        public int IndexOf(int target)
        {
            if (Count == 0 || target < Start)
            {
                return -1;
            }

            var delta = target - Start;
            if (delta % Length != 0)
            {
                return -1;
            }

            var index = delta / Length;
            return index < Count ? index : -1;
        }

        /// <summary>Marks a record as named by a run; false when a run named it before.</summary>
        public bool TryOwn(int index)
        {
            if (_owned[index])
            {
                return false;
            }

            _owned[index] = true;
            return true;
        }

        /// <summary>The first record no run named, or -1.</summary>
        public int FirstUnowned()
        {
            return Array.IndexOf(_owned, false);
        }
    }

    /// <summary>One read of one resource: the arrays, the claims, the findings and the refusal.</summary>
    private sealed class Walk
    {
        private readonly OblivionPspBlockResource _container;
        private readonly OblivionPspConversationLayout _layout;
        private readonly ReadOnlyMemory<byte> _block;
        private readonly OblivionPspBlockClaims _claims;
        private readonly List<OblivionPspFinding> _findings = [];
        private RecordArray _conversations = RecordArray.Empty("Conversation array");
        private RecordArray _states = RecordArray.Empty("State array");
        private RecordArray _blocks = RecordArray.Empty("Block array");
        private RecordArray _lines = RecordArray.Empty("Line array");
        private RecordArray _groups = RecordArray.Empty("Choice group array");
        private RecordArray _choices = RecordArray.Empty("Choice array");
        private RecordArray _actions = RecordArray.Empty("Action array");

        public Walk(OblivionPspBlockResource container, OblivionPspConversationLayout layout)
        {
            _container = container;
            _layout = layout;
            _block = container.Block;
            _claims = new OblivionPspBlockClaims(container);
        }

        /// <summary>Why the resource was refused, or null.</summary>
        public string? Refusal { get; private set; }

        public OblivionPspConversationResource? Run()
        {
            if (!ReadHeader())
            {
                return null;
            }

            var conversations = new List<OblivionPspConversation>(_conversations.Count);
            for (var index = 0; index < _conversations.Count; index++)
            {
                var conversation = ReadConversation(index);
                if (conversation is null)
                {
                    return null;
                }

                conversations.Add(conversation);
            }

            if (!CheckPartition(_states) || !CheckPartition(_blocks) || !CheckPartition(_lines)
                || !CheckPartition(_groups) || !CheckPartition(_choices) || !CheckPartition(_actions))
            {
                return null;
            }

            if (!_claims.TryClose(out var closeError))
            {
                Refusal = closeError;
                return null;
            }

            return new OblivionPspConversationResource(_layout.Family, _container, conversations.AsReadOnly(),
                _findings.AsReadOnly());
        }

        private bool Refuse(string? text)
        {
            Refusal = text;
            return false;
        }

        private void ValueFinding(string check, string text, int blockOffset)
        {
            _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ValueFinding, check, text, blockOffset));
        }

        private void ContentNote(string check, string text, int blockOffset)
        {
            _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ContentNote, check, text, blockOffset));
        }

        private uint U32(int blockOffset)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(_block.Span[blockOffset..]);
        }

        private bool ReadHeader()
        {
            var layout = _layout;
            var pointerBytes = layout.HeaderPointerCount * sizeof(uint);
            if (!_claims.TryClaim(0, layout.HeaderLength, "type header", out var headerError))
            {
                return Refuse(headerError);
            }

            for (var field = 0; field < pointerBytes; field += sizeof(uint))
            {
                _claims.DeclarePointerField(field);
                if (!_container.TryGetFixup(field, out _))
                {
                    return Refuse(string.Create(CultureInfo.InvariantCulture,
                        $"The type header's pointer at block offset 0x{field:X} has no fixup pair."));
                }
            }

            foreach (var fixup in _container.Fixups)
            {
                if (fixup.FieldOffset >= pointerBytes && fixup.FieldOffset < layout.HeaderLength)
                {
                    return Refuse(string.Create(CultureInfo.InvariantCulture,
                        $"The fixup pair at field 0x{fixup.FieldOffset:X} lies among the type header's counts, 0x{pointerBytes:X} to 0x{layout.HeaderLength - 1:X}."));
                }
            }

            CheckFill("type header", 0, layout.HeaderFill);

            var conversationCount = HeaderCount(layout.ConversationCount);
            var stateCount = HeaderCount(layout.StateCount);
            var blockCount = HeaderCount(layout.BlockCount);
            var lineCount = HeaderCount(layout.LineCount);
            var groupCount = HeaderCount(layout.GroupCount);
            var choiceCount = HeaderCount(layout.ChoiceCount);
            if (!FitsTheBlock("Conversation array", conversationCount, layout.ConversationLength)
                || !FitsTheBlock("State array", stateCount, layout.StateLength)
                || !FitsTheBlock("Block array", blockCount, layout.BlockLength)
                || !FitsTheBlock("Line array", lineCount, layout.LineLength)
                || !FitsTheBlock("Choice group array", groupCount, layout.GroupLength)
                || !FitsTheBlock("Choice array", choiceCount, layout.ChoiceLength))
            {
                return false;
            }

            var records = conversationCount + stateCount + blockCount + lineCount + groupCount + choiceCount;
            if (records > MaximumRecords)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The type header counts {records} records; a conversation resource holds at most {MaximumRecords}."));
            }

            if (!TryPlace("Conversation array", layout.ConversationPointer, conversationCount, layout.ConversationLength,
                    out _conversations)
                || !TryPlace("State array", layout.StatePointer, stateCount, layout.StateLength, out _states)
                || !TryPlace("Block array", layout.BlockPointer, blockCount, layout.BlockLength, out _blocks)
                || !TryPlace("Line array", layout.LinePointer, lineCount, layout.LineLength, out _lines)
                || !TryPlace("Choice group array", layout.GroupPointer, groupCount, layout.GroupLength, out _groups)
                || !TryPlace("Choice array", layout.ChoicePointer, choiceCount, layout.ChoiceLength, out _choices))
            {
                return false;
            }

            if (layout.ActionPointer == None)
            {
                return true;
            }

            // H24: the Action array has no header count; its count is the sum of every Line's and Choice's.
            var span = _block.Span;
            long actionCount = 0;
            for (var index = 0; index < _lines.Count; index++)
            {
                actionCount += span[_lines.OffsetOf(index) + layout.LineActionCount];
            }

            for (var index = 0; index < _choices.Count; index++)
            {
                actionCount += span[_choices.OffsetOf(index) + layout.ChoiceActionCount];
            }

            if (!FitsTheBlock("Action array", actionCount, layout.ActionLength))
            {
                return false;
            }

            if (records + actionCount > MaximumRecords)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The resource holds {records + actionCount} records with its Actions; a conversation resource holds at most {MaximumRecords}."));
            }

            return TryPlace("Action array", layout.ActionPointer, actionCount, layout.ActionLength, out _actions);
        }

        private long HeaderCount(int field)
        {
            if (field == None)
            {
                return 0;
            }

            return _layout.CountWidth == sizeof(uint) ? U32(field) : _block.Span[field];
        }

        private bool FitsTheBlock(string what, long count, int length)
        {
            if (count * length <= _container.BlockLength)
            {
                return true;
            }

            return Refuse(string.Create(CultureInfo.InvariantCulture,
                $"The {what} would hold {count} records of {length} bytes, more than the {_container.BlockLength}-byte block."));
        }

        private bool TryPlace(string what, int pointerField, long count, int length, out RecordArray array)
        {
            array = RecordArray.Empty(what);
            if (pointerField == None)
            {
                return true;
            }

            if (!_container.TryGetFixup(pointerField, out var fixup))
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The {what}'s header pointer at block offset 0x{pointerField:X} has no fixup pair."));
            }

            if (fixup.TargetOffset is not int start)
            {
                if (count == 0)
                {
                    return true;
                }

                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The {what}'s header pointer at block offset 0x{pointerField:X} is null and its count is {count}."));
            }

            if (count == 0)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"The {what}'s header pointer names block offset 0x{start:X} and its count is 0; the array is read as empty."),
                    pointerField);
                return true;
            }

            var bytes = (int)(count * length);
            if (!_claims.TryClaim(start, bytes, what, out var claimError))
            {
                return Refuse(claimError);
            }

            array = new RecordArray(what, start, (int)count, length);
            return true;
        }

        private OblivionPspConversation? ReadConversation(int index)
        {
            var layout = _layout;
            var offset = _conversations.OffsetOf(index);
            var span = _block.Span;
            var hash = U32(offset + ConversationHash);
            var nameBuffer = span.Slice(offset + ConversationName, TextLength);
            var name = OblivionPspFixedText.Read(nameBuffer, out var terminated);
            var start = span[offset + ConversationStart];
            var stateCount = span[offset + ConversationStateCount];
            if (!terminated)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The name of conversation {index} at block 0x{offset + ConversationName:X} has no 0x00 in its 32 bytes."),
                    offset + ConversationName);
            }

            var folded = OblivionPspKeyHash.AddFold31(TextBytes(nameBuffer));
            if (folded != hash)
            {
                ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                    $"The hash of conversation {index} ({name}) at block 0x{offset + ConversationHash:X} is 0x{hash:X8}; the fold of its name is 0x{folded:X8}."),
                    offset + ConversationHash);
            }

            CheckFill("Conversation", offset, layout.ConversationFill);
            byte? elementCount = null;
            ReadOnlyMemory<byte>? status = null;
            if (layout.ConversationStatusPointer != None)
            {
                var count = span[offset + layout.ConversationElementCount];
                if (!TryReadStatus(index, offset + layout.ConversationStatusPointer, count, out var bytes))
                {
                    return null;
                }

                elementCount = count;
                status = bytes;
            }

            var context = new ConversationContext(index, name, elementCount, status);
            var counter = 1;
            if (!TryRun(_states, offset + ConversationStatesPointer, stateCount,
                    string.Create(CultureInfo.InvariantCulture, $"the States of conversation {index}"), out var firstState))
            {
                return null;
            }

            var states = new List<OblivionPspConversationState>(stateCount);
            for (var stateIndex = 0; stateIndex < stateCount; stateIndex++)
            {
                var state = ReadState(firstState + stateIndex, stateIndex, context, ref counter);
                if (state is null)
                {
                    return null;
                }

                states.Add(state);
            }

            if (elementCount is byte stored && stored != counter)
            {
                ValueFinding("C10", string.Create(CultureInfo.InvariantCulture,
                    $"The element count of conversation {index} ({name}) is {stored}; the walk numbers {counter} elements."),
                    offset + layout.ConversationElementCount);
            }

            var conversation = new OblivionPspConversation(index, offset, name, terminated, hash, start, stateCount,
                elementCount, status, states.AsReadOnly());
            CheckNumbers(conversation);
            CheckStatuses(conversation);
            return conversation;
        }

        private bool TryReadStatus(int index, int field, byte elementCount, out ReadOnlyMemory<byte> status)
        {
            _claims.DeclarePointerField(field);
            status = ReadOnlyMemory<byte>.Empty;
            if (!_container.TryGetFixup(field, out var fixup))
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The status pointer of conversation {index} at block offset 0x{field:X} has no fixup pair."));
            }

            var length = (elementCount + 3) / 4;
            if (fixup.TargetOffset is not int target)
            {
                if (length == 0)
                {
                    return true;
                }

                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The status pointer of conversation {index} at block offset 0x{field:X} is null and its element count is {elementCount}."));
            }

            if (length == 0)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"The status pointer of conversation {index} names block offset 0x{target:X} and its element count is 0; no status byte is read."),
                    field);
                return true;
            }

            var what = string.Create(CultureInfo.InvariantCulture, $"status bytes of conversation {index}");
            if (!_claims.TryClaim(target, length, what, out var claimError))
            {
                return Refuse(claimError);
            }

            status = _block.Slice(target, length);
            return true;
        }

        private OblivionPspConversationState? ReadState(int arrayIndex, int index, ConversationContext context,
            ref int counter)
        {
            var layout = _layout;
            var offset = _states.OffsetOf(arrayIndex);
            var span = _block.Span;
            var number = span[offset + layout.StateNumber];
            var next = span[offset + layout.StateNext];
            var word = U32(offset + layout.StateWord);
            byte? element = null;
            if (layout.StateElement != None)
            {
                element = span[offset + layout.StateElement];
                CheckElement("State", offset, element.Value, ref counter);
            }

            byte? byteAt0A = null;
            if (layout.StateByteAt0A != None)
            {
                byteAt0A = span[offset + layout.StateByteAt0A];
                if (byteAt0A != 0xFF)
                {
                    ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                        $"The byte at State +0x0A (block 0x{offset + layout.StateByteAt0A:X}) is {byteAt0A}; every measured one is 255."),
                        offset + layout.StateByteAt0A);
                }
            }

            var unknown = new List<OblivionPspRawField>(layout.StateZeroBytes.Count);
            foreach (var field in layout.StateZeroBytes)
            {
                unknown.Add(new OblivionPspRawField("State", field, _block.Slice(offset + field, 1)));
                if (span[offset + field] != 0)
                {
                    ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                        $"The byte at State +0x{field:X} (block 0x{offset + field:X}) is {span[offset + field]}; every measured one is 0."),
                        offset + field);
                }
            }

            if (word > 1)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The word of State {index} of conversation {context.Index} (block 0x{offset + layout.StateWord:X}) is {word}; every measured one is 0 or 1."),
                    offset + layout.StateWord);
            }

            CheckFill("State", offset, layout.StateFill);
            var what = string.Create(CultureInfo.InvariantCulture, $"State {index} of conversation {context.Index}");
            var blocks = new List<OblivionPspConversationBlock>();
            var lines = new List<OblivionPspConversationLine>();
            if (layout.StateBlockPointer != None)
            {
                var blockCount = span[offset + layout.StateBlockCount];
                if (blockCount > 1)
                {
                    ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                        $"{what} holds {blockCount} Blocks; every measured State holds 0 or 1, and they are read one after the other."),
                        offset);
                }

                if (!TryRun(_blocks, offset + layout.StateBlockPointer, blockCount, "the Blocks of " + what,
                        out var firstBlock))
                {
                    return null;
                }

                for (var blockIndex = 0; blockIndex < blockCount; blockIndex++)
                {
                    var block = ReadBlock(firstBlock + blockIndex, what, lines, context, ref counter);
                    if (block is null)
                    {
                        return null;
                    }

                    blocks.Add(block);
                }
            }
            else if (!TryReadLines(offset + layout.StateLinePointer, span[offset + layout.StateLineCount],
                         "the Lines of " + what, lines, context, ref counter))
            {
                return null;
            }

            var groupCount = span[offset + layout.StateGroupCount];
            if (groupCount > 1)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"{what} holds {groupCount} Choice groups; every measured State holds 0 or 1, and they are read one after the other."),
                    offset);
            }

            if (!TryRun(_groups, offset + layout.StateGroupPointer, groupCount, "the Choice groups of " + what,
                    out var firstGroup))
            {
                return null;
            }

            var groups = new List<OblivionPspConversationChoiceGroup>(groupCount);
            for (var groupIndex = 0; groupIndex < groupCount; groupIndex++)
            {
                var group = ReadGroup(firstGroup + groupIndex, what, context, ref counter);
                if (group is null)
                {
                    return null;
                }

                groups.Add(group);
            }

            return new OblivionPspConversationState(index, offset, number, next, word, element,
                StatusOf(context, element), byteAt0A, blocks.AsReadOnly(), lines.AsReadOnly(), groups.AsReadOnly(),
                unknown.AsReadOnly());
        }

        private OblivionPspConversationBlock? ReadBlock(int arrayIndex, string stateWhat,
            List<OblivionPspConversationLine> lines, ConversationContext context, ref int counter)
        {
            var offset = _blocks.OffsetOf(arrayIndex);
            var span = _block.Span;
            var element = span[offset + BlockElement];
            CheckElement("Block", offset, element, ref counter);
            var byteAt04 = span[offset + BlockByteAt04];
            if (byteAt04 != 0)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The byte at Block +0x04 (block 0x{offset + BlockByteAt04:X}) is {byteAt04}; every measured one is 0."),
                    offset + BlockByteAt04);
            }

            var lineCount = span[offset + BlockLineCount];
            CheckFill("Block", offset, BlockFill);
            var firstLine = lines.Count;
            if (!TryReadLines(offset + BlockLinesPointer, lineCount, "the Lines of a Block of " + stateWhat, lines,
                    context, ref counter))
            {
                return null;
            }

            return new OblivionPspConversationBlock(offset, element, StatusOf(context, element), byteAt04, firstLine,
                lineCount);
        }

        private bool TryReadLines(int pointerField, int count, string what, List<OblivionPspConversationLine> lines,
            ConversationContext context, ref int counter)
        {
            if (!TryRun(_lines, pointerField, count, what, out var first))
            {
                return false;
            }

            for (var lineIndex = 0; lineIndex < count; lineIndex++)
            {
                var line = ReadLine(first + lineIndex, lines.Count, context, ref counter);
                if (line is null)
                {
                    return false;
                }

                lines.Add(line);
            }

            return true;
        }

        private OblivionPspConversationLine? ReadLine(int arrayIndex, int indexInState, ConversationContext context,
            ref int counter)
        {
            var layout = _layout;
            var offset = _lines.OffsetOf(arrayIndex);
            var span = _block.Span;
            var key = U32(offset + LineKey);
            var idName = ReadText("Line", offset, LineIdName);
            CheckKey("Line", offset, key, span.Slice(offset + LineIdName, TextLength));
            byte? element = null;
            if (layout.LineElement != None)
            {
                element = span[offset + layout.LineElement];
                CheckElement("Line", offset, element.Value, ref counter);
            }

            byte? target = layout.LineTarget != None ? span[offset + layout.LineTarget] : null;
            var unknown = new List<OblivionPspRawField>();
            if (layout.LineZeroRun != None)
            {
                AddZeroRun("Line", offset, layout.LineZeroRun, unknown);
            }

            if (layout.LineWordAt88 != None)
            {
                AddWord("Line", offset, layout.LineWordAt88, 0, unknown);
            }

            var actions = new List<OblivionPspConversationAction>();
            string? inlineText = null;
            string? inlineSecondText = null;
            if (layout.LineInlineText != None)
            {
                inlineText = ReadText("Line", offset, layout.LineInlineText);
                inlineSecondText = ReadText("Line", offset, layout.LineInlineSecondText);
                if (inlineText.Length > 0)
                {
                    actions.Add(new OblivionPspConversationAction(offset + layout.LineInlineText, inlineText,
                        inlineSecondText, true));
                }
            }

            if (layout.LineActionPointer != None)
            {
                var actionCount = span[offset + layout.LineActionCount];
                var what = string.Create(CultureInfo.InvariantCulture, $"the Actions of the Line at block 0x{offset:X}");
                if (!TryReadActions(offset + layout.LineActionPointer, actionCount, what, actions))
                {
                    return null;
                }
            }

            CheckFill("Line", offset, layout.LineFill);
            return new OblivionPspConversationLine(indexInState, offset, key, idName, target, element,
                StatusOf(context, element), inlineText, inlineSecondText, actions.AsReadOnly(), unknown.AsReadOnly());
        }

        private bool TryReadActions(int pointerField, int count, string what,
            List<OblivionPspConversationAction> actions)
        {
            if (!TryRun(_actions, pointerField, count, what, out var first))
            {
                return false;
            }

            for (var actionIndex = 0; actionIndex < count; actionIndex++)
            {
                var offset = _actions.OffsetOf(first + actionIndex);
                var text = ReadText("Action", offset, ActionText);
                var secondText = ReadText("Action", offset, ActionSecondText);
                actions.Add(new OblivionPspConversationAction(offset, text, secondText, false));
            }

            return true;
        }

        private OblivionPspConversationChoiceGroup? ReadGroup(int arrayIndex, string stateWhat,
            ConversationContext context, ref int counter)
        {
            var layout = _layout;
            var offset = _groups.OffsetOf(arrayIndex);
            var span = _block.Span;
            byte? element = null;
            if (layout.GroupElement != None)
            {
                element = span[offset + layout.GroupElement];
                CheckElement("Choice group", offset, element.Value, ref counter);
            }

            var byteAt04 = span[offset + GroupByteAt04];
            if (byteAt04 != 0)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The byte at Choice group +0x04 (block 0x{offset + GroupByteAt04:X}) is {byteAt04}; every measured one is 0."),
                    offset + GroupByteAt04);
            }

            var choiceCount = span[offset + GroupChoiceCount];
            CheckFill("Choice group", offset, layout.GroupFill);
            if (!TryRun(_choices, offset + GroupChoicesPointer, choiceCount, "the Choices of a group of " + stateWhat,
                    out var first))
            {
                return null;
            }

            var choices = new List<OblivionPspConversationChoice>(choiceCount);
            for (var choiceIndex = 0; choiceIndex < choiceCount; choiceIndex++)
            {
                var choice = ReadChoice(first + choiceIndex, choiceIndex, context, ref counter);
                if (choice is null)
                {
                    return null;
                }

                choices.Add(choice);
            }

            return new OblivionPspConversationChoiceGroup(offset, byteAt04, element, StatusOf(context, element),
                choices.AsReadOnly());
        }

        private OblivionPspConversationChoice? ReadChoice(int arrayIndex, int indexInGroup,
            ConversationContext context, ref int counter)
        {
            var layout = _layout;
            var offset = _choices.OffsetOf(arrayIndex);
            var span = _block.Span;
            int? owner = null;
            if (layout.ChoiceOwnerPointer != None && !TryOwner(offset + layout.ChoiceOwnerPointer, context, out owner))
            {
                return null;
            }

            var key = U32(offset + layout.ChoiceKey);
            var idName = ReadText("Choice", offset, layout.ChoiceIdName);
            CheckKey("Choice", offset, key, span.Slice(offset + layout.ChoiceIdName, TextLength));
            byte? element = null;
            if (layout.ChoiceElement != None)
            {
                element = span[offset + layout.ChoiceElement];
                CheckElement("Choice", offset, element.Value, ref counter);
            }

            var target = span[offset + layout.ChoiceTarget];
            var tag = layout.ChoiceTag != None ? ReadText("Choice", offset, layout.ChoiceTag) : null;
            var unknown = new List<OblivionPspRawField>();
            if (layout.ChoiceZeroRun != None)
            {
                AddZeroRun("Choice", offset, layout.ChoiceZeroRun, unknown);
            }

            if (layout.ChoiceWordAt88 != None)
            {
                AddWord("Choice", offset, layout.ChoiceWordAt88, 0, unknown);
            }

            uint? wordAt90 = null;
            if (layout.ChoiceWordAt90 != None)
            {
                wordAt90 = U32(offset + layout.ChoiceWordAt90);
                if (wordAt90 != 1)
                {
                    ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                        $"The word at Choice +0x90 (block 0x{offset + layout.ChoiceWordAt90:X}) is {wordAt90}; every measured one is 1."),
                        offset + layout.ChoiceWordAt90);
                }
            }

            var actions = new List<OblivionPspConversationAction>();
            string? inlineText = null;
            string? inlineSecondText = null;
            if (layout.ChoiceInlineText != None)
            {
                inlineText = ReadText("Choice", offset, layout.ChoiceInlineText);
                inlineSecondText = ReadText("Choice", offset, layout.ChoiceInlineSecondText);
                if (inlineText.Length > 0)
                {
                    actions.Add(new OblivionPspConversationAction(offset + layout.ChoiceInlineText, inlineText,
                        inlineSecondText, true));
                }
            }

            if (layout.ChoiceActionPointer != None)
            {
                var actionCount = span[offset + layout.ChoiceActionCount];
                var what = string.Create(CultureInfo.InvariantCulture, $"the Actions of the Choice at block 0x{offset:X}");
                if (!TryReadActions(offset + layout.ChoiceActionPointer, actionCount, what, actions))
                {
                    return null;
                }
            }

            CheckFill("Choice", offset, layout.ChoiceFill);
            return new OblivionPspConversationChoice(indexInGroup, offset, key, idName, target, tag, owner, element,
                StatusOf(context, element), inlineText, inlineSecondText, wordAt90, actions.AsReadOnly(),
                unknown.AsReadOnly());
        }

        /// <summary>The Conversation an H24 Choice's pointer names (C7 refuses a target that is no record start; C15 notes another).</summary>
        private bool TryOwner(int field, ConversationContext context, out int? owner)
        {
            _claims.DeclarePointerField(field);
            owner = null;
            if (!_container.TryGetFixup(field, out var fixup))
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The Choice's conversation pointer at block offset 0x{field:X} has no fixup pair."));
            }

            if (fixup.TargetOffset is not int target)
            {
                ValueFinding("C15", string.Create(CultureInfo.InvariantCulture,
                    $"The Choice's conversation pointer at block offset 0x{field:X} is null; every measured Choice names its own conversation."),
                    field);
                return true;
            }

            var index = _conversations.IndexOf(target);
            if (index < 0)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The Choice's conversation pointer at block offset 0x{field:X} names block offset 0x{target:X}, which is no record start of the Conversation array."));
            }

            owner = index;
            if (index != context.Index)
            {
                ValueFinding("C15", string.Create(CultureInfo.InvariantCulture,
                    $"The Choice's conversation pointer at block offset 0x{field:X} names conversation {index}, not its own conversation {context.Index}."),
                    field);
            }

            return true;
        }

        /// <summary>
        ///     A child run: the pointer's pair, a record start of the array (C7), the run inside the array, no record named
        ///     twice; a null pointer with a count is refused, a set pointer with a count of 0 noted (C8).
        /// </summary>
        private bool TryRun(RecordArray array, int pointerField, int count, string what, out int first)
        {
            _claims.DeclarePointerField(pointerField);
            first = 0;
            if (!_container.TryGetFixup(pointerField, out var fixup))
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The pointer at block offset 0x{pointerField:X} ({what}) has no fixup pair."));
            }

            if (count == 0)
            {
                if (fixup.TargetOffset is int unused)
                {
                    ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                        $"The pointer at block offset 0x{pointerField:X} ({what}) names block offset 0x{unused:X} and its count is 0."),
                        pointerField);
                }

                return true;
            }

            if (fixup.TargetOffset is not int target)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The pointer at block offset 0x{pointerField:X} ({what}) is null and its count is {count}."));
            }

            var index = array.IndexOf(target);
            if (index < 0)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The pointer at block offset 0x{pointerField:X} ({what}) names block offset 0x{target:X}, which is no record start of the {array.What}."));
            }

            if ((long)index + count > array.Count)
            {
                return Refuse(string.Create(CultureInfo.InvariantCulture,
                    $"The run of {count} records for {what} from record {index} passes the {array.Count} records of the {array.What}."));
            }

            for (var record = index; record < index + count; record++)
            {
                if (!array.TryOwn(record))
                {
                    return Refuse(string.Create(CultureInfo.InvariantCulture,
                        $"Record {record} of the {array.What} is named by two runs; the second is {what}."));
                }
            }

            first = index;
            return true;
        }

        private bool CheckPartition(RecordArray array)
        {
            var unnamed = array.FirstUnowned();
            if (unnamed < 0)
            {
                return true;
            }

            return Refuse(string.Create(CultureInfo.InvariantCulture,
                $"Record {unnamed} of the {array.What} (block offset 0x{array.OffsetOf(unnamed):X}) is in no run of its parents."));
        }

        private void CheckElement(string record, int offset, byte stored, ref int counter)
        {
            if (stored != counter)
            {
                ValueFinding("C10", string.Create(CultureInfo.InvariantCulture,
                    $"The {record} at block 0x{offset:X} holds the element number {stored}; the walking order gives {counter}."),
                    offset);
            }

            counter++;
        }

        private void CheckFill(string record, int offset, IReadOnlyList<(int Offset, int Length)> fills)
        {
            var span = _block.Span;
            foreach (var (field, length) in fills)
            {
                var bytes = span.Slice(offset + field, length);
                if (bytes.IndexOfAnyExcept(FillByte) >= 0)
                {
                    ValueFinding("C9", string.Create(CultureInfo.InvariantCulture,
                        $"The fill at {record} +0x{field:X} (block 0x{offset + field:X}) is {OblivionPspBlockResource.HexBytes(bytes)}; every measured fill byte is 0xCD."),
                        offset + field);
                }
            }
        }

        private void CheckKey(string record, int offset, uint key, ReadOnlySpan<byte> idName)
        {
            var folded = OblivionPspKeyHash.AddFold31(TextBytes(idName));
            if (folded != key)
            {
                ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                    $"The key of the {record} at block 0x{offset:X} is 0x{key:X8}; the fold of its id name is 0x{folded:X8}."),
                    offset);
            }
        }

        private string ReadText(string record, int offset, int field)
        {
            var text = OblivionPspFixedText.Read(_block.Span.Slice(offset + field, TextLength), out var terminated);
            if (!terminated)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The text at {record} +0x{field:X} (block 0x{offset + field:X}) has no 0x00 in its 32 bytes."),
                    offset + field);
            }

            return text;
        }

        private void AddZeroRun(string record, int offset, int field, List<OblivionPspRawField> unknown)
        {
            var bytes = _block.Slice(offset + field, OblivionPspConversationLayout.ZeroRunLength);
            unknown.Add(new OblivionPspRawField(record, field, bytes));
            if (bytes.Span.IndexOfAnyExcept((byte)0) >= 0)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The {OblivionPspConversationLayout.ZeroRunLength} bytes at {record} +0x{field:X} (block 0x{offset + field:X}) are not all 0; every measured run is."),
                    offset + field);
            }
        }

        private void AddWord(string record, int offset, int field, uint measured, List<OblivionPspRawField> unknown)
        {
            unknown.Add(new OblivionPspRawField(record, field, _block.Slice(offset + field, sizeof(uint))));
            var value = U32(offset + field);
            if (value != measured)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The word at {record} +0x{field:X} (block 0x{offset + field:X}) is {value}; every measured one is {measured}."),
                    offset + field);
            }
        }

        /// <summary>
        ///     C14: the stored start, every next and every target against the conversation's State numbers (an H28 Choice
        ///     target against the State count, rule 5); the authored cases as content notes.
        /// </summary>
        private void CheckNumbers(OblivionPspConversation conversation)
        {
            var name = conversation.Name;
            var start = conversation.StoredStart;
            if (start == OblivionPspConversation.NoState)
            {
                ContentNote("C14", "A stored start of 255: conversation " + name + " holds 255 at +0x28.",
                    conversation.BlockOffset);
            }
            else if (conversation.FirstStateIndexWithNumber(start) < 0)
            {
                ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                    $"The stored start of conversation {name} at +0x28 is {start}, neither 255 nor the number of one of its States."),
                    conversation.BlockOffset);
            }

            var byNumber = new SortedDictionary<byte, List<int>>();
            foreach (var state in conversation.States)
            {
                if (!byNumber.TryGetValue(state.Number, out var indexes))
                {
                    indexes = [];
                    byNumber.Add(state.Number, indexes);
                }

                indexes.Add(state.Index);
            }

            foreach (var (number, indexes) in byNumber)
            {
                if (indexes.Count > 1)
                {
                    ContentNote("C14", string.Create(CultureInfo.InvariantCulture,
                        $"A State number stored more than once: {indexes.Count} States of conversation {name} are numbered {number} (stored indexes {string.Join(", ", indexes)})."),
                        conversation.BlockOffset);
                }
            }

            foreach (var state in conversation.States)
            {
                if (state.Next != OblivionPspConversation.NoState && conversation.FirstStateIndexWithNumber(state.Next) < 0)
                {
                    ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                        $"The next of State {state.Index} of conversation {name} is {state.Next}, neither 255 nor the number of one of its States."),
                        state.BlockOffset);
                }

                foreach (var line in state.Lines)
                {
                    if (line.Target is byte target && target != OblivionPspConversation.NoState
                        && conversation.FirstStateIndexWithNumber(target) < 0)
                    {
                        ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                            $"The target of Line {line.IndexInState} of State {state.Index} of conversation {name} is {target}, neither 255 nor the number of one of its States."),
                            line.BlockOffset);
                    }
                }

                foreach (var group in state.Groups)
                {
                    foreach (var choice in group.Choices)
                    {
                        CheckChoiceTarget(conversation, choice);
                    }
                }
            }
        }

        private void CheckChoiceTarget(OblivionPspConversation conversation, OblivionPspConversationChoice choice)
        {
            var name = conversation.Name;
            var target = choice.Target;
            if (target == OblivionPspConversation.NoState)
            {
                ContentNote("C14", "A choice target of 255: choice " + choice.IdName + " of conversation " + name + ".",
                    choice.BlockOffset);
                return;
            }

            if (_layout.Family != OblivionPspConversationFamily.H28)
            {
                if (conversation.FirstStateIndexWithNumber(target) < 0)
                {
                    ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                        $"The target of choice {choice.IdName} of conversation {name} is {target}, neither 255 nor the number of one of its States."),
                        choice.BlockOffset);
                }

                return;
            }

            if (target >= conversation.States.Count)
            {
                ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                    $"The target of choice {choice.IdName} of conversation {name} is {target}, neither 255 nor below its {conversation.States.Count} States."),
                    choice.BlockOffset);
            }
            else if (conversation.States[target].Number != target)
            {
                ContentNote("C14", string.Create(CultureInfo.InvariantCulture,
                    $"A choice target whose State holds another number: choice {choice.IdName} of conversation {name} has the target {target}; the State at index {target} is numbered {conversation.States[target].Number}."),
                    choice.BlockOffset);
            }
        }

        /// <summary>C11, C11a, C11b: the status bits against the values measured on every retail conversation.</summary>
        private void CheckStatuses(OblivionPspConversation conversation)
        {
            if (conversation.StatusBytes is null)
            {
                return;
            }

            var name = conversation.Name;
            var start = conversation.StoredStart;
            foreach (var state in conversation.States)
            {
                if (state.Status is byte status)
                {
                    var initial = start != OblivionPspConversation.NoState && state.Number == start;
                    if (status > 1)
                    {
                        ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                            $"The status of State {state.Index} of conversation {name} is {status}; every measured status is 0 or 1."),
                            state.BlockOffset);
                    }
                    else if (initial && status != 1)
                    {
                        ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                            $"State {state.Index} of conversation {name} is numbered as the stored start {start} and its status is 0; every measured such State holds 1."),
                            state.BlockOffset);
                    }
                    else if (!initial && status == 1)
                    {
                        ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                            $"State {state.Index} of conversation {name} is not numbered as the stored start and its status is 1; every measured such State holds 0."),
                            state.BlockOffset);
                    }
                }

                foreach (var block in state.Blocks)
                {
                    CheckZeroStatus("Block", block.Status, block.BlockOffset);
                }

                foreach (var line in state.Lines)
                {
                    CheckZeroStatus("Line", line.Status, line.BlockOffset);
                }

                foreach (var group in state.Groups)
                {
                    CheckZeroStatus("Choice group", group.Status, group.BlockOffset);
                    foreach (var choice in group.Choices)
                    {
                        CheckChoiceStatus(choice);
                    }
                }
            }
        }

        private void CheckZeroStatus(string record, byte? status, int offset)
        {
            if (status is byte value && value != 0)
            {
                ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                    $"The status of the {record} at block 0x{offset:X} is {value}; every measured {record} holds 0."),
                    offset);
            }
        }

        private void CheckChoiceStatus(OblivionPspConversationChoice choice)
        {
            if (choice.Status is not byte status)
            {
                return;
            }

            if (status > 1)
            {
                ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                    $"The status of choice {choice.IdName} at block 0x{choice.BlockOffset:X} is {status}; every measured status is 0 or 1."),
                    choice.BlockOffset);
            }
            else if (_layout.Family == OblivionPspConversationFamily.H24 && string.IsNullOrEmpty(choice.Tag) && status != 1)
            {
                ValueFinding("C11a", string.Create(CultureInfo.InvariantCulture,
                    $"The untagged choice {choice.IdName} at block 0x{choice.BlockOffset:X} has the status 0; every measured untagged choice holds 1."),
                    choice.BlockOffset);
            }
            else if (_layout.Family == OblivionPspConversationFamily.H1C && status != 0)
            {
                ValueFinding("C11b", string.Create(CultureInfo.InvariantCulture,
                    $"The choice {choice.IdName} at block 0x{choice.BlockOffset:X} has the status 1; every measured choice of this family holds 0."),
                    choice.BlockOffset);
            }
        }
    }
}
