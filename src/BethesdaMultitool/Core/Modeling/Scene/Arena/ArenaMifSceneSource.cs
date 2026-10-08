using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     A MIF map prepared for the scene: its bytes and SHA-256, its chunk table from a strict structure walk, and the map
///     BMT's <see cref="ArenaMifFile" /> parses from the same bytes (one decode path for the voxel planes).
/// </summary>
/// <remarks>
///     <para>
///         The walk is the parser's own (<see cref="ArenaMifFile.Parse" /> and <c>ArenaMifLevel.TryParse</c>): an MHDR
///         header of its u16 size (at least 25 bytes, the fields the parser reads), then LEVL blocks; inside a level, chunks
///         of a known tag (<see cref="KnownLevelTags" />, the parser's switch) follow one another by their u16 sizes up to the
///         level's declared end, and an unknown tag ends the level. The level advance is the cursor, not the declared size,
///         exactly as the parser advances (WILD.MIF's LEVL size is six bytes short of the truth).
///     </para>
///     <para>
///         Strictness: the walk must end exactly at the end of the file ("tiles"); measured on retail, all 554 map
///         occurrences (533 in GLOBAL.BSA, 21 loose) tile, with a 61-byte header each. A map that does not tile, carries no
///         level, or exceeds <see cref="ArenaSceneFormat.MaximumMapSide" /> or <see cref="ArenaSceneFormat.MaximumLevels" />
///         is refused before any plane is decoded.
///     </para>
/// </remarks>
internal sealed class ArenaMifSceneSource
{
    /// <summary>The tag every map opens with.</summary>
    public const string HeaderTag = "MHDR";

    /// <summary>The tag of a level block.</summary>
    public const string LevelTag = "LEVL";

    /// <summary>The bytes of a chunk header: a four-character tag and a u16 size.</summary>
    public const int ChunkHeaderBytes = 6;

    /// <summary>The fewest MHDR payload bytes the parser reads (through the depth word at +23).</summary>
    public const int MinimumHeaderBytes = 25;

    /// <summary>The fixed reason a map whose chunks do not tile it is declined.</summary>
    public const string TilingReason =
        "the map's MHDR and LEVL chunks do not tile it exactly (bytes are left over, or a chunk runs past the end); the " +
        "map is not read";

    /// <summary>The fixed reason a map without a level is declined.</summary>
    public const string NoLevelReason = "the map holds no LEVL block, so there is nothing to build";

    /// <summary>The level chunk tags the parser knows (<c>ArenaMifLevel.TryParse</c>); any other tag ends a level.</summary>
    public static IReadOnlySet<string> KnownLevelTags { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "FLOR", "MAP1", "MAP2", "NAME", "INFO", "NUMF", "LOCK", "TRIG", "TARG", "FLAT", "INNS", "LOOT", "STOR"
    };

    private ArenaMifSceneSource(byte[] bytes, string sha256, ArenaMifFile map, IReadOnlyList<ArenaSceneChunk> chunks,
        int headerBytes)
    {
        Bytes = bytes;
        Sha256 = sha256;
        Map = map;
        Chunks = chunks;
        HeaderBytes = headerBytes;
    }

    /// <summary>The whole map.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The parsed map.</summary>
    public ArenaMifFile Map { get; }

    /// <summary>Every chunk the walk found: MHDR, then each LEVL header followed by its chunks, in file order.</summary>
    public IReadOnlyList<ArenaSceneChunk> Chunks { get; }

    /// <summary>The MHDR payload size the header declares (61 on every retail map).</summary>
    public int HeaderBytes { get; }

    /// <summary>The outcome of a structure walk.</summary>
    /// <param name="Chunks">Every chunk found before the walk stopped.</param>
    /// <param name="Levels">The LEVL blocks found.</param>
    /// <param name="Width">The header's width.</param>
    /// <param name="Depth">The header's depth.</param>
    /// <param name="HeaderBytes">The header's declared payload size.</param>
    /// <param name="Tiles">Whether the walk ended exactly at the end of the content.</param>
    internal sealed record WalkResult(IReadOnlyList<ArenaSceneChunk> Chunks, int Levels, int Width, int Depth,
        int HeaderBytes, bool Tiles);

