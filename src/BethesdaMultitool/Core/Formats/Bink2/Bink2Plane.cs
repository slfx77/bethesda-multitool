// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 2.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>One plane of samples: the whole decoded area, rows joined without gaps.</summary>
internal sealed class Bink2Plane
{
    /// <summary>Samples on each side of a block.</summary>
    internal const int BlockSize = 8;

    private readonly byte[] _samples;

    /// <summary>Makes a plane whose samples are all 0.</summary>
    /// <param name="width">Decoded width, a multiple of 16.</param>
    /// <param name="height">Decoded height, a multiple of 16.</param>
    /// <param name="shownHeight">Lines that are smoothed and referred to.</param>
    internal Bink2Plane(int width, int height, int shownHeight)
    {
        Stride = width;
        Height = height;
        ShownHeight = shownHeight;
        _samples = new byte[width * height];
    }

    /// <summary>Samples in a row, which is also the distance between rows.</summary>
    internal int Stride { get; }

    /// <summary>Decoded rows.</summary>
    internal int Height { get; }

    /// <summary>Rows that are smoothed and that the next picture refers to.</summary>
    internal int ShownHeight { get; }

    /// <summary>All samples, row by row.</summary>
    internal Span<byte> Samples => _samples;

    /// <summary>The samples from the given position to the end of the plane.</summary>
    internal Span<byte> From(int row, int column) => _samples.AsSpan((row * Stride) + column);
}
