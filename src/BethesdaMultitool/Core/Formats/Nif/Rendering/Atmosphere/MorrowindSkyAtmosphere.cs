using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>The two opaque vertex colors and the background of TES3's sky_atmosphere.nif.</summary>
internal static class MorrowindSkyAtmosphere
{
    internal const int VertexCount = 32;

    internal static byte[] BlendWeights()
    {
        var weights = new byte[VertexCount * 4];
        for (var i = 0; i < VertexCount; i += 2)
        {
            // The shader selects Sky with B and Fog with R. 0x43BB17 writes Sky to even vertices.
            weights[i * 4 + 2] = 255;
            weights[i * 4 + 3] = 255;
            weights[(i + 1) * 4] = 255;
            weights[(i + 1) * 4 + 3] = 255;
        }

        return weights;
    }

    // 0x43BA63 packs the two vertex colors with FISTP. 0x6A9C89 packs the clear using _ftol.
    internal static Vector3 VertexColor(Vector3 rgb) => new(
        MathF.Round(rgb.X * 255f) / 255f, MathF.Round(rgb.Y * 255f) / 255f, MathF.Round(rgb.Z * 255f) / 255f);

    internal static Vector3 ClearColor(Vector3 rgb) => new(
        (int)(rgb.X * 255d) / 255f, (int)(rgb.Y * 255d) / 255f, (int)(rgb.Z * 255d) / 255f);
}
