using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A whole Oblivion PSP pack entry read strictly: its class registry, its named resources (<c>0x0716</c>,
///     <see cref="OblivionPspResourceWrapper" />) and its entities (<c>0x0704</c>, <see cref="OblivionPspEntity" />).
/// </summary>
/// <remarks>
///     <para>
///         An entry is a flat run of 12-byte <c>{u32 type, u32 size, u32 libraryId}</c> chunks that must tile the entry
///         exactly: one <c>0x071C</c> registry first (25 April 2007 armour entries have none and open with a resource),
///         then resources and entities interleaved, sometimes <c>0x1300</c> chunks at the end, whose declared size
///         overstates their body by 8 (<see cref="OblivionPspResourceReader.ReadChunkSize" />'s correction, applied here
///         too). Every resource and every entity is read strictly, and the registry's counts must equal the entities of
///         each class, as they do on 553 of 553 registries. Any failure refuses the entry with its reason; chunks of other
///         types are counted and kept opaque.
///     </para>
///     <para>
///         This is the strict reader the world adapter uses. <see cref="OblivionPspResourceReader" /> stays the lenient
///         survey reader its tests pin (it bounds a payload by the body and recognizes a closed set of root chunk ids); this
///         one bounds each payload by the wrapper's own length at <c>headerLength + 4</c>, as the verifier's section 9.B
///         directs, and recognizes no root ids at all: the caller checks the root it needs.
///     </para>
/// </remarks>
internal sealed class OblivionPspEntryContent
{
    private OblivionPspEntryContent(OblivionPspClassRegistry? registry, IReadOnlyList<OblivionPspResourceWrapper> resources,
        IReadOnlyList<OblivionPspEntity> entities, int otherChunks)
    {
        Registry = registry;
        Resources = resources;
        Entities = entities;
        OtherChunks = otherChunks;
    }

    /// <summary>The class registry, or null for an entry that opens without one.</summary>
    public OblivionPspClassRegistry? Registry { get; }

    /// <summary>The named resources in stored order.</summary>
    public IReadOnlyList<OblivionPspResourceWrapper> Resources { get; }

    /// <summary>The entities in stored order; each one's <see cref="OblivionPspEntity.Ordinal" /> is its index here.</summary>
    public IReadOnlyList<OblivionPspEntity> Entities { get; }

    /// <summary>The chunks of any other type (the <c>0x1300</c> trailers), kept opaque.</summary>
    public int OtherChunks { get; }

    /// <summary>
    ///     Reads only the registry an entry opens with, for a caller deciding whether to read the whole entry: null (and no
    ///     error) when the first chunk is not a registry.
    /// </summary>
    /// <param name="head">The entry's first bytes: at least the first chunk's header and body.</param>
    /// <param name="error">Why the opening registry does not read, or null.</param>
    /// <returns>The registry, or null.</returns>
    public static OblivionPspClassRegistry? TryReadRegistry(ReadOnlySpan<byte> head, out string? error)
    {
        error = null;
        if (head.Length < OblivionPspResourceReader.ChunkHeaderLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(head) != OblivionPspResourceReader.ClassRegistryChunk)
        {
            return null;
        }

        var size = OblivionPspResourceReader.ReadChunkSize(head, 0);
        if (size < 0 || size > head.Length - OblivionPspResourceReader.ChunkHeaderLength)
        {
            error = "The opening class registry runs past the bytes read.";
            return null;
        }

        return OblivionPspClassRegistry.TryParse(head.Slice(OblivionPspResourceReader.ChunkHeaderLength, size),
            out error);
    }

    /// <summary>Reads an entry (see the type remarks).</summary>
    /// <param name="entry">The entry's bytes.</param>
    /// <param name="error">Why the entry does not read, or null.</param>
    /// <returns>The content, or null.</returns>
    public static OblivionPspEntryContent? TryRead(ReadOnlySpan<byte> entry, out string? error)
    {
        OblivionPspClassRegistry? registry = null;
        var resources = new List<OblivionPspResourceWrapper>();
        var entities = new List<OblivionPspEntity>();
        var other = 0;
        var position = 0;
        var index = 0;
        while (position < entry.Length)
        {
            var size = OblivionPspResourceReader.ReadChunkSize(entry, position);
            var body = position + OblivionPspResourceReader.ChunkHeaderLength;
            if (size < 0 || size > entry.Length - body)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Chunk {index} at {position} does not fit the {entry.Length}-byte entry.");
                return null;
            }

            var type = BinaryPrimitives.ReadUInt32LittleEndian(entry[position..]);
            var content = entry.Slice(body, size);
            error = type switch
            {
                OblivionPspResourceReader.ClassRegistryChunk => ReadRegistry(content, index, ref registry),
                OblivionPspResourceReader.NamedResourceChunk => ReadResource(content, body, index, resources),
                OblivionPspResourceReader.BulkDataChunk => ReadEntity(content, index, entities),
                _ => null
            };
            if (error is not null)
            {
                return null;
            }

            if (type is not (OblivionPspResourceReader.ClassRegistryChunk or OblivionPspResourceReader.NamedResourceChunk
                or OblivionPspResourceReader.BulkDataChunk))
            {
                other++;
            }

            position = body + size;
            index++;
        }

        if (registry is not null && CountMismatch(registry, entities) is { } mismatch)
        {
            error = mismatch;
            return null;
        }

        error = null;
        return new OblivionPspEntryContent(registry, resources.AsReadOnly(), entities.AsReadOnly(), other);
    }

    /// <summary>The resource whose GUID is <paramref name="guid" />, or null.</summary>
    /// <param name="guid">The GUID an entity attaches.</param>
    /// <returns>The first resource with that GUID, or null.</returns>
    public OblivionPspResourceWrapper? FindResource(Guid guid)
    {
        foreach (var resource in Resources)
        {
            if (resource.Guid == guid)
            {
                return resource;
            }
        }

        return null;
    }

    /// <summary>The entities of a class, in stored order.</summary>
    /// <param name="className">The class, compared ordinally.</param>
    /// <returns>The entities.</returns>
    public IEnumerable<OblivionPspEntity> OfClass(string className)
    {
        ArgumentNullException.ThrowIfNull(className);
        return Entities.Where(entity => string.Equals(entity.ClassName, className, StringComparison.Ordinal));
    }

    private static string? ReadRegistry(ReadOnlySpan<byte> body, int index, ref OblivionPspClassRegistry? registry)
    {
        if (index != 0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Chunk {index} is a class registry; only the entry's first chunk may be one.");
        }

        registry = OblivionPspClassRegistry.TryParse(body, out var error);
        return error;
    }

    private static string? ReadResource(ReadOnlySpan<byte> body, int bodyOffset, int index,
        List<OblivionPspResourceWrapper> resources)
    {
        var resource = OblivionPspResourceWrapper.TryParse(body, bodyOffset, out var error);
        if (resource is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Resource chunk {index}: {error}");
        }

        resources.Add(resource);
        return null;
    }

    private static string? ReadEntity(ReadOnlySpan<byte> body, int index, List<OblivionPspEntity> entities)
    {
        var entity = OblivionPspEntity.TryParse(body, entities.Count, out var error);
        if (entity is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Entity chunk {index}: {error}");
        }

        entities.Add(entity);
        return null;
    }

    private static string? CountMismatch(OblivionPspClassRegistry registry, List<OblivionPspEntity> entities)
    {
        var actual = entities.GroupBy(static entity => entity.ClassName, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);
        foreach (var registered in registry.Classes)
        {
            var count = actual.GetValueOrDefault(registered.Name);
            if (count != registered.Count)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The registry declares {registered.Count} {registered.Name} entities; the entry holds {count}.");
            }
        }

        var declared = registry.Classes.Sum(static registered => registered.Count);
        return declared == entities.Count
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"The registry declares {declared} entities in all; the entry holds {entities.Count}.");
    }
}
