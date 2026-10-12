using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The square the engine draws a water element over (docs/formats/bos-level-worlds.md section 10 [C 0x001AC6B8]):
///     corner (round(minX), round(minY)), side round(maxX - minX) for both axes (the X extent), at height pz / 4.
/// </summary>
/// <param name="CornerX">round(minX), world units.</param>
/// <param name="CornerY">round(minY), world units.</param>
/// <param name="Side">round(maxX - minX), world units.</param>
/// <param name="Height">pz / 4, world units.</param>
internal readonly record struct BosLevelSceneWaterSquare(double CornerX, double CornerY, double Side, double Height)
{
    /// <summary>
    ///     The square of a water element: rounding to nearest with ties to even (Assumed: no retail bound lies at a half,
    ///     so the tie rule is not exercised; the bounds are integers stored with float noise, such as -959.99988).
    /// </summary>
    /// <param name="element">The water element.</param>
    /// <returns>The square.</returns>
    public static BosLevelSceneWaterSquare Of(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var minX = (double)element.BoundsMin.X;
        var minY = (double)element.BoundsMin.Y;
        var maxX = (double)element.BoundsMax.X;
        return new BosLevelSceneWaterSquare(Math.Round(minX, MidpointRounding.ToEven),
            Math.Round(minY, MidpointRounding.ToEven), Math.Round(maxX - minX, MidpointRounding.ToEven),
            element.PositionZ * (double)BosLevelSceneUnits.QuarterUnit);
    }
}
