using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.FaceGen.Egm;

/// <summary>Reads the FREGM002 layout in either byte order, chosen by content, with exact length, bounded allocations and finite modes.</summary>
/// <remarks>
///     <para>
///         Layout: a 64-byte header (<c>FREGM002</c>; u32 vertex count at 8, symmetric mode count at 12, asymmetric mode
///         count at 16, an opaque basis key at 20, then 40 reserved bytes), then every symmetric and then every asymmetric
///         mode as a float32 scale and the vertex count's XYZ triples of int16.
///     </para>
///     <para>
///         Byte order, measured 2026-10-13 over the 275 New Vegas EGMs of each retail build: the PC and Xbox 360 files
///         are little-endian and byte-identical to each other; the PlayStation 3 stores all 275, in its separate
///         <c>FALLOUT - FACEGEN.BSA</c>, as the same layout with every u32, float32 and int16 byte-swapped and the magic
///         and reserved bytes as stored, and each decodes bit for bit equal to its PC counterpart (22,000 of 22,000
///         modes). The magic reads the same in both orders, so the order comes from the framing: little-endian when its
///         header words frame the input exactly, as this reader always required; otherwise big-endian when those do.
///         Both can frame the input only when it has no modes and its vertex word's first and last bytes are zero; that
///         document is read little-endian, as before. When neither frames it, the refusal is the little-endian one
///         unless only the big-endian words fit the profile, so a truncated big-endian file reports its length.
///     </para>
///     <para>
///         The header decides the order of every field: a body has no byte order of its own to check, so a big-endian
///         header over a little-endian body reads as big-endian throughout.
///     </para>
/// </remarks>
public static class EgmReader
{
    /// <summary>Maximum encoded input supported by this bounded reader.</summary>
    public const int MaximumEncodedBytes = 16 * 1024 * 1024;
    /// <summary>Maximum complete vertex domain supported by this reader.</summary>
    public const int MaximumVertices = 500_000;
    /// <summary>Maximum symmetric or asymmetric modes, matching the existing carving profile's independent family caps.</summary>
    public const int MaximumModesPerFamily = 200;

