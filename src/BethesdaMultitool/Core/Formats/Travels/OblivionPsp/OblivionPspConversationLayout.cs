namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The record tables of one <see cref="OblivionPspConversationFamily" />: the type header (its length, its array
///     pointers, the width and place of its counts), each record's length and the offset of each field inside the record,
///     the 0xCD fill runs and the pointer fields. Offsets count from the record's first byte; every word is
///     little-endian. <see cref="None" /> marks a field the family does not store.
/// </summary>
/// <remarks>
///     <para>
///         Measured (the conversation layout study of 2026-11-17, on every conversation resource of the five builds that
///         hold them; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"):
///     </para>
///     <code>
///     record         H28 (2006-11-21)               H1C (2007-1-11 to 2007-2-1)    H24 (2007-4-27)
///     type header    0x28: 5 ptr, 5 u32 counts      0x1C: 5 ptr, 5 count bytes     0x24: 7 ptr, 6 count bytes
///     Conversation   44: +0 ptr States, +4 hash,    52: as H28, +0x2C ptr status,  52: as H1C
///                    +8 name[32], +0x28 start,      +0x30 element count
///                    +0x29 State count
///     State          20: +0 ptr Lines, +4 ptr       20: +0 ptr Lines, +4 ptr       24: +0 ptr Block, +4 ptr group,
///                    group, +8 Line count, +9       group, +8 number, +9 next,     +8 number, +9 next, +0xA 0xFF,
///                    group count, +0xC u32 word,    +0xA Line count, +0xB group    +0xB Block count, +0xC group
///                    +0x10 0, +0x11 0, +0x12        count, +0xC u32 word, +0x10    count, +0x10 u32 word, +0x14
///                    number, +0x13 next             0, +0x11 0, +0x12 element      element
///     Block          none                           none                           8: +0 ptr Lines, +4 0, +5 Line
///                                                                                  count, +7 element
///     Line           140: +0 key, +4 id name[32],   140: as H28 to +0x87, +0x88    44: +0 key, +4 id name[32],
///                    +0x24 36 zero, +0x48 text[32], target, +0x89 element          +0x24 ptr Actions, +0x28 Action
///                    +0x68 text[32], +0x88 u32 0                                   count, +0x29 target, +0x2A element
///     Choice group   8: +0 ptr Choices, +4 0, +5    8: as H28, +6 element          8: as H1C
///                    count
///     Choice         148: the Line to +0x8B, +0x8C  140: the H1C Line record       80: +0 ptr own Conversation, +4
///                    target, +0x90 u32 1            (+0x88 the target)             key, +8 id name[32], +0x28 ptr
///                                                                                  Actions, +0x2C Action count, +0x2D
///                                                                                  tag[32], +0x4D target, +0x4E element
///     Action         inline (+0x48, +0x68)          inline                         64: +0 text[32], +0x20 text[32]
///     </code>
///     <para>
///         Every byte the build tool never wrote is 0xCD (<see cref="HeaderFill" /> and the other fill lists). The
///         pointer fields are exactly the fields the container's fixup pairs name, null ones included (Measured on all
///         229 conversation and quest resources).
///     </para>
/// </remarks>
internal sealed class OblivionPspConversationLayout
{
    /// <summary>A field the family does not store.</summary>
    public const int None = -1;

    /// <summary>The bytes of a fixed text buffer: a name, an action text, a tag.</summary>
    public const int TextLength = 32;

    /// <summary>The bytes of the zero run at +0x24 of an H28 or H1C Line and Choice.</summary>
    public const int ZeroRunLength = 36;

    /// <summary>The 2006-11-21 family.</summary>
    public static OblivionPspConversationLayout H28 { get; } = new()
    {
        Family = OblivionPspConversationFamily.H28,
        HeaderLength = 0x28,
        HeaderPointerCount = 5,
        CountWidth = 4,
        ConversationPointer = 0x00,
        StatePointer = 0x04,
        BlockPointer = None,
        LinePointer = 0x08,
        GroupPointer = 0x0C,
        ChoicePointer = 0x10,
        ActionPointer = None,
        ConversationCount = 0x14,
        StateCount = 0x18,
        BlockCount = None,
        LineCount = 0x1C,
        GroupCount = 0x20,
        ChoiceCount = 0x24,
        HeaderFill = [],
        ConversationLength = 44,
        ConversationStatusPointer = None,
        ConversationElementCount = None,
        ConversationFill = [(0x2A, 2)],
        StateLength = 20,
        StateLinePointer = 0x00,
        StateBlockPointer = None,
        StateGroupPointer = 0x04,
        StateNumber = 0x12,
        StateNext = 0x13,
        StateLineCount = 0x08,
        StateBlockCount = None,
        StateGroupCount = 0x09,
        StateWord = 0x0C,
        StateElement = None,
        StateByteAt0A = None,
        StateZeroBytes = [0x10, 0x11],
        StateFill = [(0x0A, 2)],
        BlockLength = 0,
        LineLength = 140,
        LineActionPointer = None,
        LineActionCount = None,
        LineTarget = None,
        LineElement = None,
        LineInlineText = 0x48,
        LineInlineSecondText = 0x68,
        LineZeroRun = 0x24,
        LineWordAt88 = 0x88,
        LineFill = [],
        GroupLength = 8,
        GroupElement = None,
        GroupFill = [(0x06, 2)],
        ChoiceLength = 148,
        ChoiceOwnerPointer = None,
        ChoiceKey = 0x00,
        ChoiceIdName = 0x04,
        ChoiceZeroRun = 0x24,
        ChoiceInlineText = 0x48,
        ChoiceInlineSecondText = 0x68,
        ChoiceWordAt88 = 0x88,
        ChoiceActionPointer = None,
        ChoiceActionCount = None,
        ChoiceTag = None,
        ChoiceTarget = 0x8C,
        ChoiceElement = None,
        ChoiceWordAt90 = 0x90,
        ChoiceFill = [(0x8D, 3)],
        ActionLength = 0
    };

    /// <summary>The 2007-1-11, 2007-1-31 and 2007-2-1 family.</summary>
    public static OblivionPspConversationLayout H1C { get; } = new()
    {
        Family = OblivionPspConversationFamily.H1C,
        HeaderLength = 0x1C,
        HeaderPointerCount = 5,
        CountWidth = 1,
        ConversationPointer = 0x00,
        StatePointer = 0x04,
        BlockPointer = None,
        LinePointer = 0x08,
        GroupPointer = 0x0C,
        ChoicePointer = 0x10,
        ActionPointer = None,
        ConversationCount = 0x14,
        StateCount = 0x15,
        BlockCount = None,
        LineCount = 0x16,
        GroupCount = 0x17,
        ChoiceCount = 0x18,
        HeaderFill = [(0x19, 3)],
        ConversationLength = 52,
        ConversationStatusPointer = 0x2C,
        ConversationElementCount = 0x30,
        ConversationFill = [(0x2A, 2), (0x31, 3)],
        StateLength = 20,
        StateLinePointer = 0x00,
        StateBlockPointer = None,
        StateGroupPointer = 0x04,
        StateNumber = 0x08,
        StateNext = 0x09,
        StateLineCount = 0x0A,
        StateBlockCount = None,
        StateGroupCount = 0x0B,
        StateWord = 0x0C,
        StateElement = 0x12,
        StateByteAt0A = None,
        StateZeroBytes = [0x10, 0x11],
        StateFill = [(0x13, 1)],
        BlockLength = 0,
        LineLength = 140,
        LineActionPointer = None,
        LineActionCount = None,
        LineTarget = 0x88,
        LineElement = 0x89,
        LineInlineText = 0x48,
        LineInlineSecondText = 0x68,
        LineZeroRun = 0x24,
        LineWordAt88 = None,
        LineFill = [(0x8A, 2)],
        GroupLength = 8,
        GroupElement = 0x06,
        GroupFill = [(0x07, 1)],
        ChoiceLength = 140,
        ChoiceOwnerPointer = None,
        ChoiceKey = 0x00,
        ChoiceIdName = 0x04,
        ChoiceZeroRun = 0x24,
        ChoiceInlineText = 0x48,
        ChoiceInlineSecondText = 0x68,
        ChoiceWordAt88 = None,
        ChoiceActionPointer = None,
        ChoiceActionCount = None,
        ChoiceTag = None,
        ChoiceTarget = 0x88,
        ChoiceElement = 0x89,
        ChoiceWordAt90 = None,
        ChoiceFill = [(0x8A, 2)],
        ActionLength = 0
    };

    /// <summary>The 2007-4-27 family.</summary>
    public static OblivionPspConversationLayout H24 { get; } = new()
    {
        Family = OblivionPspConversationFamily.H24,
        HeaderLength = 0x24,
        HeaderPointerCount = 7,
        CountWidth = 1,
        ConversationPointer = 0x00,
        StatePointer = 0x04,
        BlockPointer = 0x08,
        LinePointer = 0x0C,
        GroupPointer = 0x10,
        ChoicePointer = 0x14,
        ActionPointer = 0x18,
        ConversationCount = 0x1C,
        StateCount = 0x1D,
        BlockCount = 0x1E,
        LineCount = 0x1F,
        GroupCount = 0x20,
        ChoiceCount = 0x21,
        HeaderFill = [(0x22, 2)],
        ConversationLength = 52,
        ConversationStatusPointer = 0x2C,
        ConversationElementCount = 0x30,
        ConversationFill = [(0x2A, 2), (0x31, 3)],
        StateLength = 24,
        StateLinePointer = None,
        StateBlockPointer = 0x00,
        StateGroupPointer = 0x04,
        StateNumber = 0x08,
        StateNext = 0x09,
        StateLineCount = None,
        StateBlockCount = 0x0B,
        StateGroupCount = 0x0C,
        StateWord = 0x10,
        StateElement = 0x14,
        StateByteAt0A = 0x0A,
        StateZeroBytes = [],
        StateFill = [(0x0D, 3), (0x15, 3)],
        BlockLength = 8,
        LineLength = 44,
        LineActionPointer = 0x24,
        LineActionCount = 0x28,
        LineTarget = 0x29,
        LineElement = 0x2A,
        LineInlineText = None,
        LineInlineSecondText = None,
        LineZeroRun = None,
        LineWordAt88 = None,
        LineFill = [(0x2B, 1)],
        GroupLength = 8,
        GroupElement = 0x06,
        GroupFill = [(0x07, 1)],
        ChoiceLength = 80,
        ChoiceOwnerPointer = 0x00,
        ChoiceKey = 0x04,
        ChoiceIdName = 0x08,
        ChoiceZeroRun = None,
        ChoiceInlineText = None,
        ChoiceInlineSecondText = None,
        ChoiceWordAt88 = None,
        ChoiceActionPointer = 0x28,
        ChoiceActionCount = 0x2C,
        ChoiceTag = 0x2D,
        ChoiceTarget = 0x4D,
        ChoiceElement = 0x4E,
        ChoiceWordAt90 = None,
        ChoiceFill = [(0x4F, 1)],
        ActionLength = 64
    };

    /// <summary>The family these tables describe.</summary>
    public required OblivionPspConversationFamily Family { get; init; }

    /// <summary>The type header's length: the target of the fixup pair at block offset 0.</summary>
    public required int HeaderLength { get; init; }

    /// <summary>The type header's pointers, from block offset 0 in steps of 4 (5 or 7).</summary>
    public required int HeaderPointerCount { get; init; }

    /// <summary>The bytes of one header count: 4 (u32, H28) or 1.</summary>
    public required int CountWidth { get; init; }

    /// <summary>The header pointer of the Conversation array.</summary>
    public required int ConversationPointer { get; init; }

    /// <summary>The header pointer of the State array.</summary>
    public required int StatePointer { get; init; }

    /// <summary>The header pointer of the Block array (H24), or <see cref="None" />.</summary>
    public required int BlockPointer { get; init; }

    /// <summary>The header pointer of the Line array.</summary>
    public required int LinePointer { get; init; }

    /// <summary>The header pointer of the Choice group array.</summary>
    public required int GroupPointer { get; init; }

    /// <summary>The header pointer of the Choice array.</summary>
    public required int ChoicePointer { get; init; }

    /// <summary>The header pointer of the Action array (H24; it has no count), or <see cref="None" />.</summary>
    public required int ActionPointer { get; init; }

    /// <summary>The header count of Conversations.</summary>
    public required int ConversationCount { get; init; }

    /// <summary>The header count of States.</summary>
    public required int StateCount { get; init; }

    /// <summary>The header count of Blocks (H24), or <see cref="None" />.</summary>
    public required int BlockCount { get; init; }

    /// <summary>The header count of Lines.</summary>
    public required int LineCount { get; init; }

    /// <summary>The header count of Choice groups.</summary>
    public required int GroupCount { get; init; }

    /// <summary>The header count of Choices.</summary>
    public required int ChoiceCount { get; init; }

    /// <summary>The 0xCD runs of the type header (offset, length).</summary>
    public required IReadOnlyList<(int Offset, int Length)> HeaderFill { get; init; }

    /// <summary>A Conversation record's length.</summary>
    public required int ConversationLength { get; init; }

    /// <summary>The Conversation's status pointer (H1C, H24), or <see cref="None" />.</summary>
    public required int ConversationStatusPointer { get; init; }

    /// <summary>The Conversation's element count byte (H1C, H24), or <see cref="None" />.</summary>
    public required int ConversationElementCount { get; init; }

    /// <summary>The 0xCD runs of a Conversation.</summary>
    public required IReadOnlyList<(int Offset, int Length)> ConversationFill { get; init; }

    /// <summary>A State record's length.</summary>
    public required int StateLength { get; init; }

    /// <summary>The State's pointer to its first Line (H28, H1C), or <see cref="None" />.</summary>
    public required int StateLinePointer { get; init; }

    /// <summary>The State's pointer to its Block (H24), or <see cref="None" />.</summary>
    public required int StateBlockPointer { get; init; }

    /// <summary>The State's pointer to its Choice group.</summary>
    public required int StateGroupPointer { get; init; }

    /// <summary>The State's number byte.</summary>
    public required int StateNumber { get; init; }

    /// <summary>The State's next byte.</summary>
    public required int StateNext { get; init; }

    /// <summary>The State's Line count (H28, H1C), or <see cref="None" />.</summary>
    public required int StateLineCount { get; init; }

    /// <summary>The State's Block count (H24), or <see cref="None" />.</summary>
    public required int StateBlockCount { get; init; }

    /// <summary>The State's Choice group count.</summary>
    public required int StateGroupCount { get; init; }

    /// <summary>The State's u32 word (0 or 1 in retail; meaning not read).</summary>
    public required int StateWord { get; init; }

    /// <summary>The State's element number (H1C, H24), or <see cref="None" />.</summary>
    public required int StateElement { get; init; }

    /// <summary>The State's byte at +0x0A (H24; 0xFF in retail), or <see cref="None" />.</summary>
    public required int StateByteAt0A { get; init; }

    /// <summary>The State's single bytes that are 0 in retail (+0x10 and +0x11 of H28 and H1C).</summary>
    public required IReadOnlyList<int> StateZeroBytes { get; init; }

    /// <summary>The 0xCD runs of a State.</summary>
    public required IReadOnlyList<(int Offset, int Length)> StateFill { get; init; }

    /// <summary>A Block record's length (H24; 0 where there is none). Its fields: +0 ptr Lines, +4 0, +5 count, +6 0xCD, +7 element.</summary>
    public required int BlockLength { get; init; }

    /// <summary>A Line record's length.</summary>
    public required int LineLength { get; init; }

    /// <summary>The Line's pointer to its first Action (H24), or <see cref="None" />.</summary>
    public required int LineActionPointer { get; init; }

    /// <summary>The Line's Action count (H24), or <see cref="None" />.</summary>
    public required int LineActionCount { get; init; }

    /// <summary>The Line's target byte (H1C, H24), or <see cref="None" />.</summary>
    public required int LineTarget { get; init; }

    /// <summary>The Line's element number (H1C, H24), or <see cref="None" />.</summary>
    public required int LineElement { get; init; }

    /// <summary>The Line's inline action text (H28, H1C), or <see cref="None" />.</summary>
    public required int LineInlineText { get; init; }

    /// <summary>The Line's inline second text (H28, H1C), or <see cref="None" />.</summary>
    public required int LineInlineSecondText { get; init; }

    /// <summary>The Line's 36-byte zero run (H28, H1C), or <see cref="None" />.</summary>
    public required int LineZeroRun { get; init; }

    /// <summary>The Line's u32 at +0x88 (H28; 0 in retail), or <see cref="None" />.</summary>
    public required int LineWordAt88 { get; init; }

    /// <summary>The 0xCD runs of a Line.</summary>
    public required IReadOnlyList<(int Offset, int Length)> LineFill { get; init; }

    /// <summary>A Choice group record's length. Its fields: +0 ptr Choices, +4 0, +5 count.</summary>
    public required int GroupLength { get; init; }

    /// <summary>The group's element number (H1C, H24), or <see cref="None" />.</summary>
    public required int GroupElement { get; init; }

    /// <summary>The 0xCD runs of a Choice group.</summary>
    public required IReadOnlyList<(int Offset, int Length)> GroupFill { get; init; }

    /// <summary>A Choice record's length.</summary>
    public required int ChoiceLength { get; init; }

    /// <summary>The Choice's pointer to its Conversation (H24), or <see cref="None" />.</summary>
    public required int ChoiceOwnerPointer { get; init; }

    /// <summary>The Choice's string key.</summary>
    public required int ChoiceKey { get; init; }

    /// <summary>The Choice's id name buffer.</summary>
    public required int ChoiceIdName { get; init; }

    /// <summary>The Choice's 36-byte zero run (H28, H1C), or <see cref="None" />.</summary>
    public required int ChoiceZeroRun { get; init; }

    /// <summary>The Choice's inline action text (H28, H1C), or <see cref="None" />.</summary>
    public required int ChoiceInlineText { get; init; }

    /// <summary>The Choice's inline second text (H28, H1C), or <see cref="None" />.</summary>
    public required int ChoiceInlineSecondText { get; init; }

    /// <summary>The Choice's u32 at +0x88 (H28; 0 in retail), or <see cref="None" />.</summary>
    public required int ChoiceWordAt88 { get; init; }

    /// <summary>The Choice's pointer to its first Action (H24), or <see cref="None" />.</summary>
    public required int ChoiceActionPointer { get; init; }

    /// <summary>The Choice's Action count (H24), or <see cref="None" />.</summary>
    public required int ChoiceActionCount { get; init; }

    /// <summary>The Choice's tag buffer (H24), or <see cref="None" />.</summary>
    public required int ChoiceTag { get; init; }

    /// <summary>The Choice's target byte.</summary>
    public required int ChoiceTarget { get; init; }

    /// <summary>The Choice's element number (H1C, H24), or <see cref="None" />.</summary>
    public required int ChoiceElement { get; init; }

    /// <summary>The Choice's u32 at +0x90 (H28; 1 in retail), or <see cref="None" />.</summary>
    public required int ChoiceWordAt90 { get; init; }

    /// <summary>The 0xCD runs of a Choice.</summary>
    public required IReadOnlyList<(int Offset, int Length)> ChoiceFill { get; init; }

    /// <summary>An Action record's length (H24: +0 text[32], +0x20 second text[32]; 0 where actions are inline).</summary>
    public required int ActionLength { get; init; }

    /// <summary>The tables of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>Its tables.</returns>
    public static OblivionPspConversationLayout For(OblivionPspConversationFamily family)
    {
        return family switch
        {
            OblivionPspConversationFamily.H28 => H28,
            OblivionPspConversationFamily.H1C => H1C,
            OblivionPspConversationFamily.H24 => H24,
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown conversation family.")
        };
    }

    /// <summary>The family whose type header is this long (0x28, 0x1C or 0x24), or null.</summary>
    /// <param name="headerLength">The target of the fixup pair at block offset 0.</param>
    /// <returns>The tables, or null for any other length.</returns>
    public static OblivionPspConversationLayout? ForHeaderLength(int headerLength)
    {
        return headerLength switch
        {
            0x28 => H28,
            0x1C => H1C,
            0x24 => H24,
            _ => null
        };
    }
}
