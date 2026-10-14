using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>Verifies complete EGM representation and malformed boundaries with authored synthetic bytes.</summary>
public sealed class EgmReaderTests
{
    /// <summary>The basis word is retained separately from forty reserved bytes, and both mode families cover every vertex.</summary>
    [Fact]
    public void RetainsBasisSourceIdentityAndAllPackedVertices()
    {
        var bytes = EgmFixture.Create();
        bytes[24] = 0xA7;
        bytes[63] = 0x13;
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        Assert.False(document.IsBigEndian);
        Assert.Equal(5, document.VertexCount);
        Assert.Equal(2001060901u, document.BasisKey);
        Assert.Equal(40, document.Reserved.Length);
        Assert.Equal(0xA7, document.Reserved.Span[0]);
        Assert.Equal(0x13, document.Reserved.Span[^1]);
        Assert.Equal(2, document.SymmetricModes.Count);
        Assert.Single(document.AsymmetricModes);
        Assert.Equal(15, document.SymmetricModes[0].PackedDeltas.Length);
        Assert.Equal(new Vector3(0, 5, 0), document.SymmetricModes[0].GetDelta(4));
        Assert.Equal(new Vector3(0, 0, -2), document.SymmetricModes[1].GetDelta(4));
        Assert.Equal(new Vector3(2, 0, 0), document.AsymmetricModes[0].GetDelta(4));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), document.SourceHash);
        Assert.Equal(166, document.EncodedSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AsymmetricModes[0].GetDelta(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AsymmetricModes[0].GetDelta(5));
        var unknownBasis = EgmReader.Read(EgmFixture.Create(0xFEDCBA98), TestContext.Current.CancellationToken);
        Assert.Equal(0xFEDCBA98u, unknownBasis.BasisKey);
    }

    /// <summary>Every proper prefix and a surplus suffix fail exact document framing.</summary>
    [Fact]
    public void RejectsAllTruncationsTrailingBytesAndUnknownMagic()
    {
        var bytes = EgmFixture.Create();
        for (var length = 0; length < bytes.Length; length++)
        {
            var prefix = bytes[..length];
            Assert.Throws<InvalidDataException>(() => EgmReader.Read(prefix, TestContext.Current.CancellationToken));
        }
        Assert.Throws<InvalidDataException>(() => EgmReader.Read([.. bytes, 1], TestContext.Current.CancellationToken));
        bytes[0] = 0;
        Assert.Throws<NotSupportedException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Hostile unsigned counts are rejected before allocations and valid zero-mode documents remain inspectable.</summary>
    [Fact]
    public void EnforcesCountCapsAndExactArithmetic()
    {
        foreach (var offset in new[] { 8, 12, 16 })
        {
            var bytes = EgmFixture.Create();
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), uint.MaxValue);
            Assert.Throws<NotSupportedException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
        }
        var empty = EgmFixture.Create();
        BinaryPrimitives.WriteUInt32LittleEndian(empty.AsSpan(8), 0);
        Assert.Throws<InvalidDataException>(() => EgmReader.Read(empty, TestContext.Current.CancellationToken));
        var zeroModes = EgmFixture.Create()[..64];
        BinaryPrimitives.WriteUInt32LittleEndian(zeroModes.AsSpan(12), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(zeroModes.AsSpan(16), 0);
        var zero = EgmReader.Read(zeroModes, TestContext.Current.CancellationToken);
        Assert.Equal(5, zero.VertexCount);
        Assert.Empty(zero.SymmetricModes);
        Assert.Empty(zero.AsymmetricModes);
    }

    /// <summary>Rejects non-finite stored scales and overflowing products despite otherwise finite source fields.</summary>
    [Fact]
    public void RejectsNonFiniteAndOverflowingModes()
    {
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var bytes = EgmFixture.Create();
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), value);
            Assert.Throws<InvalidDataException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
        }
        var overflow = EgmFixture.Create();
        BinaryPrimitives.WriteSingleLittleEndian(overflow.AsSpan(64), float.MaxValue);
        Assert.Throws<InvalidDataException>(() => EgmReader.Read(overflow, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The big-endian twin decodes to the little-endian document field for field: counts, basis key, reserved bytes,
    ///     every scale's bits and every packed component; only the byte order and the source hash differ. The fixture is
    ///     checked against hand-written bytes first, so a fixture that wrote little-endian could not pass.
    /// </summary>
    [Fact]
    public void BigEndianTwinDecodesEqualToItsLittleEndianSource()
    {
        var bytes = EgmFixture.CreateBigEndian();
        Assert.Equal("FREGM002"u8.ToArray(), bytes[..8]);
        Assert.Equal(new byte[] { 0, 0, 0, 5, 0, 0, 0, 2, 0, 0, 0, 1, 0x77, 0x45, 0xC4, 0x25 }, bytes[8..24]);
        Assert.Equal(new byte[] { 0x3F, 0, 0, 0, 0, 2 }, bytes[64..70]);
        var big = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        var little = EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken);
        Assert.True(big.IsBigEndian);
        Assert.False(little.IsBigEndian);
        Assert.Equal(little.VertexCount, big.VertexCount);
        Assert.Equal(little.BasisKey, big.BasisKey);
        Assert.Equal(little.Reserved.ToArray(), big.Reserved.ToArray());
        Assert.Equal(little.SymmetricModes.Count, big.SymmetricModes.Count);
        Assert.Equal(little.AsymmetricModes.Count, big.AsymmetricModes.Count);
        foreach (var (expected, actual) in little.SymmetricModes.Concat(little.AsymmetricModes)
                     .Zip(big.SymmetricModes.Concat(big.AsymmetricModes)))
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(expected.Scale), BitConverter.SingleToUInt32Bits(actual.Scale));
            Assert.Equal(expected.PackedDeltas.ToArray(), actual.PackedDeltas.ToArray());
        }
        Assert.Equal(new Vector3(0, 5, 0), big.SymmetricModes[0].GetDelta(4));
        Assert.Equal(new Vector3(0, 0, -2), big.SymmetricModes[1].GetDelta(4));
        Assert.Equal(new Vector3(2, 0, 0), big.AsymmetricModes[0].GetDelta(4));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), big.SourceHash);
        Assert.NotEqual(little.SourceHash, big.SourceHash);
        Assert.Equal(166, big.EncodedSize);
    }

    /// <summary>
    ///     With no modes the order still follows the framing: a big-endian vertex word reads big-endian, and a vertex word
    ///     with zero first and last bytes, which frames the input in both orders, reads little-endian, as the little-endian
    ///     reader always read it. Rejects a reader that prefers big-endian on that tie or ignores the header's order.
    /// </summary>
    [Fact]
    public void ZeroModeDocumentsFollowTheFramingAndTieLittleEndian()
    {
        var big = EgmFixture.CreateBigEndian()[..64];
        big.AsSpan(12, 8).Clear();
        var bigDocument = EgmReader.Read(big, TestContext.Current.CancellationToken);
        Assert.True(bigDocument.IsBigEndian);
        Assert.Equal(5, bigDocument.VertexCount);
        Assert.Equal(2001060901u, bigDocument.BasisKey);
        Assert.Empty(bigDocument.SymmetricModes);
        Assert.Empty(bigDocument.AsymmetricModes);

        var tie = EgmFixture.Create()[..64];
        tie.AsSpan(8, 12).Clear();
        tie[9] = 1;
        tie[10] = 2;
        var tieDocument = EgmReader.Read(tie, TestContext.Current.CancellationToken);
        Assert.False(tieDocument.IsBigEndian);
        Assert.Equal(0x00020100, tieDocument.VertexCount);
        Assert.Empty(tieDocument.SymmetricModes);
        Assert.Empty(tieDocument.AsymmetricModes);
    }

    /// <summary>
    ///     A header whose count words mix the two byte orders frames the input in neither and is refused: the vertex count
    ///     big-endian under little-endian mode counts, the reverse, and the two mode families in different orders. Rejects
    ///     a reader that chooses the order per field.
    /// </summary>
    /// <param name="bigEndianWords">The byte offsets of the count words written big-endian; the others stay little-endian.</param>
    [Theory]
    [InlineData(new[] { 8 })]
    [InlineData(new[] { 12, 16 })]
    [InlineData(new[] { 8, 12 })]
    [InlineData(new[] { 16 })]
    public void RejectsHeadersThatMixByteOrders(int[] bigEndianWords)
    {
        var bytes = EgmFixture.Create();
        foreach (var offset in bigEndianWords)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)));
        }
        Assert.Throws<NotSupportedException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Every proper prefix and a surplus suffix of the big-endian twin fail exact framing as invalid data, as the
    ///     little-endian layout's do. Rejects a reader that reports a truncated big-endian file through its little-endian
    ///     reading, whose counts exceed the profile.
    /// </summary>
    [Fact]
    public void RejectsAllBigEndianTruncationsAndTrailingBytes()
    {
        var bytes = EgmFixture.CreateBigEndian();
        for (var length = 0; length < bytes.Length; length++)
        {
            var prefix = bytes[..length];
            Assert.Throws<InvalidDataException>(() => EgmReader.Read(prefix, TestContext.Current.CancellationToken));
        }
        Assert.Throws<InvalidDataException>(() => EgmReader.Read([.. bytes, 1], TestContext.Current.CancellationToken));
    }

    /// <summary>A big-endian count above the bounded profile is unsupported before any allocation, as a little-endian one is.</summary>
    /// <param name="offset">The count word's byte offset.</param>
    /// <param name="value">The hostile big-endian value: one above the vertex or per-family mode cap.</param>
    [Theory]
    [InlineData(8, 500_001u)]
    [InlineData(12, 201u)]
    [InlineData(16, 201u)]
    public void EnforcesCountCapsOnBigEndianHeaders(int offset, uint value)
    {
        var bytes = EgmFixture.CreateBigEndian();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);
        Assert.Throws<NotSupportedException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Non-finite big-endian scales and overflowing products are refused, as little-endian ones are.</summary>
    [Fact]
    public void RejectsNonFiniteAndOverflowingBigEndianModes()
    {
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue })
        {
            var bytes = EgmFixture.CreateBigEndian();
            BinaryPrimitives.WriteSingleBigEndian(bytes.AsSpan(64), value);
            Assert.Throws<InvalidDataException>(() => EgmReader.Read(bytes, TestContext.Current.CancellationToken));
        }
    }

    /// <summary>
    ///     The header decides the order of every field: a big-endian header over the little-endian body reads the body
    ///     big-endian (scale bits 0x0000003F, first component 0x0200), because a body has no byte order of its own to
    ///     check. Rejects a reader that chooses each field's order separately.
    /// </summary>
    [Fact]
    public void HeaderByteOrderGovernsTheWholeBody()
    {
        var mixed = EgmFixture.CreateBigEndian();
        EgmFixture.Create().AsSpan(64).CopyTo(mixed.AsSpan(64));
        var document = EgmReader.Read(mixed, TestContext.Current.CancellationToken);
        Assert.True(document.IsBigEndian);
        Assert.Equal(0x0000003Fu, BitConverter.SingleToUInt32Bits(document.SymmetricModes[0].Scale));
        Assert.Equal((short)0x0200, document.SymmetricModes[0].PackedDeltas.Span[0]);
    }

    /// <summary>File length is bounded before allocation, handles are released and pre-cancellation precedes file opening.</summary>
    /// <returns>A task completing after bounded I/O and cancellation controls, with its authored temporary file removed.</returns>
    [Fact]
    public async Task BoundsFileReadsAndObservesCancellation()
    {
        var directory = Path.Combine("TestOutput", "egm-reader");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".egm");
        try
        {
            var bytes = EgmFixture.Create();
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
            var document = await EgmReader.ReadFileAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(166, document.EncodedSize);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                stream.SetLength(EgmReader.MaximumEncodedBytes + 1L);
            }
            await Assert.ThrowsAsync<NotSupportedException>(() => EgmReader.ReadFileAsync(path, TestContext.Current.CancellationToken));
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            Assert.Throws<OperationCanceledException>(() => EgmReader.Read(bytes, cancellation.Token));
            await Assert.ThrowsAsync<OperationCanceledException>(() => EgmReader.ReadFileAsync(path + ".missing", cancellation.Token));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
