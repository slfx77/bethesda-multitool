using BethesdaMultitool.Core.Modeling.Shadowkey;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Which palette light program the Shadowkey world view draws its zones' terrain with, chosen here in code (owner call
///     O6, open on review page update 15): the vertex light by default; the October 26 stand-in, one row per triangle
///     (<see cref="ShadowkeyZoneLightProgram.TriangleRow" />), is this one switch away. No setting, flag or environment
///     variable chooses it.
/// </summary>
/// <remarks>
///     The programs and the Shared environment are built by the zone reader (<see cref="ShadowkeyZonePaletteLight" />,
///     <see cref="ShadowkeyZoneTerrain" />), which owns the zone's tables and images and must not depend on the world
///     layer; the world source asks for them only while a palette light publisher is attached (Explore &gt; Maps and the
///     classic capture), so every other read keeps today's light-row variant images.
/// </remarks>
internal static class ShadowkeyPaletteLightEnvironment
{
    /// <summary>The program the world view draws.</summary>
    public const ShadowkeyZoneLightProgram Program = ShadowkeyZoneLightProgram.VertexLight;

    /// <summary>The terrain request of an attached world source.</summary>
    /// <returns>The request for <see cref="Program" />.</returns>
    public static ShadowkeyZoneLightRequest Request()
    {
        return new ShadowkeyZoneLightRequest(Program);
    }
}
