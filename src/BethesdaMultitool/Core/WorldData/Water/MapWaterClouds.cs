using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     The clouds Fallout 3's and New Vegas's water mirrors on the 2D map: the cloud sheets of the weather the map is lit
///     by, each with its own texture, tinted by its color at the map's hour and blended over the sky's zenith in source
///     order, as SkyGeometryRenderer12 and sky_geo.frag.hlsl draw them (mode 2, at the top of the cloud dome).
///     <para>
///         How large the sheets lie on the map is BMT's choice, not read from the game: the live view mirrors one dome
///         over the whole screen, and a map has no camera. The owner chose this look from a picture on December 22: a
///         sheet spans 14 cells, laid over a turned, smaller copy of itself so that it does not visibly repeat, and
///         fades to its average color as the map zooms out (<see cref="StrengthAt" />).
///     </para>
/// </summary>
internal sealed class MapWaterClouds
{
    /// <summary>World units one sheet spans: 14 cells of 4,096.</summary>
    internal const float SheetSpan = 57344f;

    // How far a ripple's slope moves the cloud mirrored in it, in world units.
    private const float RippleShift = 1100f;

    // The second copy: its share, size and turn.
    private const float CopyShare = 0.4f;
    private const float CopySpan = SheetSpan * 0.61f;
    private static readonly Vector2 CopyAxis = new(MathF.Cos(0.7f), MathF.Sin(0.7f));

    private readonly Sheet[] _sheets;

    private MapWaterClouds(Sheet[] sheets)
    {
        _sheets = sheets;
    }

