#if WINDOWS_GUI
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>The decals of one texture set and quarter that a frame draws together.</summary>
internal sealed class PlacedDecalGroup12
{
    /// <summary>Their boxes, relative to the frame's origin.</summary>
    internal List<Matrix4x4> Boxes { get; } = [];

    /// <summary>The state they are drawn with, kept while the box model stays the same.</summary>
    internal OpaqueBatchState? Batch { get; set; }
}
#endif
