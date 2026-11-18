using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Little-endian writers for synthetic Oblivion PSP <c>rwID_QUESTS</c> payloads, on
///     <see cref="OblivionPspBlockFixtures.Container" />. The tables below are typed from the layout study, never from the
///     production reader's <see cref="OblivionPspQuestLayout" />: <c>TestOutput/mobile-20261111/PSP-CONV/layout/LAYOUT.md</c>
///     sections 1.5 and 1.6 (arrays, element numbers, status bytes), 4.1 to 4.4 (the 2007-4-27 records), 5 (the 2007-1-31
///     records) and 11.3 (the 2006-11-21 records), <c>layout/QUESTIONS.md</c> lines 59 to 65, and the dumps
///     <c>dumps/2007-4-27/Quests-R10-rwID_QUESTS.txt</c>, <c>dumps/2007-1-31/Quests-R30-rwID_QUESTS.txt</c> and
///     <c>dumps/2006-11-21/Quests-R2-rwID_QUESTS.txt</c>.
/// </summary>
/// <remarks>
///     The block is written as the dumps show it: the type header, the Quest array, the Stage list array (H14), the Stage
///     array, the Objective array, then the pool (each distinct string once, in the order objectives, stage names, quest
///     strings, with every Quest's status bytes after the first <c>statusAfterStrings</c> strings). Set pointers store a
///     made-up nonzero address word, null pointers 0; every pointer field gets a pair, null ones included. One record kind
///     may be written at another size (the desynchronised controls): its fields stay at their offsets, a field that no
///     longer fits is dropped with its pair, and added bytes are 0.
/// </remarks>
internal static class OblivionPspQuestFixtures
{
    /// <summary>The type word of every quest resource (LAYOUT.md 1.2).</summary>
    public const uint QuestsWord = 0x1108;

    /// <summary>A null pointer's stored target.</summary>
    public const uint NullTarget = 0xFFFFFFFF;

    private const byte Unwritten = 0xCD;
    private const uint AddressBase = 0x00BA0000;
    private const int StageListBytes = 20;
    private const int StageBytes = 56;
    private const int NameBytes = 32;

    /// <summary>The Stage list bytes at +0x0C on every measured list (LAYOUT.md 4.2).</summary>
    private static readonly byte[] ListBytesAt0C = [0xFF, 0x00, 0x00, 0x00, 0x00];

    /// <summary>LAYOUT.md 11.3 (Quest 236, status pointer +0xE4, count +0xE8; Objective 68, type +0x40).</summary>
    private static readonly Table H10Quest236Table = new(0x10, 3, false, 236, 0x4C, 0x70, 0x94, 0x48, 0xE4, 0xE8, 68, 0x40);

    /// <summary>LAYOUT.md section 5 (Quest 248, +0x48 Stages, title +0x4C; Objective 88, type +0x54).</summary>
    private static readonly Table H10Quest248Table = new(0x10, 3, false, 248, 0x4C, 0x70, 0x94, 0x48, 0xF0, 0xF4, 88, 0x54);

    /// <summary>LAYOUT.md 4.1 to 4.4 (Quest 248, title +0x48, +0xB4 Stage list; Objective 88, type +0x54).</summary>
    private static readonly Table H14Table = new(0x14, 4, true, 248, 0x48, 0x6C, 0x90, 0xB4, 0xF0, 0xF4, 88, 0x54);

    /// <summary>A record kind, for the size controls.</summary>
    internal enum QuestFixtureRecord
    {
        Quest,
        StageList,
        Stage,
        Objective
    }

