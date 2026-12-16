// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 3 and 4.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Reads the bits of one slice, the lowest bit of each byte first. Every read starts with
///     <see cref="Peek" />, which fails when an earlier read went past the end of the slice, so a damaged
///     stream cannot be read without end.
/// </summary>
internal ref struct Bink2BitReader
{
    /// <summary>Bytes that must follow the last slice in the buffer, so a peek never leaves it.</summary>
    internal const int Padding = 16;

    /// <summary>Bits that a peek gives at least.</summary>
    internal const int PeekBits = 57;

    /// <summary>The most 1 bits that <see cref="CountOnes" /> counts.</summary>
    internal const int LongestRunOfOnes = 11;

    private readonly ReadOnlySpan<byte> _bytes;
    private readonly int _end;
    private int _position;

    /// <summary>Starts at the first bit of a slice.</summary>
    /// <param name="buffer">The buffer, with <see cref="Padding" /> bytes after the slice's end.</param>
    /// <param name="start">Offset of the slice's first byte.</param>
    /// <param name="end">Offset of the first byte after the slice.</param>
    internal Bink2BitReader(ReadOnlySpan<byte> buffer, int start, int end)
    {
        _bytes = buffer[start..(end + Padding)];
        _end = (end - start) * 8;
    }

    /// <summary>The next bits, at least <see cref="PeekBits" /> of them, without moving on.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ulong Peek()
    {
        var position = _position;
        if (position > _end)
        {
            ThrowPastEnd();
        }

        return BinaryPrimitives.ReadUInt64LittleEndian(_bytes[(position >> 3)..]) >> (position & 7);
    }

    /// <summary>Moves on by a number of bits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Skip(int count) => _position += count;

    /// <summary>Reads up to 32 bits; the first one read is the lowest.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Read(int count)
    {
        var value = Peek() & ((1ul << count) - 1);
        _position += count;
        return (int)value;
    }

    /// <summary>Reads one bit.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadFlag()
    {
        var value = Peek() & 1;
        _position++;
        return value != 0;
    }

    /// <summary>Counts the 1 bits before the first 0 bit, at most <see cref="LongestRunOfOnes" />.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CountOnes(ulong bits) =>
        BitOperations.TrailingZeroCount(~bits | (1ul << LongestRunOfOnes));

    /// <summary>Checks that the bits read so far, rounded up to four bytes, fill the slice exactly.</summary>
    internal readonly void CheckEnd(int slice)
    {
        if (((_position + 31L) & ~31L) != _end)
        {
            throw new InvalidDataException(
                $"Slice {slice} of the picture has {_end} bits, but its macroblocks use {_position}.");
        }
    }

    private static void ThrowPastEnd() =>
        throw new InvalidDataException("The bits of a slice end inside a macroblock.");
}
