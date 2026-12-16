// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 2 and 3.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     The sizes that stay the same for every picture of a movie: the decoded area, the part of it that
///     is smoothed and shown, and the macroblock rows of each slice.
/// </summary>
internal sealed class Bink2PictureLayout
{
    /// <summary>Luma samples on each side of a macroblock.</summary>
    internal const int MacroblockSize = 32;

    /// <summary>The longest side of a picture this decoder accepts, in pixels.</summary>
    internal const int SideLimit = 8192;

    private readonly int[] _sliceEndRows;

    /// <summary>Computes the layout.</summary>
    /// <exception cref="NotSupportedException">The header asks for something that was never measured.</exception>
    /// <exception cref="InvalidDataException">The picture size cannot be decoded.</exception>
    internal Bink2PictureLayout(Bink2VideoFormat format)
    {
        CheckFormat(format);
        Width = format.Width;
        Height = format.Height;
        DecodedWidth = RoundUp(Width, MacroblockSize);
        DecodedHeight = RoundUp(Height, MacroblockSize);
        ShownHeight = RoundUp(Height, MacroblockSize / 2);
        _sliceEndRows = ComputeSliceEndRows(format.Version, format.Flags, DecodedHeight);
    }

    /// <summary>Width of the picture in pixels.</summary>
    internal int Width { get; }

    /// <summary>Height of the picture in pixels.</summary>
    internal int Height { get; }

    /// <summary>Width of the decoded area: a multiple of 32.</summary>
    internal int DecodedWidth { get; }

    /// <summary>Height of the decoded area: a multiple of 32.</summary>
    internal int DecodedHeight { get; }

    /// <summary>Height of the area that is smoothed and referred to: a multiple of 16.</summary>
    internal int ShownHeight { get; }

    /// <summary>Macroblocks in a row.</summary>
    internal int MacroblockColumns => DecodedWidth / MacroblockSize;

    /// <summary>Rows of macroblocks.</summary>
    internal int MacroblockRows => DecodedHeight / MacroblockSize;

    /// <summary>Number of slices.</summary>
    internal int SliceCount => _sliceEndRows.Length;

    /// <summary>True when only the upper half of the given macroblock row belongs to the picture.</summary>
    internal bool IsHalfRow(int macroblockRow) => (macroblockRow + 1) * MacroblockSize > ShownHeight;

    /// <summary>The first macroblock row of a slice.</summary>
    internal int GetSliceStartRow(int slice) => slice == 0 ? 0 : _sliceEndRows[slice - 1];

    /// <summary>The macroblock row after the last one of a slice.</summary>
    internal int GetSliceEndRow(int slice) => _sliceEndRows[slice];

    private static int RoundUp(int value, int step) => (value + step - 1) & -step;

    private static void CheckFormat(Bink2VideoFormat format)
    {
        if (format.Version is not ('g' or 'j' or 'n'))
        {
            throw new NotSupportedException($"Bink 2 version KB2{format.Version} is not supported.");
        }

        if ((format.Flags & Bink2VideoFormat.AlphaPlaneFlag) != 0)
        {
            throw new NotSupportedException("Bink 2 movies with an alpha plane are not supported.");
        }

        if ((format.Flags & Bink2VideoFormat.GrayscaleFlag) != 0)
        {
            throw new NotSupportedException("Grayscale Bink 2 movies are not supported.");
        }

        if (format.Height is >= 1 and <= MacroblockSize / 2)
        {
            throw new NotSupportedException(
                $"Bink 2 pictures of 16 lines or less are not supported ({format.Width} x {format.Height} pixels): "
                + "the motion filter needs more lines than they have.");
        }

        if (format.Width is < 1 or > SideLimit || format.Height is < 1 or > SideLimit)
        {
            throw new InvalidDataException(
                $"A Bink 2 picture of {format.Width} x {format.Height} pixels cannot be decoded.");
        }
    }

    private static int[] ComputeSliceEndRows(char version, uint flags, int decodedHeight)
    {
        if (decodedHeight < 128)
        {
            return [decodedHeight / MacroblockSize];
        }

        if (version == 'g')
        {
            return [decodedHeight / 2 / MacroblockSize, decodedHeight / MacroblockSize];
        }

        ReadOnlySpan<int> sliceCounts = [2, 3, 4, 8];
        var rows = new int[sliceCounts[(int)(flags & 3)]];
        var current = 0;
        for (var remaining = rows.Length; remaining >= 2; remaining--)
        {
            var target = ((remaining * MacroblockSize) - 1 + decodedHeight - current) / remaining;
            current += target & -MacroblockSize;
            rows[^remaining] = current / MacroblockSize;
        }

        rows[^1] = decodedHeight / MacroblockSize;
        return rows;
    }
}
