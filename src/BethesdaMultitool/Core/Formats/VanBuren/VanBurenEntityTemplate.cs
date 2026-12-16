using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>One chunk of an entity template.</summary>
/// <param name="Tag">The chunk's four-character tag, e.g. <c>GENT</c>.</param>
/// <param name="Version">The dword after the tag.</param>
/// <param name="Offset">Where the chunk's tag sits in the record.</param>
/// <param name="Length">The chunk's length as stored: counted from its tag, so the 12-byte header is included.</param>
internal readonly record struct VanBurenEntityChunk(string Tag, uint Version, int Offset, int Length);

/// <summary>
///     An <c>EEN2</c> entity template of the Van Buren prototype read WHOLE, by exact tiling: what the record source
///     builds its records from. Original RE 2026-11-29 (VB-OPEN), derived from the 285 records of the Dec 9 2003 build;
///     the only other reference is GPL and none of it is consulted or ported.
///     <para>
///         Little-endian. <c>EEN2</c>, a zero dword, the OFFSET of the record's <c>GENT</c> chunk, then THREE
///         u16-length-prefixed ASCII strings, then five bytes, then chunks to the end of the record, each a
///         four-character tag, a u32 version and a u32 length counted from the tag.
///     </para>
///     <para>
///         ⚑ Measured over all 285: the walk ends exactly on the last byte of every record, the first chunk is
///         <c>EEOV</c> on every one, each holds one <c>GENT</c> (44 bytes, version 1) and the dword at +8 is its offset
///         on 285 of 285. The first string is a mesh name <c>resource.rht</c> lists on 282 (the other three are empty);
///         the second is empty or a <c>*_INV.dds</c> name (79); the third is empty except on 50 weapons
///         (<c>*_ACT.dds</c>). The five bytes are <c>01</c> then a dword of 1 (272) or 0 (13) and are not interpreted.
///     </para>
///     <para>
///         ⚠ Each near miss of this layout fails every retail record, not some: reading TWO strings before the five
///         bytes (as <see cref="VanBurenEntityRecord" /> does) starts two bytes early on the 235 records whose third
///         string is empty and inside the third string on the 50 weapons, four bytes instead of five misses every first
///         tag, and a chunk length that counts only the body walks off every first chunk.
///     </para>
///     <para>
///         ⚑ <c>GENT</c>'s first four dwords are <c>English.stf</c> string ids, ONE-BASED (id <c>n</c> is the table's
///         string <c>n - 1</c>, 0 is none): read that way the name of <c>Ammo9mm</c> is "9mm FMJ" and its description
///         the 9mm text, where the zero-based reading gives "9mm FMJ ammunition" as the name of the ammunition and "A
///         first aid kit" as the 9mm description. The four are a name, a description, a second name and a second
///         description by their prose; which of the two names the game shows when is not established. The other four
///         dwords are not interpreted.
///     </para>
/// </summary>
internal sealed class VanBurenEntityTemplate
{
    /// <summary>Tag, version and length.</summary>
    public const int ChunkHeaderLength = 12;

    /// <summary>The bytes between the third string and the first chunk, constant on all 285 retail records.</summary>
    public const int FlagLength = 5;

    /// <summary>The chunk every retail template opens with.</summary>
    public const string FirstChunkTag = "EEOV";

    /// <summary>The chunk holding the string ids, whose offset the dword at +8 gives.</summary>
    public const string StringChunkTag = "GENT";

    /// <summary>The <c>GENT</c> chunk's length on all 285 retail records: the header and eight dwords.</summary>
    public const int StringChunkLength = 44;

    /// <summary>How many of <c>GENT</c>'s dwords are string ids.</summary>
    public const int StringIdCount = 4;

    private VanBurenEntityTemplate(
        string model,
        string texture,
        string secondTexture,
        IReadOnlyList<VanBurenEntityChunk> chunks,
        IReadOnlyList<uint> stringIds)
    {
        Model = model;
        Texture = texture;
        SecondTexture = secondTexture;
        Chunks = chunks;
        StringIds = stringIds;
    }

    /// <summary>The first string, a mesh name (<c>GD_WP_9mmAutoloader</c>, <c>HumMNor</c>); may be empty.</summary>
    public string Model { get; }

    /// <summary>The second string, empty or a <c>*_INV.dds</c> texture name.</summary>
    public string Texture { get; }

    /// <summary>The third string, empty except on the weapons (<c>*_ACT.dds</c>).</summary>
    public string SecondTexture { get; }

    /// <summary>
    ///     The chunks in record order; they tile the record from the end of the five bytes to its last byte.
    /// </summary>
    public IReadOnlyList<VanBurenEntityChunk> Chunks { get; }

    /// <summary>The four <c>GENT</c> string ids as stored: one-based <c>English.stf</c> ids, 0 for none.</summary>
    public IReadOnlyList<uint> StringIds { get; }

    /// <summary>The first id, the name.</summary>
    public uint NameId => StringIds[0];

    /// <summary>The second id, the description.</summary>
    public uint DescriptionId => StringIds[1];

