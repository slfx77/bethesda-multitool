using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Esm.Subrecords;

/// <summary>
///     Decodes a <c>MODS</c> ("Alternate Textures") subrecord payload into its
///     <see cref="AlternateTextureEntry" /> list. Wire format (xEdit
///     <c>
///         wbArrayS(MODS, …,
///         wbAlternateTexture, -1)
///     </c>
///     ): a <c>u32</c> count, then per entry a length-prefixed
///     3D name (<c>u32 length</c> + ASCII bytes), a <c>u32</c> TXST FormID, and an <c>s32</c>
///     3D index. <c>MO2S</c> to <c>MO5S</c> and <c>DMDS</c> share the layout.
///     <para>
///         Byte order: only the count follows the record. On an Xbox 360 master (Fallout 3, New Vegas, Skyrim) the
///         count is big-endian while every entry field (name length, FormID, index) stays little-endian, as on PC.
///         Measured 2026-10-22 over the whole family against each master's PC twin: the count is big-endian on 2,492
///         of 2,492 Skyrim, 532 of 532 New Vegas and 328 of 328 Fallout 3 subrecords, and that reading tiles every one
///         of them exactly, while an all-big-endian or an all-little-endian reading tiles none. The Xbox 360 converter
///         swaps only the count for the same reason (SubrecordSchemaRegistry: MODS, MO2S, MO3S, MO4S).
///     </para>
///     <para>
///         Entries come back in STORED order. The Fallout 3 and New Vegas Xbox 360 masters store many lists in the
///         reverse of the PC order (the same entries reversed in 140 of 328 Fallout 3 and 300 of 532 New Vegas
///         subrecords; Skyrim keeps the PC order), and nothing here reorders them: a reader keeps the source's values.
///     </para>
///     <para>
///         Defensive against truncation: parsing stops early and returns whatever entries fully
///         decoded rather than throwing, matching the tolerant style of the typed handlers.
///     </para>
/// </summary>
public static class AlternateTextureParser
{
    /// <summary>
    ///     Parses a <c>MODS</c> payload. Returns an empty list for empty / malformed / count-zero data.
    /// </summary>
    /// <param name="mods">The subrecord payload.</param>
    /// <param name="isBigEndian">
    ///     Whether the record is big-endian (an Xbox 360 master). It decides the count's byte order only.
    /// </param>
    public static List<AlternateTextureEntry> Parse(ReadOnlySpan<byte> mods, bool isBigEndian)
    {
        _ = ParseCore(mods, isBigEndian, out var result);
        return result;
    }

    /// <summary>Decodes alternate textures only when the complete payload matches its declared entry count.</summary>
    /// <param name="mods">Borrowed subrecord bytes; the method neither changes nor retains them.</param>
    /// <param name="isBigEndian">Whether only the count is big-endian; entry fields always remain little-endian.</param>
    /// <param name="entries">A newly allocated list in stored order on success, or an empty list on failure; no partial entries escape.</param>
    /// <returns>True when every declared entry has a nonempty decoded name and the last entry consumes the payload exactly.</returns>
    /// <remarks>
    /// Malformed, truncated and trailing data return false rather than throwing. A zero count is valid only
    /// with its exact four-byte header. Names use the same ASCII decoding and terminal-NUL trimming as
    /// <see cref="Parse"/>. Work and allocation are linear in consumed payload bytes and decoded entries;
    /// the declared count alone does not reserve memory. The caller owns the returned entries and strings.
    /// </remarks>
    public static bool TryParseComplete(ReadOnlySpan<byte> mods, bool isBigEndian,
        out IReadOnlyList<AlternateTextureEntry> entries)
    {
        var complete = ParseCore(mods, isBigEndian, out var result);
        entries = complete ? result : Array.Empty<AlternateTextureEntry>();
        return complete;
    }

    /// <summary>Decodes the tolerant entry prefix while recording whether the entire payload is valid.</summary>
    /// <param name="mods">Borrowed payload bytes, including the declared count.</param>
    /// <param name="isBigEndian">Selects the count's byte order only.</param>
    /// <param name="result">Owned decoded nonempty entries in stored order, including a valid prefix on failure.</param>
    /// <returns>True only for exact count/extent agreement with no empty decoded names.</returns>
    /// <remarks>
    /// Malformed input does not throw. Each entry advances by its checked extent, bounding work by available
    /// bytes even for a corrupt count. Allocations scale with decoded entries and names; input bytes are not retained.
    /// </remarks>
    private static bool ParseCore(ReadOnlySpan<byte> mods, bool isBigEndian,
        out List<AlternateTextureEntry> result)
    {
        result = new List<AlternateTextureEntry>();
        if (mods.Length < 4)
        {
            return false;
        }

        var count = isBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(mods)
            : BinaryPrimitives.ReadUInt32LittleEndian(mods);
        var pos = 4;
        var complete = true;

        for (var i = 0; i < count; i++)
        {
            // Length-prefixed 3D name. Every entry field is little-endian, whatever the record's byte order.
            if (mods.Length - pos < 4)
            {
                return false;
            }

            var nameLen = BinaryPrimitives.ReadInt32LittleEndian(mods[pos..]);
            pos += 4;

            // Guard against a corrupt length that would over-read the payload (or the trailing
            // FormID + index that must follow the name). Compared against remaining space rather than
            // summed, so a huge nameLen can't integer-overflow the bounds check.
            if (nameLen < 0 || nameLen > mods.Length - pos - 8)
            {
                return false;
            }

            var name = Encoding.ASCII.GetString(mods.Slice(pos, nameLen)).TrimEnd('\0');
            pos += nameLen;

            var txstFormId = BinaryPrimitives.ReadUInt32LittleEndian(mods[pos..]);
            pos += 4;

            var index = BinaryPrimitives.ReadInt32LittleEndian(mods[pos..]);
            pos += 4;

            if (!string.IsNullOrEmpty(name))
            {
                result.Add(new AlternateTextureEntry(name, txstFormId, index));
            }
            else
            {
                complete = false;
            }
        }

        return complete && pos == mods.Length;
    }
}