    /// <summary>
    ///     HU1_SQ1's shape (2007-4-27 Quests R10, LAYOUT.md 4.6; the same quest is 2007-1-31 Quests R30): one Quest, two
    ///     Stages of one Objective each (type 0 with a string at +0x08, then type 5), with its measured hashes and keys. One
    ///     string is named twice: the Quest's +0xC0 and the first Objective's +0x0C. In the 2007 families the name buffers
    ///     keep the default text's remains as measured; in 2006-11-21's they are zero filled (LAYOUT.md 11.3).
    ///     <paramref name="typeFiveTrigger" />, when given, is a string at +0x08 of the type 5 Objective (as 2007-4-27 Quests
    ///     R42 holds one, K3 2007-4-27 line 128).
    /// </summary>
    public static FixtureQuest[] Hu1Sq1(OblivionPspQuestFamily family, string? typeFiveTrigger = null)
    {
        var later = family != OblivionPspQuestFamily.H10Quest236;
        var quest = new FixtureQuest(
            new FixtureName(0x7053C822, "HU1_SQ1", later ? " Been Forcibly Set" : string.Empty),
            new FixtureName(0, later ? "Hash Has Been Forcibly Set" : string.Empty),
            new FixtureName(0x3EF96EC3, "HU1_SQ1_TITLE"),
            new FixtureName(0, string.Empty),
            new FixtureName(0x57913D0C, "ICON_WEYNON_PRIORY"),
            "HU1_SQ1_Done",
            null,
            "HU1_SQ1_Start",
            [
                new FixtureStage("HU1_SQ1_TASK1", 0x079483AF, "HU1_SQ1_QL1",
                    [new FixtureObjective(0, At08: "HU1_SQ1_Achieved", At0C: "HU1_SQ1_Done")]),
                new FixtureStage("HU1_SQ1_COMPLETELOG", 0x079483B0, "HU1_SQ1_QL2",
                    [new FixtureObjective(5, At08: typeFiveTrigger)])
            ]);
        return [quest];
    }

    /// <summary>
    ///     A quest whose neighboring fields all hold different values (the silently mis-valued controls): QUEST2's name,
    ///     title and icon (2006-11-21 Quests R2), the description of 2007-4-27 Quests R20 (0x2A2F26DF, <c>Q1_TEST_DESC</c>,
    ///     LAYOUT.md 4.1), three different strings at +0xC0, +0xC4 and +0xC8, and one Stage (QUEST2's first:
    ///     <c>Q2_TASK1</c>, key 0x30E3FC64, <c>Q2_TASK1_DESC</c>) with two Objectives: type 4 with <c>ARROW, 5</c> and
    ///     <c>MSG_AcquiredItem</c>, then type 0 with <c>Q2_TASK1_COMPLETED</c> at +0x08, <c>MSG_ActivateTask2</c> at
    ///     +0x0C, and the measured pair <c>MSG_ReachedVillage</c> at +0x10 and <c>MSG_StartGuards</c> at +0x14 (2007-4-27
    ///     Quests R37, LAYOUT.md 4.4).
    /// </summary>
    public static FixtureQuest[] TwoGoals()
    {
        var quest = new FixtureQuest(
            new FixtureName(0x431B4004, "QUEST2"),
            new FixtureName(0, string.Empty),
            new FixtureName(0x1227C825, "QUEST2_TITLE"),
            new FixtureName(0x2A2F26DF, "Q1_TEST_DESC"),
            new FixtureName(0x2CB72FFA, "HAMMER"),
            "HU1_SQ2_Done",
            "Q1_FAILED",
            "Q2_STARTED",
            [
                new FixtureStage("Q2_TASK1", 0x30E3FC64, "Q2_TASK1_DESC",
                [
                    new FixtureObjective(4, At04: "ARROW, 5", At08: "MSG_AcquiredItem"),
                    new FixtureObjective(0, At08: "Q2_TASK1_COMPLETED", At0C: "MSG_ActivateTask2",
                        At10: "MSG_ReachedVillage", At14: "MSG_StartGuards")
                ])
            ]);
        return [quest];
    }

    /// <summary>One Quest with one Stage that has no Objective (its pointer null, its count 0).</summary>
    public static FixtureQuest[] OneStageNoGoals()
    {
        var quest = new FixtureQuest(
            new FixtureName(0x7053C822, "HU1_SQ1"),
            new FixtureName(0, string.Empty),
            new FixtureName(0x3EF96EC3, "HU1_SQ1_TITLE"),
            new FixtureName(0, string.Empty),
            new FixtureName(0x57913D0C, "ICON_WEYNON_PRIORY"),
            null,
            null,
            "HU1_SQ1_Start",
            [new FixtureStage("HU1_SQ1_TASK1", 0x079483AF, "HU1_SQ1_QL1", [])]);
        return [quest];
    }

