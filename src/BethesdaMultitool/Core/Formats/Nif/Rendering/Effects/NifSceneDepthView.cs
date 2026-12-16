using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;

/// <summary>The depth of the solid parts of a frame as soft effects read it in the reference shader.</summary>
/// <param name="BindlessIndex">The slot of the depth texture.</param>
/// <param name="SampleCount">The samples per pixel of that texture.</param>
/// <param name="Near">The near plane of the camera.</param>
/// <param name="Far">The far plane of the camera.</param>
/// <param name="IsParallel">Whether the camera has no perspective (model tiles).</param>
internal readonly record struct NifSceneDepthView(
    uint BindlessIndex,
    int SampleCount,
    float Near,
    float Far,
    bool IsParallel = false)
{
    /// <summary>
    ///     The SoftParticle constants of one effect: depth slot, near plane, far plane (negative for a parallel view) and
    ///     fade distance, positive to fade the opacity and negative to fade the color.
    /// </summary>
    /// <param name="effect">The fade the effect asks for.</param>
    public Vector4 Lane(in NifSoftParticleSettings effect) => effect.Enabled
        ? new Vector4(
            NifSoftParticleDepthBinding.Encode(BindlessIndex, SampleCount),
            Near,
            IsParallel ? -Far : Far,
            effect.FadeTarget == NifSoftParticleFadeTarget.Alpha ? effect.FalloffDepth : -effect.FalloffDepth)
        : Vector4.Zero;
}
