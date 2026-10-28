namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     Which texels of a Shadowkey mesh skin <c>6r51.app</c>'s mesh rasterizers can fetch
///     (docs/formats/shadowkey-6r51-entity-composite-20261027.md, the texel fetch).
/// </summary>
/// <remarks>
///     <para>
///         Read (2026-10-27, investigator and binding verifier): the mesh drawer maps the skin width to a shift (2..256 to
///         1..8, any other width 7; 0x10056F9C..0x10057034) and every rasterizer masks BOTH texture coordinates with
///         (1 &lt;&lt; shift) - 1 and reads one u16 at index u + (v &lt;&lt; shift), no blend (0x1005116C..0x1005118C; 12 of
///         12 index computations share the one mask). So a skin is point sampled, u wraps at the width and v wraps at the
///         width too: a skin taller than wide shows its first <c>width</c> rows only (retail: startooth and urn, 32 x 64,
///         51 placements), and a skin wider than tall shows its <c>height</c> rows, the game reading the words after the
///         skin for a v past the height (no retail face does). The 2026-10-12 texture-sampling document's
///         <c>v = (V &gt;&gt; 8) &amp; (h - 1)</c> is corrected by this rule. That the v mask is the width's is Read only:
///         the earlier emulation used square skins.
///     </para>
/// </remarks>
internal static class ShadowkeyMeshTexelFetch
{
    /// <summary>The evidence the mesh header row states for the fetch (<c>texelFetch</c>).</summary>
    public const string Evidence =
        "point sampled (no blend): the rasterizers mask u and v with the WIDTH's mask and read the u16 at u + (v << " +
        "shift) (0x1005116C..0x1005118C; the shift from the width 0x10056F9C..0x10057034), so a skin shows min(w, h) " +
        "rows; a skin taller than wide never shows rows w..h-1";

    /// <summary>The rows of a <paramref name="width" /> x <paramref name="height" /> skin the game can show: min(w, h).</summary>
    /// <param name="width">The skin width.</param>
    /// <param name="height">The skin height.</param>
    /// <returns>The shown rows.</returns>
    public static int ShownRows(int width, int height)
    {
        return Math.Min(width, height);
    }

    /// <summary>
    ///     True when the drawer's mask matches the width: a power of two from 2 to 256. Any other width is drawn through a
    ///     128-texel mask (shift 7), which no document models (no retail record).
    /// </summary>
    /// <param name="width">The skin width.</param>
    /// <returns>Whether the width is one the drawer masks exactly.</returns>
    public static bool IsMaskedWidth(int width)
    {
        return width is >= 2 and <= 256 && (width & (width - 1)) == 0;
    }

    /// <summary>The first <c>width x ShownRows</c> texels of a skin's displayed texels, top row first.</summary>
    /// <param name="texels">The skin's displayed texels, <c>width x height</c> of them.</param>
    /// <param name="width">The skin width.</param>
    /// <param name="height">The skin height.</param>
    /// <returns>The shown texels (a copy).</returns>
    /// <exception cref="ArgumentException">The texel count is not <c>width x height</c>.</exception>
    public static ushort[] ShownTexels(IReadOnlyList<ushort> texels, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(texels);
        if (texels.Count != width * height)
        {
            throw new ArgumentException("A skin's texels must cover width x height texels.", nameof(texels));
        }

        var shown = new ushort[width * ShownRows(width, height)];
        for (var i = 0; i < shown.Length; i++)
        {
            shown[i] = texels[i];
        }

        return shown;
    }
}
