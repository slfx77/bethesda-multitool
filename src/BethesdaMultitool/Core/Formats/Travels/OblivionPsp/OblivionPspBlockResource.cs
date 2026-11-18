using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The block container of an Oblivion PSP pack resource: the payload of an <c>rwID_CONVERSATION</c>,
///     <c>rwID_QUESTS</c>, <c>rwID_ITEMS</c>, <c>rwID_RULES</c> or <c>rwID_ICONS</c> wrapper, read strictly. Every word is
///     LITTLE-endian (the PSP is little-endian, unlike the big-endian J2ME titles of the same family).
/// </summary>
/// <remarks>
///     <code>
///     +0x00          u32 type word          0x1100 conversation, 0x1108 quests, 0x1101 items, 0x1104 rules, 0x1400 icons
///     +0x04          u32 L                  the payload's length
///     +0x08          u32                    2 on every measured resource (meaning Open)
///     +0x0C          u32                    0xFFFF on every measured resource (meaning Open)
///     +0x10          u32                    1 on every measured resource (meaning Open)
///     +0x14          u32 B                  the block's length
///     +0x18          B bytes                the block: a type header, record arrays, status bytes, a pool of C strings
///     +0x18 + B      u32 N                  the number of fixup pairs
///     then           N x (u32, u32)         field offset and target offset, both from the block's start;
///                                           a target of 0xFFFFFFFF is a null pointer
///     then           8 bytes                0xFF x 8
///     L == 0x18 + B + 4 + 8N + 8
///     </code>
///     <para>
///         Measured (the layout studies of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///         conversation and quest resources"): this form, with L equal to the sum of its parts and the eight 0xFF, holds on
///         all 229 conversation and quest resources of the five builds that have them, and on the item, rule and icon
///         resources of the same builds (one of each per build; no icons in 2006-11-21). The type header differs by type
///         (a conversation's or a quest's begins with its array pointers; an item, rule or icon resource's is 8 bytes, a
///         u16 count, two unwritten bytes and one array pointer), so nothing here reads a type header: each type's reader
///         checks its own type word and header.
///     </para>
///     <para>
///         Read (the program reading of the 2007-1-31 boot file): the loader reads two words and discards them, then the
///         block length and the block, checks none of the words 2, 0xFFFF and 1, and applies the pairs in place without
///         a check, leaving a field whose target is 0xFFFFFFFF as stored. Inferred there: the type word, L and the word
///         at +0x08 are a chunk header consumed before the loader, so the two discarded words are the 0xFFFF at +0x0C
///         and the 1 at +0x10 (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest
///         resources"). So a word other than the
///         measured one is a NOTE here, not a refusal, and so is a stored word that disagrees with its pair (a null pair's
///         stored word left in place is the loader's own behavior). What the reader refuses is a form it cannot read: a
///         length, a count, an end mark or a pair that does not fit (<see cref="TryRead(ReadOnlySpan{byte}, int, out string)" />).
///     </para>
///     <para>
///         The payload handed over must be exactly the wrapper's <see cref="OblivionPspResourceWrapper.PayloadLength" />
///         bytes, the slack after it stripped (the strict wrapper accepts only 0 to 3 bytes of 'X' there). Measured: the
///         wrapper's length word equals L on 229 of 229 conversation and quest resources; whether it does on the item,
///         rule and icon resources is not measured. A payload whose L is not its length is refused with both numbers.
///     </para>
/// </remarks>
internal sealed class OblivionPspBlockResource
{
    /// <summary>Bytes before the block: six words.</summary>
    public const int HeaderLength = 0x18;

    /// <summary>Bytes of the end mark after the fixup pairs.</summary>
    public const int EndMarkLength = 8;

    /// <summary>The smallest container: the header, an empty block, a count of 0 and the end mark.</summary>
    public const int MinimumPayloadBytes = 0x24;

    /// <summary>
    ///     The largest payload read: 1 MiB. Measured: the largest is 81,837 bytes (the 2007-4-27 items), 13,828 among the
    ///     conversations (2006-11-21).
    /// </summary>
    public const int MaximumPayloadBytes = 1024 * 1024;

    /// <summary>The word at +0x08 on every measured resource.</summary>
    public const uint MeasuredWord08 = 2u;

    /// <summary>The word at +0x0C on every measured resource.</summary>
    public const uint MeasuredWord0C = 0xFFFFu;

    /// <summary>The word at +0x10 on every measured resource.</summary>
    public const uint MeasuredWord10 = 1u;

    /// <summary>The stored target of a null pointer.</summary>
    public const uint NullTarget = 0xFFFFFFFFu;