    /// <summary>Writes a quest block and its pairs.</summary>
    /// <param name="family">The family whose tables (this file's own) are used.</param>
    /// <param name="quests">The quests, in array order.</param>
    /// <param name="resized">A record kind written at another size, or null.</param>
    /// <param name="resizedTo">That size.</param>
    /// <param name="statusAfterStrings">How many pool strings precede the status bytes.</param>
    public static QuestFixture Write(OblivionPspQuestFamily family, FixtureQuest[] quests,
        QuestFixtureRecord? resized = null, int resizedTo = 0, int statusAfterStrings = 2)
    {
        var table = family switch
        {
            OblivionPspQuestFamily.H10Quest236 => H10Quest236Table,
            OblivionPspQuestFamily.H10Quest248 => H10Quest248Table,
            _ => H14Table
        };
        var questSize = resized == QuestFixtureRecord.Quest ? resizedTo : table.Quest;
        var listSize = resized == QuestFixtureRecord.StageList ? resizedTo : StageListBytes;
        var stageSize = resized == QuestFixtureRecord.Stage ? resizedTo : StageBytes;
        var objectiveSize = resized == QuestFixtureRecord.Objective ? resizedTo : table.Objective;

        var questCount = quests.Length;
        var listCount = table.Lists ? questCount : 0;
        var stageCount = quests.Sum(static quest => quest.Stages.Length);
        var objectiveCount = quests.Sum(static quest => quest.Stages.Sum(static stage => stage.Objectives.Length));
        var questStart = table.Header;
        var listStart = questStart + questCount * questSize;
        var stageStart = listStart + listCount * listSize;
        var objectiveStart = stageStart + stageCount * stageSize;
        var poolStart = objectiveStart + objectiveCount * objectiveSize;

        var strings = PoolStrings(quests);
        var elements = new int[questCount];
        for (var index = 0; index < questCount; index++)
        {
            var quest = quests[index];
            var goals = quest.Stages.Sum(static stage => stage.Objectives.Length);
            elements[index] = 1 + (table.Lists ? 1 : 0) + quest.Stages.Length + goals;
        }

        var stringOffsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var statusOffsets = new int[questCount];
        var cursor = poolStart;
        var statusAt = Math.Clamp(statusAfterStrings, 0, strings.Count);
        for (var index = 0; index <= strings.Count; index++)
        {
            if (index == statusAt)
            {
                for (var quest = 0; quest < questCount; quest++)
                {
                    statusOffsets[quest] = cursor;
                    cursor += (elements[quest] + 3) / 4;
                }
            }

            if (index < strings.Count)
            {
                stringOffsets.Add(strings[index], cursor);
                cursor += Encoding.Latin1.GetByteCount(strings[index]) + 1;
            }
        }

        var block = new byte[cursor];
        var pairs = new List<(uint Field, uint Target)>();
        foreach (var (text, offset) in stringOffsets)
        {
            Encoding.Latin1.GetBytes(text).CopyTo(block, offset);
        }

        var header = new Slot(block, 0, table.Header, pairs);
        header.Pointer(0x00, questCount > 0 ? questStart : null);
        var next = 0x04;
        if (table.Lists)
        {
            header.Pointer(next, listCount > 0 ? listStart : null);
            next += 4;
        }

        header.Pointer(next, stageCount > 0 ? stageStart : null);
        header.Pointer(next + 4, objectiveCount > 0 ? objectiveStart : null);
        var counts = table.Pointers * 4;
        header.Byte(counts, (byte)questCount);
        if (table.Lists)
        {
            header.Byte(counts + 1, (byte)listCount);
            header.Byte(counts + 2, (byte)stageCount);
            header.Byte(counts + 3, (byte)objectiveCount);
        }
        else
        {
            header.Byte(counts + 1, (byte)stageCount);
            header.Byte(counts + 2, (byte)objectiveCount);
            header.Byte(counts + 3, Unwritten);
        }

        var questOffsets = new List<int>();
        var listOffsets = new List<int>();
        var stageOffsets = new List<int>();
        var objectiveOffsets = new List<int>();
        var stageIndex = 0;
        var objectiveIndex = 0;
        for (var index = 0; index < questCount; index++)
        {
            var quest = quests[index];
            var questOffset = questStart + index * questSize;
            questOffsets.Add(questOffset);
            var record = new Slot(block, questOffset, questSize, pairs);
            record.Name(0x00, quest.Name);
            record.Name(0x24, quest.SecondName);
            record.Name(table.Title, quest.Title);
            record.Name(table.Description, quest.Description);
            record.Name(table.Icon, quest.Icon);
            int? firstStage = quest.Stages.Length > 0 ? stageStart + stageIndex * stageSize : null;
            if (table.Lists)
            {
                record.Pointer(table.ChildPointer, listStart + index * listSize);
                record.Byte(0xB8, 1);
            }
            else
            {
                record.Pointer(table.ChildPointer, firstStage);
                record.Byte(0xB8, (byte)quest.Stages.Length);
            }

            for (var field = 0xB9; field <= 0xBF; field++)
            {
                record.Byte(field, Unwritten);
            }

            record.Pointer(0xC0, StringAt(stringOffsets, quest.AtC0));
            record.Pointer(0xC4, StringAt(stringOffsets, quest.AtC4));
            record.Pointer(0xC8, StringAt(stringOffsets, quest.AtC8));
            record.Pointer(table.StatusPointer, statusOffsets[index]);
            record.Byte(table.ElementCount, (byte)elements[index]);
            for (var field = table.ElementCount + 1; field <= table.ElementCount + 3; field++)
            {
                record.Byte(field, Unwritten);
            }

            var element = 1;
            var parentOfStages = questOffset;
            if (table.Lists)
            {
                var listOffset = listStart + index * listSize;
                listOffsets.Add(listOffset);
                var list = new Slot(block, listOffset, listSize, pairs);
                list.Pointer(0x00, questOffset);
                list.Pointer(0x04, firstStage);
                list.Byte(0x08, (byte)quest.Stages.Length);
                list.Byte(0x09, Unwritten);
                list.Byte(0x0A, Unwritten);
                list.Byte(0x0B, Unwritten);
                list.Bytes(0x0C, ListBytesAt0C);
                list.Byte(0x11, (byte)element++);
                list.Byte(0x12, Unwritten);
                list.Byte(0x13, Unwritten);
                parentOfStages = listOffset;
            }

            foreach (var stage in quest.Stages)
            {
                var stageOffset = stageStart + stageIndex * stageSize;
                stageOffsets.Add(stageOffset);
                var slot = new Slot(block, stageOffset, stageSize, pairs);
                slot.Pointer(0x00, parentOfStages);
                slot.Pointer(0x04, stage.Objectives.Length > 0 ? objectiveStart + objectiveIndex * objectiveSize : null);
                slot.Byte(0x08, (byte)stage.Objectives.Length);
                slot.Byte(0x09, Unwritten);
                slot.Byte(0x0A, Unwritten);
                slot.Byte(0x0B, Unwritten);
                slot.Pointer(0x0C, StringAt(stringOffsets, stage.Name));
                slot.U32(0x10, stage.Key);
                slot.Bytes(0x14, Encoding.Latin1.GetBytes(stage.IdName));
                slot.Byte(0x34, (byte)element++);
                slot.Byte(0x35, Unwritten);
                slot.Byte(0x36, Unwritten);
                slot.Byte(0x37, Unwritten);
                foreach (var objective in stage.Objectives)
                {
                    var objectiveOffset = objectiveStart + objectiveIndex * objectiveSize;
                    objectiveOffsets.Add(objectiveOffset);
                    var goal = new Slot(block, objectiveOffset, objectiveSize, pairs);
                    goal.Pointer(0x00, stageOffset);
                    goal.Pointer(0x04, StringAt(stringOffsets, objective.At04));
                    goal.Pointer(0x08, StringAt(stringOffsets, objective.At08));
                    goal.Pointer(0x0C, StringAt(stringOffsets, objective.At0C));
                    goal.Pointer(0x10, StringAt(stringOffsets, objective.At10));
                    goal.Pointer(0x14, StringAt(stringOffsets, objective.At14));
                    goal.Byte(table.ObjectiveType, objective.Type);
                    goal.Byte(table.ObjectiveType + 1, (byte)element++);
                    goal.Byte(table.ObjectiveType + 2, Unwritten);
                    goal.Byte(table.ObjectiveType + 3, Unwritten);
                    objectiveIndex++;
                }

                stageIndex++;
            }
        }

        return new QuestFixture(block, pairs, questOffsets, listOffsets, stageOffsets, objectiveOffsets, statusOffsets,
            stringOffsets);
    }

