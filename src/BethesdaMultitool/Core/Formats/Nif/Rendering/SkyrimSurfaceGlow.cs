using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     The light that a Skyrim surface gives off (BSLightingShader): it joins the sun and the ambient light before the
///     surface's color takes them, so a black spot stays black.
/// </summary>
/// <param name="Color">The glow's color times its multiple.</param>
/// <param name="TexturePath">The texture that says where the surface glows, or null for a glow all over.</param>
internal readonly record struct SkyrimSurfaceGlow(Vector3 Color, string? TexturePath);
