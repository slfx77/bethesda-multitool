namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What a world document's elements carry (bos-map-layers, design 3.A.8).</summary>
internal enum BosLevelSceneSurface
{
    /// <summary>The 3D view's surfaces: textures with the S11 vertex lighting baked in, alpha, water (the default).</summary>
    Textured,

    /// <summary>
    ///     The S11 vertex color Cf alone, for the lighting layer of the 2D map: every drawable element one untextured, white,
    ///     OPAQUE, unlit primitive whose COLOR_0 is <see cref="BosLevelSceneWorld.LightingTexel" /> of Cf per pool vertex
    ///     (0x80, the unlit 1.0, shows as code 128, the overbright range above it); cutout holes are filled (no texture is
    ///     read, so no texel is tested), water squares are left out (S11 gives them no Cf), and no texture is decoded.
    /// </summary>
    Lighting
}
