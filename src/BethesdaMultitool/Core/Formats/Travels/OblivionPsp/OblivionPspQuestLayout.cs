namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The record tables of one <see cref="OblivionPspQuestFamily" />: the type header, the record sizes and the offsets
///     <see cref="OblivionPspQuestReader" /> reads. Offsets count from the record's first byte; every word is
///     little-endian; a pointer field is a u32 that the block's fixup pairs resolve (its stored word is never used).
/// </summary>
/// <remarks>
///     <para>
///         Measured by the layout study of 2026-11-17 on the dumps of the quest resources and checked on all 76 quest
///         resources of five builds by exact tiling and the pointer set (docs/formats/reference/oblivion-psp.md,
///         "Oblivion PSP: conversation and quest resources"):
///     </para>
///     <code>
///     Record       H10Quest236             H10Quest248             H14
///     Type header  0x10: 3 ptrs, 3 counts  0x10: 3 ptrs, 3 counts  0x14: 4 ptrs, 4 counts
///     Quest        236                     248                     248 (+0xB4 ptr Stage list)
///     Stage list   -                       -                       20
///     Stage        56 (parent: Quest)      56 (parent: Quest)      56 (parent: Stage list)
///     Objective    68 (type at +0x40)      88 (type at +0x54)      88 (type at +0x54)
///     </code>
///     <para>
///         A hashed name is a u32 followed by a 32-byte text buffer (36 bytes). Every field read lies inside its record,
///         so a reader that has claimed a record array may read any field of its records.
///     </para>
/// </remarks>
internal sealed class OblivionPspQuestLayout
{
    /// <summary>The type header's pointer to the Quest array (+0x00 in every family).</summary>
    public const int HeaderQuestPointer = 0x00;

    /// <summary>A hashed name: a u32 hash or key, then a 32-byte text buffer.</summary>
    public const int HashedNameLength = 36;

    /// <summary>A fixed text buffer.</summary>
    public const int NameBufferLength = 32;

    /// <summary>Quest +0x00: the quest's hashed name.</summary>
    public const int QuestName = 0x00;

    /// <summary>Quest +0x24: a second hashed name (hash 0 on every measured quest).</summary>
    public const int QuestSecondName = 0x24;

    /// <summary>Quest +0xB8: the Stage count (H10 families) or the Stage list count (H14), one byte.</summary>
    public const int QuestChildCount = 0xB8;

    /// <summary>
    ///     Quest +0xBC: four bytes, 0xCD on every measured quest (2007-4-27: the program writes the Stage list index here
    ///     at run time and only ever 0, rule 18, Read by both; for any other build not read).
    /// </summary>
    public const int QuestBytesAtBC = 0xBC;

    /// <summary>The length of <see cref="QuestBytesAtBC" />.</summary>
    public const int QuestBytesAtBCLength = 4;

    /// <summary>Quest +0xC0: a pointer to a pool string, or null.</summary>
    public const int QuestNameAtC0 = 0xC0;

    /// <summary>Quest +0xC4: a pointer to a pool string, or null.</summary>
    public const int QuestNameAtC4 = 0xC4;

    /// <summary>Quest +0xC8: a pointer to a pool string, or null.</summary>
    public const int QuestNameAtC8 = 0xC8;

    /// <summary>Quest +0xCC: a run of bytes, 0 on every measured quest (24 or 36 bytes by family).</summary>
    public const int QuestZeroRun = 0xCC;

    /// <summary>The Stage list record (H14).</summary>
    public const int StageListSize = 20;

    /// <summary>Stage list +0x00: a pointer to its Quest.</summary>
    public const int ListQuest = 0x00;

    /// <summary>Stage list +0x04: a pointer to its first Stage.</summary>
    public const int ListStages = 0x04;

    /// <summary>Stage list +0x08: its Stage count, one byte.</summary>
    public const int ListStageCount = 0x08;

    /// <summary>Stage list +0x0C: five bytes, <c>FF 00 00 00 00</c> on every measured list.</summary>
    public const int ListBytesAt0C = 0x0C;

    /// <summary>The length of <see cref="ListBytesAt0C" />.</summary>
    public const int ListBytesAt0CLength = 5;

    /// <summary>Stage list +0x11: its element number.</summary>
    public const int ListElement = 0x11;

