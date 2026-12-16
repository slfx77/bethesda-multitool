using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     What Skyrim's eye shader (BSLightingShader type 16) knows beyond a reflecting surface: the middles of both eyeballs.
///     The reflection and the ambient light turn about them, not about the shape of the thin mesh in front.
/// </summary>
/// <param name="Reflection">The strength of the reflection.</param>
/// <param name="Left">The middle of the left eyeball, in the space of the stored vertices.</param>
/// <param name="Right">The middle of the right eyeball.</param>
internal sealed record SkyrimEyes(float Reflection, Vector3 Left, Vector3 Right);
