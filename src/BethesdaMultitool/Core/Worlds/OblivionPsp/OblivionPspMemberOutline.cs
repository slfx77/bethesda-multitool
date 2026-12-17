using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A member of an Oblivion PSP pack with only those bytes read that <see cref="OblivionPspMemberCatalog" /> looks
///     at; the rest is zero. It lists a pack's models without reading their geometry and textures, which on a disc
///     image have to be decompressed first.
/// </summary>
/// <remarks>
///     <para>
///         Read are every chunk's header, the class registry and the entities whole, a resource's own header and the
///         bytes that close it, and inside an <c>rwID_RWS</c> resource the headers of its chunks, which say whether it
///         holds a model. Passed over are the resources' payloads and the chunks of other types.
///     </para>
///     <para>
///         ⚠ The result is for the catalog alone: nothing may be decoded from it. The catalog of the outline equals
///         that of the whole member on all six builds (OblivionPspModelListingRetailTests).
///     </para>
/// </remarks>
internal static class OblivionPspMemberOutline
{
    /// <summary>How far a read goes past what was asked, so that a run of small chunks costs few reads.</summary>
    private const int ReadAhead = 16 * 1024;

    /// <summary>Reads a member's outline (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The member.</param>
    /// <returns>A buffer of the member's whole length.</returns>
    /// <exception cref="InvalidDataException">The member is larger than a catalog reads.</exception>
    public static byte[] Read(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Size > OblivionPspMemberCatalog.MaximumEntryBytes)
        {
            throw new InvalidDataException($"The member '{entry.Name}' is larger than a catalog reads.");
        }

        var outline = new Window(install, entry);
        var position = 0;
        while (position < outline.Bytes.Length)
        {
            outline.Need(position, OblivionPspResourceReader.ChunkHeaderLength);
            var size = OblivionPspResourceReader.ReadChunkSize(outline.Bytes, position);
            var body = position + OblivionPspResourceReader.ChunkHeaderLength;
            if (size < 0 || size > outline.Bytes.Length - body)
            {
                break; // The catalog refuses the member at this chunk.
            }

            switch (BinaryPrimitives.ReadUInt32LittleEndian(outline.Bytes.AsSpan(position)))
            {
                case OblivionPspResourceReader.NamedResourceChunk:
                    ReadResource(outline, body, size);
                    break;
                case OblivionPspResourceReader.ClassRegistryChunk or OblivionPspResourceReader.BulkDataChunk:
                    outline.Need(body, size);
                    break;
            }

            position = body + size;
        }

        return outline.Bytes;
    }

    /// <summary>One resource: its header, the bytes after its payload, and for a stream the headers inside.</summary>
    private static void ReadResource(Window outline, int body, int size)
    {
        outline.Need(body, Math.Min(size, sizeof(uint)));
        var header = size < sizeof(uint)
            ? uint.MaxValue
            : BinaryPrimitives.ReadUInt32LittleEndian(outline.Bytes.AsSpan(body));
        if (header > (uint)Math.Max(0, size - OblivionPspResourceWrapper.TailLength))
        {
            outline.Need(body, size);
            return;
        }

        var payload = body + (int)header + OblivionPspResourceWrapper.TailLength;
        var end = body + size;
        outline.Need(body, payload - body);
        if (IsStream(outline.Bytes.AsSpan(body, (int)header)))
        {
            var chunk = payload;
            while (chunk <= end - RwChunk.HeaderLength)
            {
                outline.Need(chunk, RwChunk.HeaderLength);
                var length = OblivionPspResourceReader.ReadChunkSize(outline.Bytes, chunk);
                if (length < 0 || length > end - chunk - RwChunk.HeaderLength)
                {
                    break; // The stream's reader refuses it here.
                }

                chunk += RwChunk.HeaderLength + length;
            }
        }

        var slack = Math.Min(end - payload, OblivionPspResourceWrapper.MaximumSlack + 1);
        outline.Need(end - slack, slack);
    }

    /// <summary>Whether a resource header declares the type that may hold a model among other chunks.</summary>
    private static bool IsStream(ReadOnlySpan<byte> header)
    {
        return OblivionPspPaddedText.TryReadPrefixed(header, sizeof(uint), out _, out var guid) &&
               OblivionPspPaddedText.TryReadPrefixed(header, guid + OblivionPspResourceWrapper.GuidLength, out var type,
                   out _) &&
               string.Equals(type, OblivionPspPlacementRules.RwsType, StringComparison.Ordinal);
    }

    /// <summary>The member's buffer and the part of it that the last reads filled.</summary>
    private sealed class Window(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry)
    {
        private int _from;
        private int _to;

        public byte[] Bytes { get; } = new byte[entry.Size];

        /// <summary>Fills the buffer at <paramref name="at" />, as far as the member goes.</summary>
        public void Need(int at, int count)
        {
            var end = (int)Math.Min((long)at + count, Bytes.Length);
            if (at >= _from && end <= _to)
            {
                return;
            }

            if (at < _from || at > _to)
            {
                _from = _to = at;
            }

            var reach = (int)Math.Min(Math.Max(end, (long)_to + ReadAhead), Bytes.Length);
            install.ReadAt(entry, _to, Bytes.AsSpan(_to, reach - _to));
            _to = reach;
        }
    }
}
