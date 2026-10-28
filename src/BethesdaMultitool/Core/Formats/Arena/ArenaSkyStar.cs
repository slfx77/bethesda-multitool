using System.Collections.ObjectModel;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>One entry of ACD.EXE's star field: a point and either one STARn.IMG or a cluster of single pixels.</summary>
/// <param name="X">The point's x, +-(0x800 + (r &amp; 0xFFF)).</param>
/// <param name="Y">The point's y.</param>
/// <param name="Z">The point's z.</param>
/// <param name="Image">The image, 0 to 7 for STAR1.IMG to STAR8.IMG, or -1 for a cluster.</param>
/// <param name="Cluster">A cluster's pixels: the offset from the point and the palette index; empty for an image.</param>
internal readonly record struct ArenaSkyStar(
    short X,
    short Y,
    short Z,
    int Image,
    ReadOnlyCollection<(short Dx, short Dy, byte Color)> Cluster)
{
    /// <summary>Whether the entry is a cluster of pixels rather than an image.</summary>
    public bool IsCluster => Image < 0;
}
