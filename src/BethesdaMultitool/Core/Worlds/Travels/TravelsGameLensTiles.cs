using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The floor and ceiling tiles of a Stormhold or Dawnstar map under the game's depth scale
///     (<see cref="TravelsGameLens" />): each tile row is the background picture's row the game draws at that row's
///     depth, and the picture's own darkening with depth is evened out, so that only the fog darkens with distance.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rows.</b> The games draw no floor: one background picture stands behind the walls, the same every frame
///         (TravelsSceneLook). Under the depth scale a floor point y units below the eye at depth D (from the eye's
///         cell's back edge) is drawn at row cy + y s_v(D), a ceiling point at cy - y s_v(D) (the measured side-wall
///         line and eye row). Tile row j (row 0 the far edge) stands at D = 432 - 144 (j + 0.5) / 108, two to three
///         cells ahead, the nearest whole cell the view shows floor for; it takes the picture row at its depth. In that
///         band the floor drawn under the scale shows the game's own rows; the cells nearer and farther repeat them.
///     </para>
///     <para>
///         <b>Across.</b> Unchanged: a row's columns are the picture's columns 0 to 35, three copies a cell
///         (TravelsSceneLook.TileCopies). The game repeats them every 36 screen pixels at every depth, which no floor
///         in space does; three copies a cell match it at the far edge of the band (D = 432), and are 33 percent wider
///         at its near edge.
///     </para>
///     <para>
///         <b>Evening.</b> Each row's mean brightness (the mean of its red, green and blue over its opaque pixels) is
///         brought to the band's nearest row's by one gain a row, the gains quantized to steps of
///         <see cref="GainStep" /> so the tile keeps at most 256 colors (the fog palettizes it); a coarser step is
///         taken, doubling, until it does. DERIVED: every texel is a picture pixel scaled in brightness.
///     </para>
/// </remarks>
internal static class TravelsGameLensTiles
{
    /// <summary>The rule of the tiles.</summary>
    public const string Rule = "bmt.travels.game-lens-tiles/1";

    /// <summary>The finest gain step of the evening, as a ratio.</summary>
    public const double GainStep = 1.02;

    /// <summary>The most colors a tile may hold.</summary>
    public const int MaximumColors = 256;

    private const int Rows = TravelsSceneLook.TileRows;
    private const int Columns = TravelsSceneLook.TileWidth;

    /// <summary>The floor and ceiling tiles of an art's background under a depth scale.</summary>
    /// <param name="background">The art's background picture (its <see cref="TravelsSceneArt.FloorPicture" />).</param>
    /// <param name="art">The art: its eye and wall heights.</param>
    /// <param name="lens">The depth scale; its full-strength rule is read.</param>
    /// <returns>The two tiles.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The picture is narrower than 36 pixels.</exception>
    public static (TravelsSceneTile Floor, TravelsSceneTile Ceiling) For(TravelsPicture background,
        TravelsSceneArt art, ScenePaletteLightDepthScale lens)
    {
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(lens);
        if (background.Width < Columns)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"{background.Name} is {background.Width} pixels wide; a tile reads its columns 0 to {Columns - 1}."),
                nameof(background));
        }

        var eyeRow = 78.0 + lens.ShiftY;
        var floor = Tile(background, art, lens, eyeRow, art.EyeHeight);
        var ceiling = Tile(background, art, lens, eyeRow, -(art.WallHeight - art.EyeHeight));
        return (floor, ceiling);
    }

    /// <summary>The picture row a tile row takes: the row the game draws a point <paramref name="below" /> units under the eye.</summary>
    /// <param name="lens">The depth scale.</param>
    /// <param name="eyeRow">The eye row.</param>
    /// <param name="below">Units below the eye (negative above).</param>
    /// <param name="row">The tile row, 0 the far edge.</param>
    /// <param name="height">The picture's height, for the clamp.</param>
    /// <returns>The row, clamped to the picture.</returns>
    internal static int PictureRow(ScenePaletteLightDepthScale lens, double eyeRow, double below, int row, int height)
    {
        var depth = 3 * TravelsSceneUnits.CellUnits - TravelsSceneUnits.CellUnits * (row + 0.5) / Rows;
        var scale = lens.VerticalAlpha - (double)lens.VerticalBeta * depth;
        return Math.Clamp((int)Math.Floor(eyeRow + below * scale), 0, height - 1);
    }

    private static TravelsSceneTile Tile(TravelsPicture background, TravelsSceneArt art,
        ScenePaletteLightDepthScale lens, double eyeRow, double below)
    {
        var source = background.Rgba;
        var raw = new byte[4 * Columns * Rows];
        var rows = new int[Rows];
        for (var row = 0; row < Rows; row++)
        {
            rows[row] = PictureRow(lens, eyeRow, below, row, background.Height);
            source.Slice(4 * rows[row] * background.Width, 4 * Columns).CopyTo(raw.AsSpan(4 * Columns * row));
        }

        // The rows' mean brightness; the nearest row (the last) is the target.
        var means = new double[Rows];
        for (var row = 0; row < Rows; row++)
        {
            double sum = 0;
            var count = 0;
            for (var column = 0; column < Columns; column++)
            {
                var at = 4 * (Columns * row + column);
                if (raw[at + 3] == 0)
                {
                    continue;
                }

                sum += raw[at] + raw[at + 1] + raw[at + 2];
                count++;
            }

            means[row] = count == 0 ? 0 : sum / (3.0 * count);
        }

        var target = means[Rows - 1];
        var step = GainStep;
        byte[] evened = raw;
        for (var attempt = 0; attempt < 8; attempt++, step = 1 + (step - 1) * 2)
        {
            evened = Even(raw, means, target, step);
            if (CountColors(evened) <= MaximumColors)
            {
                break;
            }
        }

        if (CountColors(evened) > MaximumColors)
        {
            evened = raw;
        }

        var transparent = false;
        for (var alpha = 3; alpha < evened.Length; alpha += 4)
        {
            if (evened[alpha] == 0)
            {
                transparent = true;
                break;
            }
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(source));
        return new TravelsSceneTile(background.Name, Columns, Rows, evened, rows[0], rows[Rows - 1], art.Horizon,
            transparent, digest);
    }

    /// <summary>Each row scaled by its quantized gain toward the target brightness.</summary>
    private static byte[] Even(byte[] raw, double[] means, double target, double step)
    {
        var result = (byte[])raw.Clone();
        var logStep = Math.Log(step);
        for (var row = 0; row < Rows; row++)
        {
            if (means[row] <= 0 || target <= 0)
            {
                continue;
            }

            var gain = Math.Exp(Math.Round(Math.Log(target / means[row]) / logStep) * logStep);
            for (var column = 0; column < Columns; column++)
            {
                var at = 4 * (Columns * row + column);
                for (var channel = 0; channel < 3; channel++)
                {
                    result[at + channel] = (byte)Math.Clamp((int)Math.Floor(raw[at + channel] * gain + 0.5), 0, 255);
                }
            }
        }

        return result;
    }

    private static int CountColors(byte[] rgba)
    {
        var colors = new HashSet<int>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            colors.Add(rgba[at] << 24 | rgba[at + 1] << 16 | rgba[at + 2] << 8 | rgba[at + 3]);
        }

        return colors.Count;
    }
}