    /// <summary>Reads one bounded file and releases its handle before returning owned document data.</summary>
    /// <param name="path">The explicit filesystem path to one EGM document.</param>
    /// <param name="cancellationToken">Cancellation checked before opening, during I/O and while parsing modes.</param>
    /// <returns>A complete document whose retained arrays do not depend on the file handle or input buffer.</returns>
    /// <exception cref="NotSupportedException">The revision or declared resource limits are unsupported.</exception>
    /// <exception cref="InvalidDataException">The complete bytes contain invalid framing, counts or arithmetic.</exception>
    /// <exception cref="IOException">The file cannot be read completely or changes length during the read.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested before or during the operation.</exception>
    public static async Task<EgmDocument> ReadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > MaximumEncodedBytes)
        {
            throw new NotSupportedException($"EGM exceeds the {MaximumEncodedBytes}-byte input limit.");
        }
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        var extra = new byte[1];
        if (await stream.ReadAsync(extra, cancellationToken).ConfigureAwait(false) != 0)
        {
            throw new IOException("EGM file length changed while being read.");
        }
        return Read(bytes, cancellationToken);
    }

    /// <summary>Parses both mode families and preserves every header field without interpreting an unknown basis version.</summary>
    /// <param name="bytes">One complete encoded document in either byte order; retained fields are copied before returning.</param>
    /// <param name="cancellationToken">Cancellation checked before allocation and at bounded parsing intervals.</param>
    /// <returns>An owned document with original packed values, its byte order and the exact source SHA-256.</returns>
    /// <exception cref="NotSupportedException">The revision or declared resource limits are unsupported.</exception>
    /// <exception cref="InvalidDataException">Framing, counts, stored scales or decoded displacements are invalid.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested during an authored check.</exception>
    public static EgmDocument Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (bytes.Length < 64)
        {
            throw new InvalidDataException("EGM header is truncated.");
        }
        if (bytes.Length > MaximumEncodedBytes)
        {
            throw new NotSupportedException($"EGM exceeds the {MaximumEncodedBytes}-byte input limit.");
        }
        if (!bytes[..8].SequenceEqual("FREGM002"u8))
        {
            throw new NotSupportedException("Only FREGM002 input is supported.");
        }
        var header = SelectByteOrder(bytes);
        var vertexCount = (int)header.VertexCount;
        var offset = 64;
        var symmetric = ReadModes(bytes, ref offset, vertexCount, (int)header.SymmetricCount, header.BigEndian,
            cancellationToken);
        var asymmetric = ReadModes(bytes, ref offset, vertexCount, (int)header.AsymmetricCount, header.BigEndian,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new EgmDocument(vertexCount, header.BasisKey, bytes.Slice(24, 40).ToArray(), symmetric, asymmetric,
            Convert.ToHexString(SHA256.HashData(bytes)), bytes.Length, header.BigEndian);
    }

    /// <summary>Chooses the byte order whose header words frame the complete input exactly, little-endian first.</summary>
    /// <param name="bytes">The complete input, at least 64 bytes long with the FREGM002 magic already checked.</param>
    /// <returns>The header words in the order that frames the input.</returns>
    /// <exception cref="NotSupportedException">The declared counts exceed this reader's bounded profile in either order.</exception>
    /// <exception cref="InvalidDataException">Neither order frames the input exactly.</exception>
    private static HeaderWords SelectByteOrder(ReadOnlySpan<byte> bytes)
    {
        var little = HeaderWords.Parse(bytes, bigEndian: false);
        var littleRefusal = little.Refusal(bytes.Length);
        if (littleRefusal is null)
        {
            return little;
        }
        var big = HeaderWords.Parse(bytes, bigEndian: true);
        var bigRefusal = big.Refusal(bytes.Length);
        if (bigRefusal is null)
        {
            return big;
        }
        throw big.FitsProfile && !little.FitsProfile ? bigRefusal : littleRefusal;
    }

    /// <summary>Copies one source family after the complete document length has been validated with wide arithmetic.</summary>
    /// <param name="bytes">The complete input with exact framing already checked.</param>
    /// <param name="offset">The current source position, advanced past this family's modes.</param>
    /// <param name="vertexCount">The bounded complete number of XYZ triples per mode.</param>
    /// <param name="modeCount">The bounded number of modes in this family.</param>
    /// <param name="bigEndian">Whether every scale and packed component is stored big-endian, as the header words are.</param>
    /// <param name="cancellationToken">Cancellation checked per mode and every 4096 packed components.</param>
    /// <returns>A newly owned array of original packed basis modes.</returns>
    /// <exception cref="InvalidDataException">A scale or decoded displacement is non-finite.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested during an authored check.</exception>
    private static EgmBasisMode[] ReadModes(ReadOnlySpan<byte> bytes, ref int offset, int vertexCount, int modeCount,
        bool bigEndian, CancellationToken cancellationToken)
    {
        var result = new EgmBasisMode[modeCount];
        for (var mode = 0; mode < result.Length; mode++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scale = bigEndian
                ? BinaryPrimitives.ReadSingleBigEndian(bytes[offset..])
                : BinaryPrimitives.ReadSingleLittleEndian(bytes[offset..]);
            offset += 4;
            if (!float.IsFinite(scale))
            {
                throw new InvalidDataException("EGM contains a non-finite mode scale.");
            }
            var packed = new short[checked(vertexCount * 3)];
            for (var component = 0; component < packed.Length; component++)
            {
                if ((component & 4095) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
                var value = bigEndian
                    ? BinaryPrimitives.ReadInt16BigEndian(bytes[offset..])
                    : BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]);
                offset += 2;
                if (!float.IsFinite(value * scale))
                {
                    throw new InvalidDataException("EGM scaled mode displacement overflows a finite coordinate.");
                }
                packed[component] = value;
            }
            result[mode] = new EgmBasisMode(scale, packed);
        }
        return result;
    }

    /// <summary>The four header words at bytes 8 to 23, read in one byte order.</summary>
    /// <param name="VertexCount">The declared complete domain size.</param>
    /// <param name="SymmetricCount">The declared symmetric mode count.</param>
    /// <param name="AsymmetricCount">The declared asymmetric mode count.</param>
    /// <param name="BasisKey">The opaque geometry-basis word.</param>
    /// <param name="BigEndian">Whether the words were read big-endian.</param>
    private readonly record struct HeaderWords(uint VertexCount, uint SymmetricCount, uint AsymmetricCount, uint BasisKey,
        bool BigEndian)
    {
        /// <summary>Whether the counts are nonzero where required and within this reader's bounded profile.</summary>
        internal bool FitsProfile => VertexCount != 0 && VertexCount <= MaximumVertices &&
                                     SymmetricCount <= MaximumModesPerFamily && AsymmetricCount <= MaximumModesPerFamily;

        /// <summary>Reads the four words in the requested order.</summary>
        /// <param name="bytes">The complete input, at least 64 bytes long.</param>
        /// <param name="bigEndian">Read the words big-endian instead of little-endian.</param>
        /// <returns>The words as declared in that order.</returns>
        internal static HeaderWords Parse(ReadOnlySpan<byte> bytes, bool bigEndian)
        {
            return new HeaderWords(Word(bytes[8..], bigEndian), Word(bytes[12..], bigEndian), Word(bytes[16..], bigEndian),
                Word(bytes[20..], bigEndian), bigEndian);
        }

        /// <summary>
        ///     The reason these words cannot frame an input of <paramref name="length" /> bytes, checked in the reader's
        ///     order (empty domain, bounded profile, exact length), or null when they frame it exactly.
        /// </summary>
        /// <param name="length">The complete input length in bytes.</param>
        /// <returns>The refusal to throw for these words, or null.</returns>
        internal Exception? Refusal(int length)
        {
            if (VertexCount == 0)
            {
                return new InvalidDataException("EGM requires a nonempty vertex domain.");
            }
            if (!FitsProfile)
            {
                return new NotSupportedException("EGM declared counts exceed this reader's bounded profile.");
            }
            var expectedSize = 64L + ((long)SymmetricCount + AsymmetricCount) * (4L + VertexCount * 6L);
            return expectedSize == length
                ? null
                : new InvalidDataException($"EGM exact encoded length is {expectedSize}, but the input has {length} bytes.");
        }

        /// <summary>Reads one unsigned header word in the requested order.</summary>
        /// <param name="bytes">The input starting at the word.</param>
        /// <param name="bigEndian">Read big-endian instead of little-endian.</param>
        /// <returns>The word's value.</returns>
        private static uint Word(ReadOnlySpan<byte> bytes, bool bigEndian)
        {
            return bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }
    }
}