    /// <summary>The third id, a second name.</summary>
    public uint SecondNameId => StringIds[2];

    /// <summary>The fourth id, a second description.</summary>
    public uint SecondDescriptionId => StringIds[3];

    /// <summary>The chunk tags in order, space-separated, e.g. <c>EEOV GENT GITM GIWP</c>.</summary>
    public string ChunkSequence => string.Join(' ', Chunks.Select(static chunk => chunk.Tag));

    /// <summary>The first chunk of a tag, or null.</summary>
    /// <param name="tag">The tag.</param>
    public VanBurenEntityChunk? Find(string tag)
    {
        foreach (var chunk in Chunks)
        {
            if (string.Equals(chunk.Tag, tag, StringComparison.Ordinal))
            {
                return chunk;
            }
        }

        return null;
    }

    /// <summary>Walks one record, throwing <see cref="InvalidDataException" /> when it does not tile.</summary>
    /// <param name="bytes">The record's payload.</param>
    /// <param name="name">The record's name, for messages.</param>
    /// <returns>The template.</returns>
    public static VanBurenEntityTemplate Parse(ReadOnlySpan<byte> bytes, string name)
    {
        if (!TryParse(bytes, name, out var template, out var error))
        {
            throw new InvalidDataException(error);
        }

        return template;
    }

    /// <summary>Walks one record, reporting why rather than throwing.</summary>
    /// <param name="bytes">The record's payload.</param>
    /// <param name="name">The record's name, for messages.</param>
    /// <param name="template">The template when the walk succeeds.</param>
    /// <param name="error">Why it failed, else empty.</param>
    /// <returns>True when every rule holds.</returns>
    public static bool TryParse(
        ReadOnlySpan<byte> bytes,
        string name,
        out VanBurenEntityTemplate template,
        out string error)
    {
        template = null!;
        if (!VanBurenEntityRecord.IsEntityRecord(bytes))
        {
            error = $"{name}: does not open with the {VanBurenEntityRecord.Tag} tag.";
            return false;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != 0)
        {
            error = $"{name}: the dword at +4 is not the zero every retail record carries.";
            return false;
        }

        var stringChunkOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var position = VanBurenEntityRecord.HeaderLength;
        if (!VanBurenEntityRecord.TryReadString(bytes, ref position, out var model) ||
            !VanBurenEntityRecord.TryReadString(bytes, ref position, out var texture) ||
            !VanBurenEntityRecord.TryReadString(bytes, ref position, out var secondTexture))
        {
            error = $"{name}: the three length-prefixed strings run past the record.";
            return false;
        }

        if (position + FlagLength > bytes.Length)
        {
            error = $"{name}: the record ends inside the {FlagLength} bytes after its strings.";
            return false;
        }

        position += FlagLength;
        var chunks = new List<VanBurenEntityChunk>();
        while (position < bytes.Length)
        {
            if (position + ChunkHeaderLength > bytes.Length)
            {
                error = $"{name}: {bytes.Length - position} bytes at {position} are too few for a chunk header.";
                return false;
            }

            var tag = bytes.Slice(position, 4);
            if (!VanBurenEntityRecord.IsTag(tag))
            {
                error = $"{name}: the bytes at {position} are not a chunk tag.";
                return false;
            }

            var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(position + 4)..]);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(position + 8)..]);
            if (length < ChunkHeaderLength || position + (long)length > bytes.Length)
            {
                error = $"{name}: the chunk at {position} declares {length} bytes, which do not fit the record.";
                return false;
            }

            chunks.Add(new VanBurenEntityChunk(Encoding.ASCII.GetString(tag), version, position, (int)length));
            position += (int)length;
        }

        if (chunks.Count == 0 || !string.Equals(chunks[0].Tag, FirstChunkTag, StringComparison.Ordinal))
        {
            error = $"{name}: the first chunk is not the {FirstChunkTag} every retail record opens with.";
            return false;
        }

        var stringChunks = chunks
            .Where(static chunk => string.Equals(chunk.Tag, StringChunkTag, StringComparison.Ordinal))
            .ToList();
        if (stringChunks.Count != 1)
        {
            error = $"{name}: {stringChunks.Count} {StringChunkTag} chunks where every retail record holds one.";
            return false;
        }

        var strings = stringChunks[0];
        if (strings.Offset != stringChunkOffset)
        {
            error = $"{name}: the dword at +8 names {stringChunkOffset}, but the {StringChunkTag} chunk sits at " +
                    $"{strings.Offset}.";
            return false;
        }

        if (strings.Length != StringChunkLength)
        {
            error = $"{name}: the {StringChunkTag} chunk is {strings.Length} bytes, not {StringChunkLength}.";
            return false;
        }

        var ids = new uint[StringIdCount];
        for (var i = 0; i < StringIdCount; i++)
        {
            ids[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(strings.Offset + ChunkHeaderLength + 4 * i)..]);
        }

        template = new VanBurenEntityTemplate(model, texture, secondTexture, chunks, ids);
        error = string.Empty;
        return true;
    }
}
