// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>One point of a ribbon, in the frame of its particle system.</summary>
/// <param name="Place">The middle of the ribbon.</param>
/// <param name="First">Half the width along the first side.</param>
/// <param name="Second">Half the width along the second side.</param>
/// <param name="Color">The color that the particle had when the point was made.</param>
internal readonly record struct ParticleRibbonPoint(Vector3 Place, Vector3 First, Vector3 Second, Vector4 Color)
{
    /// <summary>The point between this one and the next.</summary>
    /// <param name="next">The newer neighbor.</param>
    /// <param name="share">How far towards it, from 0 to 1.</param>
    /// <returns>The shifted point; the color stays.</returns>
    internal ParticleRibbonPoint Towards(ParticleRibbonPoint next, float share) => this with
    {
        Place = Vector3.Lerp(Place, next.Place, share),
        First = Vector3.Lerp(First, next.First, share),
        Second = Vector3.Lerp(Second, next.Second, share)
    };
}

/// <summary>The ribbon behind one particle, from its oldest point to the particle.</summary>
/// <param name="Points">Two points or more.</param>
/// <param name="TextureStep">The share of the texture between two points.</param>
internal sealed record ParticleRibbon(IReadOnlyList<ParticleRibbonPoint> Points, float TextureStep)
{
    /// <summary>A ribbon that nothing shows of, for a system that is quiet at the start.</summary>
    internal static ParticleRibbon Hidden { get; } = new([default, default], 1f);
}