    /// <summary>The Stage record (all three families).</summary>
    public const int StageSize = 56;

    /// <summary>Stage +0x00: a pointer to its parent (the Quest, or in H14 the Stage list).</summary>
    public const int StageParent = 0x00;

    /// <summary>Stage +0x04: a pointer to its first Objective.</summary>
    public const int StageObjectives = 0x04;

    /// <summary>Stage +0x08: its Objective count, one byte.</summary>
    public const int StageObjectiveCount = 0x08;

    /// <summary>Stage +0x0C: a pointer to a pool string (the Stage's name), or null.</summary>
    public const int StageName = 0x0C;

    /// <summary>Stage +0x10: the string-database key of its text.</summary>
    public const int StageKey = 0x10;

    /// <summary>Stage +0x14: the 32-byte id name of that text.</summary>
    public const int StageIdName = 0x14;

    /// <summary>Stage +0x34: its element number.</summary>
    public const int StageElement = 0x34;

    /// <summary>Objective +0x00: a pointer to its Stage.</summary>
    public const int ObjectiveParent = 0x00;

    /// <summary>Objective +0x04: a pointer to a pool string, or null.</summary>
    public const int ObjectiveAt04 = 0x04;

    /// <summary>Objective +0x08: a pointer to a pool string, or null.</summary>
    public const int ObjectiveAt08 = 0x08;

    /// <summary>Objective +0x0C: a pointer to a pool string, or null.</summary>
    public const int ObjectiveAt0C = 0x0C;

    /// <summary>Objective +0x10: a pointer to a pool string, or null.</summary>
    public const int ObjectiveAt10 = 0x10;

    /// <summary>Objective +0x14: a pointer to a pool string, or null.</summary>
    public const int ObjectiveAt14 = 0x14;

    /// <summary>Objective +0x18: a run of bytes, 0 on every measured objective (40 or 60 bytes by family).</summary>
    public const int ObjectiveZeroRun = 0x18;

    private OblivionPspQuestLayout()
    {
    }

    /// <summary>The 2006-11-21 family (Measured on its 5 quest resources).</summary>
    public static OblivionPspQuestLayout H10Quest236 { get; } = new()
    {
        Family = OblivionPspQuestFamily.H10Quest236,
        HeaderSize = 0x10,
        HeaderListPointer = null,
        HeaderStagePointer = 0x04,
        HeaderObjectivePointer = 0x08,
        HeaderQuestCount = 0x0C,
        HeaderListCount = null,
        HeaderStageCount = 0x0D,
        HeaderObjectiveCount = 0x0E,
        HeaderUnwritten = [0x0F],
        QuestSize = 236,
        QuestChildPointer = 0x48,
        QuestTitle = 0x4C,
        QuestDescription = 0x70,
        QuestIcon = 0x94,
        QuestZeroRunLength = 24,
        QuestStatusPointer = 0xE4,
        QuestElementCount = 0xE8,
        ObjectiveSize = 68,
        ObjectiveZeroRunLength = 40,
        ObjectiveType = 0x40
    };

    /// <summary>The family of 2007-1-11, 2007-1-31 and 2007-2-1 (Measured on 17 quest resources of each).</summary>
    public static OblivionPspQuestLayout H10Quest248 { get; } = new()
    {
        Family = OblivionPspQuestFamily.H10Quest248,
        HeaderSize = 0x10,
        HeaderListPointer = null,
        HeaderStagePointer = 0x04,
        HeaderObjectivePointer = 0x08,
        HeaderQuestCount = 0x0C,
        HeaderListCount = null,
        HeaderStageCount = 0x0D,
        HeaderObjectiveCount = 0x0E,
        HeaderUnwritten = [0x0F],
        QuestSize = 248,
        QuestChildPointer = 0x48,
        QuestTitle = 0x4C,
        QuestDescription = 0x70,
        QuestIcon = 0x94,
        QuestZeroRunLength = 36,
        QuestStatusPointer = 0xF0,
        QuestElementCount = 0xF4,
        ObjectiveSize = 88,
        ObjectiveZeroRunLength = 60,
        ObjectiveType = 0x54
    };

