using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One top-level chunk of an <c>rwID_RWS</c> payload.</summary>
/// <param name="Type">The chunk type.</param>
/// <param name="HeaderOffset">The chunk header's offset in the payload.</param>
/// <param name="Size">The body's length (the 0x1300 correction applied, as <see cref="RwChunk.TryRead" /> does).</param>
/// <param name="LibraryId">The chunk's library id, raw.</param>
internal readonly record struct OblivionPspRwsChunk(uint Type, int HeaderOffset, int Size, uint LibraryId)
{
    /// <summary>The body's offset in the payload.</summary>
    public int PayloadOffset => HeaderOffset + RwChunk.HeaderLength;

    /// <summary>The chunk's whole length: its 12-byte header and its body.</summary>
    public int Length => RwChunk.HeaderLength + Size;
}

/// <summary>
///     The top level of an Oblivion PSP <c>rwID_RWS</c> resource payload (a RenderWare Studio stream: effects, torches,
///     fountains, sky domes), read as the game's RWS loader walks it, and the one chunk the placed-object path draws: the
///     FIRST <c>0x10</c> CLUMP.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read from the EBOOT</b> (2007-1-31; placed-objects investigator report section 3.5, CONFIRMED and corrected by
///         its verifier, <c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt</c> claim 14 and section
///         5.1). The payload is a run of top-level chunks <c>{u32 type, u32 size, u32 library}</c> that tile it exactly. The
///         rwID_RWS handler's load (0xADC5C) skips the group markers <c>0x29</c> (group start: a u32 and a STRING holding the
///         group's name) and <c>0x2A</c> (group end, empty) at 0xADD10..0xADD60, looks every other type up in the handler
///         registry (0xB5414 -> 0x1862C8), and FORCES chunk <c>0x23</c>, the stream's own PI texture dictionary, to "no
///         handler" and skips it (0xADD80..0xADD8C, then RwStreamSkip 0x20C854). The same skip is read in every build:
///         2006-6-9 0xC93E8..0xC93F4, 2006-11-21 0xAEE68..0xAEE74, 2007-1-11 0xB5598..0xB55A4, 2007-2-1 0xADDFC..0xADE08,
///         2007-4-27 0xF5590..0xF559C. Other retail types: <c>0x24</c> table of contents, <c>0x2B</c> UV-animation
///         dictionary, <c>0x1B</c> animation, <c>0xA04</c> / <c>0xA0A</c> effect chunks, <c>0x809</c>.
///     </para>
///     <para>
///         <b>The model.</b> The entity's RWS path (0x17134) asks the loaded object for its first entry of type
///         <c>rwID_CLUMP</c> (0xAE17C -> 0xAE0A8 with index 0): <see cref="FirstClump" />. A stream with none gives the entity
///         no model.
///     </para>
///     <para>
///         ⛔ <b>The 0x23 PI dictionary is NEVER a texture source.</b> Placed RWS materials bind native TEXDICTIONARY
///         rasters by name; the PI copy differs in pixels on about a fifth of the shared names (2007-1-31: 213 identical, 50
///         different, 5 different in size) and carries 7 or 8 levels where the native raster has 1. It is counted here for
///         inspection only (<see cref="PiTextureDictionaries" />, <see cref="PiTextures" />).
///     </para>
/// </remarks>
internal sealed class OblivionPspRwsStream
{
    /// <summary>The CLUMP chunk type, the model an RWS holds.</summary>
    public const uint ClumpChunk = RwChunk.Clump;

    /// <summary>An animation chunk.</summary>
    public const uint AnimationChunk = 0x1B;

    /// <summary>The stream's own PI texture dictionary, which the loader skips (see the type remarks).</summary>
    public const uint PiTextureDictionaryChunk = 0x23;

    /// <summary>The table of contents.</summary>
    public const uint TableOfContentsChunk = 0x24;

    /// <summary>A group start marker: a u32 and a STRING holding the group's name.</summary>
    public const uint GroupStartChunk = 0x29;

    /// <summary>A group end marker (empty).</summary>
    public const uint GroupEndChunk = 0x2A;

    /// <summary>The UV-animation dictionary.</summary>
    public const uint UvAnimationDictionaryChunk = 0x2B;

