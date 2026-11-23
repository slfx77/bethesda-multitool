using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Owned RGM bytes and bounded placement inputs for S2. This is source preparation, not a registered model reader.
///     Only RAHD framing, MPOB, MPSO and MPSF are interpreted, plus (RG-3DC) the animation table over RAHD, RAAN and RAGR
///     that names each actor row's rest frame (<see cref="RedguardRgmAnimations" />); every other chunk remains an exact
///     native span. Script, navigation, collision, light and marker payloads are never reported as typed scene content.
/// </summary>
/// <remarks>
///     <see cref="MeshNames" /> and <see cref="PlacementCount" /> keep their meaning (the rows that name a mesh, as the
///     independent October 5 source collection counts them); the actor rows add <see cref="ActorMeshNames" /> and
///     <see cref="ActorPlacementCount" />, and <see cref="ComposedPlacementCount" /> is what the composer places (without
///     the terrain).
/// </remarks>
internal sealed class RedguardSceneSource
{
    /// <summary>Conservative source ceiling, pending a fresh pinned retail size census.</summary>
    internal const int MaximumSourceBytes = 8 * 1024 * 1024;

    /// <summary>Maximum chunk directory size; this bounds bookkeeping independently of the byte ceiling.</summary>
    internal const int MaximumChunks = 256;

    /// <summary>Shared composition's placement ceiling; terrain requires one additional slot at composition time.</summary>
    internal const int MaximumPlacements = 4096;

    private RedguardSceneSource(string name, byte[] bytes, IReadOnlyList<RedguardRgmChunk> chunks,
        IReadOnlyList<RedguardRgmPlacement> objects, IReadOnlyList<RedguardRgmStaticMesh> statics,
        IReadOnlyList<RedguardRgmFlat> flats, RedguardRgmAnimationTable animations)
    {
        Name = name;
        Bytes = bytes;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Chunks = chunks;
        Objects = objects;
        Statics = statics;
        Flats = flats;
        MeshNames = statics.Select(static row => row.MeshName)
            .Concat(objects.Where(static row => row.HasMesh && row.MeshStem.Length > 0)
                .Select(static row => row.MeshStem))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        PlacementCount = statics.Count + objects.Count(static row => row.HasMesh && row.MeshStem.Length > 0) + flats.Count;
        Animations = animations;
        var actors = new RedguardRgmAnimatedObject?[objects.Count];
        var rests = new RedguardRgmRestFrame?[objects.Count];
        var actorNames = new List<string>();
        var named = new HashSet<string>(MeshNames, StringComparer.OrdinalIgnoreCase);
        for (var k = 0; k < objects.Count; k++)
        {
            actors[k] = animations.ActorFor(objects[k]);
            rests[k] = actors[k]?.RestFrame;
            if (rests[k] is { } rest && named.Add(rest.Stem))
            {
                actorNames.Add(rest.Stem);
            }
        }

        ObjectActors = actors;
        ObjectRestFrames = rests;
        ActorMeshNames = actorNames;
        ActorPlacementCount = rests.Count(static rest => rest is not null);
        if (ComposedPlacementCount > MaximumPlacements)
        {
            throw new InvalidDataException("The Redguard scene exceeds the composition placement ceiling.");
        }
    }

    /// <summary>Caller-supplied source name, retained as provenance rather than used for format admission.</summary>
    internal string Name { get; }

    /// <summary>Owned original bytes, including native-only and unknown chunks.</summary>
    internal ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>Exact source hash, independent of interpreted fields.</summary>
    internal string Sha256 { get; }

    /// <summary>Every chunk in source order; offsets point to original payloads.</summary>
    internal IReadOnlyList<RedguardRgmChunk> Chunks { get; }

    /// <summary>Every MPOB row, including nonmesh objects, with source ordinal and unnormalized native fields.</summary>
    internal IReadOnlyList<RedguardRgmPlacement> Objects { get; }

    /// <summary>Every MPSO row, with original matrix words.</summary>
    internal IReadOnlyList<RedguardRgmStaticMesh> Statics { get; }

    /// <summary>Every flat's position and exact texture archive/record binding; no billboard dimensions are invented.</summary>
    internal IReadOnlyList<RedguardRgmFlat> Flats { get; }

    /// <summary>Distinct mesh requests, in static then object first-use order, scoped to this map's own ROB.</summary>
    internal IReadOnlyList<string> MeshNames { get; }

    /// <summary>Mesh placements plus flat rows, before any optional terrain placement (the rows that name a mesh).</summary>
    internal int PlacementCount { get; }

    /// <summary>The map's animation table (a refused table keeps its reason and places no actor).</summary>
    internal RedguardRgmAnimationTable Animations { get; }

