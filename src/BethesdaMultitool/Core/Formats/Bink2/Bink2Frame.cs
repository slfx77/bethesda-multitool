// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 2.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>The three planes of one decoded picture.</summary>
internal sealed class Bink2Frame
{
    /// <summary>Number of planes: Y, Cr and Cb, in the order of the stream.</summary>
    internal const int PlaneCount = 3;

    private readonly Bink2Plane[] _planes;

    /// <summary>Makes a picture of the given layout.</summary>
    internal Bink2Frame(Bink2PictureLayout layout)
    {
        var width = layout.DecodedWidth;
        var height = layout.DecodedHeight;
        var shown = layout.ShownHeight;
        _planes =
        [
            new Bink2Plane(width, height, shown),
            new Bink2Plane(width / 2, height / 2, shown / 2),
            new Bink2Plane(width / 2, height / 2, shown / 2)
        ];
    }

    /// <summary>A plane by its number: 0 for Y, 1 for Cr, 2 for Cb.</summary>
    internal Bink2Plane this[int plane] => _planes[plane];
}
