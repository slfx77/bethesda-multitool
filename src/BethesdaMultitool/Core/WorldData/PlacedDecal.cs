using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     A stain, puddle or patch of moss that a cell places. The game projects it onto whatever lies inside its box.
/// </summary>
/// <param name="FormId">The reference a click on it selects.</param>
/// <param name="BaseFormId">What it shows: a texture set, or a decal of Starfield.</param>
/// <param name="Quarter">0 for the whole texture, 1 to 4 for its top left, top right, bottom left or bottom right quarter.</param>
/// <param name="Box">
///     From a unit cube about the origin to the world: across the picture, down the picture, and into the surface.
/// </param>
/// <param name="FindsSurface">
///     Whether the box still stands at the reference and belongs on the first surface in front of it.
/// </param>
/// <param name="IsInitiallyDisabled">Whether it starts disabled.</param>
/// <param name="Category">The category that can hide it.</param>
/// <param name="Opacity">How strongly it shows, from 0 to 1.</param>
internal sealed record PlacedDecal(
    uint FormId,
    uint BaseFormId,
    int Quarter,
    Matrix4x4 Box,
    bool FindsSurface,
    bool IsInitiallyDisabled,
    PlacedObjectCategory Category,
    float Opacity = 1f)
{
    /// <summary>The point the box stands around.</summary>
    internal Vector3 Center => Box.Translation;

    /// <summary>The direction it is projected in, of length one.</summary>
    internal Vector3 Direction => Vector3.Normalize(new Vector3(Box.M31, Box.M32, Box.M33));

    /// <summary>The radius of a sphere that holds the box.</summary>
    internal float Radius { get; } = 0.5f * MathF.Sqrt(
        new Vector3(Box.M11, Box.M12, Box.M13).LengthSquared() +
        new Vector3(Box.M21, Box.M22, Box.M23).LengthSquared() +
        new Vector3(Box.M31, Box.M32, Box.M33).LengthSquared());
}
