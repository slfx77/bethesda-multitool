using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The cut-1a TRS rule (plan section 3): the stored Matrix33 is row-major for column vectors, the document rotation
///     is its transpose, orthonormal rotations within 1e-5 become TRS (a reflection through a negated uniform scale),
///     anything else becomes a matrix node with exact element copies, since exact-rest B1 declared as its stored
///     linear-slot components (RE-29).
/// </summary>
public class NifModelTransformTests
{
    private static readonly float[] Identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     Oblivion slaughterfish/skeleton.nif block 16 'Bip01 Pelvis' (the census row): translation and the nine stored
    ///     Matrix33 words in file order, scale 1.0. E = 1.3561577e-3, not symmetric.
    /// </summary>
    private static readonly uint[] PelvisTranslation = [3053716798, 1097475482, 1093892310];

    private static readonly uint[] PelvisRotation =
        [976346810, 0, 1065341832, 3212809483, 1026919427, 0, 3174220928, 3212809483, 976346632];

    /// <summary>The same file's block 26 'Bip01 Tail', the threshold neighbour: E = 5.788e-6, still TRS.</summary>
    private static readonly uint[] TailTranslation = [1097423348, 1058315910, 3024629070];

    private static readonly uint[] TailRotation =
        [1065285919, 1035415387, 3000427331, 3182899035, 1065285919, 866335929, 856177740, 3013461491, 1065353216];