    /// <summary>
    ///     Walks a map's structure (see the type remarks) without decoding a plane. Null when the content does not open
    ///     with an MHDR header the parser would accept (the tag, at least 67 bytes, a 25-byte header, a non-empty map).
    /// </summary>
    /// <param name="content">The map, or a prefix of it (a prefix never tiles).</param>
    /// <returns>The walk, or null.</returns>
    public static WalkResult? Walk(ReadOnlySpan<byte> content)
    {
        if (content.Length < ChunkHeaderBytes + ArenaMifFile.HeaderPayloadSize || !content[..4].SequenceEqual("MHDR"u8))
        {
            return null;
        }

        var headerBytes = BinaryPrimitives.ReadUInt16LittleEndian(content[4..]);
        var available = Math.Min(headerBytes, content.Length - ChunkHeaderBytes);
        if (available < MinimumHeaderBytes)
        {
            return null;
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(content[(ChunkHeaderBytes + 21)..]);
        var depth = BinaryPrimitives.ReadUInt16LittleEndian(content[(ChunkHeaderBytes + 23)..]);
        if (width == 0 || depth == 0)
        {
            return null;
        }

        var chunks = new List<ArenaSceneChunk> { new(0, HeaderTag, headerBytes, -1) };
        var offset = (long)headerBytes + ChunkHeaderBytes;
        var levels = 0;
        while (offset < content.Length)
        {
            var remaining = content.Length - (int)offset;
            if (remaining < ChunkHeaderBytes || !content.Slice((int)offset, 4).SequenceEqual("LEVL"u8))
            {
                break;
            }

            var level = levels++;
            var declared = BinaryPrimitives.ReadUInt16LittleEndian(content[((int)offset + 4)..]);
            chunks.Add(new ArenaSceneChunk((int)offset, LevelTag, declared, level));
            var cursor = (long)ChunkHeaderBytes;
            var declaredEnd = Math.Min(cursor + declared, remaining);
            while (cursor + ChunkHeaderBytes <= declaredEnd)
            {
                var at = (int)(offset + cursor);
                var tag = ArenaMifFile.SafeTag(content.Slice(at, 4));
                if (!KnownLevelTags.Contains(tag))
                {
                    break;
                }

                var size = BinaryPrimitives.ReadUInt16LittleEndian(content[(at + 4)..]);
                chunks.Add(new ArenaSceneChunk(at, tag, size, level));
                cursor += ChunkHeaderBytes + size;
            }

            offset += Math.Max(cursor, ChunkHeaderBytes);
        }

        return new WalkResult(chunks, levels, width, depth, headerBytes, offset == content.Length);
    }

    /// <summary>
    ///     Why a complete walk cannot be read, or null when it can: it must tile, carry at least one level, and stay inside
    ///     the reader's map bounds.
    /// </summary>
    /// <param name="walk">A walk over the whole map.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(WalkResult walk)
    {
        ArgumentNullException.ThrowIfNull(walk);
        if (!walk.Tiles)
        {
            return TilingReason;
        }

        if (walk.Levels == 0)
        {
            return NoLevelReason;
        }

        if (walk.Width > ArenaSceneFormat.MaximumMapSide || walk.Depth > ArenaSceneFormat.MaximumMapSide)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the map declares {walk.Width} x {walk.Depth} voxels, more than the reader's " +
                $"{ArenaSceneFormat.MaximumMapSide} x {ArenaSceneFormat.MaximumMapSide} bound (retail maximum 128 x 128)");
        }

        return walk.Levels > ArenaSceneFormat.MaximumLevels
            ? string.Create(CultureInfo.InvariantCulture,
                $"the map carries {walk.Levels} levels, more than the reader's {ArenaSceneFormat.MaximumLevels} (retail " +
                $"maximum 32)")
            : null;
    }

    /// <summary>Prepares a whole map (see the type remarks).</summary>
    /// <param name="bytes">The whole map.</param>
    /// <param name="fileName">Its file name.</param>
    /// <param name="cancellationToken">Cancels before parsing.</param>
    /// <returns>The prepared map.</returns>
    /// <exception cref="NotSupportedException">The map does not tile, holds no level, or exceeds a bound.</exception>
    /// <exception cref="InvalidDataException">The header or a voxel plane is malformed.</exception>
    public static ArenaMifSceneSource Read(byte[] bytes, string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        cancellationToken.ThrowIfCancellationRequested();
        var walk = Walk(bytes) ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"'{fileName}' does not open with an MHDR header the Arena map parser accepts ({bytes.Length} bytes)."));
        if (Refusal(walk) is { } reason)
        {
            throw new NotSupportedException("'" + fileName + "': " + reason + ".");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var map = ArenaMifFile.Parse(bytes, fileName);
        if (map.Levels.Count != walk.Levels || map.Width != walk.Width || map.Depth != walk.Depth)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}': the structure walk found {walk.Levels} levels of {walk.Width} x {walk.Depth} voxels and " +
                $"the parser {map.Levels.Count} of {map.Width} x {map.Depth}."));
        }

        return new ArenaMifSceneSource(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), map, walk.Chunks,
            walk.HeaderBytes);
    }
}
