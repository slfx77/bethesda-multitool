using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace BethesdaMultitool.Core.Formats.FaceGen.Egt;

/// <summary>
///     A complete little-endian FREGT003 texture-morph document as <see cref="EgtReader" /> accepted it: the texel domain,
///     both morph families with their planes in image order, and the source identity.
/// </summary>
/// <remarks>
///     Every instance comes out of <see cref="EgtReader.Read" />, including the synthetic ones
///     <see cref="CreateFromMorphs" /> makes for tests and analysis tools, so a document has always passed the strict
///     profile. The morph arrays are the reader's own; consumers read them and never modify them.
/// </remarks>
internal sealed class EgtDocument
{
    private readonly byte[] _header;

    /// <summary>Publishes the reader-owned header copy and morph arrays without copying them again.</summary>
    /// <param name="rows">The validated texel rows.</param>
    /// <param name="cols">The validated texel columns.</param>
    /// <param name="header">The reader-owned copy of the 64 header bytes.</param>
    /// <param name="symmetricMorphs">The symmetric family in source order.</param>
    /// <param name="asymmetricMorphs">The asymmetric family in source order.</param>
    /// <param name="sourceHash">Uppercase SHA-256 of the complete encoded document.</param>
    /// <param name="encodedSize">The exactly consumed source length in bytes.</param>
    internal EgtDocument(int rows, int cols, byte[] header, EgtMorph[] symmetricMorphs, EgtMorph[] asymmetricMorphs,
        string sourceHash, int encodedSize)
    {
        Rows = rows;
        Cols = cols;
        _header = header;
        SymmetricMorphs = symmetricMorphs;
        AsymmetricMorphs = asymmetricMorphs;
        SourceHash = sourceHash;
        EncodedSize = encodedSize;
    }

    /// <summary>Texel rows (the texture height).</summary>
    public int Rows { get; }

    /// <summary>Texel columns (the texture width).</summary>
    public int Cols { get; }

    /// <summary>Symmetric morphs in source order; the FGTS coefficients weight these.</summary>
    public EgtMorph[] SymmetricMorphs { get; }

    /// <summary>Asymmetric morphs in source order (none in any retail file).</summary>
    public EgtMorph[] AsymmetricMorphs { get; }

    /// <summary>The opaque basis word at byte 24 (81 in every retail file), kept as identity and not interpreted.</summary>
    public uint BasisKey => BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(24));

    /// <summary>The 36 reserved header bytes after the basis word.</summary>
    public ReadOnlyMemory<byte> Reserved => _header.AsMemory(28, 36);

    /// <summary>Uppercase SHA-256 over the exact complete source file.</summary>
    public string SourceHash { get; }

    /// <summary>The exactly consumed encoded file length.</summary>
    public int EncodedSize { get; }

    /// <summary>
    ///     Builds a document from in-memory morphs for tests and analysis tools: the morphs are encoded as FREGT003 (basis
    ///     word 0, reserved bytes zero, no asymmetric family, rows stored bottom to top and padded to eight bytes) and read
    ///     back through <see cref="EgtReader.Read" />, so a synthetic document passes the same strict checks as a file.
    /// </summary>
    /// <param name="cols">Texel columns.</param>
    /// <param name="rows">Texel rows.</param>
    /// <param name="symmetricMorphs">Morphs whose planes hold <paramref name="rows" /> * <paramref name="cols" /> texels in image order.</param>
    /// <returns>The strict document; its planes are fresh copies.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    /// <exception cref="ArgumentException">A plane holds the wrong number of texels.</exception>
    /// <exception cref="InvalidDataException">The strict reader refused the encoding, for example a non-finite scale.</exception>
    /// <exception cref="NotSupportedException">A dimension or the morph count exceeds the reader's bounded profile.</exception>
    internal static EgtDocument CreateFromMorphs(int cols, int rows, EgtMorph[] symmetricMorphs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cols);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        ArgumentNullException.ThrowIfNull(symmetricMorphs);
        var stride = EgtReader.AlignedRowStride(cols);
        var morphBytes = checked(4 + EgtReader.ChannelCount * stride * rows);
        var bytes = new byte[checked(EgtReader.HeaderSize + symmetricMorphs.Length * morphBytes)];
        "FREGT003"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)rows);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), (uint)cols);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)symmetricMorphs.Length);
        var offset = EgtReader.HeaderSize;
        foreach (var morph in symmetricMorphs)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), morph.Scale);
            offset += 4;
            foreach (var plane in new[] { morph.DeltaR, morph.DeltaG, morph.DeltaB })
            {
                if (plane.Length != cols * rows)
                {
                    throw new ArgumentException($"Every plane must hold {cols * rows} texels.", nameof(symmetricMorphs));
                }

                for (var fileRow = 0; fileRow < rows; fileRow++)
                {
                    MemoryMarshal.AsBytes(plane.AsSpan((rows - 1 - fileRow) * cols, cols)).CopyTo(bytes.AsSpan(offset));
                    offset += stride;
                }
            }
        }

        return EgtReader.Read(bytes);
    }
}
