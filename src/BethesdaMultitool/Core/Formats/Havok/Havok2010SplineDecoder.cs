// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Bounded decoding of the original 2010.2 byte-knot, vector8/16 and THREECOMP40 profile.</summary>
internal static class Havok2010SplineDecoder
{
    // This is a resource admission bound, not a reduction of the encoded track or control-point counts.
    private const int MaximumDecodedValues = 1_048_576;

    /// <summary>Decodes every block and track, rejecting unsupported encodings rather than substituting identities.</summary>
    /// <param name="animation">Immutable original compressed storage.</param>
    /// <param name="cancellationToken">Cancellation checked during each block, track and control-point traversal.</param>
    /// <returns>Validated complete blocks without interpreting the separate animation binding.</returns>
    public static ImmutableArray<Havok2010SplineBlock> Decode(
        Havok2010SplineAnimation animation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(animation);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateProfile(animation, cancellationToken);
        var blocks = ImmutableArray.CreateBuilder<Havok2010SplineBlock>(animation.BlockCount);
        var remainingValues = MaximumDecodedValues;
        for (var blockIndex = 0; blockIndex < animation.BlockCount; blockIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = checked((int)animation.BlockOffsets[blockIndex]);
            var end = blockIndex + 1 == animation.BlockCount
                ? animation.Data.Length : checked((int)animation.BlockOffsets[blockIndex + 1]);
            var floatStart = animation.FloatTrackCount == 0
                ? end : checked(start + (int)animation.FloatBlockOffsets[blockIndex]);
            var payload = checked(start + animation.MaskAndQuantizationSize);
            if (floatStart < payload || floatStart > end)
            {
                throw Invalid("A float-block offset overlaps the masks or escapes its compression block.");
            }

            var cursor = new Cursor(animation.Data, payload, floatStart);
            var transforms = ImmutableArray.CreateBuilder<Havok2010SplineTransformChannels>(animation.TransformTrackCount);
            for (var track = 0; track < animation.TransformTrackCount; track++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mask = start + track * 4;
                var control = animation.Data[mask];
                var translation = ReadVector(cursor, animation.Data[mask + 1], control & 3,
                    Vector4.Zero, ref remainingValues, cancellationToken);
                var rotation = ReadRotation(cursor, animation.Data[mask + 2], (control >> 2) & 15,
                    ref remainingValues, cancellationToken);
                var scale = ReadVector(cursor, animation.Data[mask + 3], control >> 6,
                    new Vector4(1, 1, 1, 0), ref remainingValues, cancellationToken);
                transforms.Add(new Havok2010SplineTransformChannels(translation, rotation, scale));
            }

            cursor.RequirePaddingOnly();
            var floats = ImmutableArray.CreateBuilder<Havok2010SplineChannel>(animation.FloatTrackCount);
            cursor = new Cursor(animation.Data, floatStart, end);
            for (var track = 0; track < animation.FloatTrackCount; track++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mask = animation.Data[start + animation.TransformTrackCount * 4 + track];
                var componentMask = mask & 0xf9;
                if ((componentMask & ~0x11) != 0)
                {
                    throw new NotSupportedException("Only the scalar X component is supported in a Havok float track.");
                }

                floats.Add(ReadVector(cursor, componentMask, (mask >> 1) & 3,
                    Vector4.Zero, ref remainingValues, cancellationToken));
            }

            cursor.RequirePaddingOnly();
            blocks.Add(new Havok2010SplineBlock(transforms.MoveToImmutable(), floats.MoveToImmutable()));
        }

        return blocks.MoveToImmutable();
    }

