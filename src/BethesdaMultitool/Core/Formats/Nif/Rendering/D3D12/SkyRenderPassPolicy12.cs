using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Selects the staged sky route recovered from the FO3/FNV renderer. SkyShaderProperty::GetRenderPasses assigns
///     identical pass ids per sky-object type in Fallout3.exe 1.7.0.4 (0xBA9230) and FNV PC 1.4 (0xBAE7B0)
///     (FO3-IDENTITY C6, Read); the order the shader accumulator gives them is the 2026-09-03 New Vegas reading and
///     was not compared for Fallout 3 (Inferred). Later Bethesda games keep their established unified route until
///     their own pass ordering has an equally strong oracle.
/// </summary>
internal static class SkyRenderPassPolicy12
{
    // Oblivion Stars::Update at 0x544581 unculls the mesh for every positive opacity.
    internal static bool CullStars(BethesdaGame game, float alpha) =>
        alpha <= (game == BethesdaGame.Oblivion ? 0f : 0.001f);

    public static bool UsesFallout3NewVegasSunOrder(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }
}

/// <summary>Subset of retained sky-NIF geometry to submit during one sky stage.</summary>
internal enum SkyGeometryPass12
{
    All,
    AtmosphereAndStars,
    Clouds
}

/// <summary>Subset of celestial billboards to submit during one sky stage.</summary>
internal enum SkyBillboardPass12
{
    All,
    SunBase,
    SunGlareAndMoons,
    AdditiveSunBaseAndMoons,
    SunGlare
}
