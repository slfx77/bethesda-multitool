using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The chunks every random dungeon level is assembled from: the levels of RANDOM1.MIF, each a 32 x 32 MAP1 and FLOR
///     with its TARG, TRIG and LOCK lists, as the chunk reader 0000:2A73 takes them.
///     <para>
///         Which file (<see cref="TryRead" />): 0000:299F opens the name at DGROUP:6540 through 0000:6B26, which tries the
///         plain file first (int 21h AX = 3D02) and falls back to GLOBAL.BSA (0000:692E) only when that open fails, so the
///         loose file when the install has one, else the archived entry, never both; <see cref="Residency" /> says which.
///         Every retail release ships the loose file (Steam, the v1.07 CD and the v1.04 floppy disk 8 carry the same 22,880
///         bytes, SHA-256 48d36718...). ⚠ The copy in GLOBAL.BSA is a different revision: 25 of its 32 levels differ (0-11,
///         14-22, 25, 26, 29, 31) and it reproduces 8 of the 112 named dungeons generated from the loose file, so it is read
///         only when the game would read it (the RE verifier, TestOutput/arena-random-dungeon-re-verify-20261012, claim 3:
///         loose present, the emulated game matches the loose reference 112/112; loose hidden, the archived one 112/112).
///     </para>
///     <para>
///         Chunk k is the k-th LEVL record: the game seeks 0x43 (just past a 61-byte MHDR) and skips k records by their
///         LEVL size field (0000:EB88). <see cref="Parse" /> refuses a file whose sizes do not tile that walk to the end of
///         the file, so the parsed levels and the game's walk name the same records, and a file whose header does not say
///         32 x 32, the chunk the generator places every 32 voxels (RANDOM1's does), rather than guess at another size.
///     </para>
/// </summary>
internal sealed class ArenaRandomDungeonChunks
{
    /// <summary>The file 0000:299F opens (DGROUP:6540).</summary>
    public const string FileName = "RANDOM1.MIF";

    /// <summary>Voxels on a chunk's side.</summary>
    public const int ChunkSize = 32;

    /// <summary>Where the first LEVL record starts: the game seeks there directly (0x43, past a 61-byte MHDR).</summary>
    public const int FirstLevelOffset = 0x43;

    private ArenaRandomDungeonChunks(string name, string sha256, bool fromArchive, IReadOnlyList<ArenaMifLevel> chunks)
    {
        Name = name;
        Sha256 = sha256;
        Residency = fromArchive ? ArenaDataFileResidency.Archive : ArenaDataFileResidency.Loose;
        Chunks = chunks;
    }

    /// <summary>The file the chunks were read from.</summary>
    public string Name { get; }

    /// <summary>The SHA-256 of the file's bytes, lowercase hexadecimal (the provenance every generated level states).</summary>
    public string Sha256 { get; }

    /// <summary>
    ///     Where the bytes came from: <see cref="ArenaDataFileResidency.Loose" /> (the loose file, which the game opens even
    ///     when GLOBAL.BSA also holds one) or <see cref="ArenaDataFileResidency.Archive" /> (the GLOBAL.BSA fallback).
    /// </summary>
    public ArenaDataFileResidency Residency { get; }

    /// <summary>The residency as the generated documents state it: <c>loose</c>, or <c>GLOBAL.BSA</c>.</summary>
    public string ResidencyLabel => Residency == ArenaDataFileResidency.Archive ? ArenaLevelLibrary.GlobalArchiveName : "loose";

    /// <summary>The chunks, in file order (chunk k is RANDOM1.MIF level k; 32 in the retail file).</summary>
    public IReadOnlyList<ArenaMifLevel> Chunks { get; }

    /// <summary>Parses RANDOM1.MIF's bytes.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <param name="fromArchive">Whether GLOBAL.BSA served the bytes (the fallback) rather than a loose file.</param>
    /// <returns>The chunks.</returns>
    /// <exception cref="InvalidDataException">The file is not laid out the way the game reads it (see the type remarks).</exception>
    public static ArenaRandomDungeonChunks Parse(ReadOnlySpan<byte> bytes, string name, bool fromArchive = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        var map = ArenaMifFile.Parse(bytes, name);
        var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        if (headerSize != ArenaMifFile.HeaderPayloadSize)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' has an MHDR of {headerSize} bytes; the game seeks 0x43, past one of {ArenaMifFile.HeaderPayloadSize}."));
        }

        if (map.Width != ChunkSize || map.Depth != ChunkSize)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' declares {map.Width} x {map.Depth} levels; the generator places {ChunkSize} x {ChunkSize} chunks."));
        }

        var walked = WalkLevels(bytes, name);
        if (walked != map.Levels.Count || map.Levels.Count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' parses into {map.Levels.Count} level(s) but its LEVL sizes walk {walked} (0000:EB88 skips by the size field)."));
        }

        for (var k = 0; k < map.Levels.Count; k++)
        {
            var level = map.Levels[k];
            if (level.Map1.Length < ChunkSize * ChunkSize || level.Floor.Length < ChunkSize * ChunkSize)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' level {k} lacks a full MAP1 or FLOR plane."));
            }
        }

        return new ArenaRandomDungeonChunks(name, Convert.ToHexStringLower(SHA256.HashData(bytes)), fromArchive,
            map.Levels);
    }

    /// <summary>
    ///     Reads RANDOM1.MIF as 0000:6B26 opens it (see the type remarks): the loose file when the install has one, else the
    ///     GLOBAL.BSA entry, never both, the precedence <see cref="ArenaLevelLibrary.ReadFile" /> applies.
    /// </summary>
    /// <param name="library">The install's files.</param>
    /// <param name="reason">Why there are no chunks, when there are none.</param>
    /// <returns>The chunks, or null.</returns>
    public static ArenaRandomDungeonChunks? TryRead(ArenaLevelLibrary library, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(library);
        try
        {
            var bytes = library.ReadFile(FileName, out var fromArchive);
            if (bytes is null)
            {
                reason = "the install holds no " + FileName + ", loose or in " + ArenaLevelLibrary.GlobalArchiveName +
                         ": the file the game assembles every random dungeon from";
                return null;
            }

            var chunks = Parse(bytes, FileName, fromArchive);
            reason = null;
            return chunks;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            reason = FileName + " could not be read: " + error.Message;
            return null;
        }
    }

    /// <summary>The chunk the game copies for RANDOM1.MIF level <paramref name="index" />.</summary>
    /// <param name="index">The level index the generator drew.</param>
    /// <returns>The level.</returns>
    /// <exception cref="InvalidDataException">The file has no such level (the game would read past its records).</exception>
    public ArenaMifLevel Chunk(int index)
    {
        if (index < 0 || index >= Chunks.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The generator drew {Name} level {index}, but the file holds {Chunks.Count}; the game would read past its records."));
        }

        return Chunks[index];
    }

    /// <summary>The LEVL records the game's walk reaches: from 0x43, each skipped by its size field, ending at the file's end.</summary>
    private static int WalkLevels(ReadOnlySpan<byte> bytes, string name)
    {
        var count = 0;
        var offset = FirstLevelOffset;
        while (offset < bytes.Length)
        {
            if (offset + 6 > bytes.Length || !bytes.Slice(offset, 4).SequenceEqual("LEVL"u8))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' holds no LEVL record at 0x{offset:X} where the size walk lands."));
            }

            offset += 6 + BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]);
            count++;
        }

        if (offset != bytes.Length)
        {
            throw new InvalidDataException("'" + name + "': the last LEVL record runs past the end of the file.");
        }

        return count;
    }
}