    private const byte EndMarkByte = 0xFF;

    private const int PairLength = 8;

    private readonly Dictionary<int, OblivionPspBlockFixup> _byField;

    private OblivionPspBlockResource(uint typeWord, int declaredLength, uint word08, uint word0C, uint word10,
        byte[] block, OblivionPspBlockFixup[] fixups, Dictionary<int, OblivionPspBlockFixup> byField, List<string> notes)
    {
        TypeWord = typeWord;
        DeclaredLength = declaredLength;
        Word08 = word08;
        Word0C = word0C;
        Word10 = word10;
        BlockLength = block.Length;
        Block = block;
        Fixups = Array.AsReadOnly(fixups);
        _byField = byField;
        Notes = notes.AsReadOnly();
    }

    /// <summary>The type word at +0x00, as stored; each type's reader checks its own.</summary>
    public uint TypeWord { get; }

    /// <summary>L, the word at +0x04: the payload's length.</summary>
    public int DeclaredLength { get; }

    /// <summary>The word at +0x08, as stored.</summary>
    public uint Word08 { get; }

    /// <summary>The word at +0x0C, as stored.</summary>
    public uint Word0C { get; }

    /// <summary>The word at +0x10, as stored.</summary>
    public uint Word10 { get; }

    /// <summary>B, the block's length in bytes.</summary>
    public int BlockLength { get; }

    /// <summary>A copy of the block's bytes; every block offset of a fixup counts from its first byte.</summary>
    public ReadOnlyMemory<byte> Block { get; }

    /// <summary>The fixup pairs in stored order (the order carries no meaning: readers use the pairs).</summary>
    public IReadOnlyList<OblivionPspBlockFixup> Fixups { get; }

    /// <summary>
    ///     The container's value findings, read and never refused: a word at +0x08, +0x0C or +0x10 other than the measured
    ///     one; a null pair whose stored word is not 0; a set pair whose stored word is 0 (neither occurs in retail).
    /// </summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>The pair of a pointer field.</summary>
    /// <param name="fieldOffset">The field's block offset.</param>
    /// <param name="fixup">The pair, when there is one.</param>
    /// <returns>Whether the table names the field.</returns>
    public bool TryGetFixup(int fieldOffset, out OblivionPspBlockFixup fixup)
    {
        return _byField.TryGetValue(fieldOffset, out fixup);
    }

    /// <summary>Reads a container (see the type remarks) under <see cref="MaximumPayloadBytes" />.</summary>
    /// <param name="payload">Exactly the wrapper's payload, its slack stripped.</param>
    /// <param name="error">Why the payload is not a container, or null.</param>
    /// <returns>The container, or null.</returns>
    public static OblivionPspBlockResource? TryRead(ReadOnlySpan<byte> payload, out string? error)
    {
        return TryRead(payload, MaximumPayloadBytes, out error);
    }