    /// <summary>A shear, rows (1, 0.5, 0), (0, 1, 0), (0, 0, 1): E = 0.5, not symmetric.</summary>
    private static readonly float[] Shear = [1f, 0.5f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     The composite cases <see cref="LinearComposite_IsComposeMatrix_BitForBit" /> pins: signed zeros under a
    ///     negative scale, a negative and a zero scale, products that are subnormal, and products that overflow Float32.
    /// </summary>
    public static TheoryData<string, float[], float> CompositeCases => new()
    {
        { "signed zeros", [1f, 0.5f, -0f, -0f, 1f, 0f, 0f, -0f, 1f], -1f },
        { "negative scale", Shear, -1.5f },
        { "zero scale", [1f, -0.5f, 0f, 0f, 1f, -0f, 0f, 0f, 1f], 0f },
        { "subnormal products", [1e-20f, 0.5f, 0f, 0f, 1f, 0f, 0f, 0f, 3e-20f], 1e-20f },
        { "overflow", [3e38f, 0.5f, 0f, 0f, 1f, 0f, 0f, 0f, -3e38f], 2f }
    };

    /// <summary>+90 degrees about Z for column vectors: R (1, 0, 0) = (0, 1, 0). Row-major.</summary>
    private static readonly float[] QuarterTurnAboutZ = [0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f];

    /// <summary>The affine column (elements 3, 7, 11, 15) of a pure linear slot.</summary>
    private static readonly float[] AffineColumn = [0f, 0f, 0f, 1f];

    /// <summary>The translation row (elements 12, 13, 14) of a pure linear slot.</summary>
    private static readonly float[] ZeroTranslationRow = [0f, 0f, 0f];

    /// <summary>The words of a unit scale on every axis (1.0f).</summary>
    private static readonly uint[] UnitScaleBits = [0x3F800000u, 0x3F800000u, 0x3F800000u];

    [Fact]
    public void Identity_IsTrs_WithTheExactIdentityQuaternion()
    {
        var result = NifModelTransform.Resolve(new Vector3(1f, 2f, 3f), Identity, 1f);

        Assert.Equal(NifModelTransformKind.Trs, result.Kind);
        var trs = Assert.NotNull(result.Trs);
        Assert.Equal(Quaternion.Identity, trs.Rotation);
        Assert.Equal(Vector3.One, trs.Scale);
        Assert.Equal(new Vector3(1f, 2f, 3f), trs.Translation);
        Assert.Equal(0.0, result.OrthonormalityError);
        Assert.Equal(1.0, result.Determinant);
        Assert.Equal(0.0, result.QuaternionReconstructionError);
        Assert.Equal(Matrix4x4.CreateTranslation(1f, 2f, 3f), result.Matrix);
    }

    /// <summary>
    ///     The transpose is what makes the row-vector document agree with the column-vector file. Control: reading the
    ///     nine floats straight into the row-vector matrix (no transpose) sends +X to -Y instead of +Y.
    /// </summary>
    [Fact]
    public void QuarterTurn_IsTransposedIntoTheRowVectorConvention()
    {
        var result = NifModelTransform.Resolve(Vector3.Zero, QuarterTurnAboutZ, 1f);

        Assert.Equal(NifModelTransformKind.Trs, result.Kind);
        var mapped = Vector3.Transform(Vector3.UnitX, result.Matrix);
        Assert.Equal(0f, mapped.X, 1e-6f);
        Assert.Equal(1f, mapped.Y, 1e-6f);
        Assert.Equal(0f, mapped.Z, 1e-6f);
        var rotation = result.Trs!.Value.Rotation;
        Assert.Equal(MathF.Sqrt(0.5f), rotation.Z, 1e-6f);
        Assert.Equal(MathF.Sqrt(0.5f), rotation.W, 1e-6f);

        var untransposed = new Matrix4x4(
            QuarterTurnAboutZ[0], QuarterTurnAboutZ[1], QuarterTurnAboutZ[2], 0f,
            QuarterTurnAboutZ[3], QuarterTurnAboutZ[4], QuarterTurnAboutZ[5], 0f,
            QuarterTurnAboutZ[6], QuarterTurnAboutZ[7], QuarterTurnAboutZ[8], 0f,
            0f, 0f, 0f, 1f);
        Assert.Equal(-1f, Vector3.Transform(Vector3.UnitX, untransposed).Y, 1e-6f);
    }

    [Fact]
    public void Float32Rotation_WithinTolerance_IsTrs_WithAUnitQuaternion()
    {
        // A 30-degree turn about a skew axis, rounded to Float32: close to, not exactly, orthonormal.
        var rowVector = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 2f, 3f)), MathF.PI / 6f);
        float[] stored =
        [
            rowVector.M11, rowVector.M21, rowVector.M31,
            rowVector.M12, rowVector.M22, rowVector.M32,
            rowVector.M13, rowVector.M23, rowVector.M33
        ];

        var result = NifModelTransform.Resolve(new Vector3(0.25f, -8f, 100f), stored, 0.75f);

        Assert.Equal(NifModelTransformKind.Trs, result.Kind);
        Assert.InRange(result.OrthonormalityError, 0.0, NifModelTransform.OrthonormalTolerance);
        var trs = result.Trs!.Value;
        Assert.InRange(MathF.Abs(trs.Rotation.LengthSquared() - 1f), 0f, 1e-6f);
        Assert.InRange(result.QuaternionReconstructionError!.Value, 0.0, 1e-6);
        Assert.Equal(new Vector3(0.75f, 0.75f, 0.75f), trs.Scale);
        AssertLinearClose(Matrix4x4.CreateScale(0.75f) * rowVector, result.Matrix, 1e-6f);
        Assert.Equal(new Vector3(0.25f, -8f, 100f), result.Matrix.Translation);
    }

    /// <summary>
    ///     det R &lt; 0: the quaternion of (-R)^T with scale (-s, -s, -s) composes to exactly s R^T. Control: the same
    ///     quaternion with the positive scale composes to the wrong matrix, so the negated scale is what makes it exact.
    /// </summary>
    [Fact]
    public void Reflection_IsTrsWithNegatedScale_AndComposesToExactlySR()
    {
        float[] mirrorZ = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, -1f];

        var result = NifModelTransform.Resolve(Vector3.Zero, mirrorZ, 2f);

        Assert.Equal(NifModelTransformKind.TrsNegatedScale, result.Kind);
        Assert.Equal(-1.0, result.Determinant);
        var trs = result.Trs!.Value;
        Assert.Equal(new Vector3(-2f, -2f, -2f), trs.Scale);
        Assert.Equal(new Quaternion(0f, 0f, 1f, 0f), trs.Rotation);
        Assert.Equal(Matrix4x4.CreateScale(2f, 2f, -2f), result.Matrix);

        var positiveScale = Matrix4x4.CreateScale(2f) * Matrix4x4.CreateFromQuaternion(trs.Rotation);
        Assert.NotEqual(result.Matrix, positiveScale);
    }

    [Fact]
    public void Shear_IsAMatrixNode_WithBitExactTransposedCopies()
    {
        float[] shear = [1f, 0.5f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

        var result = NifModelTransform.Resolve(new Vector3(4f, 5f, 6f), shear, 1f);

        Assert.Equal(NifModelTransformKind.Matrix, result.Kind);
        Assert.Null(result.Trs);
        Assert.Null(result.QuaternionReconstructionError);
        // Rows (1, 0.5, 0) and (0, 1, 0) have dot product 0.5, the largest deviation of R R^T from I.
        Assert.Equal(0.5, result.OrthonormalityError);
        var expected = new Matrix4x4(
            1f, 0f, 0f, 0f,
            0.5f, 1f, 0f, 0f,
            0f, 0f, 1f, 0f,
            4f, 5f, 6f, 1f);
        Assert.Equal(expected, result.Matrix);
    }

    /// <summary>
    ///     Control for the 1e-5 threshold: perturbing one element of an exact quarter turn by d makes E = d, so 1e-4
    ///     must route to a matrix node while 1e-6 stays TRS.
    /// </summary>
    [Theory]
    [InlineData(1e-4f, NifModelTransformKind.Matrix)]
    [InlineData(1e-6f, NifModelTransformKind.Trs)]
    internal void Perturbation_RoutesAtTheToleranceBoundary(float delta, NifModelTransformKind expected)
    {
        var perturbed = (float[])QuarterTurnAboutZ.Clone();
        perturbed[0] += delta;

        var result = NifModelTransform.Resolve(Vector3.Zero, perturbed, 1f);

        Assert.Equal(expected, result.Kind);
        Assert.Equal(delta, result.OrthonormalityError, 1e-9);
    }

    [Fact]
    public void NonFiniteInput_IsRejected()
    {
        var withNan = (float[])Identity.Clone();
        withNan[4] = float.NaN;

        Assert.Throws<ArgumentOutOfRangeException>(() => NifModelTransform.Resolve(Vector3.Zero, withNan, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NifModelTransform.Resolve(Vector3.Zero, Identity, float.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => NifModelTransform.Resolve(Vector3.Zero, new float[8], 1f));

        // Control: the same inputs with finite values resolve.
        Assert.Equal(NifModelTransformKind.Trs, NifModelTransform.Resolve(Vector3.Zero, Identity, 1f).Kind);
    }

    /// <summary>
    ///     The slaughterfish pelvis words resolve to the Matrix kind carrying its stored linear-slot components: slot
    ///     element (r, c) is stored word 3c + r bit for bit, the stored scale is on every axis and the translation is
    ///     copied; the matrix is the components' composite. Controls: the stored matrix is not symmetric, so a missing
    ///     transpose would change the slot; the threshold neighbour 'Bip01 Tail' stays TRS with no linear-slot
    ///     components. Fails before B1: the Matrix kind carried no components (<c>result.Linear</c> is null).
    /// </summary>
    [Fact]
    public void PelvisWords_AreLinearSlotComponents_WithTheTransposedStoredWords()
    {
        var result = NifModelTransform.Resolve(Vector(PelvisTranslation), Floats(PelvisRotation), 1f);

        Assert.Equal(NifModelTransformKind.Matrix, result.Kind);
        Assert.Null(result.Trs);
        Assert.Null(result.QuaternionReconstructionError);
        Assert.Equal(1.3561577468987895e-3, result.OrthonormalityError, 1e-15);
        var linear = Assert.NotNull(result.Linear);
        var slot = Elements(linear.RotationSlot);
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                Assert.Equal(PelvisRotation[3 * c + r], Bits(slot[r * 4 + c]));
            }
        }

        Assert.Equal(AffineColumn, new[] { slot[3], slot[7], slot[11], slot[15] });
        Assert.Equal(ZeroTranslationRow, new[] { slot[12], slot[13], slot[14] });
        Assert.Equal(PelvisTranslation,
            new[] { Bits(linear.Translation.X), Bits(linear.Translation.Y), Bits(linear.Translation.Z) });
        Assert.Equal(UnitScaleBits,
            new[] { Bits(linear.Scale.X), Bits(linear.Scale.Y), Bits(linear.Scale.Z) });
        Assert.Equal(Elements(linear.ToMatrix()).Select(Bits), Elements(result.Matrix).Select(Bits));
        Assert.NotEqual(PelvisRotation[1], PelvisRotation[3]);

        var tail = NifModelTransform.Resolve(Vector(TailTranslation), Floats(TailRotation), 1f);
        Assert.Equal(NifModelTransformKind.Trs, tail.Kind);
        Assert.NotNull(tail.Trs);
        Assert.Null(tail.Linear);
        Assert.InRange(tail.OrthonormalityError, 1e-6, NifModelTransform.OrthonormalTolerance);
    }

    /// <summary>
    ///     The linear-slot composite (one Float32 multiply per element) is <see cref="NifModelTransform.ComposeMatrix" />
    ///     (the double product rounded once) bit for bit, which the NiSkinData inverse binds keep using: signed zeros,
    ///     negative and zero scales, subnormal products and Float32 overflow, which the components do not refuse
    ///     (callers check the composite). Fails before B1: the Matrix kind carried no components.
    /// </summary>
    [Theory]
    [MemberData(nameof(CompositeCases))]
    public void LinearComposite_IsComposeMatrix_BitForBit(string name, float[] rotation, float scale)
    {
        Assert.False(string.IsNullOrEmpty(name));
        var translation = new Vector3(-0f, 2f, 3f);

        var result = NifModelTransform.Resolve(translation, rotation, scale);

        Assert.Equal(NifModelTransformKind.Matrix, result.Kind);
        var linear = Assert.NotNull(result.Linear);
        var expected = Elements(NifModelTransform.ComposeMatrix(translation, rotation, scale)).Select(Bits).ToArray();
        Assert.Equal(expected, Elements(linear.ToMatrix()).Select(Bits));
        Assert.Equal(expected, Elements(result.Matrix).Select(Bits));
        Assert.Equal(0x80000000u, Bits(linear.Translation.X));
    }

    /// <summary>
    ///     A negative scale on a rotation that is not orthonormal keeps its stored sign on every axis and leaves the slot
    ///     unnegated, because the engine keeps the scale and the matrix apart (RE-29 Q1e); the TRS kinds' sign folding is
    ///     not applied. Control: the folded reading (scale +1.5, slot -R^T) has an equal composite, so only the components
    ///     tell them apart. Fails before B1: the Matrix kind carried no components.
    /// </summary>
    [Fact]
    public void NegativeScale_OnANonOrthonormalRotation_KeepsTheStoredSign()
    {
        var result = NifModelTransform.Resolve(Vector3.Zero, Shear, -1.5f);

        Assert.Equal(NifModelTransformKind.Matrix, result.Kind);
        var linear = Assert.NotNull(result.Linear);
        Assert.Equal(new Vector3(-1.5f), linear.Scale);
        Assert.Equal(1f, linear.RotationSlot.M11);
        Assert.Equal(0.5f, linear.RotationSlot.M21);
        Assert.Equal(0f, linear.RotationSlot.M12);
        var folded = new Matrix4x4(-1f, -0f, -0f, 0f, -0.5f, -1f, -0f, 0f, -0f, -0f, -1f, 0f, 0f, 0f, 0f, 1f);
        Assert.Equal(Matrix4x4.CreateScale(1.5f) * folded, linear.ToMatrix());
    }

    private static Vector3 Vector(uint[] words)
    {
        return new Vector3(BitConverter.UInt32BitsToSingle(words[0]), BitConverter.UInt32BitsToSingle(words[1]),
            BitConverter.UInt32BitsToSingle(words[2]));
    }

    private static float[] Floats(uint[] words)
    {
        return words.Select(BitConverter.UInt32BitsToSingle).ToArray();
    }

    private static float[] Elements(Matrix4x4 m)
    {
        return
        [
            m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24,
            m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44
        ];
    }

    private static uint Bits(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    private static void AssertLinearClose(Matrix4x4 expected, Matrix4x4 actual, float tolerance)
    {
        Assert.Equal(expected.M11, actual.M11, tolerance);
        Assert.Equal(expected.M12, actual.M12, tolerance);
        Assert.Equal(expected.M13, actual.M13, tolerance);
        Assert.Equal(expected.M21, actual.M21, tolerance);
        Assert.Equal(expected.M22, actual.M22, tolerance);
        Assert.Equal(expected.M23, actual.M23, tolerance);
        Assert.Equal(expected.M31, actual.M31, tolerance);
        Assert.Equal(expected.M32, actual.M32, tolerance);
        Assert.Equal(expected.M33, actual.M33, tolerance);
    }
}