    /// <summary>
    ///     Per MPOB row, the animated object it draws as an actor (R9): the object its row names, by label, when the row
    ///     names no mesh and the object owns RAAN entries; otherwise null.
    /// </summary>
    internal IReadOnlyList<RedguardRgmAnimatedObject?> ObjectActors { get; }

    /// <summary>Per MPOB row, the rest frame of its actor (R8), or null.</summary>
    internal IReadOnlyList<RedguardRgmRestFrame?> ObjectRestFrames { get; }

    /// <summary>The rest frames' mesh stems not already among <see cref="MeshNames" />, in object first-use order.</summary>
    internal IReadOnlyList<string> ActorMeshNames { get; }

    /// <summary>The MPOB rows with a rest frame.</summary>
    internal int ActorPlacementCount { get; }

    /// <summary>What the composer places before any terrain: <see cref="PlacementCount" /> plus <see cref="ActorPlacementCount" />.</summary>
    internal int ComposedPlacementCount => PlacementCount + ActorPlacementCount;

    /// <summary>Reads a borrowed stream, retains its bytes, and prepares only the independently specified scene fields.</summary>
    internal static RedguardSceneSource Read(Stream stream, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bytes = RedguardSceneBytes.Read(stream, MaximumSourceBytes, cancellationToken);
        var chunks = Scan(bytes, cancellationToken);
        var objects = RedguardSceneRecords.Objects(Payload(bytes, chunks, "MPOB"), cancellationToken);
        var statics = RedguardSceneRecords.Statics(Payload(bytes, chunks, "MPSO"), cancellationToken);
        var flats = RedguardSceneRecords.Flats(Payload(bytes, chunks, "MPSF"), cancellationToken);
        var animations = ReadAnimations(bytes, chunks, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new RedguardSceneSource(name, bytes, chunks, objects, statics, flats, animations);
    }

    /// <summary>Reads the map's object animation tables without preparing geometry or placements.</summary>
    internal static RedguardRgmAnimationTable ReadAnimations(Stream stream, CancellationToken cancellationToken)
    {
        var bytes = RedguardSceneBytes.Read(stream, MaximumSourceBytes, cancellationToken);
        return ReadAnimations(bytes, Scan(bytes, cancellationToken), cancellationToken);
    }

    private static RedguardRgmAnimationTable ReadAnimations(byte[] bytes, IReadOnlyList<RedguardRgmChunk> chunks,
        CancellationToken cancellationToken) =>
        RedguardRgmAnimations.Read(Payload(bytes, chunks, "RAHD"), Payload(bytes, chunks, "RAAN"),
            Payload(bytes, chunks, "RAGR"), cancellationToken);

    private static IReadOnlyList<RedguardRgmChunk> Scan(byte[] bytes, CancellationToken cancellationToken)
    {
        if (bytes.Length < 20 || !bytes.AsSpan(0, 4).SequenceEqual("RAHD"u8))
        {
            throw new InvalidDataException("The source does not begin with an RGM RAHD chunk.");
        }

        var chunks = new List<RedguardRgmChunk>();
        var interpreted = new HashSet<string>(StringComparer.Ordinal);
        var at = 0;
        while (at < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes.Length - at == 4 && bytes.AsSpan(at).SequenceEqual("END "u8))
            {
                return chunks.AsReadOnly();
            }

            if (bytes.Length - at < 8 || chunks.Count == MaximumChunks)
            {
                throw new InvalidDataException("The RGM chunk directory is truncated or exceeds its allowance.");
            }

            var tagBytes = bytes.AsSpan(at, 4);
            foreach (var value in tagBytes)
            {
                if (value < 0x20 || value > 0x7e)
                {
                    throw new InvalidDataException("An RGM tag is not printable ASCII.");
                }
            }

            var tag = Encoding.ASCII.GetString(tagBytes);
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at + 4));
            if (tag == "END " || length > bytes.Length - at - 8)
            {
                throw new InvalidDataException("An RGM chunk does not tile the source.");
            }

            if ((tag is "RAHD" or "MPOB" or "MPSO" or "MPSF" or "RAAN" or "RAGR") && !interpreted.Add(tag))
            {
                throw new InvalidDataException("Duplicate interpreted RGM chunks are ambiguous.");
            }

            if (tag == "RAHD" && (length < 8 ||
                8L + 165L * BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 8)) != length))
            {
                throw new InvalidDataException("The RAHD object records do not tile their chunk.");
            }

            chunks.Add(new RedguardRgmChunk(tag, at + 8, (int)length));
            at += 8 + (int)length;
        }

        throw new InvalidDataException("The RGM source has no exact final END terminator.");
    }

    private static ReadOnlySpan<byte> Payload(byte[] bytes, IReadOnlyList<RedguardRgmChunk> chunks, string tag)
    {
        foreach (var chunk in chunks)
        {
            if (chunk.Tag == tag)
            {
                return bytes.AsSpan(chunk.Offset, chunk.Length);
            }
        }

        return [];
    }
}
