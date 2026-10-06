using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One parsed level for the scene reader (cut-2 SCENE-3D plan, slice S1): BMT's <see cref="Bs6File" /> parse, the
///     level's SHA-256, and every chunk of the GNRL tree located by its header offset, in pre-order, with the chunks of
///     the placements, flats and lights the parser interprets, in the parser's order.
/// </summary>
/// <remarks>
///     The parser (<see cref="Bs6File.Parse" />) walks every chunk by its own declared length and interprets only the
///     first OBJS, LITS and FLAS group and, inside each record, the first child of each tag; this type adds only
///     locations, so the scene's census (<see cref="Bs6SceneCoverage" />) can name every chunk the parser does not
///     interpret. The GNRL chunk must span the whole level: anything before or after it is no chunk of the level
///     (the probe declines such a source; a read that still meets one fails).
/// </remarks>
internal sealed class Bs6SceneLevel
{
    private Bs6SceneLevel(string name, byte[] bytes, Bs6File file, IReadOnlyList<Bs6SceneChunk> chunks,
        IReadOnlyList<int> objectChunks, IReadOnlyList<int> flatChunks, IReadOnlyList<int> lightChunks)
    {
        Name = name;
        Bytes = bytes;
        File = file;
        Chunks = chunks;
        ObjectChunks = objectChunks;
        FlatChunks = flatChunks;
        LightChunks = lightChunks;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The level's file or entry name.</summary>
    public string Name { get; }

    /// <summary>The level's bytes, as read.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The parser's view: mesh list, placements, flats, lights and the level facts.</summary>
    public Bs6File File { get; }

    /// <summary>Every chunk of the GNRL tree in pre-order (GNRL first).</summary>
    public IReadOnlyList<Bs6SceneChunk> Chunks { get; }

    /// <summary>The chunk ordinal of each placement in <see cref="Bs6File.Objects" /> order (the first OBJS group's OBJD chunks).</summary>
    public IReadOnlyList<int> ObjectChunks { get; }

    /// <summary>The chunk ordinal of each flat in <see cref="Bs6File.Flats" /> order (the first FLAS group's FLAD chunks).</summary>
    public IReadOnlyList<int> FlatChunks { get; }

    /// <summary>The chunk ordinal of each light in <see cref="Bs6File.Lights" /> order (the first LITS group's LITD chunks).</summary>
    public IReadOnlyList<int> LightChunks { get; }

    /// <summary>Parses a level and locates its chunks.</summary>
    /// <param name="bytes">The whole level.</param>
    /// <param name="name">The level's name, for messages.</param>
    /// <returns>The parsed level.</returns>
    /// <exception cref="InvalidDataException">
    ///     The bytes are not a level (no GNRL root, a chunk past its parent's end), or the GNRL chunk does not span them.
    /// </exception>
    public static Bs6SceneLevel Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        var file = Bs6File.Parse(bytes, name);
        if ((long)file.Root.Payload.Length + 8 != bytes.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{name}: the GNRL chunk spans {file.Root.Payload.Length + 8L} of the level's {bytes.Length} bytes."));
        }

        var chunks = new List<Bs6SceneChunk>();
        var ordinals = new Dictionary<Bs6Chunk, int>(ReferenceEqualityComparer.Instance);
        Add(file.Root, 0, -1, chunks, ordinals);
        return new Bs6SceneLevel(name, bytes, file, chunks.AsReadOnly(),
            GroupMembers(file.Root, "OBJS", "OBJD", ordinals),
            GroupMembers(file.Root, "FLAS", "FLAD", ordinals),
            GroupMembers(file.Root, "LITS", "LITD", ordinals));
    }

    /// <summary>The chunk ordinal of the first child of <paramref name="parent" /> with a tag, or -1.</summary>
    /// <param name="parent">The parent chunk's ordinal.</param>
    /// <param name="tag">The tag.</param>
    /// <returns>The child's ordinal, or -1 when the parent has no such child.</returns>
    public int FirstChild(int parent, string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        for (var index = parent + 1; index < Chunks.Count && Chunks[index].Depth > Chunks[parent].Depth; index++)
        {
            if (Chunks[index].Parent == parent && string.Equals(Chunks[index].Tag, tag, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static void Add(Bs6Chunk chunk, int depth, int parent, List<Bs6SceneChunk> chunks,
        Dictionary<Bs6Chunk, int> ordinals)
    {
        if (!MemoryMarshal.TryGetArray(chunk.Payload, out var segment))
        {
            throw new InvalidDataException("A level chunk's payload is not a slice of the level's bytes.");
        }

        var index = chunks.Count;
        chunks.Add(new Bs6SceneChunk(index, chunk.Tag, segment.Offset - 8, chunk.Payload.Length, depth, parent, chunk));
        ordinals[chunk] = index;
        foreach (var child in chunk.Children)
        {
            Add(child, depth + 1, index, chunks, ordinals);
        }
    }

    /// <summary>The ordinals of the record chunks of the first group with a tag directly under GNRL, in order.</summary>
    private static IReadOnlyList<int> GroupMembers(Bs6Chunk root, string group, string record,
        Dictionary<Bs6Chunk, int> ordinals)
    {
        var first = root.Children.FirstOrDefault(c => string.Equals(c.Tag, group, StringComparison.Ordinal));
        if (first is null)
        {
            return [];
        }

        return first.Children.Where(c => string.Equals(c.Tag, record, StringComparison.Ordinal))
            .Select(c => ordinals[c]).ToList().AsReadOnly();
    }
}
