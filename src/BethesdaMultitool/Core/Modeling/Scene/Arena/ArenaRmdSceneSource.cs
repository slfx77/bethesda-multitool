using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     An RMD wilderness chunk prepared for the scene: its bytes and SHA-256, the form its arithmetic established, how many
///     bytes the stream used, and the planes BMT's <see cref="ArenaRmdFile" /> parses from the same bytes.
/// </summary>
/// <remarks>
///     <para>
///         An RMD has no magic, so the arithmetic is the whole content test (<see cref="Measure" />): the raw form is a first
///         word of 0 and exactly <see cref="ArenaRmdFile.UncompressedFileLength" /> bytes (the length word is then already
///         the first floor voxel); the RLE form is a first word of exactly 12,288 (three 64 x 64 planes) followed by signed
///         word packets that produce exactly 12,288 words without a zero header, an overrun or a packet running past the
///         end. Measured 2026-10-07 over every file of the retail install (2,441 GLOBAL.BSA entries and the loose data
///         directory): the raw arithmetic claims exactly the 4 raw RMDs and the RLE arithmetic exactly the 70 compressed
///         ones, no other file. The probe additionally requires the <c>.RMD</c> name, as BMT gates every no-magic
///         format.
///     </para>
///     <para>
///         Trailing bytes: 7 of the 70 retail RLE chunks carry 2 to 458 bytes after the stream (WILD032, 043, 044, 045,
///         047, 049, 051); the parser stops at 12,288 words and never reads them, and the scene keeps them in the chunk
///         row.
///     </para>
/// </remarks>
internal sealed class ArenaRmdSceneSource
{
    /// <summary>The words three 64 x 64 planes hold, the RLE form's first word.</summary>
    public const int PlaneWords = ArenaRmdFile.VoxelsPerLayer * 3;

    /// <summary>The fixed reason content that does not meet either form is not read.</summary>
    public const string FormReason =
        "the chunk is neither a raw RMD (first word 0, exactly 24,576 bytes) nor a word-RLE RMD whose packets decode " +
        "exactly 12,288 words inside the file";

    private ArenaRmdSceneSource(byte[] bytes, string sha256, ArenaRmdFile chunk, bool compressed, int streamBytes)
    {
        Bytes = bytes;
        Sha256 = sha256;
        Chunk = chunk;
        IsCompressed = compressed;
        StreamBytes = streamBytes;
    }

    /// <summary>The whole chunk.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The parsed planes.</summary>
    public ArenaRmdFile Chunk { get; }

    /// <summary>True for the RLE form.</summary>
    public bool IsCompressed { get; }

    /// <summary>The bytes the stream uses: the length word and every packet, or the whole raw file.</summary>
    public int StreamBytes { get; }

    /// <summary>The bytes after the stream (0 for a raw chunk).</summary>
    public int TrailingBytes => Bytes.Length - StreamBytes;

    /// <summary>
    ///     The arithmetic of either form (see the type remarks), without allocating a plane: the bytes the stream uses,
    ///     or null when the content meets neither form. A raw chunk needs its whole length known.
    /// </summary>
    /// <param name="content">The chunk, or a prefix of it.</param>
    /// <param name="length">The chunk's whole length when known.</param>
    /// <param name="compressed">Whether the RLE form matched.</param>
    /// <returns>The stream's byte count, or null.</returns>
    public static int? Measure(ReadOnlySpan<byte> content, long? length, out bool compressed)
    {
        compressed = false;
        if (content.Length < 2)
        {
            return null;
        }

        var words = BinaryPrimitives.ReadUInt16LittleEndian(content);
        if (words == 0)
        {
            return length == ArenaRmdFile.UncompressedFileLength ? ArenaRmdFile.UncompressedFileLength : null;
        }

        if (words != PlaneWords)
        {
            return null;
        }

        var read = 2;
        var written = 0;
        while (written < PlaneWords)
        {
            if (read + 2 > content.Length)
            {
                return null;
            }

            var sample = BinaryPrimitives.ReadInt16LittleEndian(content[read..]);
            read += 2;
            if (sample == 0)
            {
                return null;
            }

            var count = sample > 0 ? sample : -sample;
            var needed = sample > 0 ? count * 2 : 2;
            if (written + count > PlaneWords || read + needed > content.Length)
            {
                return null;
            }

            read += needed;
            written += count;
        }

        compressed = true;
        return read;
    }

    /// <summary>Prepares a whole chunk (see the type remarks).</summary>
    /// <param name="bytes">The whole chunk.</param>
    /// <param name="fileName">Its file name.</param>
    /// <param name="cancellationToken">Cancels before parsing.</param>
    /// <returns>The prepared chunk.</returns>
    /// <exception cref="NotSupportedException">The bytes meet neither form.</exception>
    public static ArenaRmdSceneSource Read(byte[] bytes, string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        cancellationToken.ThrowIfCancellationRequested();
        if (Measure(bytes, bytes.Length, out var compressed) is not { } stream)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' ({bytes.Length} bytes): {FormReason}."));
        }

        var chunk = ArenaRmdFile.Parse(bytes, fileName);
        return new ArenaRmdSceneSource(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), chunk, compressed,
            stream);
    }
}
