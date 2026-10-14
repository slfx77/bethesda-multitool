using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A 3 x 4 affine matrix in column-vector form, in double: rows (R00, R01, R02, T0), (R10, R11, R12, T1),
///     (R20, R21, R22, T2); a point p maps to R p + T.
/// </summary>
/// <param name="R00">Row 0, column 0.</param>
/// <param name="R01">Row 0, column 1.</param>
/// <param name="R02">Row 0, column 2.</param>
/// <param name="T0">Row 0's translation.</param>
/// <param name="R10">Row 1, column 0.</param>
/// <param name="R11">Row 1, column 1.</param>
/// <param name="R12">Row 1, column 2.</param>
/// <param name="T1">Row 1's translation.</param>
/// <param name="R20">Row 2, column 0.</param>
/// <param name="R21">Row 2, column 1.</param>
/// <param name="R22">Row 2, column 2.</param>
/// <param name="T2">Row 2's translation.</param>
internal readonly record struct BosBoneMatrix(
    double R00,
    double R01,
    double R02,
    double T0,
    double R10,
    double R11,
    double R12,
    double T1,
    double R20,
    double R21,
    double R22,
    double T2)
{
    /// <summary>The identity.</summary>
    public static BosBoneMatrix Identity { get; } = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0);

    /// <summary>This matrix applied after <paramref name="inner" />: (this inner) p = this (inner p).</summary>
    /// <param name="inner">The matrix applied first.</param>
    /// <returns>The product.</returns>
    public BosBoneMatrix Compose(BosBoneMatrix inner)
    {
        return new BosBoneMatrix(
            R00 * inner.R00 + R01 * inner.R10 + R02 * inner.R20,
            R00 * inner.R01 + R01 * inner.R11 + R02 * inner.R21,
            R00 * inner.R02 + R01 * inner.R12 + R02 * inner.R22,
            R00 * inner.T0 + R01 * inner.T1 + R02 * inner.T2 + T0,
            R10 * inner.R00 + R11 * inner.R10 + R12 * inner.R20,
            R10 * inner.R01 + R11 * inner.R11 + R12 * inner.R21,
            R10 * inner.R02 + R11 * inner.R12 + R12 * inner.R22,
            R10 * inner.T0 + R11 * inner.T1 + R12 * inner.T2 + T1,
            R20 * inner.R00 + R21 * inner.R10 + R22 * inner.R20,
            R20 * inner.R01 + R21 * inner.R11 + R22 * inner.R21,
            R20 * inner.R02 + R21 * inner.R12 + R22 * inner.R22,
            R20 * inner.T0 + R21 * inner.T1 + R22 * inner.T2 + T2);
    }

    /// <summary>R p + T.</summary>
    public (double X, double Y, double Z) TransformPoint(double x, double y, double z)
    {
        return (R00 * x + R01 * y + R02 * z + T0, R10 * x + R11 * y + R12 * z + T1, R20 * x + R21 * y + R22 * z + T2);
    }

    /// <summary>R d (no translation).</summary>
    public (double X, double Y, double Z) TransformDirection(double x, double y, double z)
    {
        return (R00 * x + R01 * y + R02 * z, R10 * x + R11 * y + R12 * z, R20 * x + R21 * y + R22 * z);
    }

    /// <summary>
    ///     The System.Numerics row-vector form (<c>v' = v M</c>): M11 = R00, M12 = R10, M13 = R20, M21 = R01, ..., the
    ///     translation in row 4, each entry rounded once to float.
    /// </summary>
    public Matrix4x4 ToRowVector()
    {
        return new Matrix4x4(
            (float)R00, (float)R10, (float)R20, 0f,
            (float)R01, (float)R11, (float)R21, 0f,
            (float)R02, (float)R12, (float)R22, 0f,
            (float)T0, (float)T1, (float)T2, 1f);
    }
}