    /// <summary>
    ///     The sheets of <paramref name="weather" /> at <paramref name="hour" />; null when it has none to draw. A layer
    ///     without a texture, on the transparent placeholder (sky\alpha.dds) or whose texture does not load draws
    ///     nothing, as in the 3D view.
    /// </summary>
    internal static MapWaterClouds? TryCreate(BethesdaGame game, WeatherRecord? weather, float hour,
        AtmosphereState.ClimateTiming timing, Func<string, DecodedTexture?>? loadTexture)
    {
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) || weather is null ||
            loadTexture is null)
        {
            return null;
        }

        // DNAM, CNAM, ANAM and BNAM: four layers, drawn in this order.
        var sheets = new List<Sheet>();
        for (var index = 0; index < 4; index++)
        {
            if (weather.FindCloudLayerBySourceIndex(index) is not { Texture: { Length: > 0 } path } layer ||
                Path.GetFileNameWithoutExtension(path).Equals("alpha", StringComparison.OrdinalIgnoreCase) ||
                loadTexture(path) is not { Width: > 0, Height: > 0 } texture)
            {
                continue;
            }

            var color = layer.Color ?? (index < weather.CloudColors.Count ? weather.CloudColors[index] : null);
            var tint = Vector3.One;
            if (color is not null)
            {
                var sampled = AtmosphereState.SampleCloudColor(color, hour, timing, game);
                tint = new Vector3(sampled.X, sampled.Y, sampled.Z);
            }

            sheets.Add(new Sheet(Levels(texture), tint, index * 0.37f));
        }

        return sheets.Count > 0 ? new MapWaterClouds([.. sheets]) : null;
    }

    /// <summary>
    ///     How much of the clouds' pattern shows at <paramref name="pixelsPerCell" />: none below 6 pixels a cell, where a
    ///     whole world is in view and the sheets would repeat across it, all of it from 16.
    /// </summary>
    internal static float StrengthAt(float pixelsPerCell)
    {
        return pixelsPerCell <= 0f ? 0f : Math.Clamp((MathF.Log2(pixelsPerCell) - 2.6f) / 1.4f, 0f, 1f);
    }

    /// <summary>
    ///     The sky mirrored at a world point: <paramref name="zenith" /> under the sheets, moved by the ripple's slope
    ///     (<paramref name="slope" />, zero for flat water), filtered to samples <paramref name="unitsPerSample" /> apart;
    ///     at <paramref name="strength" /> 0 every sheet is its average color.
    /// </summary>
    internal Vector3 Over(Vector3 zenith, float worldX, float worldY, Vector2 slope, float unitsPerSample,
        float strength)
    {
        var x = worldX + slope.X * RippleShift;
        var y = worldY + slope.Y * RippleShift;
        var turnedX = (x * CopyAxis.X - y * CopyAxis.Y) / CopySpan;
        var turnedY = (x * CopyAxis.Y + y * CopyAxis.X) / CopySpan;
        var sky = zenith;
        foreach (var sheet in _sheets)
        {
            var texel = sheet.Average;
            if (strength > 0f)
            {
                var pattern = Vector4.Lerp(
                    sheet.Sample(x / SheetSpan + sheet.Shift, y / SheetSpan, unitsPerSample / SheetSpan),
                    sheet.Sample(turnedX + 0.31f, turnedY + 0.17f + sheet.Shift, unitsPerSample / CopySpan), CopyShare);
                texel = Vector4.Lerp(texel, pattern, strength);
            }

            sky = Vector3.Lerp(sky, new Vector3(texel.X, texel.Y, texel.Z) * sheet.Tint, Math.Clamp(texel.W, 0f, 1f));
        }

        return sky;
    }

    // The texture and its 2 x 2 means down to one texel (a texture may ship without mips).
    private static List<Level> Levels(DecodedTexture texture)
    {
        var levels = new List<Level> { new(texture.Pixels, texture.Width, texture.Height) };
        while (levels[^1] is { } last && (last.Width > 1 || last.Height > 1))
        {
            int width = Math.Max(1, last.Width / 2), height = Math.Max(1, last.Height / 2);
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    int x0 = Math.Min(x * 2, last.Width - 1), x1 = Math.Min(x * 2 + 1, last.Width - 1);
                    int y0 = Math.Min(y * 2, last.Height - 1), y1 = Math.Min(y * 2 + 1, last.Height - 1);
                    for (var c = 0; c < 4; c++)
                    {
                        pixels[(y * width + x) * 4 + c] = (byte)((last.Pixels[(y0 * last.Width + x0) * 4 + c] +
                            last.Pixels[(y0 * last.Width + x1) * 4 + c] + last.Pixels[(y1 * last.Width + x0) * 4 + c] +
                            last.Pixels[(y1 * last.Width + x1) * 4 + c] + 2) / 4);
                    }
                }
            }

            levels.Add(new Level(pixels, width, height));
        }

        return levels;
    }

    private sealed record Level(byte[] Pixels, int Width, int Height)
    {
        // Wrapped, linear between texel centers at half.
        internal Vector4 Sample(float u, float v)
        {
            var x = (u - MathF.Floor(u)) * Width - 0.5f;
            var y = (v - MathF.Floor(v)) * Height - 0.5f;
            var x0 = (int)MathF.Floor(x);
            var y0 = (int)MathF.Floor(y);
            return Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x0 + 1, y0), x - x0),
                Vector4.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), x - x0), y - y0);
        }

        private Vector4 At(int x, int y)
        {
            var i = ((y + Height) % Height * Width + (x + Width) % Width) * 4;
            return new Vector4(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]) / 255f;
        }
    }

    // One cloud layer: its texture's levels, its tint and an offset that keeps two layers of one texture apart.
    private sealed record Sheet(List<Level> Levels, Vector3 Tint, float Shift)
    {
        internal Vector4 Average { get; } = Levels[^1].Sample(0.5f, 0.5f);

        internal Vector4 Sample(float u, float v, float repeatsPerSample)
        {
            var level = Math.Clamp(MathF.Log2(MathF.Max(repeatsPerSample * Levels[0].Width, 1f)), 0f, Levels.Count - 1);
            var fine = (int)level;
            return Vector4.Lerp(Levels[fine].Sample(u, v), Levels[Math.Min(fine + 1, Levels.Count - 1)].Sample(u, v),
                level - fine);
        }
    }
}
