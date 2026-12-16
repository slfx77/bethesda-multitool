// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>CPU sampling of the bounded 2010.2 spline profile; does not bind tracks to a skeleton.</summary>
internal sealed class Havok2010SplineSampler
{
    private readonly Havok2010SplineAnimation animation;
    private readonly ImmutableArray<Havok2010SplineBlock> blocks;
    private readonly ImmutableArray<Havok2010SplineTransform> resting;

    /// <summary>Retains validated, immutable block data.</summary>
    private Havok2010SplineSampler(Havok2010SplineAnimation animation, ImmutableArray<Havok2010SplineBlock> blocks,
        ImmutableArray<Havok2010SplineTransform> resting)
    {
        this.animation = animation;
        this.blocks = blocks;
        this.resting = resting;
    }

    /// <summary>The same clip with bones that it does not move: their transforms follow those of the stored tracks in every sample.</summary>
    /// <param name="transforms">The resting transforms.</param>
    internal Havok2010SplineSampler WithResting(ImmutableArray<Havok2010SplineTransform> transforms) =>
        new(animation, blocks, transforms);

    /// <summary>Decodes supported storage once without sampling, normalizing or inferring binding semantics.</summary>
    /// <param name="animation">Exact stored animation returned by the packfile reader.</param>
    /// <param name="cancellationToken">Cancellation during bounded block/channel decoding.</param>
    /// <returns>An immutable sampler retaining all transform and float tracks.</returns>
    /// <exception cref="InvalidDataException">Compressed ranges, knots, masks or numbers are malformed.</exception>
    /// <exception cref="NotSupportedException">The stored compression profile has not been qualified.</exception>
    public static Havok2010SplineSampler Create(Havok2010SplineAnimation animation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(animation);
        return new Havok2010SplineSampler(animation, Havok2010SplineDecoder.Decode(animation, cancellationToken), []);
    }

    /// <summary>Samples original track order. Finite nonnegative times beyond duration retain the final sample.</summary>
    /// <param name="time">Seconds from animation start; negative and nonfinite values are rejected.</param>
    /// <param name="cancellationToken">Cancellation between tracks.</param>
    /// <returns>All raw local TRS lanes and float values before downstream binding or normalization.</returns>
    public Havok2010SplineSample Sample(float time, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(time);
        if (!float.IsFinite(time))
        {
            throw new ArgumentOutOfRangeException(nameof(time), "Sample time must be finite.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        // The 2010 sampler truncates a stored Float32 frame position. The last interval uses delta=1.
        var position = (float)((double)time / animation.Duration * (animation.FrameCount - 1));
        var frame = animation.FrameCount - 2;
        var delta = 1.0f;
        if (position < animation.FrameCount - 1)
        {
            frame = (int)position;
            delta = position - frame;
        }

        var framesPerBlock = animation.MaxFramesPerBlock - 1;
        var blockIndex = Math.Min(frame / framesPerBlock, blocks.Length - 1);
        var localFrame = frame - blockIndex * framesPerBlock;
        var blockTime = (float)((float)(localFrame + (double)delta) * (double)animation.FrameDuration);
        var spanPosition = (double)blockTime * animation.BlockInverseDuration * framesPerBlock;
        if (!double.IsFinite(spanPosition) || spanPosition < 0 || spanPosition >= 256)
        {
            throw new InvalidDataException("Spline timing escapes the supported byte-knot frame domain.");
        }

        var spanFrame = (int)spanPosition;
        var block = blocks[blockIndex];
        var transforms = ImmutableArray.CreateBuilder<Havok2010SplineTransform>(block.Transforms.Length + resting.Length);
        foreach (var track in block.Transforms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rotation = Evaluate(track.Rotation, blockTime, spanFrame, animation.FrameDuration);
            transforms.Add(new Havok2010SplineTransform(
                Evaluate(track.Translation, blockTime, spanFrame, animation.FrameDuration),
                new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W),
                Evaluate(track.Scale, blockTime, spanFrame, animation.FrameDuration)));
        }

        transforms.AddRange(resting);

        var floats = ImmutableArray.CreateBuilder<float>(block.Floats.Length);
        foreach (var track in block.Floats)
        {
            cancellationToken.ThrowIfCancellationRequested();
            floats.Add(Evaluate(track, blockTime, spanFrame, animation.FrameDuration).X);
        }

        return new Havok2010SplineSample(transforms.MoveToImmutable(), floats.MoveToImmutable());
    }

    /// <summary>Evaluates component B-spline weights without quaternion sign repair or normalization.</summary>
    private static Vector4 Evaluate(Havok2010SplineChannel channel, float time, int frame, float frameDuration)
    {
        var degree = channel.Degree;
        if (degree == 0)
        {
            return channel.Values[0];
        }

        var last = channel.Values.Length - 1;
        var span = degree;
        if (frame >= channel.Knots[last + 1])
        {
            span = last;
        }
        else if (frame > channel.Knots[0])
        {
            var high = last + 1;
            while (high - span > 1)
            {
                var middle = (span + high) / 2;
                if (frame < channel.Knots[middle])
                {
                    high = middle;
                }
                else
                {
                    span = middle;
                }
            }
        }

        Span<float> basis = stackalloc float[4];
        Span<float> left = stackalloc float[4];
        Span<float> right = stackalloc float[4];
        basis[0] = 1;
        for (var order = 1; order <= degree; order++)
        {
            left[order] = time - (float)(channel.Knots[span + 1 - order] * (double)frameDuration);
            right[order] = (float)(channel.Knots[span + order] * (double)frameDuration) - time;
            var saved = 0.0f;
            for (var index = 0; index < order; index++)
            {
                var divisor = (float)((double)right[index + 1] + left[order - index]);
                if (!(divisor > 0) || !float.IsFinite(divisor))
                {
                    throw new InvalidDataException("Spline knots do not define a finite positive basis interval.");
                }

                var part = basis[index] / divisor;
                if (!float.IsFinite(part))
                {
                    throw new InvalidDataException("Spline timing produces a nonfinite basis weight.");
                }

                if (degree == 1)
                {
                    // The native linear kernel stores alpha before deriving its complementary weight.
                    var alpha = left[1] / divisor;
                    basis[index] = (float)(1.0 - alpha);
                    saved = alpha;
                }
                else
                {
                    // The native cubic kernel rounds this product before adding the saved term.
                    var product = (float)((double)right[index + 1] * part);
                    basis[index] = (float)((double)saved + product);
                    saved = (float)((double)left[order - index] * part);
                }

                if (!float.IsFinite(basis[index]) || !float.IsFinite(saved))
                {
                    throw new InvalidDataException("Spline timing produces a nonfinite basis weight.");
                }
            }

            basis[order] = saved;
        }

        var first = span - degree;
        var result = Vector4.Zero;
        for (var component = 0; component < 4; component++)
        {
            var value = 0.0f;
            if (degree == 1)
            {
                value = (float)((double)channel.Values[first][component] * basis[0] +
                    (double)channel.Values[first + 1][component] * basis[1]);
            }
            else
            {
                for (var index = 0; index <= degree; index++)
                {
                    value = (float)((double)value + (double)channel.Values[first + index][component] * basis[index]);
                }
            }

            if (!float.IsFinite(value))
            {
                throw new InvalidDataException("Spline evaluation produces a nonfinite component.");
            }

            result[component] = value;
        }

        return result;
    }
}