/// <summary>
///     The skinning palette of one sampled <see cref="BosAnimation" /> (TestOutput/bos-anm-re-20261013 section 2, the
///     verifier's sections 2 and 6, binding): per bone, in bone order, <c>L_b = [R(normalize(q_b)) | p_b]</c>,
///     <c>N_b = N_slot[depth_b] L_b</c>, <c>N_slot[depth_b + 1] = N_b</c> (slot 0 the identity), and
///     <c>M_b = N_b T(o_b)</c> with o_b the bone's offset words / 64; a skinned vertex is
///     <c>sum_k w_k M_bone(k) v</c> in model units (stored / 16), then the object matrix.
/// </summary>
/// <remarks>
///     <para>
///         Read [C, PS2]: the evaluator 0x00129BE8 normalizes each quaternion on the EE FPU (the sum taken
///         ((w^2 + x^2) + y^2) + z^2, then 1 / sqrt, then four multiplies) and calls the VU0 microprogram (overlay entry 0,
///         <c>vcallms 0x20</c>) with vi1 = depth x 3: rows r0 = (1 - 2(y^2 + z^2), 2(xy - zw), 2(xz + yw)),
///         r1 = (2(xy + zw), 1 - 2(x^2 + z^2), 2(yz - xw)), r2 = (2(xz - yw), 2(yz + xw), 1 - 2(x^2 + y^2)), p in the w
///         lanes; N = P L with P read at vi1 + 0..2 and N stored at vi1 + 3..5 BEFORE the fold; the fold M.w = o . N + N.w
///         with o loaded as (s16 &lt;&lt; 16) &gt;&gt; 10 then itof12, i.e. stored / 64, not negated (0x0012A3FC); then the
///         rotation is stored with ftoi12 and the translation times 4 with ftoi4, the low 16 bits of each (PPACH at
///         0x0012A4A8: they wrap, they do not saturate; no retail value reaches it), and VU1 program 58 reads them back with
///         itof12 and itof4 x 0.25 (<see cref="Quantize" />, <see cref="Dequantize" />). The Xbox (0x00064F80 composes,
///         0x0006F390 folds the offsets with words x 0.015625) keeps 12 floats per bone, not quantized. [E] Its shipped
///         evaluator (0x00067580, 0x00066AD0, the decoder 0x00064C00), run unmodified on all 85 Xbox rest animations at
///         frames 0, 13 and 27.5, equals this double model in row-vector layout on 251 of 251 poses within 9.05e-05 (the
///         transposed layout on 8; TestOutput/bos-xbox-hardpoints-re-20261013 section 3, reproduced by its verifier).
///     </para>
///     <para>
///         ⚑ Controls (verifier, data only, no emulator): the depth stack fits the bind offsets of 72,380 of 73,925 unkeyed
///         non-root bones within 0.25 unit, "previous bone as parent" 55,615, +0x10 read as a parent index 1,042, the
///         negated fold 0; the rotation sense R(q) puts the lowest posed joint within 2 units of the bind floor on 168 of 182
///         start poses, the conjugate on 101.
///     </para>
///     <para>
///         ⚠ Arithmetic: double here. The toward-zero float32 model of the EE and VU0 (the investigator's "PS2-exact"
///         mode, matched bit for bit by its own emulation) is a MODEL, Assumed: every self-consistent rounding model
///         reproduces its own emulation (verifier section 6), so no data settles the hardware's. It is NOT implemented; the
///         double path quantized by <see cref="Quantize" /> differs from it by at most 1 LSB on any word (99.81% equal over
///         2,896,416 words, verifier sweep).
///     </para>
/// </remarks>
internal sealed class BosSkeletonPose
{
    /// <summary>Rotation units per stored palette word (ftoi12 / itof12).</summary>
    public const double RotationWordScale = 4096.0;

    /// <summary>Translation units per stored palette word: x 4, then ftoi4 (itof4 x 0.25 back): 64.</summary>
    public const double TranslationWordScale = 64.0;

    /// <summary>Words per bone in the PS2 palette (three rows of four s16).</summary>
    public const int WordsPerBone = 12;

    private BosSkeletonPose(IReadOnlyList<BosBoneMatrix> bones, IReadOnlyList<BosBoneMatrix> joints)
    {
        Bones = bones;
        Joints = joints;
    }

    /// <summary>M_b, the skinning matrix of each bone (after the offset fold), in bone order.</summary>
    public IReadOnlyList<BosBoneMatrix> Bones { get; }

    /// <summary>N_b, each bone's accumulated frame before the offset fold (the depth stack's slot value).</summary>
    public IReadOnlyList<BosBoneMatrix> Joints { get; }

    /// <summary>Builds the palette of one sample (see the type summary), or says why not.</summary>
    /// <param name="animation">The animation (its depths and offsets).</param>
    /// <param name="sample">The sampled channels.</param>
    /// <param name="pose">The palette, on success.</param>
    /// <param name="error">Why not: a quaternion whose squared length is not positive (the code would divide by 0).</param>
    /// <returns>True when every bone's rotation normalizes.</returns>
    public static bool TryBuild(BosAnimation animation, BosAnimationSample sample, out BosSkeletonPose pose,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(sample);
        pose = null!;
        var n = animation.BoneCount;
        var slots = new BosBoneMatrix[animation.MaximumDepth + 2];
        slots[0] = BosBoneMatrix.Identity;
        var bones = new BosBoneMatrix[n];
        var joints = new BosBoneMatrix[n];
        for (var b = 0; b < n; b++)
        {
            var channels = sample.Bones[b];
            var (w, x, y, z) = (channels.W, channels.QX, channels.QY, channels.QZ);
            var sum = w * w + x * x + y * y + z * z;
            if (sum <= 0 || !double.IsFinite(sum))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{animation.Name}: bone {b}'s rotation has squared length {sum} at frame {sample.SampledFrame}, which does not normalize.");
                return false;
            }

            var r = 1.0 / Math.Sqrt(sum);
            x *= r;
            y *= r;
            z *= r;
            w *= r;
            var local = Rotation(x, y, z, w, channels.X, channels.Y, channels.Z);
            var depth = animation.Depths[b];
            var joint = slots[depth].Compose(local);
            slots[depth + 1] = joint;
            joints[b] = joint;
            var offset = animation.Offsets[b];
            bones[b] = Fold(joint, offset.X / 64.0, offset.Y / 64.0, offset.Z / 64.0);
        }

