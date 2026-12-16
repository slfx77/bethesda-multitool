using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     The highlight of a Skyrim surface (BSLightingShader with SPECULAR): light * pow(N.H, Power) * normal map alpha *
///     Color, added after the surface's color, so black bones shine too.
/// </summary>
/// <param name="Color">The stored specular color times its strength.</param>
/// <param name="Power">The stored glossiness, an exponent.</param>
internal readonly record struct SkyrimSurfaceHighlight(Vector3 Color, float Power)
{
    private const float Mark = -4f;

    /// <summary>The Specular lane of the reference shader, which knows this highlight by a w of -4 or less.</summary>
    public Vector4 Lane => new(Color, Mark - Power);
}
