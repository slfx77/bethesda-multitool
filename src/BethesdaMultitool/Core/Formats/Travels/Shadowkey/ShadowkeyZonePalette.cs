using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     A Shadowkey zone's <c>.pal</c> file: 768 raw bytes, 256 RGB triplets, uncompressed (this is
///     the one per-zone file that is NOT wrapped in the <see cref="ShadowkeyCompressedFile" />
///     envelope). It is what the zone's <c>.ztx</c> textures and <c>.zsk</c> sky index.
///     <para>
///         The components are FULL-RANGE 8-bit, not 6-bit VGA: the maximum component is 255 in all
///         21 retail palettes, so they go through <see cref="Palette.FromRgb8" /> and must never be
///         promoted — the same trap the Arena COL palettes carry, where promoting turns grey into
///         cyan.
///     </para>
///     <para>
///         Seven distinct palettes serve the 21 zones (12 share one, 4 share another, 5 zones have
///         their own). In 13 zones entry 6 is 0xFF00FF and no other entry is magenta; the other
///         zones' palettes carry no magenta at all. Index 255 is black in all 21.
///     </para>
///     <para>
///         ⚑ Entry 6 is NOT transparent in a zone texture (reverse-engineered from <c>6R51.APP</c> 2026-10-12, verified
///         independently): the zone's <c>.zlu</c> maps it to 0x0F0F at every bank and level, but the four <c>.ztx</c>
///         rasterizers (0x10059970, 0x1005A9E0, 0x1005BBC8, 0x1005C1A4, reached through 0x1005D784 and 0x1005D074)
///         index the light-table row with the texel and store the value with no compare (emulated: a light-table value
///         of 0x0F0F was written on every pixel), and the final resolve 0x1005DFE0 has no key either. The game draws
///         those texels magenta; the readers draw entry 6 as an opaque color. Retail: 85 texels use it, all in
///         <c>erthcave</c> texture 4. The 0x0F0F key is a mesh-skin and sprite rule
///         (<see cref="ShadowkeyMesh.MagentaColourKey" />).
///     </para>
///     <para>
///         ⚑ The game never opens a <c>.pal</c> (<c>6R51.APP</c>, verified 2026-10-26: its 12 per-zone format strings name
///         .ent .pth .s .stn .sur .zcp .zfg .zlu .zmp .zon .zsk .ztx, and ".pal" occurs nowhere in ASCII or UTF-16): a zone's
///         colors exist only as <c>.zlu</c> rows (<see cref="ShadowkeyLightTable" />), which
///         <see cref="ShadowkeyLightTable.Synthesize" /> reproduces from this palette. BMT keeps the palette as the PLTE of
///         each <c>.ztx</c> base image (the stored indices travel unchanged) and draws every zone face through a <c>.zlu</c>
///         row (<c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>).
///     </para>
/// </summary>
internal static class ShadowkeyZonePalette
{
    /// <summary>Bytes in a <c>.pal</c> file: 256 RGB triplets.</summary>
    public const int FileLength = Palette.RgbByteCount;

    /// <summary>
    ///     Magenta, entry 6 in 13 of the 21 retail zones: the entry the <c>.zlu</c> maps to 0x0F0F
    ///     (<see cref="ShadowkeyLightTable.MagentaEntry" />), the value the engine keys out of mesh skins and sprites. A zone
    ///     texture draws it as an opaque color (see the type remarks), so it is named for its color, not as a key (owner
    ///     ruling 2026-10-14).
    /// </summary>
    public const uint MagentaRgb = 0xFF00FFu;

    /// <summary>
    ///     Parses a <c>.pal</c> file. Throws <see cref="InvalidDataException" /> naming
    ///     <paramref name="name" /> when it is not exactly <see cref="FileLength" /> bytes.
    /// </summary>
    public static Palette Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (bytes.Length != FileLength)
        {
            throw new InvalidDataException(
                $"'{name}': a Shadowkey palette is {FileLength} bytes (256 x RGB8), got {bytes.Length}.");
        }

        return Palette.FromRgb8(bytes);
    }

    /// <summary>
    ///     Returns the index of the single <see cref="MagentaRgb" /> entry, or null when the palette has none.
    ///     Retail: 6 in 13 zones, absent in the other 8. The entry is drawn opaque in a zone texture
    ///     (see the type remarks); the index is a palette fact, not a transparency.
    /// </summary>
    public static int? FindMagentaIndex(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != FileLength)
        {
            return null;
        }

        for (var i = 0; i < Palette.EntryCount; i++)
        {
            var offset = i * 3;
            if (bytes[offset] == 0xFF && bytes[offset + 1] == 0x00 && bytes[offset + 2] == 0xFF)
            {
                return i;
            }
        }

        return null;
    }
}