    /// <summary>The 2007-4-27 family (Measured on its 20 quest resources).</summary>
    public static OblivionPspQuestLayout H14 { get; } = new()
    {
        Family = OblivionPspQuestFamily.H14,
        HeaderSize = 0x14,
        HeaderListPointer = 0x04,
        HeaderStagePointer = 0x08,
        HeaderObjectivePointer = 0x0C,
        HeaderQuestCount = 0x10,
        HeaderListCount = 0x11,
        HeaderStageCount = 0x12,
        HeaderObjectiveCount = 0x13,
        HeaderUnwritten = [],
        QuestSize = 248,
        QuestChildPointer = 0xB4,
        QuestTitle = 0x48,
        QuestDescription = 0x6C,
        QuestIcon = 0x90,
        QuestZeroRunLength = 36,
        QuestStatusPointer = 0xF0,
        QuestElementCount = 0xF4,
        ObjectiveSize = 88,
        ObjectiveZeroRunLength = 60,
        ObjectiveType = 0x54
    };

    /// <summary>The family these tables belong to.</summary>
    public OblivionPspQuestFamily Family { get; private init; }

    /// <summary>The type header's length; the first header pointer names the block offset right after it.</summary>
    public int HeaderSize { get; private init; }

    /// <summary>The type header's pointer to the Stage list array (H14 only), or null.</summary>
    public int? HeaderListPointer { get; private init; }

    /// <summary>The type header's pointer to the Stage array.</summary>
    public int HeaderStagePointer { get; private init; }

    /// <summary>The type header's pointer to the Objective array.</summary>
    public int HeaderObjectivePointer { get; private init; }

    /// <summary>The type header's Quest count byte.</summary>
    public int HeaderQuestCount { get; private init; }

    /// <summary>The type header's Stage list count byte (H14 only), or null.</summary>
    public int? HeaderListCount { get; private init; }

    /// <summary>The type header's Stage count byte.</summary>
    public int HeaderStageCount { get; private init; }

    /// <summary>The type header's Objective count byte.</summary>
    public int HeaderObjectiveCount { get; private init; }

    /// <summary>The type header bytes that every measured resource leaves unwritten (0xCD).</summary>
    public IReadOnlyList<int> HeaderUnwritten { get; private init; } = [];

    /// <summary>The number of pointers the type header begins with (3, or 4 in H14).</summary>
    public int HeaderPointerCount => HeaderListPointer is null ? 3 : 4;

    /// <summary>Whether a Quest owns Stage lists (H14) rather than Stages.</summary>
    public bool HasStageLists => HeaderListPointer is not null;

    /// <summary>The Quest record's length.</summary>
    public int QuestSize { get; private init; }

    /// <summary>The Quest's pointer to its Stages (H10 families, +0x48) or to its Stage list (H14, +0xB4).</summary>
    public int QuestChildPointer { get; private init; }

    /// <summary>The Quest's hashed title: a string-database key and its id name.</summary>
    public int QuestTitle { get; private init; }

    /// <summary>The Quest's hashed description: a key and its id name, or hash 0.</summary>
    public int QuestDescription { get; private init; }

    /// <summary>The Quest's hashed icon name.</summary>
    public int QuestIcon { get; private init; }

    /// <summary>The length of the run at <see cref="QuestZeroRun" />.</summary>
    public int QuestZeroRunLength { get; private init; }

    /// <summary>The Quest's pointer to its status bytes.</summary>
    public int QuestStatusPointer { get; private init; }

    /// <summary>The Quest's element count byte; the three bytes after it are left unwritten (0xCD).</summary>
    public int QuestElementCount { get; private init; }

    /// <summary>The Objective record's length.</summary>
    public int ObjectiveSize { get; private init; }

    /// <summary>The length of the run at <see cref="ObjectiveZeroRun" />.</summary>
    public int ObjectiveZeroRunLength { get; private init; }

    /// <summary>The Objective's type byte; the element number follows it, then two unwritten bytes (0xCD).</summary>
    public int ObjectiveType { get; private init; }

    /// <summary>The Objective's element number byte.</summary>
    public int ObjectiveElement => ObjectiveType + 1;

    /// <summary>The tables of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>Its tables.</returns>
    public static OblivionPspQuestLayout For(OblivionPspQuestFamily family)
    {
        return family switch
        {
            OblivionPspQuestFamily.H10Quest236 => H10Quest236,
            OblivionPspQuestFamily.H10Quest248 => H10Quest248,
            OblivionPspQuestFamily.H14 => H14,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown quest family.")
        };
    }
}
