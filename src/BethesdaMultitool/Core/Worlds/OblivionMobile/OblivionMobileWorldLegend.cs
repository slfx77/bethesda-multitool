using System.Numerics;
using BethesdaMultitool.Core.Formats;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>The marker categories of every Oblivion mobile level map, and the element identities its markers carry.</summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the tiles of the live object layer (the
///         last <c>.jtm</c> layer, which the scripts change at run time, so its tiles are the level's objects as the engine
///         treats them) and the half-cell blockers (cells of passability 2 to 5; which half each value blocks is not
///         established), the latter hidden by default. Swatches follow the World tab's category palette: OKLCH lightness
///         0.72 and chroma 0.22 on spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />) name the source cell, not the category: the top byte is the
///         family (1 a live object tile, 2 a half-cell blocker), the low 56 bits the cell's index in the <c>.jtm</c>'s
///         j-major layout, <c>j * W + i</c>. Identities are unique within a document and stable across loads of the same
///         file.
///     </para>
/// </remarks>
internal static class OblivionMobileWorldLegend
{
    /// <summary>The live object layer's tiles.</summary>
    public const int LiveTile = 0;

    /// <summary>The half-cell blockers.</summary>
    public const int HalfBlocker = 1;

    /// <summary>The family of a live object tile.</summary>
    public const int LiveTileFamily = 1;

    /// <summary>The family of a half-cell blocker.</summary>
    public const int HalfBlockerFamily = 2;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("oblivion-mobile.live-tile", "Live object layer tiles (the last .jtm layer)", Swatch(60)),
        new MapCategory("oblivion-mobile.half-blocker", "Half-cell blockers (passability 2 to 5)", Swatch(300),
            visibleByDefault: false)
    ]);

    /// <summary>The element identity of a cell's marker.</summary>
    /// <param name="family">The family (<see cref="LiveTileFamily" /> or <see cref="HalfBlockerFamily" />).</param>
    /// <param name="cellIndex">The cell's index, <c>j * W + i</c>.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int family, int cellIndex)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(family, LiveTileFamily);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(family, HalfBlockerFamily);
        ArgumentOutOfRangeException.ThrowIfNegative(cellIndex);
        return ((ulong)(uint)family << 56) | (uint)cellIndex;
    }

    /// <summary>The family and cell index an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="family">The family on success.</param>
    /// <param name="cellIndex">The cell index on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int family, out int cellIndex)
    {
        family = (int)(elementId >> 56);
        var ordinal = elementId & OrdinalMask;
        cellIndex = ordinal <= int.MaxValue ? (int)ordinal : -1;
        return family is >= LiveTileFamily and <= HalfBlockerFamily && cellIndex >= 0;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
