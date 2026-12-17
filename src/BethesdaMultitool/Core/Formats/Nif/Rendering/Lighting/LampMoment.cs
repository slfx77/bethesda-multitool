using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>What a flickering or pulsing lamp does at one moment.</summary>
/// <param name="Brightness">The share of the lamp's set brightness: 1 is the brightness its record asks for.</param>
/// <param name="Offset">
///     How far the light has moved, in game units along the axes of the node that holds it. The games write it into
///     the light's own translation, so a turned or scaled lamp turns and scales it too.
/// </param>
internal readonly record struct LampMoment(float Brightness, Vector3 Offset)
{
    /// <summary>A lamp that neither flickers nor pulses.</summary>
    internal static readonly LampMoment Steady = new(1f, Vector3.Zero);
}