    private OblivionPspRwsStream(List<OblivionPspRwsChunk> chunks, List<string> groups,
        OblivionPspRwsChunk? firstClump, int piTextures, List<OblivionPspUvAnimationDictionary> uvDictionaries)
    {
        Chunks = chunks.AsReadOnly();
        Groups = groups.AsReadOnly();
        FirstClump = firstClump;
        PiTextures = piTextures;
        PiTextureDictionaries = chunks.Count(static chunk => chunk.Type == PiTextureDictionaryChunk);
        UvDictionaries = uvDictionaries.AsReadOnly();
    }

    /// <summary>The top-level chunks in stored order, the group markers included.</summary>
    public IReadOnlyList<OblivionPspRwsChunk> Chunks { get; }

    /// <summary>The group-start markers' names in stored order (empty for a name that does not read).</summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>The first CLUMP chunk, the stream's model, or null when the stream holds none.</summary>
    public OblivionPspRwsChunk? FirstClump { get; }

    /// <summary>The stream's PI texture dictionaries, skipped by the game (inspection only).</summary>
    public int PiTextureDictionaries { get; }

    /// <summary>The textures those dictionaries declare (each one's leading u16), inspection only.</summary>
    public int PiTextures { get; }

    /// <summary>UV-animation dictionaries scoped to their own chunks within this resource.</summary>
    public IReadOnlyList<OblivionPspUvAnimationDictionary> UvDictionaries { get; }

    /// <summary>Reads the top level of an RWS payload (see the type remarks).</summary>
    /// <param name="payload">The <c>rwID_RWS</c> resource's payload, exactly.</param>
    /// <param name="error">Why the payload's top level does not tile, or null.</param>
    /// <returns>The stream, or null.</returns>
    public static OblivionPspRwsStream? TryRead(ReadOnlySpan<byte> payload, out string? error)
    {
        var chunks = new List<OblivionPspRwsChunk>();
        var groups = new List<string>();
        var uvDictionaries = new List<OblivionPspUvAnimationDictionary>();
        OblivionPspRwsChunk? firstClump = null;
        var piTextures = 0;
        var position = 0;
        while (position < payload.Length)
        {
            if (!RwChunk.TryRead(payload, position, payload.Length, out var header))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The RWS payload's top-level chunk at {position} does not fit its {payload.Length} bytes.");
                return null;
            }

            var chunk = new OblivionPspRwsChunk(header.Type, position, header.Size, header.LibraryId);
            chunks.Add(chunk);
            var body = payload.Slice(header.PayloadOffset, header.Size);
            if (header.Type == GroupStartChunk)
            {
                groups.Add(GroupName(body));
            }
            else if (header.Type == PiTextureDictionaryChunk && body.Length >= sizeof(ushort))
            {
                piTextures += BinaryPrimitives.ReadUInt16LittleEndian(body);
            }
            else if (header.Type == ClumpChunk)
            {
                firstClump ??= chunk;
            }
            else if (header.Type == UvAnimationDictionaryChunk &&
                     OblivionPspUvAnimationDictionary.TryRead(position, body) is { } dictionary)
            {
                uvDictionaries.Add(dictionary);
            }

            position = header.End;
        }

        error = null;
        return new OblivionPspRwsStream(chunks, groups, firstClump, piTextures, uvDictionaries);
    }

    /// <summary>The bytes of one of the stream's chunks, header included.</summary>
    /// <param name="payload">The payload the stream was read from.</param>
    /// <param name="chunk">A chunk of <see cref="Chunks" />.</param>
    /// <returns>The chunk's bytes.</returns>
    public static ReadOnlySpan<byte> Bytes(ReadOnlySpan<byte> payload, OblivionPspRwsChunk chunk)
    {
        return payload.Slice(chunk.HeaderOffset, chunk.Length);
    }

    /// <summary>A group-start body's name (a u32, then a STRING); empty when it does not read, never a refusal.</summary>
    private static string GroupName(ReadOnlySpan<byte> body)
    {
        if (body.Length < sizeof(uint) || !RwChunk.TryRead(body, sizeof(uint), body.Length, out var text) ||
            text.Type != RwChunk.String)
        {
            return string.Empty;
        }

        var bytes = body.Slice(text.PayloadOffset, text.Size);
        var nul = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(nul < 0 ? bytes : bytes[..nul]);
    }
}
