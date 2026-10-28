using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The source census of one Oblivion PSP zone (psp-zone-export): the entry's top-level 12-byte chunks
///     <c>{u32 type, u32 size, u32 library id}</c>, walked independently from the bytes the read was handed (the tiling
///     <see cref="OblivionPspEntryContent" /> checks, the <c>0x1300</c> size correction applied), each classified by what the
///     document makes of it.
/// </summary>
/// <remarks>
///     <para>
///         Identities <c>chunk:&lt;index&gt;@0x&lt;offset&gt;</c>, kinds <c>0x&lt;type&gt;</c>. The <c>0x071C</c> registry is
///         Typed (it decides the classes). A <c>0x0716</c> resource is Typed when the document draws it (the render world,
///         the zone's own texture dictionaries, the models a drawn placement or a sky dome attaches), else Dropped (the
///         <c>CZoneCollision</c> world, sounds, conversations, quests, the AI mesh and models no drawn placement attaches
///         are not decoded by the scene reader). A <c>0x0704</c> entity is Typed when it is a drawn placement, a sky dome
///         or a light the document's lighting reads
///         (<see cref="BethesdaMultitool.Core.Worlds.OblivionPsp.OblivionPspWorldLights" />: a world light, flags &amp; 2,
///         baked into the render world's sector vertex colors; an atomic light, flags &amp; 1, baked into the lit
///         placements'), NativeOnly when only a native row keeps it (a data-only model holder, or a placement whose model
///         does not read), else Dropped (the zone, whose clear color only the world view's screen background carries,
///         spawners, triggers, cameras, patrol points, lights with neither flag or that do not read, and the classes not
///         decoded are no node of the document). Every other chunk (the <c>0x1300</c> trailers) is Dropped, kept opaque.
///     </para>
///     <para>
///         Every retail zone tiles as 12-byte chunks (ei-4, measured); a walk that does not tile, or a census over
///         <see cref="ModelSourceCoverage.MaximumElements" />, refuses the read.
///     </para>
/// </remarks>
internal static class OblivionPspZoneSceneCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "the zone entry's top-level 12-byte chunks {u32 type, u32 size, u32 library id}, walked from the entry's bytes " +
        "until they tile the entry exactly (OblivionPspEntryContent's rule, the 0x1300 size correction applied)";

    private const string ResourceDropped =
        "a named resource the scene document does not draw (the CZoneCollision world, sounds, conversations, quests, " +
        "the AI mesh, models no drawn placement attaches): not decoded by the scene reader";

    private const string EntityDropped =
        "an entity that is no node of the document (the zone, whose clear color only the world view's screen background " +
        "carries, spawners, triggers, cameras, patrol points, lights with neither the world nor the atomics flag or that " +
        "do not read, the classes not decoded)";

    private const string LightBaked =
        "a light the document's lighting reads, baked into the vertex colors (a world light, flags & 2, into the render " +
        "world's sectors; an atomic light, flags & 1, into the lit placements)";

    private const string HolderNative =
        "a model holder the scene does not draw (data-only class), kept in the bmt.oblivionpsp.objects row's holders";

    private const string UnreadNative = "a placement whose model does not read, kept in its placement row with the problem";

    private const string OtherDropped = "a chunk of another type (a 0x1300 trailer), kept opaque";

    /// <summary>The census and its classification (see the type remarks).</summary>
    /// <param name="source">The zone's reference.</param>
    /// <param name="entry">The entry's bytes, as the read was handed them.</param>
    /// <param name="read">What the read built.</param>
    /// <param name="cancellationToken">Observed per chunk.</param>
    /// <returns>The coverage.</returns>
    /// <exception cref="InvalidDataException">The chunks do not tile the entry.</exception>
    /// <exception cref="NotSupportedException">The entry holds more chunks than the census admits.</exception>
    public static ModelSourceCoverage Build(AssetReference source, ReadOnlySpan<byte> entry, OblivionPspZoneRead read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(read);
        var chunks = Walk(entry, cancellationToken);
        var geometry = read.Geometry;
        var drawnResources = new HashSet<int>();
        if (geometry.Zone.WorldResource is { } world)
        {
            drawnResources.Add(world.BodyOffset);
        }

        foreach (var dictionary in geometry.Zone.Dictionaries)
        {
            drawnResources.Add(dictionary.BodyOffset);
        }

        var drawnEntities = new HashSet<int>();
        var nativeEntities = new Dictionary<int, string>();
        foreach (var placement in geometry.Objects.Placements.Concat(geometry.Objects.SkyDomes))
        {
            if (placement.Clump is null)
            {
                nativeEntities.TryAdd(placement.Entity.Ordinal, UnreadNative);
                continue;
            }

            drawnEntities.Add(placement.Entity.Ordinal);
            drawnResources.Add(placement.Model.Resource.BodyOffset);
        }

        foreach (var holder in geometry.Objects.Holders)
        {
            nativeEntities.TryAdd(holder.EntityOrdinal, HolderNative);
        }

        var bakedLights = new HashSet<int>();
        foreach (var light in geometry.Lights.Lights)
        {
            if (light.IsWorldLight || light.IsAtomicLight)
            {
                bakedLights.Add(light.EntityOrdinal);
            }
        }

        var elements = new List<ModelSourceElement>(chunks.Count);
        var classifications = new List<ModelSourceClassification>(chunks.Count);
        var entity = 0;
        foreach (var chunk in chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"chunk:{chunk.Index}@0x{chunk.Offset:X}");
            elements.Add(new ModelSourceElement(identity, string.Create(CultureInfo.InvariantCulture, $"0x{chunk.Type:X4}")));
            classifications.Add(chunk.Type switch
            {
                OblivionPspResourceReader.ClassRegistryChunk => new ModelSourceClassification(identity,
                    ModelSourceCoverageKind.Typed),
                OblivionPspResourceReader.NamedResourceChunk => drawnResources.Contains(
                    chunk.Offset + OblivionPspResourceReader.ChunkHeaderLength)
                    ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                    : new ModelSourceClassification(identity, ModelSourceCoverageKind.Dropped, ResourceDropped),
                OblivionPspResourceReader.BulkDataChunk => Entity(identity, entity++, drawnEntities, bakedLights,
                    nativeEntities),
                _ => new ModelSourceClassification(identity, ModelSourceCoverageKind.Dropped, OtherDropped)
            });
        }

        return new ModelSourceCoverage(source, CensusEvidence, elements, classifications, cancellationToken);
    }

    /// <summary>The entry's top-level chunks (see the type remarks).</summary>
    /// <param name="entry">The entry's bytes.</param>
    /// <param name="cancellationToken">Observed per chunk.</param>
    /// <returns>The chunks in stored order.</returns>
    /// <exception cref="InvalidDataException">A chunk does not fit, or bytes are left over.</exception>
    /// <exception cref="NotSupportedException">More chunks than <see cref="ModelSourceCoverage.MaximumElements" />.</exception>
    internal static IReadOnlyList<OblivionPspZoneChunk> Walk(ReadOnlySpan<byte> entry, CancellationToken cancellationToken)
    {
        var chunks = new List<OblivionPspZoneChunk>();
        var position = 0;
        while (position < entry.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Length - position < OblivionPspResourceReader.ChunkHeaderLength)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The zone entry ends {entry.Length - position} byte(s) after its last chunk, inside a chunk header."));
            }

            var size = OblivionPspResourceReader.ReadChunkSize(entry, position);
            var body = position + OblivionPspResourceReader.ChunkHeaderLength;
            if (size < 0 || size > entry.Length - body)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"Chunk {chunks.Count} at {position} does not fit the {entry.Length}-byte zone entry."));
            }

            if (chunks.Count == ModelSourceCoverage.MaximumElements)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The zone entry holds more than {ModelSourceCoverage.MaximumElements} chunks, the census's bound."));
            }

            chunks.Add(new OblivionPspZoneChunk(chunks.Count, position,
                BinaryPrimitives.ReadUInt32LittleEndian(entry[position..])));
            position = body + size;
        }

        return chunks;
    }

    private static ModelSourceClassification Entity(string identity, int ordinal, HashSet<int> drawn,
        HashSet<int> bakedLights, Dictionary<int, string> native)
    {
        if (drawn.Contains(ordinal))
        {
            return new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed);
        }

        if (bakedLights.Contains(ordinal))
        {
            return new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed, LightBaked);
        }

        return native.TryGetValue(ordinal, out var reason)
            ? new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason)
            : new ModelSourceClassification(identity, ModelSourceCoverageKind.Dropped, EntityDropped);
    }
}

/// <summary>One top-level chunk of a zone entry.</summary>
/// <param name="Index">Its index in stored order.</param>
/// <param name="Offset">The offset of its header in the entry.</param>
/// <param name="Type">Its type word.</param>
internal readonly record struct OblivionPspZoneChunk(int Index, int Offset, uint Type);
