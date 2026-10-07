using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     Pins the strict-document compatibility adapter against coordinates worked by hand from <see cref="EgmFixture" /> and
///     against the unchanged legacy evaluator (<see cref="FaceGenMeshMorpher.ComputeAccumulatedDeltas" /> over
///     <see cref="EgmParser" />), compared bit for bit so a signed-zero difference cannot hide behind float equality.
/// </summary>
public sealed class EgmLegacyRenderAdapterTests
{
    /// <summary>
    ///     Every vertex, both families: each component is a sum of exact binary fractions (symmetric weights 0.25 and 0.5,
    ///     asymmetric weight -0.5), so the literal is exact; the legacy evaluator gives the same bits; the inputs stay
    ///     unchanged. Rejects a missing scale or coefficient factor, coefficients applied to the other family, and a planar
    ///     instead of an interleaved XYZ walk.
    /// </summary>
    [Fact]
    public void FullDomainMatchesLiteralArithmeticAndLegacyBits()
    {
        var bytes = EgmFixture.Create();
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        float[] symmetric = [0.5f, 2];
        float[] asymmetric = [-0.25f];
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, symmetric, asymmetric, 5,
            TestContext.Current.CancellationToken);
        Assert.Equal(new float[] { 1, 0, 2, 0, 0.5f, 0, 0, 0, 1, 2, 2, -0.5f, -0.5f, 2.5f, -4 }, actual);
        var legacy = Assert.IsType<EgmParser>(EgmParser.Parse(bytes));
        Assert.Equal(Bits(FaceGenMeshMorpher.ComputeAccumulatedDeltas(legacy, symmetric, asymmetric, 5)), Bits(actual));
        Assert.Equal(new float[] { 0.5f, 2 }, symmetric);
        Assert.Equal(new float[] { -0.25f }, asymmetric);
        Assert.Equal(new short[] { 2, 0, 0, 0, 4, 0, 0, 0, 6, 8, 0, 0, 0, 10, 0 },
            document.SymmetricModes[0].PackedDeltas.ToArray());
    }

    /// <summary>
    ///     The result covers the smaller of the requested and source vertex counts. Rejects using the source count alone
    ///     (rows 1 and 3 would be 15 components long) or the requested count alone (row 9 would read past the source).
    /// </summary>
    /// <param name="requested">The destination mesh's vertex count.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(9)]
    public void VisiblePrefixAndOversizedRequestKeepLegacyMinCount(int requested)
    {
        var bytes = EgmFixture.Create();
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            [0.5f, 2], [-0.25f], requested, TestContext.Current.CancellationToken);
        Assert.NotNull(actual);
        Assert.Equal(Math.Min(5, requested) * 3, actual.Length);
        Assert.Equal(Bits(FaceGenMeshMorpher.ComputeAccumulatedDeltas(EgmParser.Parse(bytes)!, [0.5f, 2], [-0.25f], requested)),
            Bits(actual));
    }

    /// <summary>An empty or negative destination is inactive (null), never an empty array or an allocation failure.</summary>
    /// <param name="requested">The destination mesh's vertex count.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EmptyDestinationRemainsInactive(int requested) =>
        Assert.Null(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(
            EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken), [1], [], requested,
            TestContext.Current.CancellationToken));

    /// <summary>
    ///     A coefficient below 1e-7 in magnitude is skipped and 1e-7 itself is used, for either sign. Rejects no cutoff (1e-8
    ///     would give a 1e-8 displacement, above the 1e-9 null threshold), an inclusive cutoff (1e-7 would be dropped) and a
    ///     signed comparison (-1e-7 would be dropped).
    /// </summary>
    /// <param name="coefficient">The only symmetric coefficient.</param>
    /// <param name="active">Whether a displacement is expected.</param>
    [Theory]
    [InlineData(1e-8f, false)]
    [InlineData(1e-7f, true)]
    [InlineData(-1e-7f, true)]
    public void CoefficientCutoffRetainsLegacyBoundary(float coefficient, bool active)
    {
        var bytes = EgmFixture.Create();
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            [coefficient], [], 5, TestContext.Current.CancellationToken);
        Assert.Equal(active, actual is not null);
        Assert.Equal(Bits(FaceGenMeshMorpher.ComputeAccumulatedDeltas(EgmParser.Parse(bytes)!, [coefficient], null, 5)),
            Bits(actual));
    }

    /// <summary>
    ///     A family uses the shorter of its modes and its coefficients: a NaN past the last symmetric mode is never read and
    ///     the zero coefficient skips mode 1. Rejects walking the coefficient array (the third entry has no mode) and
    ///     validating unused coefficients (the NaN would throw).
    /// </summary>
    [Fact]
    public void FamilyTruncationIgnoresUnusedTailWithoutChangingSourceBasis()
    {
        var document = EgmReader.Read(EgmFixture.Create(17), TestContext.Current.CancellationToken);
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, [1, 0, float.NaN], [], 5,
            TestContext.Current.CancellationToken);
        Assert.Equal(new float[] { 1, 0, 0, 0, 2, 0, 0, 0, 3, 4, 0, 0, 0, 5, 0 }, actual);
        Assert.Equal(17u, document.BasisKey);
    }

    /// <summary>
    ///     With a 1e-12 scale every component stays at or below 1e-11, so both evaluators report no displacement. Rejects a
    ///     result check that tests for exact zero instead of the 1e-9 threshold.
    /// </summary>
    [Fact]
    public void NearZeroAccumulationRemainsNull()
    {
        var bytes = EgmFixture.Create();
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), 1e-12f);
        Assert.Null(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            [1], [], 5, TestContext.Current.CancellationToken));
        Assert.Null(FaceGenMeshMorpher.ComputeAccumulatedDeltas(EgmParser.Parse(bytes)!, [1], null, 5));
    }

    /// <summary>
    ///     Swapping the first vertex's X and Y packed values moves the displacement from X to Y. Rejects an evaluator that
    ///     reads components by position within a vertex in any order other than X, Y, Z.
    /// </summary>
    [Fact]
    public void SwappedSameCountSourceComponentsChangeTheirActualDestinations()
    {
        var bytes = EgmFixture.Create();
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(68), 0);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(70), 2);
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            [1], [], 5, TestContext.Current.CancellationToken);
        Assert.NotNull(actual);
        Assert.Equal(new float[] { 0, 1, 0 }, actual[..3]);
    }

    /// <summary>
    ///     A used coefficient that is NaN or infinite fails with an argument error before any result is returned. Rejects
    ///     the legacy behavior (a NaN returns null, an infinity returns non-finite displacements) and an adapter that only
    ///     checks its final sums (that would raise a data error, not an argument error).
    /// </summary>
    /// <param name="coefficient">The only symmetric coefficient.</param>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void UsedNonfiniteCoefficientFailsBeforePublishing(float coefficient) =>
        Assert.Throws<ArgumentException>(() => EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(
            EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken), [coefficient], [], 5,
            TestContext.Current.CancellationToken));

    /// <summary>
    ///     A weighted scale that overflows (2 times float.MaxValue) fails as invalid data, and a cancelled request returns
    ///     nothing. Rejects an adapter that hands an infinite displacement on, and one that ignores its token.
    /// </summary>
    [Fact]
    public void OverflowAndCancellationPublishNoPartialResult()
    {
        var document = EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(() => EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, [],
            [float.MaxValue], 5, TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, [1], [],
            5, cancellation.Token));
    }

    /// <summary>
    ///     Seeded sources (random packed shorts, scales of both signs) and coefficients on both sides of the cutoff, with a
    ///     symmetric tail entry (NaN) the evaluators must ignore and an asymmetric family one coefficient short, agree with
    ///     the legacy evaluator bit for bit at a short, a partial, the exact and an oversized destination. Rejects any change
    ///     of operation order, rounding, family truncation or cutoff that the hand-sized fixture cannot reach.
    /// </summary>
    /// <param name="seed">The <see cref="Random" /> seed for the source and the coefficients.</param>
    [Theory]
    [InlineData(7)]
    [InlineData(20261006)]
    public void SeededSourcesMatchLegacyBitForBit(int seed)
    {
        var random = new Random(seed);
        var bytes = RandomEgm(random, vertexCount: 37, symmetricModes: 6, asymmetricModes: 4);
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        var legacy = Assert.IsType<EgmParser>(EgmParser.Parse(bytes));
        float[] symmetric = [Coefficient(random), 1e-8f, -9.9e-8f, 1e-7f, Coefficient(random), -1e-7f, float.NaN];
        float[] asymmetric = [Coefficient(random), -Coefficient(random), Coefficient(random)];
        foreach (var destination in new[] { 1, 19, 37, 64 })
        {
            var expected = FaceGenMeshMorpher.ComputeAccumulatedDeltas(legacy, symmetric, asymmetric, destination);
            Assert.NotNull(expected);
            Assert.Equal(Bits(expected), Bits(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, symmetric,
                asymmetric, destination, TestContext.Current.CancellationToken)));
        }
    }

    /// <summary>
    ///     A single negative weighted scale (-0.5) leaves every zero packed component as a positive zero, as the legacy sum
    ///     from a zeroed buffer does. Rejects an evaluator that assigns its first contribution instead of adding it: that
    ///     gives negative zeros, which element-wise float equality cannot see.
    /// </summary>
    [Fact]
    public void NegativeOnlyContributionKeepsLegacyPositiveZeros()
    {
        var bytes = EgmFixture.Create();
        var actual = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            [], [-0.25f], 5, TestContext.Current.CancellationToken);
        Assert.NotNull(actual);
        Assert.Equal(new float[] { 0.5f, 0, 0, 0, -0.5f, 0, 0, 0, -0.5f, 0, 0, -0.5f, -0.5f, 0, 0 }, actual);
        Assert.DoesNotContain(actual, static value => BitConverter.SingleToUInt32Bits(value) == 0x80000000u);
        Assert.Equal(Bits(FaceGenMeshMorpher.ComputeAccumulatedDeltas(EgmParser.Parse(bytes)!, null, [-0.25f], 5)),
            Bits(actual));
    }

    /// <summary>
    ///     Production callers hold nullable coefficient arrays; a null family contributes nothing in both evaluators and two
    ///     null families give no displacement. Rejects an adapter that substitutes default coefficients for a missing family.
    /// </summary>
    [Fact]
    public void NullCoefficientFamiliesMatchLegacyNullFamilies()
    {
        var bytes = EgmFixture.Create();
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        var legacy = Assert.IsType<EgmParser>(EgmParser.Parse(bytes));
        float[]? none = null;
        float[] symmetric = [0.5f, 2];
        var expected = FaceGenMeshMorpher.ComputeAccumulatedDeltas(legacy, symmetric, none, 5);
        Assert.NotNull(expected);
        Assert.Equal(Bits(expected), Bits(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, symmetric, none, 5,
            TestContext.Current.CancellationToken)));
        Assert.Null(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, none, none, 5,
            TestContext.Current.CancellationToken));
        Assert.Null(FaceGenMeshMorpher.ComputeAccumulatedDeltas(legacy, none, none, 5));
    }

    /// <summary>The IEEE bit patterns of a result, so a parity check also sees the sign of zero.</summary>
    /// <param name="values">A displacement array, or null for no displacement.</param>
    /// <returns>One bit pattern per component, or null.</returns>
    private static uint[]? Bits(float[]? values) => values?.Select(BitConverter.SingleToUInt32Bits).ToArray();

    /// <summary>A coefficient magnitude between 0.001 and 3, well clear of the cutoff.</summary>
    /// <param name="random">The seeded generator.</param>
    /// <returns>A positive finite coefficient.</returns>
    private static float Coefficient(Random random) => 0.001f + ((float)random.NextDouble() * 3);

    /// <summary>Writes a valid FREGM002 document with seeded packed shorts and scales of both signs below 1/128.</summary>
    /// <param name="random">The seeded generator.</param>
    /// <param name="vertexCount">The complete source domain.</param>
    /// <param name="symmetricModes">The symmetric family size.</param>
    /// <param name="asymmetricModes">The asymmetric family size.</param>
    /// <returns>The encoded document.</returns>
    private static byte[] RandomEgm(Random random, int vertexCount, int symmetricModes, int asymmetricModes)
    {
        var modes = symmetricModes + asymmetricModes;
        var bytes = new byte[64 + (modes * (4 + (vertexCount * 6)))];
        "FREGM002"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), vertexCount);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), symmetricModes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), asymmetricModes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 2001060901);
        var offset = 64;
        for (var mode = 0; mode < modes; mode++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), ((float)random.NextDouble() - 0.5f) / 64);
            offset += 4;
            for (var component = 0; component < vertexCount * 3; component++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset),
                    (short)random.Next(short.MinValue, short.MaxValue + 1));
                offset += 2;
            }
        }

        return bytes;
    }
}
