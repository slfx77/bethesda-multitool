using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Whether NifSpriteRenderer's process-wide diagnostic switches are at the defaults every stored tile assumes (plan
///     slice A4). The command line's <c>render npc</c> writes them from its options and never restores them, so a tile
///     drawn in a process where they changed differs from the same inputs drawn elsewhere. They are deliberately not part
///     of the key, because no stored tile should ever differ by them: such a tile is drawn and never stored.
/// </summary>
internal static class ActorTileRasterizerSwitches
{
    /// <summary>Reads the current switches.</summary>
    /// <returns>True when every switch is at its default.</returns>
    internal static bool AreDefault()
    {
        return AreDefault(NifSpriteRenderer.DisableBilinear, NifSpriteRenderer.DisableBumpMapping,
            NifSpriteRenderer.DisableTextures, NifSpriteRenderer.DrawWireframeOverlay, NifSpriteRenderer.BumpStrength);
    }

    /// <summary>The rule over explicit values: every flag off and the shared retail bump strength.</summary>
    /// <param name="disableBilinear">NifSpriteRenderer.DisableBilinear.</param>
    /// <param name="disableBumpMapping">NifSpriteRenderer.DisableBumpMapping.</param>
    /// <param name="disableTextures">NifSpriteRenderer.DisableTextures.</param>
    /// <param name="drawWireframeOverlay">NifSpriteRenderer.DrawWireframeOverlay.</param>
    /// <param name="bumpStrength">NifSpriteRenderer.BumpStrength.</param>
    /// <returns>True when all are at their defaults.</returns>
    internal static bool AreDefault(bool disableBilinear, bool disableBumpMapping, bool disableTextures,
        bool drawWireframeOverlay, float bumpStrength)
    {
        return !disableBilinear && !disableBumpMapping && !disableTextures && !drawWireframeOverlay &&
               BitConverter.SingleToInt32Bits(bumpStrength) ==
               BitConverter.SingleToInt32Bits(NifNormalMapStrengthPolicy.GenericDefault);
    }
}
