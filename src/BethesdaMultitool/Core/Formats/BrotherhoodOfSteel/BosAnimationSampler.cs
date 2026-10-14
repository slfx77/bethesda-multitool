using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One bone's channels at a frame: position in units, rotation w, x, y, z not yet normalized.</summary>
/// <param name="X">Position x (units: the stored value / 64 plus the integrated velocity).</param>
/// <param name="Y">Position y.</param>
/// <param name="Z">Position z.</param>
/// <param name="W">Rotation w (the scalar).</param>
/// <param name="QX">Rotation x.</param>
/// <param name="QY">Rotation y.</param>
/// <param name="QZ">Rotation z.</param>
internal readonly record struct BosAnimationChannels(double X, double Y, double Z, double W, double QX, double QY, double QZ);

/// <summary>An animation sampled at one frame (<see cref="BosAnimationSampler.Sample" />).</summary>
internal sealed class BosAnimationSample
{
    /// <summary>The frame asked for.</summary>
    public required double Frame { get; init; }

    /// <summary>
    ///     The frame sampled: <see cref="Frame" />, or the terminator's frame (last key + 255) when the clock reaches it
    ///     (<see cref="ReachesTerminator" />).
    /// </summary>
    public required double SampledFrame { get; init; }

    /// <summary>
    ///     True when <see cref="Frame" /> is at or past the last key + 255: the decoder (no end test) would read the
    ///     FF 7F terminator as a compact bone-63 position key there. The sample is the channels just before it (they are
    ///     continuous), never the misread key. Reachable in 2 retail animations, at no rest pose.
    /// </summary>
    public required bool ReachesTerminator { get; init; }

    /// <summary>Each bone's channels, in bone order.</summary>
    public required IReadOnlyList<BosAnimationChannels> Bones { get; init; }
}

/// <summary>
///     Samples a <see cref="BosAnimation" /> at a frame in double precision, with the decoder's semantics
///     (TestOutput/bos-anm-re-20261013 section 2, the verifier's section 1): every channel starts at its initial value
///     (position / 64, rotation / 4096) with zero velocity at frame 0; a key at frame t first integrates its channel to t
///     (<c>value += velocity x (t - last) x scale</c>), then loads the new velocity; at frame f the channel is its value at
///     its last key at or before floor(f) plus <c>velocity x (f - last) x scale</c>, f fractional allowed. Position
///     velocities are 1/512 unit per frame (constant 0x3B000000 at 0x00129A8C and 0x00129D2C; Xbox 0.001953125), rotation
///     velocities 2^-17 per frame (0x37000000 at 0x001298FC and 0x00129D20; Xbox the same).
/// </summary>
/// <remarks>
///     ⚠ The decoder works in float32 on both consoles (the PS2 EE FPU, the Xbox SSE scalar ops); this sampler works in
///     double. The verifier's sweep put the double path, quantized as the EE stores it, within 1 LSB of the toward-zero
///     emulation on every one of 2,896,416 palette words (99.81% equal); no rounding model of the hardware is applied
///     here (see <see cref="BosSkeletonPose" />). ⛔ Controls (verifier, data only): just before each of 790,497 rotation
///     keys the quaternion's length is within 1% of 1 on 99.96% at 2^-17, 31.11% at 2^-16 and 63.08% at 2^-18. ⚠ The
///     1/512 position unit stands on the code constant alone: neither data control the verifier tried discriminates it.
/// </remarks>
internal static class BosAnimationSampler
{
    /// <summary>Units per stored position value (1/64).</summary>
    public const double PositionUnit = 1.0 / 64.0;

    /// <summary>Units per stored rotation value (1/4096).</summary>
    public const double RotationUnit = 1.0 / 4096.0;

    /// <summary>Units per position velocity value per frame (1/512).</summary>
    public const double PositionVelocityUnit = 1.0 / 512.0;

    /// <summary>Units per rotation velocity value per frame (2^-17).</summary>
    public const double RotationVelocityUnit = 1.0 / 131072.0;

    /// <summary>Samples <paramref name="animation" /> at <paramref name="frame" /> (see the type summary).</summary>
    /// <param name="animation">The animation.</param>
    /// <param name="frame">The frame, at least 0; fractions are allowed.</param>
    /// <returns>The sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame is negative or not finite.</exception>
    public static BosAnimationSample Sample(BosAnimation animation, double frame)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (!double.IsFinite(frame) || frame < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), frame,
                string.Create(CultureInfo.InvariantCulture, $"the frame {frame} is not a finite value of at least 0"));
        }

        var terminator = (double)animation.LastKeyFrame + BosAnimation.TerminatorReach;
        var reaches = frame >= terminator;
        var sampled = reaches ? terminator : frame;
        var n = animation.BoneCount;
        var position = new double[n, 3];
        var rotation = new double[n, 4];
        var positionVelocity = new int[n, 3];
        var rotationVelocity = new int[n, 4];
        var positionLast = new int[n];
        var rotationLast = new int[n];
        for (var b = 0; b < n; b++)
        {
            var pose = animation.InitialPose[b];
            position[b, 0] = pose.X * PositionUnit;
            position[b, 1] = pose.Y * PositionUnit;
            position[b, 2] = pose.Z * PositionUnit;
            rotation[b, 0] = pose.W * RotationUnit;
            rotation[b, 1] = pose.QX * RotationUnit;
            rotation[b, 2] = pose.QY * RotationUnit;
            rotation[b, 3] = pose.QZ * RotationUnit;
        }

        var whole = Math.Floor(sampled);
        foreach (var key in animation.Keys)
        {
            if (key.Frame > whole)
            {
                break;
            }

            var b = key.Bone;
            if (key.Rotation)
            {
                var dt = (key.Frame - rotationLast[b]) * RotationVelocityUnit;
                for (var c = 0; c < 4; c++)
                {
                    rotation[b, c] += rotationVelocity[b, c] * dt;
                }

                rotationVelocity[b, 0] = key.V0;
                rotationVelocity[b, 1] = key.V1;
                rotationVelocity[b, 2] = key.V2;
                rotationVelocity[b, 3] = key.V3;
                rotationLast[b] = key.Frame;
            }
            else
            {
                var dt = (key.Frame - positionLast[b]) * PositionVelocityUnit;
                for (var c = 0; c < 3; c++)
                {
                    position[b, c] += positionVelocity[b, c] * dt;
                }

                positionVelocity[b, 0] = key.V0;
                positionVelocity[b, 1] = key.V1;
                positionVelocity[b, 2] = key.V2;
                positionLast[b] = key.Frame;
            }
        }

        var bones = new BosAnimationChannels[n];
        for (var b = 0; b < n; b++)
        {
            var dr = (sampled - rotationLast[b]) * RotationVelocityUnit;
            var dp = (sampled - positionLast[b]) * PositionVelocityUnit;
            bones[b] = new BosAnimationChannels(
                position[b, 0] + positionVelocity[b, 0] * dp,
                position[b, 1] + positionVelocity[b, 1] * dp,
                position[b, 2] + positionVelocity[b, 2] * dp,
                rotation[b, 0] + rotationVelocity[b, 0] * dr,
                rotation[b, 1] + rotationVelocity[b, 1] * dr,
                rotation[b, 2] + rotationVelocity[b, 2] * dr,
                rotation[b, 3] + rotationVelocity[b, 3] * dr);
        }

        return new BosAnimationSample
        {
            Frame = frame,
            SampledFrame = sampled,
            ReachesTerminator = reaches,
            Bones = bones
        };
    }
}
