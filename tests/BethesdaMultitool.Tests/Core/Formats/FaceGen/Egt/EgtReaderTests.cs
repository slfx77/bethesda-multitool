using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egt;

/// <summary>
///     The strict FREGT003 reader over synthetic files written by <see cref="EgtTestFile" /> (not by the product): what it
///     keeps, that it reproduces the retired parser's planes bit for bit, and that every malformation it refuses carries a
///     reason, next to what the retired parser did with the same bytes.
/// </summary>
public sealed class EgtReaderTests
{
    /// <summary>
    ///     A valid file keeps its dimensions, both families in source order, the basis word, the reserved bytes, the exact
    ///     length and the SHA-256 of the bytes, with every plane in image order. Rejects a reader that drops the asymmetric
    ///     family, reorders morphs or planes, or loses the header identity.
    /// </summary>
    [Fact]
    public void ValidFileKeepsDimensionsFamiliesAndIdentity()
    {
        EgtTestFile.Morph[] symmetric = [EgtTestFile.Ramp(2, 3, 0.25f, 1), EgtTestFile.Ramp(2, 3, -0.5f, 9)];
        EgtTestFile.Morph[] asymmetric = [EgtTestFile.Ramp(2, 3, 2f, 17)];
        var bytes = EgtTestFile.Build(2, 3, symmetric, asymmetric);

        var document = EgtReader.Read(bytes, TestContext.Current.CancellationToken);

        Assert.Equal(2, document.Rows);
        Assert.Equal(3, document.Cols);
        Assert.Equal(81u, document.BasisKey);
        Assert.Equal(new byte[36], document.Reserved.ToArray());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), document.SourceHash);
        Assert.Equal(bytes.Length, document.EncodedSize);
        AssertMorphs(symmetric, document.SymmetricMorphs);
        AssertMorphs(asymmetric, document.AsymmetricMorphs);
    }

    /// <summary>
    ///     On an unaligned width (five columns, stored in eight) with negative and positive deltas, the strict reader's
    ///     scales and planes equal the retired parser's bit for bit. Rejects any change to the row flip, the stride or the
    ///     signed reinterpretation, which would change every generated face texture.
    /// </summary>
    [Fact]
    public void PlanesEqualTheRetiredParserBitForBit()
    {
        var bytes = EgtTestFile.Build(3, 5,
            [EgtTestFile.Ramp(3, 5, 0.0002f, 3), EgtTestFile.Ramp(3, 5, 0.29f, 70), EgtTestFile.Ramp(3, 5, -1.5f, 200)]);

        var document = EgtReader.Read(bytes, TestContext.Current.CancellationToken);
        var legacy = Assert.IsType<LegacyEgtParserOracle.Document>(LegacyEgtParserOracle.Parse(bytes));

        Assert.Equal(legacy.Rows, document.Rows);
        Assert.Equal(legacy.Cols, document.Cols);
        Assert.Equal(legacy.SymmetricMorphs.Length, document.SymmetricMorphs.Length);
        for (var index = 0; index < legacy.SymmetricMorphs.Length; index++)
        {
            var expected = legacy.SymmetricMorphs[index];
            var actual = document.SymmetricMorphs[index];
            Assert.Equal(BitConverter.SingleToUInt32Bits(expected.Scale), BitConverter.SingleToUInt32Bits(actual.Scale));
            Assert.Equal(expected.DeltaR, actual.DeltaR);
            Assert.Equal(expected.DeltaG, actual.DeltaG);
            Assert.Equal(expected.DeltaB, actual.DeltaB);
        }
    }

    /// <summary>
    ///     Row padding is skipped as the engine skips it: nonzero padding bytes read the same planes as zero padding. The
    ///     reader validates the frame, not the content of bytes no consumer reads (no retail file has padding at all).
    /// </summary>
    [Fact]
    public void RowPaddingIsSkipped()
    {
        EgtTestFile.Morph[] morphs = [EgtTestFile.Ramp(2, 3, 1f, 5)];
        var token = TestContext.Current.CancellationToken;

        var zero = EgtReader.Read(EgtTestFile.Build(2, 3, morphs), token);
        var garbage = EgtReader.Read(EgtTestFile.Build(2, 3, morphs, padding: 0xCD), token);

        AssertMorphs(morphs, zero.SymmetricMorphs);
        AssertMorphs(morphs, garbage.SymmetricMorphs);
        Assert.NotEqual(zero.SourceHash, garbage.SourceHash);
    }

    /// <summary>
    ///     Every malformation is refused with its exception type and reason. The last column is what the retired parser
    ///     did with the same bytes: "null" (the slot was drawn untinted without a word), "parsed" (the malformed file was
    ///     evaluated) or "throws" (an unhandled <see cref="OverflowException" />).
    /// </summary>
    /// <param name="variant">The malformation applied to a valid one-morph 2 x 3 file.</param>
    /// <param name="refusal">The exception the strict reader must throw.</param>
    /// <param name="reason">A fragment the refusal message must contain.</param>
    /// <param name="retiredOutcome">The retired parser's outcome on the same bytes.</param>
    [Theory]
    [InlineData("truncated-header", typeof(InvalidDataException), "header is truncated", "null")]
    [InlineData("wrong-magic", typeof(NotSupportedException), "FREGT003", "null")]
    [InlineData("zero-rows", typeof(InvalidDataException), "nonempty texel domain", "null")]
    [InlineData("zero-cols", typeof(InvalidDataException), "nonempty texel domain", "null")]
    [InlineData("over-dimension", typeof(NotSupportedException), "bounded profile", "null")]
    [InlineData("over-count", typeof(NotSupportedException), "bounded profile", "null")]
    [InlineData("negative-count", typeof(NotSupportedException), "bounded profile", "throws")]
    [InlineData("one-byte-short", typeof(InvalidDataException), "exact encoded length", "null")]
    [InlineData("trailing-byte", typeof(InvalidDataException), "exact encoded length", "parsed")]
    [InlineData("nan-scale", typeof(InvalidDataException), "non-finite morph scale", "parsed")]
    [InlineData("infinite-scale", typeof(InvalidDataException), "non-finite morph scale", "parsed")]
    [InlineData("overflowing-scale", typeof(InvalidDataException), "overflows", "parsed")]
    public void MalformedInputIsRefusedWithAReason(string variant, Type refusal, string reason, string retiredOutcome)
    {
        var bytes = Malformed(variant);

        Assert.Equal(retiredOutcome, RetiredOutcome(bytes));
        var exception = Assert.Throws(refusal, () => EgtReader.Read(bytes));
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>An input above the 16 MiB bound is refused before anything else is read.</summary>
    [Fact]
    public void InputOverTheSizeLimitIsRefused()
    {
        var bytes = new byte[EgtReader.MaximumEncodedBytes + 1];

        var exception = Assert.Throws<NotSupportedException>(() => EgtReader.Read(bytes));
        Assert.Contains("input limit", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A requested cancellation stops the read before any work.</summary>
    [Fact]
    public void CancellationIsHonored()
    {
        var bytes = EgtTestFile.Build(2, 3, [EgtTestFile.Ramp(2, 3, 1f, 2)]);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => EgtReader.Read(bytes, cancelled.Token));
    }

    /// <summary>
    ///     A synthetic document is encoded exactly as the independent writer encodes it (basis word 0, zero padding), so
    ///     the two SHA-256s match, and it comes back through the strict reader with the same planes. Rejects a factory
    ///     that bypasses the reader or flips the rows the wrong way.
    /// </summary>
    [Fact]
    public void CreateFromMorphsRoundTripsThroughTheStrictReader()
    {
        EgtTestFile.Morph[] morphs = [EgtTestFile.Ramp(2, 3, 0.75f, 11), EgtTestFile.Ramp(2, 3, -0.125f, 23)];
        var independent = EgtTestFile.Build(2, 3, morphs, basisKey: 0);

        var document = EgtDocument.CreateFromMorphs(3, 2, morphs.Select(ToEgtMorph).ToArray());

        Assert.Equal(Convert.ToHexString(SHA256.HashData(independent)), document.SourceHash);
        Assert.Equal(0u, document.BasisKey);
        AssertMorphs(morphs, document.SymmetricMorphs);
        Assert.Empty(document.AsymmetricMorphs);
    }

    /// <summary>The factory refuses a plane of the wrong size, and passes a non-finite scale to the reader's refusal.</summary>
    [Fact]
    public void CreateFromMorphsRefusesWhatTheReaderWouldRefuse()
    {
        var shortPlane = new EgtMorph { Scale = 1, DeltaR = [1, 2], DeltaG = [1, 2, 3], DeltaB = [1, 2, 3] };
        var nanScale = new EgtMorph { Scale = float.NaN, DeltaR = [1, 2, 3], DeltaG = [1, 2, 3], DeltaB = [1, 2, 3] };

        Assert.Throws<ArgumentException>(() => EgtDocument.CreateFromMorphs(3, 1, [shortPlane]));
        Assert.Throws<InvalidDataException>(() => EgtDocument.CreateFromMorphs(3, 1, [nanScale]));
        Assert.Throws<ArgumentOutOfRangeException>(() => EgtDocument.CreateFromMorphs(0, 1, []));
    }

    private static void AssertMorphs(EgtTestFile.Morph[] expected, EgtMorph[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(expected[index].Scale),
                BitConverter.SingleToUInt32Bits(actual[index].Scale));
            Assert.Equal(expected[index].Red, actual[index].DeltaR);
            Assert.Equal(expected[index].Green, actual[index].DeltaG);
            Assert.Equal(expected[index].Blue, actual[index].DeltaB);
        }
    }

    private static EgtMorph ToEgtMorph(EgtTestFile.Morph morph)
    {
        return new EgtMorph { Scale = morph.Scale, DeltaR = morph.Red, DeltaG = morph.Green, DeltaB = morph.Blue };
    }

    private static string RetiredOutcome(byte[] bytes)
    {
        try
        {
            return LegacyEgtParserOracle.Parse(bytes) is null ? "null" : "parsed";
        }
        catch (OverflowException)
        {
            return "throws";
        }
    }

    /// <summary>A valid one-morph 2 x 3 file with one malformation applied.</summary>
    private static byte[] Malformed(string variant)
    {
        var bytes = EgtTestFile.Build(2, 3, [EgtTestFile.Ramp(2, 3, 0.5f, 7)]);
        switch (variant)
        {
            case "truncated-header":
                return bytes[..63];
            case "wrong-magic":
                "FREGM002"u8.CopyTo(bytes);
                return bytes;
            case "zero-rows":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0);
                return bytes;
            case "zero-cols":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 0);
                return bytes;
            case "over-dimension":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), EgtReader.MaximumDimension + 1);
                return bytes;
            case "over-count":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), EgtReader.MaximumMorphsPerFamily + 1);
                return bytes;
            case "negative-count":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), uint.MaxValue);
                return bytes;
            case "one-byte-short":
                return bytes[..^1];
            case "trailing-byte":
                return [.. bytes, 0];
            case "nan-scale":
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), float.NaN);
                return bytes;
            case "infinite-scale":
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), float.PositiveInfinity);
                return bytes;
            case "overflowing-scale":
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), 3e38f);
                return bytes;
            default:
                throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown malformation.");
        }
    }
}
