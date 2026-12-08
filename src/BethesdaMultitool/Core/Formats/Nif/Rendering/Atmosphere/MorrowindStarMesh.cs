namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>Vertex alpha written by the TES3 night-sky visitor at 0x43D5F0.</summary>
internal static class MorrowindStarMesh
{
    internal static byte[]? AlphaMask(byte[]? stored)
    {
        if (stored is null) return null;
        var colors = (byte[])stored.Clone();
        for (var i = 0; i + 3 < colors.Length; i += 4)
        {
            // Each component is compared with floor(245 / 255 * 10000). On packed bytes,
            // only 245 can match. The visitor keeps RGB and overrides the original alpha.
            var hidden = colors[i] == 245 && colors[i + 1] == 245 && colors[i + 2] == 245;
            colors[i + 3] = hidden ? (byte)0 : byte.MaxValue;
        }

        return colors;
    }

    // 0x6ECFA0 packs the ordinary vertices' fade with FISTP before drawing.
    internal static float PackedFade(float fade) => MathF.Round(Math.Clamp(fade, 0f, 1f) * 255f) / 255f;
}