    /// <summary>
    ///     Reads a container under a given size bound (tests). Refusals, in this order: a payload under 0x24 bytes or over
    ///     the bound; L not the payload's length; B leaving no room for N and the end mark, or N not closing L; an end mark
    ///     that is not eight 0xFF; then, pair by pair in stored order, a field offset that is not a multiple of 4, whose
    ///     four bytes leave the block or that occurs twice, and a target that is neither 0xFFFFFFFF nor below B.
    /// </summary>
    /// <param name="payload">Exactly the wrapper's payload, its slack stripped.</param>
    /// <param name="maximumPayloadBytes">The largest payload read; at least <see cref="MinimumPayloadBytes" />.</param>
    /// <param name="error">Why the payload is not a container, or null.</param>
    /// <returns>The container, or null.</returns>
    internal static OblivionPspBlockResource? TryRead(ReadOnlySpan<byte> payload, int maximumPayloadBytes,
        out string? error)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumPayloadBytes, MinimumPayloadBytes);
        if (payload.Length < MinimumPayloadBytes || payload.Length > maximumPayloadBytes)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {payload.Length}-byte payload is no block resource: one holds {MinimumPayloadBytes} to {maximumPayloadBytes} bytes.");
            return null;
        }

        var declared = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x04..]);
        if (declared != (uint)payload.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The length L at +0x04 is {declared}; the payload holds {payload.Length} bytes.");
            return null;
        }

        var typeWord = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        var word08 = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x08..]);
        var word0C = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x0C..]);
        var word10 = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x10..]);
        var blockLength = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x14..]);

        // 64-bit arithmetic: B is any u32 here.
        var countOffset = HeaderLength + (long)blockLength;
        if (countOffset + sizeof(uint) > payload.Length - EndMarkLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The block length B at +0x14 is {blockLength}: the fixup count and the 8-byte end mark do not fit after it in {payload.Length} bytes.");
            return null;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(payload[(int)countOffset..]);
        var closing = countOffset + sizeof(uint) + (long)PairLength * count + EndMarkLength;
        if (closing != payload.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The fixup count N at +0x{countOffset:X} is {count}: 0x18 + B + 4 + 8N + 8 is {closing}, not L = {payload.Length}.");
            return null;
        }

        var endMark = payload[^EndMarkLength..];
        if (endMark.IndexOfAnyExcept(EndMarkByte) >= 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The 8 bytes before L, at +0x{payload.Length - EndMarkLength:X}, are {HexBytes(endMark)}, not eight 0xFF.");
            return null;
        }

        // N is at most (L - 0x24) / 8 here, so the pair arrays are bounded by the payload.
        var block = payload.Slice(HeaderLength, (int)blockLength);
        var table = payload.Slice((int)countOffset + sizeof(uint), PairLength * (int)count);
        var fixups = new OblivionPspBlockFixup[count];
        var byField = new Dictionary<int, OblivionPspBlockFixup>((int)count);
        var notes = new List<string>();
        NoteWord(notes, 0x08, word08, MeasuredWord08, false);
        NoteWord(notes, 0x0C, word0C, MeasuredWord0C, true);
        NoteWord(notes, 0x10, word10, MeasuredWord10, false);

        // Bound: N pairs, one pass.
        for (var index = 0; index < fixups.Length; index++)
        {
            var field = BinaryPrimitives.ReadUInt32LittleEndian(table[(index * PairLength)..]);
            var target = BinaryPrimitives.ReadUInt32LittleEndian(table[(index * PairLength + sizeof(uint))..]);
            error = PairRefusal(index, field, target, blockLength, byField);
            if (error is not null)
            {
                return null;
            }

            var fieldOffset = (int)field;
            var stored = BinaryPrimitives.ReadUInt32LittleEndian(block[fieldOffset..]);
            int? targetOffset = target == NullTarget ? null : (int)target;
            if (targetOffset is null && stored != 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"The null fixup at field 0x{fieldOffset:X} keeps the stored word 0x{stored:X8}; every measured null pair holds 0."));
            }
            else if (targetOffset is not null && stored == 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"The fixup at field 0x{fieldOffset:X} names 0x{target:X} and its stored word is 0; every measured set pair holds the build tool's address."));
            }

            var fixup = new OblivionPspBlockFixup(fieldOffset, targetOffset, stored);
            fixups[index] = fixup;
            byField.Add(fieldOffset, fixup);
        }

        error = null;
        return new OblivionPspBlockResource(typeWord, (int)declared, word08, word0C, word10, block.ToArray(), fixups,
            byField, notes);
    }

    /// <summary>Bytes as two hex digits each, separated by spaces (<c>FF FF FE</c>).</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text.</returns>
    internal static string HexBytes(ReadOnlySpan<byte> bytes)
    {
        var builder = new StringBuilder(bytes.Length * 3);
        foreach (var value in bytes)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(value.ToString("X2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    /// <summary>Why a pair is refused (a field offset not a multiple of 4, outside the block or met twice; a target past B), or null.</summary>
    private static string? PairRefusal(int index, uint field, uint target, uint blockLength,
        Dictionary<int, OblivionPspBlockFixup> byField)
    {
        if (field % sizeof(uint) != 0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Fixup {index} names the field offset 0x{field:X}, which is not a multiple of 4.");
        }

        if ((long)field + sizeof(uint) > blockLength)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Fixup {index} names the field offset 0x{field:X}, whose four bytes leave the {blockLength}-byte block.");
        }

        if (byField.ContainsKey((int)field))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Fixup {index} names the field offset 0x{field:X} a second time.");
        }

        if (target != NullTarget && target >= blockLength)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Fixup {index} at field 0x{field:X} names the target 0x{target:X}, neither 0xFFFFFFFF nor inside the {blockLength}-byte block.");
        }

        return null;
    }

    /// <summary>Adds a note when a header word is not the measured one.</summary>
    private static void NoteWord(List<string> notes, int offset, uint value, uint measured, bool hex)
    {
        if (value == measured)
        {
            return;
        }

        if (hex)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"The word at +0x{offset:X2} is 0x{value:X}; every measured resource holds 0x{measured:X}."));
        }
        else
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"The word at +0x{offset:X2} is {value}; every measured resource holds {measured}."));
        }
    }
}
