using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     Pins the production EGM evaluator against coordinates worked by hand from <see cref="EgmFixture" /> and against the
///     retired legacy evaluator, frozen as <see cref="LegacyEgmRenderOracle" />, compared bit for bit so a signed-zero
///     difference cannot hide behind float equality.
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
        var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes));
        Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, symmetric, asymmetric, 5)), Bits(actual));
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
        Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(LegacyEgmRenderOracle.Parse(bytes)!, [0.5f, 2], [-0.25f], requested)),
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
        Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(LegacyEgmRenderOracle.Parse(bytes)!, [coefficient], null, 5)),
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
        Assert.Null(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(LegacyEgmRenderOracle.Parse(bytes)!, [1], null, 5));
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
        var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes));
        float[] symmetric = [Coefficient(random), 1e-8f, -9.9e-8f, 1e-7f, Coefficient(random), -1e-7f, float.NaN];
        float[] asymmetric = [Coefficient(random), -Coefficient(random), Coefficient(random)];
        foreach (var destination in new[] { 1, 19, 37, 64 })
        {
            var expected = LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, symmetric, asymmetric, destination);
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
        Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(LegacyEgmRenderOracle.Parse(bytes)!, null, [-0.25f], 5)),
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
        var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes));
        float[]? none = null;
        float[] symmetric = [0.5f, 2];
        var expected = LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, symmetric, none, 5);
        Assert.NotNull(expected);
        Assert.Equal(Bits(expected), Bits(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, symmetric, none, 5,
            TestContext.Current.CancellationToken)));
        Assert.Null(EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, none, none, 5,
            TestContext.Current.CancellationToken));
        Assert.Null(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, none, none, 5));
    }

    /// <summary>
    ///     In place, each mode's contribution is rounded onto the coordinate separately: at 16777216, where float32 steps
    ///     by 2, two +1 contributions each round back to 16777216, while summing them first gives 16777218 (the last
    ///     line). The other coordinates are small exact sums worked by hand. Rejects an attached-part path built on
    ///     <see cref="EgmLegacyRenderAdapter.ComputeAccumulatedDeltas" />.
    /// </summary>
    [Fact]
    public void InPlaceRoundsEachModeOntoTheCoordinateLikeTheRetiredEvaluator()
    {
        var bytes = EgmFixture.Create();
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        float[] positions = [16777216, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14];
        var expected = (float[])positions.Clone();
        float[] symmetric = [1, 0];
        float[] asymmetric = [-0.5f];

        Assert.Equal(5, EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 5, symmetric, asymmetric,
            TestContext.Current.CancellationToken));

        Assert.Equal(new float[] { 16777216, 1, 2, 3, 5, 5, 6, 7, 10, 13, 10, 10, 11, 18, 14 }, positions);
        LegacyEgmRenderOracle.ApplyInPlace(expected, LegacyEgmRenderOracle.Parse(bytes)!, symmetric, asymmetric, 5);
        Assert.Equal(Bits(expected), Bits(positions));
        var summedFirst = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, symmetric, asymmetric, 5,
            TestContext.Current.CancellationToken);
        Assert.NotNull(summedFirst);
        Assert.Equal(16777218f, 16777216f + summedFirst[0]);
    }

    /// <summary>
    ///     Only the shared prefix changes: a three-vertex part updates its nine components, and a seven-vertex part keeps
    ///     its last two vertices because the source has five. Rejects using either count alone (one reads past the part,
    ///     the other past the source).
    /// </summary>
    /// <param name="destination">The part's vertex count.</param>
    /// <param name="updatedVertices">The vertices expected to change.</param>
    [Theory]
    [InlineData(3, 3)]
    [InlineData(7, 5)]
    public void InPlaceTouchesOnlyTheSharedPrefix(int destination, int updatedVertices)
    {
        var bytes = EgmFixture.Create();
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        var positions = Enumerable.Range(0, destination * 3).Select(static index => (float)index).ToArray();
        var expected = (float[])positions.Clone();

        Assert.Equal(updatedVertices, EgmLegacyRenderAdapter.ApplyInPlace(document, positions, destination,
            [0.5f, 2], [-0.25f], TestContext.Current.CancellationToken));

        LegacyEgmRenderOracle.ApplyInPlace(expected, LegacyEgmRenderOracle.Parse(bytes)!, [0.5f, 2], [-0.25f],
            destination);
        Assert.Equal(Bits(expected), Bits(positions));
        Assert.Equal(Enumerable.Range(updatedVertices * 3, (destination - updatedVertices) * 3)
            .Select(static index => (float)index), positions[(updatedVertices * 3)..]);
    }

    /// <summary>
    ///     A coordinate that was already non-finite (a NaN position in the source mesh) stays NaN and does not fail the
    ///     morph; every coordinate matches the retired bits. Rejects a finiteness check that blames the EGM for the mesh's
    ///     own data.
    /// </summary>
    [Fact]
    public void InPlaceKeepsAPreexistingNonFiniteCoordinate()
    {
        var bytes = EgmFixture.Create();
        float[] positions = [float.NaN, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14];
        var expected = (float[])positions.Clone();

        Assert.Equal(5, EgmLegacyRenderAdapter.ApplyInPlace(EgmReader.Read(bytes, TestContext.Current.CancellationToken),
            positions, 5, [0.5f, 2], [-0.25f], TestContext.Current.CancellationToken));

        LegacyEgmRenderOracle.ApplyInPlace(expected, LegacyEgmRenderOracle.Parse(bytes)!, [0.5f, 2], [-0.25f], 5);
        Assert.True(float.IsNaN(positions[0]));
        Assert.Equal(Bits(expected), Bits(positions));
    }

    /// <summary>
    ///     Every failure leaves the positions exactly as they were: a NaN coefficient after a used one (the first mode was
    ///     already added to the private copy), a weighted-scale overflow, a coordinate pushed past float.MaxValue, a
    ///     cancelled token and a destination larger than the positions supplied. Rejects mutating the caller's positions
    ///     before validation, which would publish a partial morph.
    /// </summary>
    [Fact]
    public void InPlaceFailuresLeaveThePositionsUnchanged()
    {
        var document = EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken);
        float[] original = [3e38f, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14];
        var positions = (float[])original.Clone();
        var token = TestContext.Current.CancellationToken;

        Assert.Throws<ArgumentException>(() =>
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 5, [1, float.NaN], [], token));
        Assert.Equal(Bits(original), Bits(positions));
        Assert.Throws<InvalidDataException>(() =>
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 5, [], [float.MaxValue], token));
        Assert.Equal(Bits(original), Bits(positions));
        Assert.Throws<InvalidDataException>(() =>
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 5, [1e38f], [], token));
        Assert.Equal(Bits(original), Bits(positions));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 5, [1], [], cancellation.Token));
        Assert.Equal(Bits(original), Bits(positions));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, 6, [1], [], token));
        Assert.Equal(Bits(original), Bits(positions));
    }

    /// <summary>
    ///     Seeded sources and base coordinates agree with the retired in-place evaluator bit for bit at a short, a partial,
    ///     the exact and an oversized destination, with a symmetric tail entry (NaN) both must ignore and an asymmetric
    ///     family one coefficient short. Rejects any change of operation order or rounding the hand-sized fixture cannot
    ///     reach.
    /// </summary>
    /// <param name="seed">The <see cref="Random" /> seed for the source, the coefficients and the base coordinates.</param>
    [Theory]
    [InlineData(11)]
    [InlineData(20261008)]
    public void SeededInPlaceMatchesTheRetiredEvaluatorBitForBit(int seed)
    {
        var random = new Random(seed);
        var bytes = RandomEgm(random, vertexCount: 37, symmetricModes: 6, asymmetricModes: 4);
        var document = EgmReader.Read(bytes, TestContext.Current.CancellationToken);
        var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes));
        float[] symmetric = [Coefficient(random), 1e-8f, -9.9e-8f, 1e-7f, Coefficient(random), -1e-7f, float.NaN];
        float[] asymmetric = [Coefficient(random), -Coefficient(random), Coefficient(random)];
        foreach (var destination in new[] { 1, 19, 37, 64 })
        {
            var positions = Enumerable.Range(0, destination * 3)
                .Select(_ => ((float)random.NextDouble() - 0.5f) * 64)
                .ToArray();
            var expected = (float[])positions.Clone();
            LegacyEgmRenderOracle.ApplyInPlace(expected, legacy, symmetric, asymmetric, destination);
            EgmLegacyRenderAdapter.ApplyInPlace(document, positions, destination, symmetric, asymmetric,
                TestContext.Current.CancellationToken);
            Assert.Equal(Bits(expected), Bits(positions));
        }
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