    private static List<string> PoolStrings(FixtureQuest[] quests)
    {
        var strings = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var quest in quests)
        {
            foreach (var stage in quest.Stages)
            {
                foreach (var objective in stage.Objectives)
                {
                    AddString(strings, seen, objective.At04);
                    AddString(strings, seen, objective.At08);
                    AddString(strings, seen, objective.At0C);
                    AddString(strings, seen, objective.At10);
                    AddString(strings, seen, objective.At14);
                }
            }
        }

        foreach (var quest in quests)
        {
            foreach (var stage in quest.Stages)
            {
                AddString(strings, seen, stage.Name);
            }
        }

        foreach (var quest in quests)
        {
            AddString(strings, seen, quest.AtC0);
            AddString(strings, seen, quest.AtC4);
            AddString(strings, seen, quest.AtC8);
        }

        return strings;
    }

    private static void AddString(List<string> strings, HashSet<string> seen, string? text)
    {
        if (text is not null && seen.Add(text))
        {
            strings.Add(text);
        }
    }

    private static int? StringAt(Dictionary<string, int> offsets, string? text)
    {
        return text is null ? null : offsets[text];
    }

    /// <summary>A hashed name: the u32, then the text, a 0x00, the tail (another 0x00 after it) and zeros, cut at 32 bytes.</summary>
    internal sealed record FixtureName(uint Hash, string Text, string Tail = "");

    /// <summary>An Objective: its type and the five strings at +0x04 to +0x14 (null for a null pointer).</summary>
    internal sealed record FixtureObjective(
        byte Type,
        string? At04 = null,
        string? At08 = null,
        string? At0C = null,
        string? At10 = null,
        string? At14 = null);

    /// <summary>A Stage: the string at +0x0C, the key, the id name and its Objectives.</summary>
    internal sealed record FixtureStage(string? Name, uint Key, string IdName, FixtureObjective[] Objectives);

    /// <summary>A Quest: its five hashed names, the strings at +0xC0, +0xC4 and +0xC8, and its Stages.</summary>
    internal sealed record FixtureQuest(
        FixtureName Name,
        FixtureName SecondName,
        FixtureName Title,
        FixtureName Description,
        FixtureName Icon,
        string? AtC0,
        string? AtC4,
        string? AtC8,
        FixtureStage[] Stages);

    /// <summary>
    ///     One family's tables, this file's own: header size and pointer count, whether a Quest owns a Stage list, the Quest
    ///     size and its title, description, icon, child pointer, status pointer and element count offsets, the Objective
    ///     size and its type offset.
    /// </summary>
    private sealed record Table(
        int Header,
        int Pointers,
        bool Lists,
        int Quest,
        int Title,
        int Description,
        int Icon,
        int ChildPointer,
        int StatusPointer,
        int ElementCount,
        int Objective,
        int ObjectiveType);

    /// <summary>Writes the fields of one record; a field past the record's size is dropped (with its pair).</summary>
    private sealed class Slot
    {
        private readonly byte[] _block;
        private readonly int _start;
        private readonly int _size;
        private readonly List<(uint Field, uint Target)> _pairs;

        public Slot(byte[] block, int start, int size, List<(uint Field, uint Target)> pairs)
        {
            _block = block;
            _start = start;
            _size = size;
            _pairs = pairs;
        }

        public void Byte(int field, byte value)
        {
            if (field < _size)
            {
                _block[_start + field] = value;
            }
        }

        public void U32(int field, uint value)
        {
            if (field + 4 <= _size)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(_block.AsSpan(_start + field), value);
            }
        }

        public void Bytes(int field, byte[] value)
        {
            var fits = Math.Min(value.Length, _size - field);
            if (fits > 0)
            {
                value.AsSpan(0, fits).CopyTo(_block.AsSpan(_start + field));
            }
        }

        public void Pointer(int field, int? target)
        {
            if (field + 4 > _size)
            {
                return;
            }

            if (target is { } set)
            {
                U32(field, AddressBase + (uint)set);
                _pairs.Add(((uint)(_start + field), (uint)set));
            }
            else
            {
                U32(field, 0);
                _pairs.Add(((uint)(_start + field), NullTarget));
            }
        }

        public void Name(int field, FixtureName name)
        {
            U32(field, name.Hash);
            var buffer = new byte[NameBytes];
            var text = Encoding.Latin1.GetBytes(name.Text);
            text.AsSpan(0, Math.Min(text.Length, NameBytes)).CopyTo(buffer);
            if (name.Tail.Length > 0 && text.Length + 1 < NameBytes)
            {
                var tail = Encoding.Latin1.GetBytes(name.Tail);
                tail.AsSpan(0, Math.Min(tail.Length, NameBytes - text.Length - 1)).CopyTo(buffer.AsSpan(text.Length + 1));
            }

            Bytes(field + 4, buffer);
        }
    }

    /// <summary>A written quest block, its pairs and where each record, status array and string sits.</summary>
    internal sealed class QuestFixture
    {
        public QuestFixture(byte[] block, List<(uint Field, uint Target)> pairs, List<int> questOffsets,
            List<int> listOffsets, List<int> stageOffsets, List<int> objectiveOffsets, int[] statusOffsets,
            Dictionary<string, int> stringOffsets)
        {
            Block = block;
            Pairs = pairs;
            QuestOffsets = questOffsets;
            ListOffsets = listOffsets;
            StageOffsets = stageOffsets;
            ObjectiveOffsets = objectiveOffsets;
            StatusOffsets = statusOffsets;
            StringOffsets = stringOffsets;
        }

        /// <summary>The block bytes (tests may change them before <see cref="Payload" />).</summary>
        public byte[] Block { get; }

        /// <summary>The pairs, in the order written.</summary>
        public List<(uint Field, uint Target)> Pairs { get; }

        /// <summary>The block offset of each Quest.</summary>
        public List<int> QuestOffsets { get; }

        /// <summary>The block offset of each Stage list (H14).</summary>
        public List<int> ListOffsets { get; }

        /// <summary>The block offset of each Stage, array order.</summary>
        public List<int> StageOffsets { get; }

        /// <summary>The block offset of each Objective, array order.</summary>
        public List<int> ObjectiveOffsets { get; }

        /// <summary>The block offset of each Quest's status bytes.</summary>
        public int[] StatusOffsets { get; }

        /// <summary>The block offset of each pool string.</summary>
        public Dictionary<string, int> StringOffsets { get; }

        /// <summary>The payload: the container around the block and the pairs.</summary>
        public byte[] Payload(uint typeWord = QuestsWord)
        {
            return OblivionPspBlockFixtures.Container(typeWord, Block, Pairs);
        }

        /// <summary>Points the pair of a field at another target (0xFFFFFFFF for null) and stores a matching address word.</summary>
        public void SetPairTarget(int field, uint target)
        {
            var index = Pairs.FindIndex(pair => pair.Field == (uint)field);
            if (index < 0)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No pair names field 0x{field:X}."),
                    nameof(field));
            }

            Pairs[index] = ((uint)field, target);
            BinaryPrimitives.WriteUInt32LittleEndian(Block.AsSpan(field), target == NullTarget ? 0u : AddressBase + target);
        }

        /// <summary>Removes the pair of a field.</summary>
        public void RemovePair(int field)
        {
            Pairs.RemoveAll(pair => pair.Field == (uint)field);
        }
    }
}
