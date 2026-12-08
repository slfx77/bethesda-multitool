using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>Vertex alpha written by the TES3 weather manager to sky_clouds_01.nif.</summary>
internal static class MorrowindCloudCap
{
    internal static Vector3 Tint(Vector3 fog)
    {
        // 0x43EDE0 colors both shapes before their packed vertex colors reach the DX8 device.
        return MorrowindSkyAtmosphere.VertexColor(Vector3.One - 0.9f * (Vector3.One - fog));
    }

    internal static uint WeightedColor(uint color, float weight)
    {
        var alpha = (uint)MathF.Round((color >> 24) * weight);
        return (color & 0x00FFFFFFu) | (alpha << 24);
    }

    internal static byte[]? Colors(int vertexCount, byte[]? stored)
    {
        // 0x43D59D writes the center, then four groups of sixteen vertices. Keep substitute meshes
        // with a different topology on their authored color stream.
        if (vertexCount != 65) return stored;

        var colors = new byte[65 * 4];
        Array.Fill(colors, byte.MaxValue);
        for (var vertex = 33; vertex < 65; vertex++)
        {
            // 0x43D496 packs 63.75 with FISTP, giving 64 at the normal round-to-nearest setting.
            colors[vertex * 4 + 3] = vertex < 49 ? (byte)64 : (byte)0;
        }

        return colors;
    }
}
