using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>What sets a ghost apart from a living person: a body that lets the light through, and a glow over all of it.</summary>
/// <param name="Opacity">The opacity of the body, from 0 to 1. The glow over it keeps its full strength.</param>
/// <param name="Glows">The glows, in the order in which they are drawn over the body.</param>
internal sealed record BethesdaGhostLook(float Opacity, IReadOnlyList<BethesdaBodyGlow> Glows);

/// <summary>The opacity of one part of a glow, which may swell and fade.</summary>
/// <param name="Rest">The opacity between two beats, from 0 to 1.</param>
/// <param name="Beat">How far a beat goes, as a share of the opacity.</param>
/// <param name="BeatsPerSecond">How often it beats.</param>
internal readonly record struct BethesdaGlowOpacity(float Rest, float Beat, float BeatsPerSecond)
{
    /// <summary>Whether the opacity changes with time.</summary>
    internal bool Beats => Rest != 0f && Beat != 0f && BeatsPerSecond != 0f;

    /// <summary>The opacity at a moment.</summary>
    internal float At(float seconds) =>
        Math.Clamp(Rest * (1f + Beat * MathF.Sin(seconds * BeatsPerSecond * MathF.Tau)), 0f, 1f);
}

/// <summary>
///     A second skin of light over a whole person, such as the pale blue one of Skyrim's ghosts: a texture over the
///     surface (the fill) and a color that grows towards the outline (the edge).
/// </summary>
internal sealed record BethesdaBodyGlow
{
    /// <summary>The texture over the surface; null leaves the fill plain black.</summary>
    internal string? TexturePath { get; init; }

    /// <summary>The strip of colors that gives the glow its color or its opacity; null without one.</summary>
    internal string? StripPath { get; init; }

    /// <summary>The color comes from the strip: across by the texture's green, down by the red of the fill color.</summary>
    internal bool ColorFromStrip { get; init; }

    /// <summary>The opacity comes from the strip: across by the texture's opacity, down by that of fill and edge.</summary>
    internal bool OpacityFromStrip { get; init; }

    /// <summary>The texture goes once around the person and once from the feet to the head, whatever the model says.</summary>
    internal bool WrapsAroundBody { get; init; }

    /// <summary>The texture's own opacity does not count.</summary>
    internal bool IgnoresTextureOpacity { get; init; }

    internal Vector3 FillColor { get; init; }

    /// <summary>Multiplies the fill color, or the color from the strip.</summary>
    internal float FillStrength { get; init; } = 1f;

    internal BethesdaGlowOpacity FillOpacity { get; init; }

    internal Vector3 EdgeColor { get; init; }

    internal BethesdaGlowOpacity EdgeOpacity { get; init; }

    /// <summary>How narrow the edge is: the power of one minus the cosine of the view angle.</summary>
    internal float EdgePower { get; init; } = 1f;

    /// <summary>How far the texture moves in a second, in widths and heights of it.</summary>
    internal Vector2 TextureSpeed { get; init; }

    internal Vector2 TextureScale { get; init; } = Vector2.One;

    /// <summary>The factor of the glow's color, in the numbers of NiAlphaProperty.</summary>
    internal byte SourceBlend { get; init; } = 6;

    /// <summary>The factor of the color below the glow, in the numbers of NiAlphaProperty.</summary>
    internal byte DestinationBlend { get; init; }

    /// <summary>Whether the glow looks different from one moment to the next.</summary>
    internal bool Moves => TextureSpeed != Vector2.Zero || FillOpacity.Beats || EdgeOpacity.Beats;
}
