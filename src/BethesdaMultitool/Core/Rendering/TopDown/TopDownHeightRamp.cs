using System.Globalization;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     The ramp a top view's height paint encodes a surface height with (bos-map-layers, design 3.A.2; owner call O-5:
///     gray per level, dark low and light high): v = clamp((h - <see cref="Minimum" />) / (<see cref="Maximum" /> -
///     <see cref="Minimum" />), 0, 1), the sRGB byte round(255 v) half up on all three channels; an empty range paints 128.
///     <see cref="Look" /> colors the code; null paints gray.
/// </summary>
/// <param name="Minimum">The height painted black.</param>
/// <param name="Maximum">The height painted white.</param>
internal readonly record struct TopDownHeightRamp(double Minimum, double Maximum)
{
    /// <summary>The code an empty range (<see cref="Minimum" /> equal to <see cref="Maximum" />) paints.</summary>
    public const byte FlatCode = 128;

    /// <summary>
    ///     The preset that colors each code (<see cref="TopDownHeightLook.Color" />), applied before any reduction; null paints
    ///     the code as gray. <see cref="Of" /> sets none.
    /// </summary>
    public TopDownHeightLook? Look { get; init; }

    /// <summary>A height's gray code (see the type summary); a height that is not finite paints the range's middle.</summary>
    /// <param name="height">The height.</param>
    /// <returns>The byte.</returns>
    public byte Encode(double height)
    {
        var span = Maximum - Minimum;
        if (!(span > 0) || !double.IsFinite(span) || !double.IsFinite(height))
        {
            return FlatCode;
        }

        var value = Math.Clamp((height - Minimum) / span, 0, 1);
        return TopDownImage.RoundToByte(255 * value);
    }

    /// <summary>The ramp's range as the layer label and the CLI print it: "z {min} to {max}".</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture, $"z {Minimum:0.##} to {Maximum:0.##}");
    }

    /// <summary>
    ///     The ramp over a set's OPAQUE and MASK triangles' corner heights (the surfaces the height paint can show; BLEND
    ///     and ADDITIVE ones never win its first pass), or (0, 0) for a set with none. Deterministic and one pass over the
    ///     triangles; it can reach past the painted extremes (a corner below every drawn top).
    /// </summary>
    /// <param name="set">The surface set.</param>
    /// <returns>The ramp.</returns>
    public static TopDownHeightRamp Of(TopDownSurfaceSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        for (var index = 0; index < set.TriangleCount; index++)
        {
            ref readonly var triangle = ref set.Triangle(index);
            if (set.Materials[triangle.Material].AlphaMode is SceneAlphaMode.Blend or SceneAlphaMode.Additive)
            {
                continue;
            }

            minimum = Math.Min(minimum, Math.Min(triangle.H0, Math.Min(triangle.H1, triangle.H2)));
            maximum = Math.Max(maximum, Math.Max(triangle.H0, Math.Max(triangle.H1, triangle.H2)));
        }

        return double.IsFinite(minimum) && double.IsFinite(maximum)
            ? new TopDownHeightRamp(minimum, maximum)
            : new TopDownHeightRamp(0, 0);
    }
}