        pose = new BosSkeletonPose(bones, joints);
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     The twelve s16 words the EE stores for one bone (the PS2 palette): per row, ftoi12 of the three rotation
    ///     entries and ftoi4 of the translation times 4, each truncated toward zero, clamped to int32 as ftoi saturates,
    ///     then its low 16 bits.
    /// </summary>
    /// <param name="matrix">The bone's M.</param>
    /// <returns>R00, R01, R02, T0 x 64, R10, ..., T2 x 64.</returns>
    public static short[] Quantize(BosBoneMatrix matrix)
    {
        return
        [
            Word(matrix.R00, RotationWordScale), Word(matrix.R01, RotationWordScale),
            Word(matrix.R02, RotationWordScale), Word(matrix.T0 * 4.0, 16.0),
            Word(matrix.R10, RotationWordScale), Word(matrix.R11, RotationWordScale),
            Word(matrix.R12, RotationWordScale), Word(matrix.T1 * 4.0, 16.0),
            Word(matrix.R20, RotationWordScale), Word(matrix.R21, RotationWordScale),
            Word(matrix.R22, RotationWordScale), Word(matrix.T2 * 4.0, 16.0)
        ];
    }

    /// <summary>The matrix VU1 program 58 reads back from twelve palette words (itof12; itof4 x 0.25).</summary>
    /// <param name="words">R00, R01, R02, T0 x 64, ..., as <see cref="Quantize" /> writes them.</param>
    /// <returns>The matrix.</returns>
    public static BosBoneMatrix Dequantize(ReadOnlySpan<short> words)
    {
        if (words.Length != WordsPerBone)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"a palette bone is {WordsPerBone} words, not {words.Length}"), nameof(words));
        }

        return new BosBoneMatrix(
            words[0] / RotationWordScale, words[1] / RotationWordScale, words[2] / RotationWordScale,
            words[3] / TranslationWordScale,
            words[4] / RotationWordScale, words[5] / RotationWordScale, words[6] / RotationWordScale,
            words[7] / TranslationWordScale,
            words[8] / RotationWordScale, words[9] / RotationWordScale, words[10] / RotationWordScale,
            words[11] / TranslationWordScale);
    }

    /// <summary>The PS2 palette as drawn: every bone quantized and read back (see <see cref="Quantize" />).</summary>
    /// <returns>The read-back matrices, in bone order.</returns>
    public IReadOnlyList<BosBoneMatrix> Quantized()
    {
        return Bones.Select(static bone => Dequantize(Quantize(bone))).ToArray();
    }

    /// <summary>[R(q) | p] with the rows in the VU0 program's order of operations (see the type remarks).</summary>
    private static BosBoneMatrix Rotation(double x, double y, double z, double w, double px, double py, double pz)
    {
        var tx = x + x;
        var ty = y + y;
        var tz = z + z;
        var x2 = x * tx;
        var y2 = y * ty;
        var z2 = z * tz;
        var xy = x * ty;
        var xz = x * tz;
        var yz = y * tz;
        var wx = w * tx;
        var wy = w * ty;
        var wz = w * tz;
        return new BosBoneMatrix(
            1.0 - y2 - z2, xy - wz, xz + wy, px,
            xy + wz, 1.0 - x2 - z2, yz - wx, py,
            xz - wy, yz + wx, 1.0 - x2 - y2, pz);
    }

    /// <summary>M = N T(o): the translation becomes ((o.x N_i0 + o.y N_i1) + o.z N_i2) + N_i3.</summary>
    private static BosBoneMatrix Fold(BosBoneMatrix joint, double ox, double oy, double oz)
    {
        return joint with
        {
            T0 = ox * joint.R00 + oy * joint.R01 + oz * joint.R02 + joint.T0,
            T1 = ox * joint.R10 + oy * joint.R11 + oz * joint.R12 + joint.T1,
            T2 = ox * joint.R20 + oy * joint.R21 + oz * joint.R22 + joint.T2
        };
    }

    /// <summary>One palette word: trunc(value x scale), clamped to int32 (ftoi saturates), then its low 16 bits.</summary>
    private static short Word(double value, double scale)
    {
        var clamped = (int)Math.Clamp(Math.Truncate(value * scale), int.MinValue, int.MaxValue);
        return unchecked((short)clamped);
    }
}
