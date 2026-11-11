using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     The colors a top view's height paint shows its 8-bit ramp code in (owner note of 2026-10-28 on the Brotherhood of
///     Steel 2D layers: the presets of the later 3D games' heightmaps, Gray the default, chosen from a dropdown). Each look
///     is a World tab preset (<see cref="HeightmapColorScheme" />) applied to the code exactly as the World tab tints its
///     8-bit gray (<see cref="HeightmapColorScheme.Shade" />), before any 2 x 2 reduction, so a reduced pixel is the mean of
///     the look's colors and never the look's color of a reduced gray.
/// </summary>
/// <remarks>
///     <see cref="Gray" /> is the World tab's White, whose multiplier 255 / 255f is exactly 1, so it draws the code itself
///     and no separate White look is offered (owner call O-1). The order of <see cref="All" /> is the dropdown's and the
///     CLI's: gray, amber, green, blue, red, colorful.
/// </remarks>
internal sealed class TopDownHeightLook
{
    /// <summary>The 256 colors, three bytes each (<see cref="HeightmapColorScheme.ShadeTable" />).</summary>
    private readonly byte[] _palette;

    private TopDownHeightLook(string id, string resourceKey, HeightmapColorScheme scheme)
    {
        Id = id;
        ResourceKey = resourceKey;
        Scheme = scheme;
        _palette = scheme.ShadeTable();
    }

    /// <summary>The gray ramp itself (the World tab's White), the default.</summary>
    public static TopDownHeightLook Gray { get; } =
        new("gray", "ClassicMapHeightColors_Gray", HeightmapColorScheme.White);

    /// <summary>The World tab's Amber (the New Vegas Pip-Boy color).</summary>
    public static TopDownHeightLook Amber { get; } =
        new("amber", "ClassicMapHeightColors_Amber", HeightmapColorScheme.Amber);

    /// <summary>The World tab's Green (the Fallout 3 Pip-Boy color).</summary>
    public static TopDownHeightLook Green { get; } =
        new("green", "ClassicMapHeightColors_Green", HeightmapColorScheme.Green);

    /// <summary>The World tab's Blue.</summary>
    public static TopDownHeightLook Blue { get; } =
        new("blue", "ClassicMapHeightColors_Blue", HeightmapColorScheme.Blue);

    /// <summary>The World tab's Red (<see cref="HeightmapColorScheme.HudAlt" />).</summary>
    public static TopDownHeightLook Red { get; } =
        new("red", "ClassicMapHeightColors_Red", HeightmapColorScheme.HudAlt);

    /// <summary>The World tab's Colorful elevation gradient.</summary>
    public static TopDownHeightLook Colorful { get; } =
        new("colorful", "ClassicMapHeightColors_Colorful", HeightmapColorScheme.Colorful);

    /// <summary>Every look, in the dropdown's order, Gray first.</summary>
    public static IReadOnlyList<TopDownHeightLook> All { get; } = [Gray, Amber, Green, Blue, Red, Colorful];

    /// <summary>The <c>--height-colors</c> value and the file name suffix: gray, amber, green, blue, red or colorful.</summary>
    public string Id { get; }

    /// <summary>The display name's resource key.</summary>
    public string ResourceKey { get; }

    /// <summary>The World tab preset the look applies.</summary>
    public HeightmapColorScheme Scheme { get; }

    /// <summary>The look's color of a ramp code.</summary>
    /// <param name="code">The code, 0 low to 255 high.</param>
    /// <returns>The color.</returns>
    public (byte R, byte G, byte B) Color(byte code)
    {
        var at = 3 * code;
        return (_palette[at], _palette[at + 1], _palette[at + 2]);
    }

    /// <summary>The look a <c>--height-colors</c> value names: ordinal and exact.</summary>
    /// <param name="id">The value.</param>
    /// <returns>The look, or null for any other value.</returns>
    public static TopDownHeightLook? FromId(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        foreach (var look in All)
        {
            if (string.Equals(look.Id, id, StringComparison.Ordinal))
            {
                return look;
            }
        }

        return null;
    }

    /// <summary>Whether Explore &gt; Maps offers the look choice for a game: Brotherhood of Steel, whose height layer streams.</summary>
    /// <param name="game">The source's game.</param>
    /// <returns>True for Fallout: Brotherhood of Steel.</returns>
    public static bool IsOfferedFor(BethesdaGame game)
    {
        return game == BethesdaGame.FalloutBrotherhoodOfSteel;
    }

    /// <summary>
    ///     Sets a look on every height-painting <see cref="TopDownTileSource" /> of a map document (each one's generation
    ///     moves, so the views discard its old tiles); surface sources are left alone.
    /// </summary>
    /// <param name="document">The map document, or null.</param>
    /// <param name="look">The look.</param>
    /// <returns>How many sources changed: 0 for a null document, a document without a height source or the same look.</returns>
    public static int ApplyTo(MapDocument? document, TopDownHeightLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (document is null)
        {
            return 0;
        }

        var changed = 0;
        foreach (var layer in document.Layers)
        {
            if (layer.TileSource is TopDownTileSource { Paint: TopDownPaint.Height } tiles && tiles.SetHeightLook(look))
            {
                changed++;
            }
        }

        return changed;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Id;
    }
}
