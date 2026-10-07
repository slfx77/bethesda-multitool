using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     One flat texture key as the Redguard scene resolved it (<see cref="RedguardSceneFlats" />): the billboard quad
///     document of its TEXTURE record and the placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="Archive">The TEXTURE archive (<c>TEXTURE.aaa</c>).</param>
/// <param name="Record">The record inside it.</param>
/// <param name="Document">The quad document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, or null.</param>
/// <param name="Width">The texel width the quad is sized from, or 0.</param>
/// <param name="Height">The texel height the quad is sized from, or 0.</param>
/// <param name="ScaleWord">
///     The TEXTURE record header's i16 at +0x18 the quad is sized by (0 for a solid swatch or an unresolved key).
/// </param>
/// <param name="SizeSource">Where the size came from (<c>image</c> or <c>solid-swatch</c>), or null.</param>
/// <param name="Reason">Why the key is unresolved, or null.</param>
internal sealed record RedguardSceneFlat(
    int Archive,
    int Record,
    ModelDocument? Document,
    ModelDocument? Placement,
    int Width,
    int Height,
    short ScaleWord,
    string? SizeSource,
    string? Reason)
{
    /// <summary>Whether the key resolved to a placeable quad.</summary>
    public bool IsResolved => Placement is not null;
}
