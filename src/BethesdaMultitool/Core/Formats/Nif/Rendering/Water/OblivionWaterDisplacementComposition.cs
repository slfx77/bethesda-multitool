using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Exact scalar/vector contract around TES4 WATER007's player-centred displacement-normal
///     composition. The WATERDISPLACE simulation that would supply its input is not drawn.
/// </summary>
internal static class OblivionWaterDisplacementComposition
{
    // Oblivion.exe FUN_0049E750 passes 1024 x 1024 and UV max 1 to FUN_0049D2A0 when constructing
    // the special wading quad. FUN_0049E7F0 gates that quad on bUseWaterDisplacements @ 0x00B07090.
    internal const float WadingQuadWorldSize = 1024f;

    // The BlendRadius.x WaterRenderer12 holds after SetGame, before any input is bound.
    internal const float ProbeBlendRadius = 1f;

    internal static bool IsSourceBound(BethesdaGame game, uint sourceIndex)
    {
        return game == BethesdaGame.Oblivion && sourceIndex != uint.MaxValue;
    }

    // Zero blend is a valid binding control. It must retain the descriptor/radius/route while
    // contributing no displacement, so amount deliberately does not participate in this gate.
    internal static bool IsRouteEnabled(
        BethesdaGame game,
        bool ripplesEnabled,
        uint sourceIndex,
        float radius)
    {
        return IsSourceBound(game, sourceIndex) && ripplesEnabled && radius > 0f;
    }

    /// <summary>
    ///     Viewer adaptation of the retail player-centred quad: the camera is the only available
    ///     player stand-in. It maps the camera to (0.5, 0.5) and +/-512 world units to the quad edge.
    /// </summary>
    internal static Vector2 GetWadingUv(Vector2 worldPosition, Vector2 cameraPosition)
    {
        return (worldPosition - cameraPosition) / WadingQuadWorldSize + new Vector2(0.5f);
    }

    /// <summary>
    ///     WATER007.pso package 013 lines 612-633:
    ///     (1 - saturate(max(0.1, 2*length(uv-0.5)/radius))) * amount.
    /// </summary>
    internal static float GetBlendWeight(Vector2 uv, float radius, float amount)
    {
        // Exact zero is the authored "no displacement" amount, not a near-zero measurement.
        if (radius <= 0f || amount is 0f)
        {
            return 0f;
        }

        var distance = Vector2.Distance(uv, new Vector2(0.5f));
        var radial = 2f * distance / radius;
        var ramp = Math.Clamp(MathF.Max(0.1f, radial), 0f, 1f);
        return (1f - ramp) * amount;
    }

    internal static Vector3 DecodeNormal(Vector3 encoded)
    {
        return encoded * 2f - Vector3.One;
    }

    internal static Vector3 ComposeNormal(
        Vector3 globalNormal,
        Vector3 encodedDisplacementNormal,
        float blendWeight)
    {
        return Vector3.Normalize(Vector3.Lerp(
            globalNormal,
            DecodeNormal(encodedDisplacementNormal),
            blendWeight));
    }
}