    /// <summary>Checks block topology and timing before allocating any decoded channel storage.</summary>
    private static void ValidateProfile(Havok2010SplineAnimation animation, CancellationToken cancellationToken)
    {
        if (animation.AnimationType != 5 || animation.Endian != 0 || !animation.TransformOffsets.IsEmpty || !animation.FloatOffsets.IsEmpty)
        {
            throw new NotSupportedException("Only little-endian sequential Havok spline streams are supported.");
        }

        if (animation.Data.IsDefaultOrEmpty || animation.TransformTrackCount < 0 || animation.FloatTrackCount < 0 ||
            animation.FrameCount < 2 || animation.MaxFramesPerBlock is < 2 or > 256 || animation.BlockCount <= 0 ||
            animation.BlockOffsets.IsDefault || animation.BlockOffsets.Length != animation.BlockCount ||
            animation.FloatBlockOffsets.IsDefault ||
            (animation.FloatTrackCount != 0 && animation.FloatBlockOffsets.Length != animation.BlockCount) ||
            !PositiveFinite(animation.Duration) || !PositiveFinite(animation.FrameDuration) ||
            !PositiveFinite(animation.BlockDuration) || !PositiveFinite(animation.BlockInverseDuration))
        {
            throw Invalid("Spline counts, block arrays or time values are invalid.");
        }

        var maskBytes = (long)animation.TransformTrackCount * 4 + animation.FloatTrackCount;
        var minimumValuesPerBlock = (long)animation.TransformTrackCount * 3 + animation.FloatTrackCount;
        if (minimumValuesPerBlock == 0)
        {
            throw new NotSupportedException("A spline animation without transform or float tracks is not supported.");
        }

        if (minimumValuesPerBlock > MaximumDecodedValues ||
            minimumValuesPerBlock * animation.BlockCount > MaximumDecodedValues)
        {
            throw new NotSupportedException("The animation exceeds the bounded decoded spline track budget.");
        }

        var expectedBlocks = ((long)animation.FrameCount - 2) / (animation.MaxFramesPerBlock - 1) + 1;
        if (maskBytes > animation.MaskAndQuantizationSize || animation.MaskAndQuantizationSize < 0 ||
            animation.BlockCount != expectedBlocks || animation.BlockOffsets[0] != 0)
        {
            throw Invalid("Spline masks or block count do not cover the stored frame range.");
        }

        for (var index = 0; index < animation.BlockCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = animation.BlockOffsets[index];
            var end = index + 1 == animation.BlockCount
                ? (uint)animation.Data.Length : animation.BlockOffsets[index + 1];
            if ((start & 3) != 0 || end > animation.Data.Length || start >= end ||
                (long)start + animation.MaskAndQuantizationSize > end)
            {
                throw Invalid("Spline block extents overlap or escape the compressed bytes.");
            }

            if (animation.FloatTrackCount != 0 && animation.FloatBlockOffsets[index] > end - start)
            {
                throw Invalid("A float-block offset escapes its compression block.");
            }
        }
    }

    /// <summary>Decodes XYZ static/default/quantized vector components and preserves the supplied fourth lane.</summary>
    private static Havok2010SplineChannel ReadVector(Cursor cursor, int mask, int quantization, Vector4 defaults,
        ref int remainingValues, CancellationToken cancellationToken)
    {
        if ((mask & ~0x77) != 0 || ((mask & 7) & (mask >> 4)) != 0)
        {
            throw Invalid("A vector mask contains unsupported fourth-lane or conflicting component declarations.");
        }

        var dynamic = (mask & 0x70) != 0;
        if (dynamic && quantization is not (0 or 1))
        {
            throw new NotSupportedException("Only 8-bit and 16-bit Havok vector quantization are supported.");
        }

        var (degree, knots, count) = dynamic ? ReadSplineHeader(cursor) : (0, ImmutableArray<byte>.Empty, 1);
        ChargeValues(count, ref remainingValues);
        cursor.Align(4);
        var minimum = Vector4.Zero;
        var maximum = Vector4.Zero;
        var constant = defaults;
        for (var component = 0; component < 3; component++)
        {
            if ((mask & (1 << component)) != 0)
            {
                constant[component] = cursor.Float();
            }
            else if ((mask & (16 << component)) != 0)
            {
                minimum[component] = cursor.Float();
                maximum[component] = cursor.Float();
                if (minimum[component] > maximum[component])
                {
                    throw Invalid("A vector quantization interval is reversed.");
                }
            }
        }

        var values = ImmutableArray.CreateBuilder<Vector4>(count);
        if (dynamic)
        {
            cursor.Align(2);
        }

        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = constant;
            for (var component = 0; component < 3; component++)
            {
                if ((mask & (16 << component)) != 0)
                {
                    var integer = quantization == 0 ? cursor.Byte() : cursor.UInt16();
                    var unit = integer / (quantization == 0 ? 255.0 : 65535.0);
                    value[component] = (float)(minimum[component] + unit * ((double)maximum[component] - minimum[component]));
                }
            }

            values.Add(value);
        }

