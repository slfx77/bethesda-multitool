using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the payload of an Oblivion PSP <c>rwID_QUESTS</c> resource (type word 0x1108; every word LITTLE-endian, as on
///     the PSP, unlike the big-endian J2ME titles of the same family) into its Quests, Stage lists, Stages and Objectives,
///     strictly: a resource is read whole or refused with its reason, never in part.
/// </summary>
/// <remarks>
///     <para>
///         The family is chosen from the stored pairs alone, never by a build or a date (Measured by the layout study of
///         2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"): the pair
///         at block offset 0 names the type header's end, 0x14 for <see cref="OblivionPspQuestFamily.H14" /> and 0x10 for
///         both H10 families; under 0x10 a pair at block offset 0xF4 (the 236-byte Quest's status pointer, inside the zero
///         run of a 248-byte Quest) names <see cref="OblivionPspQuestFamily.H10Quest236" /> and is tested FIRST, because a
///         pair at 0x100 (the 248-byte Quest's status pointer) also exists in the 236 family when its Stages follow the
///         Quest at once; else a pair at 0x100 names <see cref="OblivionPspQuestFamily.H10Quest248" />; else the resource is
///         refused.
///     </para>
///     <para>
///         The walk: the type header (its pointers must have pairs, its counts none); each array by its header pointer and
///         count byte; each Quest, then (H14) its Stage lists, each Stage, its Objectives. A child pointer must name a
///         record start of the child array, and the child runs must cover each child array exactly once; a parent pointer
///         must name a record start of the parent array. The pool strings are claimed through
///         <see cref="OblivionPspBlockClaims.TryClaimString" /> (one string may be named by several pointers), the status
///         bytes as ceil(n / 4) bytes for n elements, and the claims must tile the block exactly with the layout's
///         pointer fields equal to the pairs' fields. Bounds: every count is a byte, so a resource holds at most 1,020
///         records (fewer than the 100,000 of the layout study's bound); every loop runs over those counts.
///     </para>
///     <para>
///         Refused (the resource is not read): another type word; no family; a header pointer without a pair or a pair
///         among the header's counts; a null pointer with a count above 0; a pointer that names no record start of its
///         array; a child run past its array, a record named by two parents or by none; a string without a 0x00; a claim
///         outside the block, an overlap, an unclaimed byte, a pointer field without a pair or a pair without a pointer
///         field; and every refusal of <see cref="OblivionPspBlockResource" />. Read with a value finding (check ids of the
///         layout study): a set pointer with a count of 0 (C8); a byte other than 0xCD where every record leaves one
///         unwritten (C9); an element number off the walking order, or an element count other than the walk's (C10); a
///         status value other than 0 (C11c); a stored hash or key that is not the fold of its name, or a name buffer
///         without a 0x00 (C12); a second-name hash other than 0, a Quest or Objective zero run that is not all zero, Stage
///         list bytes other than <c>FF 00 00 00 00</c> (C16); a parent pointer that names another record than the walking
///         parent (C22); an Objective type other than 0, 4 or 5, a type 0 with a string at +0x04 or without one at +0x08,
///         a type 4 whose string at +0x04 is not <c>NAME, n</c> (C23). Read with a content note: a type 5 Objective that
///         holds a string (C23; Measured: one in each of the four later builds). These counts are the reader's own, not the
///         study's.
///     </para>
/// </remarks>
internal static class OblivionPspQuestReader
{
    /// <summary>The type word of every quest resource.</summary>
    public const uint QuestsTypeWord = 0x1108;

    /// <summary>The block offset whose pair names <see cref="OblivionPspQuestFamily.H10Quest236" /> under a 0x10 header.</summary>
    public const int H10Quest236PairOffset = 0xF4;

    /// <summary>The block offset whose pair names <see cref="OblivionPspQuestFamily.H10Quest248" /> under a 0x10 header.</summary>
    public const int H10Quest248PairOffset = 0x100;

    private const byte UnwrittenByte = 0xCD;

    /// <summary>The bytes at Stage list +0x0C on every measured list.</summary>
    private static readonly byte[] MeasuredListBytes = [0xFF, 0x00, 0x00, 0x00, 0x00];

    /// <summary>The Quest bytes after the child count that every measured Quest leaves unwritten.</summary>
    private static readonly int[] QuestUnwritten = [0xB9, 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF];

    /// <summary>The Stage list bytes every measured list leaves unwritten.</summary>
    private static readonly int[] ListUnwritten = [0x09, 0x0A, 0x0B, 0x12, 0x13];

    /// <summary>The Stage bytes every measured Stage leaves unwritten.</summary>
    private static readonly int[] StageUnwritten = [0x09, 0x0A, 0x0B, 0x35, 0x36, 0x37];

    /// <summary>Reads a quest resource, its family chosen from its pairs.</summary>
    /// <param name="payload">Exactly the wrapper's payload (<see cref="OblivionPspBlockPayload.Payload" />).</param>
    /// <param name="error">Why the resource is refused, or null.</param>
    /// <returns>The resource, or null.</returns>
    public static OblivionPspQuestResource? TryRead(ReadOnlyMemory<byte> payload, out string? error)
    {
        var container = ReadContainer(payload, out error);
        if (container is null)
        {
            return null;
        }

        var layout = ChooseFamily(container, out error);
        return layout is null ? null : Read(container, layout, out error);
    }

    /// <summary>
    ///     Reads a quest resource with the given tables, without choosing a family (tests: another family's tables must
    ///     refuse the resource).
    /// </summary>
    /// <param name="payload">Exactly the wrapper's payload.</param>
    /// <param name="layout">The tables to read with.</param>
    /// <param name="error">Why the resource is refused, or null.</param>
    /// <returns>The resource, or null.</returns>
    internal static OblivionPspQuestResource? TryRead(ReadOnlyMemory<byte> payload, OblivionPspQuestLayout layout,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var container = ReadContainer(payload, out error);
        return container is null ? null : Read(container, layout, out error);
    }

    /// <summary>The family a container's pairs name (see the type remarks), or null with the reason.</summary>
    /// <param name="container">The container.</param>
    /// <param name="error">Why no family fits, or null.</param>
    /// <returns>The family's tables, or null.</returns>
    internal static OblivionPspQuestLayout? ChooseFamily(OblivionPspBlockResource container, out string? error)
    {
        ArgumentNullException.ThrowIfNull(container);
        if (!container.TryGetFixup(0, out var first) || first.TargetOffset is not { } headerEnd)
        {
            error = "The quest resource has no set pair at block offset 0, the type header's first pointer, so no family fits.";
            return null;
        }

        error = null;
        if (headerEnd == OblivionPspQuestLayout.H14.HeaderSize)
        {
            return OblivionPspQuestLayout.H14;
        }

        if (headerEnd == OblivionPspQuestLayout.H10Quest248.HeaderSize)
        {
            if (container.TryGetFixup(H10Quest236PairOffset, out _))
            {
                return OblivionPspQuestLayout.H10Quest236;
            }

            if (container.TryGetFixup(H10Quest248PairOffset, out _))
            {
                return OblivionPspQuestLayout.H10Quest248;
            }

            error = "The type header is 0x10 bytes and no pair names block offset 0xF4 (the 236-byte Quest's status pointer) or 0x100 (the 248-byte Quest's), so no family fits.";
            return null;
        }

        error = string.Create(CultureInfo.InvariantCulture,
            $"The type header's first pointer names block offset 0x{headerEnd:X}; a quest type header is 0x10 or 0x14 bytes.");
        return null;
    }

    private static OblivionPspBlockResource? ReadContainer(ReadOnlyMemory<byte> payload, out string? error)
    {
        var container = OblivionPspBlockResource.TryRead(payload.Span, out error);
        if (container is null)
        {
            return null;
        }

        if (container.TypeWord != QuestsTypeWord)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The type word is 0x{container.TypeWord:X}; a quest resource holds 0x{QuestsTypeWord:X}.");
            return null;
        }

        return container;
    }

    private static OblivionPspQuestResource? Read(OblivionPspBlockResource container, OblivionPspQuestLayout layout,
        out string? error)
    {
        var walk = new QuestWalk(container, layout);
        var quests = walk.TryRead(out error);
        return quests is null ? null : new OblivionPspQuestResource(layout.Family, container, quests, walk.Findings);
    }

    /// <summary>One record array: its block offset, record count and record size.</summary>
    private readonly record struct RecordArray(string What, int Start, int Count, int Size)
    {
        public int OffsetOf(int index)
        {
            return Start + index * Size;
        }

        public bool TryIndexOf(int offset, out int index)
        {
            index = 0;
            if (Count == 0 || offset < Start || offset >= Start + Count * Size || (offset - Start) % Size != 0)
            {
                return false;
            }

            index = (offset - Start) / Size;
            return true;
        }
    }

    /// <summary>The state of one read: the claims, the arrays, which child records a parent named, the findings.</summary>
    private sealed class QuestWalk
    {
        private readonly OblivionPspBlockResource _container;
        private readonly OblivionPspQuestLayout _layout;
        private readonly ReadOnlyMemory<byte> _block;
        private readonly OblivionPspBlockClaims _claims;
        private readonly List<OblivionPspFinding> _findings = [];
        private RecordArray _quests;
        private RecordArray _lists;
        private RecordArray _stages;
        private RecordArray _objectives;
        private bool[] _listNamed = [];
        private bool[] _stageNamed = [];
        private bool[] _objectiveNamed = [];
        private ReadOnlyMemory<byte> _statusBytes;
        private int _elementCount;
        private int _element;

        public QuestWalk(OblivionPspBlockResource container, OblivionPspQuestLayout layout)
        {
            _container = container;
            _layout = layout;
            _block = container.Block;
            _claims = new OblivionPspBlockClaims(container);
        }

        public ReadOnlyCollection<OblivionPspFinding> Findings => _findings.AsReadOnly();

        public ReadOnlyCollection<OblivionPspQuest>? TryRead(out string? error)
        {
            if (!TryHeader(out error))
            {
                return null;
            }

            DeclarePointerFields();
            var quests = new List<OblivionPspQuest>(_quests.Count);
            for (var index = 0; index < _quests.Count; index++)
            {
                var quest = TryQuest(index, out error);
                if (quest is null)
                {
                    return null;
                }

                quests.Add(quest);
            }

            var parentOfStages = _layout.HasStageLists ? "Stage list" : "Quest";
            if (!AllNamed(_listNamed, _lists, "Quest", out error)
                || !AllNamed(_stageNamed, _stages, parentOfStages, out error)
                || !AllNamed(_objectiveNamed, _objectives, "Stage", out error)
                || !_claims.TryClose(out error))
            {
                return null;
            }

            return quests.AsReadOnly();
        }

        private bool TryHeader(out string? error)
        {
            var headerSize = _layout.HeaderSize;
            if (_container.BlockLength < headerSize)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {_container.BlockLength}-byte block is shorter than the {headerSize}-byte type header of the {_layout.Family} family.");
                return false;
            }

            var pointers = _layout.HeaderPointerCount;
            for (var index = 0; index < pointers; index++)
            {
                if (!_container.TryGetFixup(index * sizeof(uint), out _))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The type header's pointer at block offset 0x{index * sizeof(uint):X} has no fixup pair.");
                    return false;
                }
            }

            for (var field = pointers * sizeof(uint); field < headerSize; field += sizeof(uint))
            {
                if (_container.TryGetFixup(field, out _))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"A fixup pair names block offset 0x{field:X}, among the type header's counts: the {_layout.Family} family has {pointers} header pointers.");
                    return false;
                }
            }

            if (!_claims.TryClaim(0, headerSize, "type header", out error))
            {
                return false;
            }

            foreach (var offset in _layout.HeaderUnwritten)
            {
                CheckUnwritten("type header", 0, offset);
            }

            _lists = new RecordArray("Stage list", 0, 0, OblivionPspQuestLayout.StageListSize);
            if (!TryArray("Quest", OblivionPspQuestLayout.HeaderQuestPointer, _layout.HeaderQuestCount, _layout.QuestSize,
                    out _quests, out error)
                || (_layout.HeaderListPointer is { } listPointer && _layout.HeaderListCount is { } listCount
                    && !TryArray("Stage list", listPointer, listCount, OblivionPspQuestLayout.StageListSize, out _lists,
                        out error))
                || !TryArray("Stage", _layout.HeaderStagePointer, _layout.HeaderStageCount,
                    OblivionPspQuestLayout.StageSize, out _stages, out error)
                || !TryArray("Objective", _layout.HeaderObjectivePointer, _layout.HeaderObjectiveCount,
                    _layout.ObjectiveSize, out _objectives, out error))
            {
                return false;
            }

            _listNamed = new bool[_lists.Count];
            _stageNamed = new bool[_stages.Count];
            _objectiveNamed = new bool[_objectives.Count];
            return true;
        }

        private bool TryArray(string what, int pointerField, int countOffset, int size, out RecordArray array,
            out string? error)
        {
            array = new RecordArray(what, 0, 0, size);
            if (!TryPair(pointerField, out var pair, out error))
            {
                return false;
            }

            int count = _block.Span[countOffset];
            if (pair.TargetOffset is not { } start)
            {
                if (count > 0)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The type header's {what} pointer at block offset 0x{pointerField:X} is null with a count of {count}.");
                    return false;
                }

                error = null;
                return true;
            }

            if (count == 0)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"The type header's {what} pointer names block offset 0x{start:X} with a count of 0."), pointerField);
                error = null;
                return true;
            }

            if (!_claims.TryClaim(start, count * size, what + " array", out error))
            {
                return false;
            }

            array = new RecordArray(what, start, count, size);
            return true;
        }

        private void DeclarePointerFields()
        {
            for (var index = 0; index < _layout.HeaderPointerCount; index++)
            {
                _claims.DeclarePointerField(index * sizeof(uint));
            }

            for (var index = 0; index < _quests.Count; index++)
            {
                var offset = _quests.OffsetOf(index);
                _claims.DeclarePointerField(offset + _layout.QuestChildPointer);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.QuestNameAtC0);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.QuestNameAtC4);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.QuestNameAtC8);
                _claims.DeclarePointerField(offset + _layout.QuestStatusPointer);
            }

            for (var index = 0; index < _lists.Count; index++)
            {
                var offset = _lists.OffsetOf(index);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.ListQuest);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.ListStages);
            }

            for (var index = 0; index < _stages.Count; index++)
            {
                var offset = _stages.OffsetOf(index);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.StageParent);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.StageObjectives);
                _claims.DeclarePointerField(offset + OblivionPspQuestLayout.StageName);
            }

            for (var index = 0; index < _objectives.Count; index++)
            {
                var offset = _objectives.OffsetOf(index);
                for (var field = OblivionPspQuestLayout.ObjectiveParent; field <= OblivionPspQuestLayout.ObjectiveAt14; field += sizeof(uint))
                {
                    _claims.DeclarePointerField(offset + field);
                }
            }
        }

        private OblivionPspQuest? TryQuest(int index, out string? error)
        {
            var offset = _quests.OffsetOf(index);
            var span = _block.Span;
            var name = HashedName(offset, OblivionPspQuestLayout.QuestName, "name");
            var secondName = HashedName(offset, OblivionPspQuestLayout.QuestSecondName, "second name");
            var title = HashedName(offset, _layout.QuestTitle, "title");
            var description = HashedName(offset, _layout.QuestDescription, "description");
            var icon = HashedName(offset, _layout.QuestIcon, "icon");
            if (secondName.StoredHash != 0)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The Quest at block offset 0x{offset:X} stores the hash 0x{secondName.StoredHash:X8} at +0x24; every measured quest holds 0 there."), offset);
            }

            var childCount = span[offset + OblivionPspQuestLayout.QuestChildCount];
            foreach (var field in QuestUnwritten)
            {
                CheckUnwritten("Quest", offset, field);
            }

            for (var field = _layout.QuestElementCount + 1; field <= _layout.QuestElementCount + 3; field++)
            {
                CheckUnwritten("Quest", offset, field);
            }

            var zeroRun = _block.Slice(offset + OblivionPspQuestLayout.QuestZeroRun, _layout.QuestZeroRunLength);
            CheckZeroRun("Quest", offset, OblivionPspQuestLayout.QuestZeroRun, zeroRun.Span);
            if (!TryString(offset + OblivionPspQuestLayout.QuestNameAtC0, QuestString(offset, 0xC0), out var atC0,
                    out error)
                || !TryString(offset + OblivionPspQuestLayout.QuestNameAtC4, QuestString(offset, 0xC4), out var atC4,
                    out error)
                || !TryString(offset + OblivionPspQuestLayout.QuestNameAtC8, QuestString(offset, 0xC8), out var atC8,
                    out error))
            {
                return null;
            }

            _elementCount = span[offset + _layout.QuestElementCount];
            if (!TryStatus(offset, out error))
            {
                return null;
            }

            var statusSpan = _statusBytes.Span;
            for (var element = 0; element < _elementCount && element / 4 < statusSpan.Length; element++)
            {
                var value = OblivionPspStatusBits.Get(statusSpan, element);
                if (value != 0)
                {
                    ValueFinding("C11c", string.Create(CultureInfo.InvariantCulture,
                        $"Element {element} of the Quest at block offset 0x{offset:X} has status {value}; every measured quest status is 0."), offset);
                }
            }

            _element = 1;
            var lists = new List<OblivionPspQuestStageList>();
            var stages = new List<OblivionPspQuestStage>();
            var owner = string.Create(CultureInfo.InvariantCulture, $"Quest at block offset 0x{offset:X}");
            if (_layout.HasStageLists)
            {
                if (!TryRun(offset + _layout.QuestChildPointer, childCount, _lists, _listNamed, owner, out var first,
                        out var length, out error))
                {
                    return null;
                }

                for (var list = first; list < first + length; list++)
                {
                    if (!TryList(list, index, lists, stages, out error))
                    {
                        return null;
                    }
                }
            }
            else
            {
                if (!TryRun(offset + _layout.QuestChildPointer, childCount, _stages, _stageNamed, owner, out var first,
                        out var length, out error))
                {
                    return null;
                }

                for (var stage = first; stage < first + length; stage++)
                {
                    var read = TryStage(stage, _quests, index, stages.Count, out error);
                    if (read is null)
                    {
                        return null;
                    }

                    stages.Add(read);
                }
            }

            if (_elementCount != _element)
            {
                ValueFinding("C10", string.Create(CultureInfo.InvariantCulture,
                    $"The Quest at block offset 0x{offset:X} stores {_elementCount} elements; its walk numbers {_element}."), offset);
            }

            OblivionPspRawField[] unknown =
            [
                new("Quest", OblivionPspQuestLayout.QuestBytesAtBC,
                    _block.Slice(offset + OblivionPspQuestLayout.QuestBytesAtBC, OblivionPspQuestLayout.QuestBytesAtBCLength)),
                new("Quest", OblivionPspQuestLayout.QuestZeroRun, zeroRun)
            ];
            error = null;
            return new OblivionPspQuest(index, offset, name, secondName, title, description, icon, atC0, atC4, atC8,
                childCount, (byte)_elementCount, _statusBytes, lists.AsReadOnly(), stages.AsReadOnly(),
                Array.AsReadOnly(unknown));
        }

        private bool TryList(int index, int questIndex, List<OblivionPspQuestStageList> lists,
            List<OblivionPspQuestStage> stages, out string? error)
        {
            var offset = _lists.OffsetOf(index);
            var span = _block.Span;
            if (!TryParent(offset + OblivionPspQuestLayout.ListQuest, _quests, questIndex, "Stage list", offset,
                    out error))
            {
                return false;
            }

            var stored = span[offset + OblivionPspQuestLayout.ListElement];
            CheckElement("Stage list", offset, stored);
            var stageCount = span[offset + OblivionPspQuestLayout.ListStageCount];
            foreach (var field in ListUnwritten)
            {
                CheckUnwritten("Stage list", offset, field);
            }

            var bytesAt0C = _block.Slice(offset + OblivionPspQuestLayout.ListBytesAt0C,
                OblivionPspQuestLayout.ListBytesAt0CLength);
            if (!bytesAt0C.Span.SequenceEqual(MeasuredListBytes))
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The Stage list at block offset 0x{offset:X} holds {OblivionPspBlockResource.HexBytes(bytesAt0C.Span)} at +0x0C; every measured list holds FF 00 00 00 00."), offset);
            }

            var owner = string.Create(CultureInfo.InvariantCulture, $"Stage list at block offset 0x{offset:X}");
            if (!TryRun(offset + OblivionPspQuestLayout.ListStages, stageCount, _stages, _stageNamed, owner,
                    out var first, out var length, out error))
            {
                return false;
            }

            lists.Add(new OblivionPspQuestStageList(offset, stageCount, bytesAt0C, stored, StatusOf(stored),
                stages.Count));
            for (var stage = first; stage < first + length; stage++)
            {
                var read = TryStage(stage, _lists, index, stages.Count, out error);
                if (read is null)
                {
                    return false;
                }

                stages.Add(read);
            }

            return true;
        }

        private OblivionPspQuestStage? TryStage(int index, RecordArray parents, int parentIndex, int indexInQuest,
            out string? error)
        {
            var offset = _stages.OffsetOf(index);
            var span = _block.Span;
            if (!TryParent(offset + OblivionPspQuestLayout.StageParent, parents, parentIndex, "Stage", offset,
                    out error))
            {
                return null;
            }

            var stored = span[offset + OblivionPspQuestLayout.StageElement];
            CheckElement("Stage", offset, stored);
            var objectiveCount = span[offset + OblivionPspQuestLayout.StageObjectiveCount];
            foreach (var field in StageUnwritten)
            {
                CheckUnwritten("Stage", offset, field);
            }

            var what = string.Create(CultureInfo.InvariantCulture, $"Stage +0x0C at 0x{offset:X}");
            if (!TryString(offset + OblivionPspQuestLayout.StageName, what, out var name, out error))
            {
                return null;
            }

            var key = BinaryPrimitives.ReadUInt32LittleEndian(span[(offset + OblivionPspQuestLayout.StageKey)..]);
            var idBuffer = span.Slice(offset + OblivionPspQuestLayout.StageIdName, OblivionPspQuestLayout.NameBufferLength);
            var idName = OblivionPspFixedText.Read(idBuffer, out var terminated);
            var idEnd = idBuffer.IndexOf((byte)0);
            var fold = OblivionPspKeyHash.AddFold31(idEnd < 0 ? idBuffer : idBuffer[..idEnd]);
            if (!terminated)
            {
                ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                    $"The Stage at block offset 0x{offset:X} has an id name buffer at +0x14 without a 0x00."), offset);
            }

            if (fold != key)
            {
                ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                    $"The Stage at block offset 0x{offset:X} stores the key 0x{key:X8} with the id name '{idName}'; the fold of the name is 0x{fold:X8}."), offset);
            }

            var owner = string.Create(CultureInfo.InvariantCulture, $"Stage at block offset 0x{offset:X}");
            if (!TryRun(offset + OblivionPspQuestLayout.StageObjectives, objectiveCount, _objectives, _objectiveNamed,
                    owner, out var first, out var length, out error))
            {
                return null;
            }

            var objectives = new List<OblivionPspQuestObjective>(length);
            for (var objective = first; objective < first + length; objective++)
            {
                var read = TryObjective(objective, index, objectives.Count, out error);
                if (read is null)
                {
                    return null;
                }

                objectives.Add(read);
            }

            return new OblivionPspQuestStage(indexInQuest, offset, name, key, idName, stored, StatusOf(stored),
                objectives.AsReadOnly());
        }

        private OblivionPspQuestObjective? TryObjective(int index, int stageIndex, int indexInStage, out string? error)
        {
            var offset = _objectives.OffsetOf(index);
            var span = _block.Span;
            if (!TryParent(offset + OblivionPspQuestLayout.ObjectiveParent, _stages, stageIndex, "Objective", offset,
                    out error)
                || !TryString(offset + OblivionPspQuestLayout.ObjectiveAt04, ObjectiveString(offset, 0x04),
                    out var parameter, out error)
                || !TryString(offset + OblivionPspQuestLayout.ObjectiveAt08, ObjectiveString(offset, 0x08),
                    out var trigger, out error)
                || !TryString(offset + OblivionPspQuestLayout.ObjectiveAt0C, ObjectiveString(offset, 0x0C),
                    out var sentWhenMet, out error)
                || !TryString(offset + OblivionPspQuestLayout.ObjectiveAt10, ObjectiveString(offset, 0x10),
                    out var failTrigger, out error)
                || !TryString(offset + OblivionPspQuestLayout.ObjectiveAt14, ObjectiveString(offset, 0x14),
                    out var sentWhenFailed, out error))
            {
                return null;
            }

            var type = span[offset + _layout.ObjectiveType];
            var stored = span[offset + _layout.ObjectiveElement];
            CheckElement("Objective", offset, stored);
            CheckUnwritten("Objective", offset, _layout.ObjectiveType + 2);
            CheckUnwritten("Objective", offset, _layout.ObjectiveType + 3);
            var zeroRun = _block.Slice(offset + OblivionPspQuestLayout.ObjectiveZeroRun, _layout.ObjectiveZeroRunLength);
            CheckZeroRun("Objective", offset, OblivionPspQuestLayout.ObjectiveZeroRun, zeroRun.Span);
            CheckType(offset, type, parameter, trigger, sentWhenMet, failTrigger, sentWhenFailed);
            return new OblivionPspQuestObjective(indexInStage, offset, parameter, trigger, sentWhenMet, failTrigger,
                sentWhenFailed, type, stored, StatusOf(stored), zeroRun);
        }

        private void CheckType(int offset, byte type, string? parameter, string? trigger, string? sentWhenMet,
            string? failTrigger, string? sentWhenFailed)
        {
            switch (type)
            {
                case 0:
                    if (parameter is not null)
                    {
                        ValueFinding("C23", string.Create(CultureInfo.InvariantCulture,
                            $"The Objective at block offset 0x{offset:X} is of type 0 and holds a string at +0x04; no measured type 0 objective does."), offset);
                    }

                    if (trigger is null)
                    {
                        ValueFinding("C23", string.Create(CultureInfo.InvariantCulture,
                            $"The Objective at block offset 0x{offset:X} is of type 0 and holds no string at +0x08; every measured type 0 objective does."), offset);
                    }

                    break;
                case 4:
                    if (parameter is null || !OblivionPspItemParameter.TryParse(parameter, out _))
                    {
                        ValueFinding("C23", string.Create(CultureInfo.InvariantCulture,
                            $"The Objective at block offset 0x{offset:X} is of type 4 and its string at +0x04 is not of the form NAME, n."), offset);
                    }

                    break;
                case 5:
                    NoteTypeFiveStrings(offset, StringsHeld(parameter, trigger, sentWhenMet, failTrigger, sentWhenFailed));
                    break;
                default:
                    ValueFinding("C23", string.Create(CultureInfo.InvariantCulture,
                        $"The Objective at block offset 0x{offset:X} is of type {type}; every measured objective is of type 0, 4 or 5."), offset);
                    break;
            }
        }

        private void NoteTypeFiveStrings(int offset, string held)
        {
            if (held.Length > 0)
            {
                _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ContentNote, "C23",
                    string.Create(CultureInfo.InvariantCulture,
                        $"The Objective at block offset 0x{offset:X} is of type 5 and holds strings at {held}."), offset));
            }
        }

        private static string StringsHeld(string? at04, string? at08, string? at0C, string? at10, string? at14)
        {
            var held = new List<string>(5);
            if (at04 is not null)
            {
                held.Add("+0x04");
            }

            if (at08 is not null)
            {
                held.Add("+0x08");
            }

            if (at0C is not null)
            {
                held.Add("+0x0C");
            }

            if (at10 is not null)
            {
                held.Add("+0x10");
            }

            if (at14 is not null)
            {
                held.Add("+0x14");
            }

            return string.Join(", ", held);
        }

        private bool TryStatus(int questOffset, out string? error)
        {
            _statusBytes = ReadOnlyMemory<byte>.Empty;
            var field = questOffset + _layout.QuestStatusPointer;
            if (!TryPair(field, out var pair, out error))
            {
                return false;
            }

            if (pair.TargetOffset is not { } target)
            {
                if (_elementCount > 0)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The Quest at block offset 0x{questOffset:X} has a null status pointer and {_elementCount} elements.");
                    return false;
                }

                return true;
            }

            if (_elementCount == 0)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"The Quest at block offset 0x{questOffset:X} points at status bytes at 0x{target:X} and has 0 elements."), questOffset);
                return true;
            }

            var length = (_elementCount + 3) / 4;
            var what = string.Create(CultureInfo.InvariantCulture, $"status bytes of the Quest at 0x{questOffset:X}");
            if (!_claims.TryClaim(target, length, what, out error))
            {
                return false;
            }

            _statusBytes = _block.Slice(target, length);
            return true;
        }

        private bool TryRun(int pointerField, int count, RecordArray children, bool[] named, string owner,
            out int first, out int length, out string? error)
        {
            first = 0;
            length = 0;
            if (!TryPair(pointerField, out var pair, out error))
            {
                return false;
            }

            if (pair.TargetOffset is not { } target)
            {
                if (count > 0)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The {owner} has a null {children.What} pointer at block offset 0x{pointerField:X} with a count of {count}.");
                    return false;
                }

                return true;
            }

            if (count == 0)
            {
                ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                    $"The {owner} points at 0x{target:X} for its {children.What} records with a count of 0."), pointerField);
                return true;
            }

            if (!children.TryIndexOf(target, out first))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {owner}'s {children.What} pointer at block offset 0x{pointerField:X} names 0x{target:X}, which is no record start of the {children.What} array.");
                return false;
            }

            if (first + count > children.Count)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {owner} names {count} {children.What} records from index {first}; the {children.What} array holds {children.Count}.");
                return false;
            }

            for (var child = first; child < first + count; child++)
            {
                if (named[child])
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The {children.What} at block offset 0x{children.OffsetOf(child):X} is named by two parents.");
                    return false;
                }

                named[child] = true;
            }

            length = count;
            return true;
        }

        private bool TryParent(int field, RecordArray parents, int expected, string what, int recordOffset,
            out string? error)
        {
            if (!TryPair(field, out var pair, out error))
            {
                return false;
            }

            if (pair.TargetOffset is not { } target || !parents.TryIndexOf(target, out var index))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {what} at block offset 0x{recordOffset:X} has a parent pointer that names no record start of the {parents.What} array.");
                return false;
            }

            if (index != expected)
            {
                ValueFinding("C22", string.Create(CultureInfo.InvariantCulture,
                    $"The {what} at block offset 0x{recordOffset:X} names the {parents.What} at 0x{target:X} as its parent; it belongs to the one at 0x{parents.OffsetOf(expected):X}."), recordOffset);
            }

            return true;
        }

        private bool TryString(int field, string what, out string? text, out string? error)
        {
            text = null;
            if (!TryPair(field, out var pair, out error))
            {
                return false;
            }

            if (pair.TargetOffset is not { } target)
            {
                return true;
            }

            if (!_claims.TryClaimString(target, what, out var value, out error))
            {
                return false;
            }

            text = value;
            return true;
        }

        private bool TryPair(int field, out OblivionPspBlockFixup pair, out string? error)
        {
            if (_container.TryGetFixup(field, out pair))
            {
                error = null;
                return true;
            }

            error = string.Create(CultureInfo.InvariantCulture,
                $"The pointer field at block offset 0x{field:X} has no fixup pair.");
            return false;
        }

        private static bool AllNamed(bool[] named, RecordArray array, string parent, out string? error)
        {
            for (var index = 0; index < named.Length; index++)
            {
                if (!named[index])
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The {array.What} at block offset 0x{array.OffsetOf(index):X} belongs to no {parent}.");
                    return false;
                }
            }

            error = null;
            return true;
        }

        private OblivionPspHashedName HashedName(int questOffset, int field, string label)
        {
            var at = questOffset + field;
            var hash = BinaryPrimitives.ReadUInt32LittleEndian(_block.Span[at..]);
            var buffer = _block.Slice(at + sizeof(uint), OblivionPspQuestLayout.NameBufferLength);
            var name = OblivionPspFixedText.Read(buffer.Span, out var terminated);
            if (!terminated)
            {
                ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                    $"The Quest at block offset 0x{questOffset:X} has a {label} buffer at +0x{field + sizeof(uint):X2} without a 0x00."), questOffset);
            }

            if (hash != 0)
            {
                var end = buffer.Span.IndexOf((byte)0);
                var fold = OblivionPspKeyHash.AddFold31(end < 0 ? buffer.Span : buffer.Span[..end]);
                if (fold != hash)
                {
                    ValueFinding("C12", string.Create(CultureInfo.InvariantCulture,
                        $"The Quest at block offset 0x{questOffset:X} stores 0x{hash:X8} at +0x{field:X2} with the {label} '{name}'; the fold of the name is 0x{fold:X8}."), questOffset);
                }
            }

            return new OblivionPspHashedName(hash, name, terminated, buffer);
        }

        private void CheckElement(string what, int offset, byte stored)
        {
            if (stored != _element)
            {
                ValueFinding("C10", string.Create(CultureInfo.InvariantCulture,
                    $"The {what} at block offset 0x{offset:X} stores the element number {stored}; the walking order gives {_element}."), offset);
            }

            _element++;
        }

        private void CheckUnwritten(string what, int recordOffset, int field)
        {
            var value = _block.Span[recordOffset + field];
            if (value != UnwrittenByte)
            {
                ValueFinding("C9", string.Create(CultureInfo.InvariantCulture,
                    $"The {what} at block offset 0x{recordOffset:X} holds 0x{value:X2} at +0x{field:X2}, where every measured record holds the unwritten byte 0xCD."), recordOffset);
            }
        }

        private void CheckZeroRun(string what, int recordOffset, int field, ReadOnlySpan<byte> run)
        {
            var first = run.IndexOfAnyExcept((byte)0);
            if (first >= 0)
            {
                ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                    $"The {what} at block offset 0x{recordOffset:X} holds 0x{run[first]:X2} at +0x{field + first:X2}, inside the {run.Length}-byte run at +0x{field:X2} that every measured record holds as zeros."), recordOffset);
            }
        }

        private byte? StatusOf(byte element)
        {
            if (element >= _elementCount || _statusBytes.IsEmpty)
            {
                return null;
            }

            return OblivionPspStatusBits.Get(_statusBytes.Span, element);
        }

        private void ValueFinding(string check, string text, int offset)
        {
            _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ValueFinding, check, text, offset));
        }

        private static string QuestString(int questOffset, int field)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Quest +0x{field:X2} at 0x{questOffset:X}");
        }

        private static string ObjectiveString(int objectiveOffset, int field)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Objective +0x{field:X2} at 0x{objectiveOffset:X}");
        }
    }
}
