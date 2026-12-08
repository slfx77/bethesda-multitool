using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>Ordinary TerrainDraw's XY projection for one near material. Scale is repeats per metre.</summary>
internal readonly record struct StarfieldTerrainUv(float Scale, float Sin, float Cos)
{
    internal static StarfieldTerrainUv FromSettings(float tilingDistance, float rotationDegrees)
    {
        var (sin, cos) = MathF.SinCos(rotationDegrees * (MathF.PI / 180f));
        return new StarfieldTerrainUv(tilingDistance == 0f ? 0.2f : 1f / tilingDistance, sin, cos);
    }

    internal Vector2? Map(float worldX, float worldY)
    {
        var x = worldX * Scale;
        var y = -worldY * Scale;
        var u = Cos * x - Sin * y;
        var v = Sin * x + Cos * y;
        return float.IsFinite(u) && float.IsFinite(v)
            ? new Vector2(u - MathF.Floor(u), v - MathF.Floor(v)) : null;
    }
}
