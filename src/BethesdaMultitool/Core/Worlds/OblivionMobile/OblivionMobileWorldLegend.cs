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
///     <para>
///         <b>Script placements.</b> Five more categories, all shown by default, mark what the scripts that load a level
///         place when it starts (<see cref="OblivionMobileWorldScriptLayers" />): actors, trigger regions, exits (trigger
///         regions whose labels load another script), pickups and the respawn point. Their identities are family 3
///         (<see cref="Placement" />): the family in the top byte, then the script's ordinal in the level's
///         <c>LoadedBy</c>, the category, the occurrence (pickups only, else 0) and the source instruction's byte offset
///         in the low 32 bits. <see cref="TryDecode" /> returns false for them, so they are never read as a cell.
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

    /// <summary>The actors a script places at start (<see cref="OblivionMobileWorldScriptLayers" />).</summary>
    public const int ScriptActor = 2;

    /// <summary>The trigger regions a script sets at start whose labels load no other script.</summary>
    public const int ScriptRegion = 3;

    /// <summary>The exits: trigger regions a script sets at start whose labels load another script.</summary>
    public const int ScriptExit = 4;

    /// <summary>The pickups a script places at start.</summary>
    public const int ScriptPickup = 5;

    /// <summary>The respawn point a script sets at start.</summary>
    public const int ScriptRespawn = 6;

    /// <summary>The family of a script placement (<see cref="Placement" />).</summary>
    public const int PlacementFamily = 3;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("oblivion-mobile.live-tile", "Live object layer tiles (the last .jtm layer)", Swatch(60)),
        new MapCategory("oblivion-mobile.half-blocker", "Half-cell blockers (passability 2 to 5)", Swatch(300),
            visibleByDefault: false),
        new MapCategory("oblivion-mobile.script-actor", "Actors the script places at start", Swatch(200)),
        new MapCategory("oblivion-mobile.script-region", "Trigger regions the script sets at start", Swatch(150)),
        new MapCategory("oblivion-mobile.script-exit", "Exits: trigger regions whose labels load another script",
            Swatch(20)),
        new MapCategory("oblivion-mobile.script-pickup", "Pickups the script places at start", Swatch(100)),
        new MapCategory("oblivion-mobile.script-respawn", "Respawn point the script sets at start", Swatch(250))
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

    /// <summary>
    ///     The element identity of a script placement: family 3 in the top byte, then the script's ordinal in the level's
    ///     <c>LoadedBy</c>, the legend category, the occurrence (pickups only, else 0) and the source instruction's byte
    ///     offset in the low 32 bits. One script layer per ordinal and one marker per (category, occurrence, offset) in it
    ///     keep the identities unique within a document.
    /// </summary>
    /// <param name="script">The script's ordinal in the level's <c>LoadedBy</c>, 0 to 255.</param>
    /// <param name="category">The category, <see cref="ScriptActor" /> to <see cref="ScriptRespawn" />.</param>
    /// <param name="occurrence">The occurrence, 0 to 255.</param>
    /// <param name="offset">The source instruction's byte offset.</param>
    /// <returns>The identity.</returns>
    public static ulong Placement(int script, int category, int occurrence, int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(script);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(script, 255);
        ArgumentOutOfRangeException.ThrowIfLessThan(category, ScriptActor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(category, ScriptRespawn);
        ArgumentOutOfRangeException.ThrowIfNegative(occurrence);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(occurrence, 255);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        return ((ulong)PlacementFamily << 56) | ((ulong)(uint)script << 48) | ((ulong)(uint)category << 40) |
               ((ulong)(uint)occurrence << 32) | (uint)offset;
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