        cursor.Align(4);
        return new Havok2010SplineChannel(degree, knots, values.MoveToImmutable());
    }

    /// <summary>Decodes original quaternion component values without normalization or hemisphere adjustment.</summary>
    private static Havok2010SplineChannel ReadRotation(Cursor cursor, int mask, int quantization,
        ref int remainingValues, CancellationToken cancellationToken)
    {
        var dynamic = (mask & 0xf0) != 0;
        if (mask != 0 && quantization != 1)
        {
            throw new NotSupportedException("Only THREECOMP40 Havok quaternion quantization is supported.");
        }

        var (degree, knots, count) = dynamic ? ReadSplineHeader(cursor) : (0, ImmutableArray<byte>.Empty, 1);
        ChargeValues(count, ref remainingValues);
        var values = ImmutableArray.CreateBuilder<Vector4>(count);
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            values.Add(mask == 0 ? new Vector4(0, 0, 0, 1) : ReadQuaternion40(cursor));
        }

        cursor.Align(4);
        return new Havok2010SplineChannel(degree, knots, values.MoveToImmutable());
    }

    /// <summary>Reads a monotonic byte-knot spline header with a supported nonconstant degree.</summary>
    private static (int Degree, ImmutableArray<byte> Knots, int Count) ReadSplineHeader(Cursor cursor)
    {
        var count = cursor.UInt16() + 1;
        var degree = cursor.Byte();
        if (degree is not (1 or 3))
        {
            throw new NotSupportedException("Only linear and cubic Havok component splines are currently supported.");
        }

        if (count <= degree)
        {
            throw Invalid("A spline does not have enough control points for its degree.");
        }

        var knots = cursor.Bytes(count + degree + 1);
        for (var index = 1; index < knots.Length; index++)
        {
            if (knots[index] < knots[index - 1])
            {
                throw Invalid("Spline knot values must be nondecreasing.");
            }
        }

        if (knots[degree] >= knots[count])
        {
            throw Invalid("Spline knot values do not cover a positive interval.");
        }

        return (degree, knots, count);
    }

    /// <summary>Reconstructs the omitted quaternion component from the packed three 12-bit values and sign.</summary>
    private static Vector4 ReadQuaternion40(Cursor cursor)
    {
        ulong packed = 0;
        for (var index = 0; index < 5; index++)
        {
            packed |= (ulong)cursor.Byte() << (index * 8);
        }

        var missing = (int)((packed >> 36) & 3);
        // The original decoder stores sqrt(2) and then its reciprocal quantization factor as Float32.
        var factor = (float)(1.0 / ((float)Math.Sqrt(2.0) * 2047.0));
        var value = Vector4.Zero;
        var sourceComponent = 0;
        for (var component = 0; component < 4; component++)
        {
            if (component != missing)
            {
                var integer = (int)((packed >> (sourceComponent * 12)) & 0xfff) - 2047;
                value[component] = (float)(integer * (double)factor);
                sourceComponent++;
            }
        }

        var remainder = (float)(1.0 - (double)value.X * value.X - (double)value.Y * value.Y -
            (double)value.Z * value.Z - (double)value.W * value.W);
        if (remainder < 0)
        {
            throw Invalid("Packed quaternion components exceed the unit-sphere reconstruction domain.");
        }

        value[missing] = (float)Math.Sqrt(remainder);
        if ((packed & (1UL << 38)) != 0)
        {
            value[missing] = -value[missing];
        }

        return value;
    }

    /// <summary>Rejects decoded expansion beyond the explicit per-animation admission budget.</summary>
    private static void ChargeValues(int count, ref int remainingValues)
    {
        if (count > remainingValues)
        {
            throw new NotSupportedException("The animation exceeds the bounded decoded spline control-value budget.");
        }

        remainingValues -= count;
    }

    /// <summary>Returns whether a stored time quantity is positive and finite.</summary>
    private static bool PositiveFinite(float value) => value > 0 && float.IsFinite(value);

    /// <summary>Creates a malformed compressed-stream diagnostic.</summary>
    private static InvalidDataException Invalid(string message) => new(message);

    /// <summary>Bounds all reads and alignment to one declared stream inside one compression block.</summary>
    /// <param name="data">Immutable compressed bytes.</param>
    /// <param name="position">First byte of this stream.</param>
    /// <param name="end">Exclusive stream boundary.</param>
    private sealed class Cursor(ImmutableArray<byte> data, int position, int end)
    {
        private int position = position;

        /// <summary>Reads one byte from the bounded stream.</summary>
        public byte Byte()
        {
            Require(1);
            return data[position++];
        }

        /// <summary>Reads one little-endian unsigned 16-bit value.</summary>
        public ushort UInt16()
        {
            Require(2);
            var value = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position, 2));
            position += 2;
            return value;
        }

        /// <summary>Reads one finite little-endian Float32 value.</summary>
        public float Float()
        {
            Require(4);
            var value = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(position, 4));
            position += 4;
            if (!float.IsFinite(value))
            {
                throw Invalid("A spline component contains a nonfinite Float32 value.");
            }

            return value;
        }

        /// <summary>Copies a bounded immutable knot sequence.</summary>
        public ImmutableArray<byte> Bytes(int count)
        {
            Require(count);
            var result = ImmutableArray.Create(data.AsSpan(position, count));
            position += count;
            return result;
        }

        /// <summary>Advances to the specified power-of-two byte alignment within this stream.</summary>
        public void Align(int alignment)
        {
            var padding = (alignment - (position & (alignment - 1))) & (alignment - 1);
            Require(padding);
            position += padding;
        }

        /// <summary>Refuses unexplained payload bytes; only a final alignment tail of at most fifteen bytes is allowed.</summary>
        public void RequirePaddingOnly()
        {
            if (end - position > 15)
            {
                throw Invalid("A spline stream contains unconsumed payload before its declared boundary.");
            }

            position = end;
        }

        /// <summary>Checks a read before accessing the immutable data span.</summary>
        private void Require(int count)
        {
            if (count < 0 || position < 0 || (long)position + count > end || end > data.Length)
            {
                throw Invalid("A compressed spline read escapes its declared block stream.");
            }
        }
    }
}
