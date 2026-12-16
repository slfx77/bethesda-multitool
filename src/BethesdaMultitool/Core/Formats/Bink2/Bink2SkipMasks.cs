// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 13.4.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>The edges between blocks that a picture leaves as they are over its whole width or height.</summary>
internal sealed class Bink2SkipMasks
{
    private const int LongestPlainGroup = 4;

    private readonly bool[] _rowEdges;
    private readonly bool[] _columnEdges;

    /// <summary>Makes empty masks for pictures of the given layout.</summary>
    internal Bink2SkipMasks(Bink2PictureLayout layout)
    {
        _rowEdges = new bool[layout.ShownHeight / Bink2Plane.BlockSize];
        _columnEdges = new bool[layout.DecodedWidth / Bink2Plane.BlockSize];
    }

    /// <summary>Tells whether the horizontal edge above a row of luma blocks is left alone.</summary>
    internal bool SkipsRowEdge(int lumaBlockRow) => _rowEdges[lumaBlockRow];

    /// <summary>Tells whether the vertical edge before a column of luma blocks is left alone.</summary>
    internal bool SkipsColumnEdge(int lumaBlockColumn) => _columnEdges[lumaBlockColumn];

    /// <summary>Forgets the masks of the picture before.</summary>
    internal void Clear()
    {
        _rowEdges.AsSpan().Clear();
        _columnEdges.AsSpan().Clear();
    }

    /// <summary>Reads the masks a picture has: one for each direction it smooths.</summary>
    internal void Read(ref Bink2BitReader bits, Bink2PictureHeader header)
    {
        if (header.SmoothsRowEdges)
        {
            ReadMask(ref bits, _rowEdges.AsSpan(1));
        }

        if (header.SmoothsColumnEdges)
        {
            ReadMask(ref bits, _columnEdges.AsSpan(1));
        }
    }

    private static void ReadMask(ref Bink2BitReader bits, Span<bool> mask)
    {
        if (bits.ReadFlag())
        {
            ReadGroups(ref bits, mask);
            return;
        }

        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = bits.ReadFlag();
        }
    }

    private static void ReadGroups(ref Bink2BitReader bits, Span<bool> mask)
    {
        var current = false;
        var flipped = false;
        while (mask.Length > 0)
        {
            int length;
            if (bits.ReadFlag())
            {
                length = ReadRun(ref bits, mask, ref current, ref flipped);
            }
            else
            {
                current = flipped ? !current : bits.ReadFlag();
                flipped = false;
                mask[0] = current;
                length = 1 + Math.Min(mask.Length - 1, LongestPlainGroup);
                for (var i = 1; i < length; i++)
                {
                    mask[i] = bits.ReadFlag();
                }
            }

            mask = mask[length..];
        }
    }

    /// <summary>Reads a run of equal bits.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="mask">The rest of the mask.</param>
    /// <param name="current">The bit of the last run; receives that of this one.</param>
    /// <param name="flipped">True when the run has the opposite bit, which is then not in the stream.</param>
    /// <returns>The length of the run.</returns>
    private static int ReadRun(ref Bink2BitReader bits, Span<bool> mask, ref bool current, ref bool flipped)
    {
        var lengthBits = GetLengthBits(mask.Length);
        var length = lengthBits + (flipped ? 1 : 2);
        current = flipped ? !current : bits.ReadFlag();
        length = Math.Min(length, mask.Length);
        if (length < mask.Length)
        {
            var more = bits.Read(lengthBits);
            if (more > mask.Length - length)
            {
                throw new InvalidDataException("A run of a skip mask is longer than the mask.");
            }

            length += more;
            flipped = more != (1 << lengthBits) - 1;
        }

        mask[..length].Fill(current);
        return length;
    }

    private static int GetLengthBits(int left)
    {
        if (left < 4)
        {
            return 2;
        }

        return left < 16 ? 4 : 5;
    }
}
