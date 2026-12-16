// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 3.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>The flag word and the slice offsets a picture starts with. One object serves all pictures.</summary>
internal sealed class Bink2PictureHeader
{
    private const uint ThresholdMask = 0xFF;
    private const uint RequiredFlag = 0x2000;
    private const uint KeepColumnEdgesFlag = 0x4000;
    private const uint KeepRowEdgesFlag = 0x8000;
    private const uint SkipMaskFlag = 0x1_0000;
    private const uint SignedVectorLimitFlag = 0x2_0000;
    private const uint WideResidueFlag = 0x4_0000;
    private const uint ConstantAlphaFlag = 0x8_0000;

    private const uint KnownFlags = ThresholdMask | RequiredFlag | KeepColumnEdgesFlag | KeepRowEdgesFlag
                                    | SkipMaskFlag | SignedVectorLimitFlag | WideResidueFlag | ConstantAlphaFlag;

    /// <summary>The largest picture accepted, in bytes. Its bits can still be counted with 32 bits.</summary>
    internal const int PictureSizeLimit = 1 << 27;

    private readonly int[] _sliceStarts;

    /// <summary>Makes a header for pictures with the given number of slices.</summary>
    internal Bink2PictureHeader(int sliceCount)
    {
        _sliceStarts = new int[sliceCount + 1];
    }

    /// <summary>The picture's flag word.</summary>
    internal uint Flags { get; private set; }

    /// <summary>Two flat blocks whose dc values differ by this much or more are not blended.</summary>
    internal int RedrawThreshold => (int)(Flags & ThresholdMask) * 8;

    /// <summary>True when the vertical edges, between columns of blocks, are smoothed.</summary>
    internal bool SmoothsColumnEdges => (Flags & KeepColumnEdgesFlag) == 0;

    /// <summary>True when the horizontal edges, between rows of blocks, are smoothed.</summary>
    internal bool SmoothsRowEdges => (Flags & KeepRowEdgesFlag) == 0;

    /// <summary>True when slice 0 starts with the skip masks.</summary>
    internal bool HasSkipMasks => (Flags & SkipMaskFlag) != 0;

    /// <summary>True for the second form of the vector limit, which compares positions with their sign.</summary>
    internal bool UsesSignedVectorLimit => (Flags & SignedVectorLimitFlag) != 0;

    /// <summary>
    ///     True when the residue has the wide dc range and no smoothing of its own. An empty luma pattern is
    ///     then not followed by its table bit.
    /// </summary>
    internal bool HasWideResidue => (Flags & WideResidueFlag) != 0;

    /// <summary>Reads the header of a picture.</summary>
    /// <exception cref="InvalidDataException">The header is damaged or asks for something unknown.</exception>
    internal void Read(ReadOnlySpan<byte> picture)
    {
        var sliceCount = _sliceStarts.Length - 1;
        var first = sliceCount < 3 ? 8 : 4 * sliceCount;
        if (picture.Length < first || picture.Length > PictureSizeLimit)
        {
            throw new InvalidDataException($"A picture cannot have {picture.Length} bytes.");
        }

        Flags = BinaryPrimitives.ReadUInt32LittleEndian(picture);
        CheckFlags(Flags);
        _sliceStarts[0] = first;
        _sliceStarts[sliceCount] = picture.Length;
        for (var i = 1; i < sliceCount; i++)
        {
            var start = BinaryPrimitives.ReadUInt32LittleEndian(picture[(4 * i)..]);
            if (start < _sliceStarts[i - 1] || start > picture.Length)
            {
                throw new InvalidDataException(
                    $"Slice {i} starts at byte {start}, which does not fit a picture of {picture.Length} bytes.");
            }

            _sliceStarts[i] = (int)start;
        }
    }

    /// <summary>Offset of a slice's first byte from the start of the picture.</summary>
    internal int GetSliceStart(int slice) => _sliceStarts[slice];

    /// <summary>Offset of the first byte after a slice.</summary>
    internal int GetSliceEnd(int slice) => _sliceStarts[slice + 1];

    private static void CheckFlags(uint flags)
    {
        if ((flags & RequiredFlag) == 0)
        {
            throw new InvalidDataException(
                $"The picture flags 0x{flags:X} lack the flag 0x2000, which every known picture has.");
        }

        if ((flags & ConstantAlphaFlag) != 0)
        {
            throw new InvalidDataException(
                $"The picture flags 0x{flags:X} ask for a constant alpha, which is not supported.");
        }

        if ((flags & ~KnownFlags) != 0)
        {
            throw new InvalidDataException(
                $"The picture flags 0x{flags:X} have bits that no known picture has.");
        }
    }
}
