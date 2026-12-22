using System.Buffers;
using System.Collections.Concurrent;
using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     The 2D map's water, seen straight down as each game draws it, for one world at the map's chosen hour: the
///     per-pixel field of <see cref="TopDownWaterField" /> over the drawn ground (<see cref="DrawnTerrainSurface" />),
///     each sample shaded by the game's own <see cref="ZenithWater" /> formula at its real depth, written as
///     premultiplied RGBA tiles the map draws over its ground. No shoreline band, no fixed coverage, no blur and no
///     stand-in colour (invented-sweep W1 to W5): a cell whose water this cannot draw gets no tile, and the reason is
///     stated (<see cref="NotDrawnReason" />, or logged once per cell kind).
///     <para>
///         Light (owner decisions of December 2): the map's game light at its hour lights the water as it lights the
///         ground, reflections on, so the sky term is the hour's zenith sky and the sun's specular is drawn
///         (<see cref="ZenithSky.FromAtmosphere" />, sunlight scale 1 as <see cref="MapGroundLight" /> takes it: the
///         image-space dimmer belongs to the HDR stage the map does not run). With the map's Lighting off (the labelled
///         diagnostic), or no weather resolving, the water is drawn unlit: no sky, so the reflection is the WATR's own
///         colour (the shaders' no-sky arm), no specular, the body under a light straight overhead.
///     </para>
///     <para>
///         Fallout 4, Fallout 76 and Starfield draw no water until it is read from their executables (owner decision
///         3); Morrowind draws its sea (<see cref="MorrowindSeaSurface" />). A lava WATR is not drawn: its look (the 3D
///         view's lava branch, OBLIV-2) is BMT's, not read.
///     </para>
///     <para>
///         The Heightmap layer draws an opaque form of it (<see cref="Opaque" />, owner decision of December 21): each
///         water's own colour where it is deep, at full opacity, so no height shows through or shades it.
///     </para>
/// </summary>
internal sealed class MapWaterLook
{
    // A tile is shaded this many pixel rows at a time, so a 1056 px tile never holds a million-pixel field.
    private const int RowsPerBand = 32;

    private static readonly ZenithWaterPixel DryPixel = new(Vector3.Zero, Vector3.One);

    private readonly ConcurrentDictionary<string, byte> _noted = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<(string Noise, WaterSurfaceParams Surface), FalloutRippleMap?> _ripples = new();

    private readonly Func<string, DecodedTexture?>? _loadTexture;

    private MapWaterLook(BethesdaGame game, ZenithSky sky, MorrowindSeaSurface? sea, string? notDrawnReason,
        bool opaque, Func<string, DecodedTexture?>? loadTexture, MapWaterClouds? clouds)
    {
        _loadTexture = loadTexture;
        Clouds = clouds;
        Game = game;
        Sky = sky;
        MorrowindSea = sea;
        NotDrawnReason = notDrawnReason;
        Opaque = opaque;
    }

    /// <summary>
    ///     The unlit sky: no sky drawn, no sun colour, the key light straight overhead (never a zero direction, which
    ///     would black out the Fallout body, ZenithWater's own warning).
    /// </summary>
    internal static ZenithSky UnlitSky { get; } =
        new(Vector3.UnitZ, Vector3.Zero, 0f, Vector3.Zero, Vector3.Zero, false, false);

    /// <summary>The game whose water this draws.</summary>
    internal BethesdaGame Game { get; }

    /// <summary>The light and sky every water sample sees.</summary>
    internal ZenithSky Sky { get; }

    /// <summary>Morrowind's sea; null for every other game, or when it cannot be drawn (<see cref="NotDrawnReason" />).</summary>
    internal MorrowindSeaSurface? MorrowindSea { get; }

    /// <summary>Null when the map draws this world's water; otherwise the reason the map shows where it would be.</summary>
    internal string? NotDrawnReason { get; }

    /// <summary>
    ///     Whether the water hides the ground under it (the Heightmap layer; <see cref="AsOpaque" />). It is then one flat
    ///     color a water, the clouds at their average and no ripples: any pattern there reads as height.
    /// </summary>
    internal bool Opaque { get; }

    /// <summary>The weather's clouds Fallout 3's and New Vegas's water mirrors; null when it mirrors a bare sky.</summary>
    internal MapWaterClouds? Clouds { get; }

    /// <summary>
    ///     The look for <paramref name="game" />. Morrowind needs <paramref name="sea" />; without it the sea is not
    ///     drawn and <paramref name="seaReason" /> says why. <paramref name="loadTexture" /> reads the noise texture behind
    ///     Fallout 3's and New Vegas's ripples (without it their water is flat) and <paramref name="clouds" /> are what
    ///     it mirrors.
    /// </summary>
    internal static MapWaterLook Create(BethesdaGame game, ZenithSky sky, MorrowindSeaSurface? sea = null,
        string? seaReason = null, bool opaque = false, Func<string, DecodedTexture?>? loadTexture = null,
        MapWaterClouds? clouds = null)
    {
        string? reason = null;
        if (!ZenithWater.IsRead(game))
        {
            reason = ZenithWater.NotReadReason(game);
        }
        else if (game == BethesdaGame.Morrowind && sea is null)
        {
            reason = seaReason ?? "Morrowind sea not drawn: its settings or frame did not load.";
        }

        return new MapWaterLook(game, sky, game == BethesdaGame.Morrowind ? sea : null, reason, opaque,
            opaque ? null : loadTexture, clouds);
    }

    /// <summary>
    ///     A water pixel at full opacity in its own colour (the shaders' <c>P / alpha</c>), so nothing under it shows.
    ///     A pixel the game draws fully transparent has no colour of its own and stays as it is.
    /// </summary>
    internal static ZenithWaterPixel AsOpaque(ZenithWaterPixel pixel)
    {
        var transmission = pixel.GroundTransmission;
        var alpha = 1f - (transmission.X + transmission.Y + transmission.Z) / 3f;
        return alpha > 1e-4f ? new ZenithWaterPixel(pixel.Premultiplied / alpha, Vector3.Zero) : pixel;
    }

    /// <summary>
    ///     The look of <paramref name="worldspace" /> at <paramref name="hour" />: lit by the hour's weather
    ///     (<paramref name="chosenWeather" />, null the climate's default; <see cref="MapDaylightResolver.TryResolveAtmosphere" />)
    ///     when <paramref name="gameLighting" /> is on and a weather resolves, unlit otherwise; Morrowind's sea from the install's [Water] settings, frame 00 through
    ///     <paramref name="loadTexture" /> and the world's sea height. <paramref name="opaque" /> is the Heightmap
    ///     layer's (<see cref="Opaque" />).
    /// </summary>
    internal static MapWaterLook ForWorld(WorldViewData data, WorldspaceRecord? worldspace, float hour,
        WeatherRecord? chosenWeather, bool gameLighting, Func<string, DecodedTexture?>? loadTexture,
        bool opaque = false)
    {
        ArgumentNullException.ThrowIfNull(data);
        var game = data.Game;
        if (!ZenithWater.IsRead(game))
        {
            return Create(game, UnlitSky, opaque: opaque);
        }

        var sky = UnlitSky;
        MapWaterClouds? clouds = null;
        if (gameLighting &&
            MapDaylightResolver.TryResolveAtmosphere(data, worldspace, hour, chosenWeather, out var atmosphere, out _))
        {
            sky = ZenithSky.FromAtmosphere(atmosphere, 1f, skyEnabled: true, lit: true);
            clouds = MapWaterClouds.TryCreate(game,
                MapDaylightResolver.ResolveWeather(data, worldspace, chosenWeather), hour,
                MapDaylightResolver.ResolveTiming(data, worldspace), loadTexture);
        }

        if (game != BethesdaGame.Morrowind)
        {
            return Create(game, sky, opaque: opaque, loadTexture: loadTexture, clouds: clouds);
        }

        var sea = MorrowindSeaSurface.TryCreate(data.MorrowindWater,
            loadTexture?.Invoke(LegacyWaterAnimation.FramePath(0)),
            data.WaterCatalog.Get(worldspace?.FormId).SeaHeight, out var seaReason);
        return Create(game, sky, sea, seaReason, opaque);
    }

    /// <summary>
    ///     The water tile of one gridded exterior cell, <paramref name="pixelsPerCell" /> square, row 0 north,
    ///     premultiplied RGBA; null where it draws no water. Which cells have water is the catalog's has-water rule
    ///     (<see cref="WorldRenderCache.GetWaterHeight" />); Morrowind's sea lies under every cell, land or none.
    ///     <paramref name="cloudStrength" /> is how much of the clouds' pattern shows, null as the resolution has it
    ///     (<see cref="MapWaterClouds.StrengthAt" />); 0 is the flat color a zoomed-out map shows.
    /// </summary>
    internal byte[]? BuildCellTile(CellRecord cell, WorldRenderCache cache, float? defaultWaterHeight,
        int pixelsPerCell, float? cloudStrength = null)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        if (NotDrawnReason is not null || cell.IsInterior || cell.GridX is not { } gx || cell.GridY is not { } gy)
        {
            return null;
        }

        return MorrowindSea is { } sea
            ? BuildSeaTile(sea, cell, cache, gx, gy, pixelsPerCell)
            : BuildWaterTile(cell, cache, defaultWaterHeight, pixelsPerCell,
                Opaque ? 0f : cloudStrength ?? MapWaterClouds.StrengthAt(pixelsPerCell));
    }

    /// <summary>
    ///     Morrowind's open sea over a grid that holds no CELL (the sea reads none), <paramref name="pixelsPerCell" />
    ///     square; null in every other game or when the sea is not drawn.
    /// </summary>
    internal byte[]? BuildOpenSeaTile(int gridX, int gridY, int pixelsPerCell)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        if (NotDrawnReason is not null || MorrowindSea is not { } sea)
        {
            return null;
        }

        var k = TopDownWaterField.SamplesPerPixelSide(MorrowindSeaSurface.LandEdge, pixelsPerCell);
        return Render(OpenWater(MorrowindSeaLattice.CellSize, pixelsPerCell, k), null,
            SeaShader(sea, gridX, gridY, k, pixelsPerCell));
    }

    /// <summary>
    ///     One texture period of Morrowind's open sea, <paramref name="pixels" /> square (premultiplied, row 0 north):
    ///     <see cref="MorrowindSeaLattice.TexturePeriod" /> world units a side, its south-west corner on the map
    ///     anchor's lattice origin, so a wrap-addressed brush repeating it from that origin draws the sea anywhere past
    ///     the map's cells. Null in every other game or when the sea is not drawn.
    /// </summary>
    internal byte[]? BuildOpenSeaPeriodTile(int pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixels);
        if (NotDrawnReason is not null || MorrowindSea is not { } sea)
        {
            return null;
        }

        var period = sea.Lattice.TexturePeriod;
        var origin = MorrowindSeaLattice.Origin(MorrowindSeaLattice.MapAnchorCellX, MorrowindSeaLattice.MapAnchorCellY);
        var unitsPerSample = period / pixels;
        var light = ZenithWater.MorrowindPlaneLight(Sky);
        return Render(OpenWater(period, pixels, 1), null,
            Seen((x, y, _) => sea.Shade(origin + new Vector2(x, y), unitsPerSample, light)));
    }

    /// <summary>
    ///     Writes a field as premultiplied RGBA: the colour <c>Water.Premultiplied</c>, the alpha one minus the ground's
    ///     transmission (every ported formula transmits the three channels alike), each rounded to a byte. False, and
    ///     nothing written, when no pixel holds water.
    /// </summary>
    internal static bool WriteTile(ReadOnlySpan<TopDownWaterPixel> field, Span<byte> rgba)
    {
        if (rgba.Length < field.Length * 4)
        {
            throw new ArgumentException($"The tile holds {rgba.Length / 4} pixels, not {field.Length}.", nameof(rgba));
        }

        var any = false;
        for (var i = 0; i < field.Length; i++)
        {
            var pixel = field[i];
            if (pixel.Coverage <= 0f)
            {
                continue;
            }

            any = true;
            var color = pixel.Water.Premultiplied;
            var transmission = pixel.Water.GroundTransmission;
            var offset = i * 4;
            rgba[offset] = ToByte(color.X);
            rgba[offset + 1] = ToByte(color.Y);
            rgba[offset + 2] = ToByte(color.Z);
            rgba[offset + 3] = ToByte(1f - (transmission.X + transmission.Y + transmission.Z) / 3f);
        }

        return any;
    }

    /// <summary>
    ///     A premultiplied water tile over premultiplied <paramref name="ground" /> of the same size, in place:
    ///     <c>water + ground * (1 - water alpha)</c> on every channel, the source-over the live map draws the tile with.
    /// </summary>
    internal static void CompositeOver(ReadOnlySpan<byte> water, Span<byte> ground)
    {
        var length = Math.Min(water.Length, ground.Length) & ~3;
        for (var i = 0; i < length; i += 4)
        {
            var keep = 255 - water[i + 3];
            if (keep == 255)
            {
                continue;
            }

            for (var c = 0; c < 4; c++)
            {
                ground[i + c] = (byte)Math.Min(255, water[i + c] + (ground[i + c] * keep + 127) / 255);
            }
        }
    }

    private byte[]? BuildSeaTile(MorrowindSeaSurface sea, CellRecord cell, WorldRenderCache cache, int gx, int gy,
        int pixelsPerCell)
    {
        var surface = DrawnTerrainSurface.Create(cell, cache);
        if (surface is null)
        {
            // A CELL without LAND: no land is drawn there, so the sea covers it whole.
            return BuildOpenSeaTile(gx, gy, pixelsPerCell);
        }

        var terrain = cache.GetTerrain(cell);
        if (!AnyUnderWater(LowestDrawnHeight(surface, terrain.MinHeight), sea.SeaHeight, true))
        {
            return null;
        }

        var k = TopDownWaterField.SamplesPerPixelSide(surface.Edge, pixelsPerCell);
        var input = new TopDownWaterCellInput(sea.SeaHeight, surface.CellWorldSize, pixelsPerCell, k,
            surface.HiddenQuadrants, terrain.MinHeight, TopDownWaterField.TieIsWater(BethesdaGame.Morrowind));
        return Render(input, surface.TryHeightAt, SeaShader(sea, gx, gy, k, pixelsPerCell));
    }

    private byte[]? BuildWaterTile(CellRecord cell, WorldRenderCache cache, float? defaultWaterHeight,
        int pixelsPerCell, float cloudStrength)
    {
        if (cache.GetWaterHeight(cell, defaultWaterHeight) is not { } waterHeight ||
            waterHeight is not (> -1e6f and < 1e6f))
        {
            return null;
        }

        var terrain = cache.GetTerrain(cell);
        var surface = DrawnTerrainSurface.Create(cell, cache);
        var tie = TopDownWaterField.TieIsWater(Game);
        if (surface is null && !LandQuadrants.AllHidden(terrain.HiddenQuadrants))
        {
            return null; // no land held and not hidden: no water shown (SA-11 of exterior-cell-water-20261027.md)
        }

        if (surface is not null && !AnyUnderWater(LowestDrawnHeight(surface, terrain.MinHeight), waterHeight, tie))
        {
            return null;
        }

        if (cache.GetWaterAppearance(cell) is not { } appearance)
        {
            NoteOnce($"{Game} water not drawn over cells whose WATR resolves no colours.");
            return null;
        }

        if (appearance.IsLava)
        {
            NoteOnce($"{Game} lava not drawn: its look is not read from the game.");
            return null;
        }

        var size = surface?.CellWorldSize ??
                   (cell.CellWorldSize > 0f ? cell.CellWorldSize : GameProfiles.CellWorldSizeOrDefault(Game));
        var samplesPerSide = surface is null ? 1 : TopDownWaterField.SamplesPerPixelSide(surface.Edge, pixelsPerCell);
        var shade = Seen(WaterShader(appearance, cell.GridX.GetValueOrDefault() * size,
            cell.GridY.GetValueOrDefault() * size, size / (pixelsPerCell * samplesPerSide), cloudStrength));
        if (surface is null)
        {
            return Render(OpenWater(size, pixelsPerCell, samplesPerSide), null, shade);
        }

        var input = new TopDownWaterCellInput(waterHeight, size, pixelsPerCell, samplesPerSide, surface.HiddenQuadrants,
            terrain.MinHeight, tie);
        return Render(input, surface.TryHeightAt, shade);
    }

    /// <summary>
    ///     The game's formula at each sample of a cell whose south-west corner is at (<paramref name="originX" />,
    ///     <paramref name="originY" />), with Fallout 3's and New Vegas's ripples and mirrored clouds at the sample's
    ///     world point, filtered to the sample spacing: far out the ripples average to flat water, close in each shows.
    /// </summary>
    private ZenithWaterAtSample WaterShader(WaterAppearance appearance, float originX, float originY,
        float unitsPerSample, float cloudStrength)
    {
        var game = Game;
        var sky = Sky;
        var clouds = Clouds;
        var ripples = RipplesOf(appearance);
        if (ripples is null && clouds is null)
        {
            return (_, _, depth) =>
                ZenithWater.TryForGame(game, depth, appearance, sky, out var pixel) ? pixel : DryPixel;
        }

        var level = ripples?.LevelFor(unitsPerSample) ?? 0f;
        return (x, y, depth) =>
        {
            var ripple = ripples?.PerturbationAt(originX + x, originY + y, level) ?? Vector3.Zero;
            var seen = sky;
            if (clouds is not null)
            {
                var normal = Vector3.Normalize(ripple + Vector3.UnitZ);
                seen = sky with
                {
                    SkyZenith = clouds.Over(sky.SkyZenith, originX + x, originY + y, new Vector2(normal.X, normal.Y),
                        unitsPerSample, cloudStrength)
                };
            }

            return ZenithWater.TryForGame(game, depth, appearance, seen, out var pixel, ripple) ? pixel : DryPixel;
        };
    }

    /// <summary>The ripples of a Fallout 3 or New Vegas WATR, composed once per texture and parameters; null: flat.</summary>
    private FalloutRippleMap? RipplesOf(WaterAppearance appearance)
    {
        if (Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) || _loadTexture is not { } load ||
            appearance.NoiseTexture is not { Length: > 0 } noise)
        {
            return null;
        }

        return _ripples.GetOrAdd((noise, appearance.Surface), key =>
        {
            var map = FalloutRippleMap.TryCreate(load(key.Noise), key.Surface);
            if (map is null)
            {
                NoteOnce($"{Game} water drawn without ripples: {key.Noise} did not load.");
            }

            return map;
        });
    }

    private ZenithWaterAtSample SeaShader(MorrowindSeaSurface sea, int gx, int gy, int samplesPerSide,
        int pixelsPerCell)
    {
        var originX = (float)gx * MorrowindSeaLattice.CellSize;
        var originY = (float)gy * MorrowindSeaLattice.CellSize;
        var unitsPerSample = (float)MorrowindSeaLattice.CellSize / (pixelsPerCell * samplesPerSide);
        var light = ZenithWater.MorrowindPlaneLight(Sky);
        return Seen((x, y, _) => sea.Shade(new Vector2(originX + x, originY + y), unitsPerSample, light));
    }

    // The game's water at each sample's depth; opaque, the same water as if over the deep (PositiveInfinity, on which
    // every depth lane saturates) at full opacity, so neither its opacity nor its colour follows the ground.
    private ZenithWaterAtSample Seen(ZenithWaterAtSample water)
    {
        return Opaque ? (x, y, _) => AsOpaque(water(x, y, float.PositiveInfinity)) : water;
    }

    // TopDownWaterField.BuildWithoutLand's input: open water over every sample.
    private static TopDownWaterCellInput OpenWater(float size, int pixelsPerCell, int samplesPerSide)
    {
        return new TopDownWaterCellInput(0f, size, pixelsPerCell, samplesPerSide, 0, float.NegativeInfinity, false);
    }

    // TopDownWaterField.Fill, a band of rows at a time, written into the tile as it goes; null when no pixel is wet.
    private static byte[]? Render(in TopDownWaterCellInput input, DrawnGroundHeight? ground, ZenithWaterAtSample shade)
    {
        var pixelsPerCell = input.PixelsPerCell;
        var bandRows = Math.Min(RowsPerBand, pixelsPerCell);
        var band = ArrayPool<TopDownWaterPixel>.Shared.Rent(bandRows * pixelsPerCell);
        var tile = new byte[pixelsPerCell * pixelsPerCell * 4];
        var any = false;
        try
        {
            for (var row = 0; row < pixelsPerCell; row += bandRows)
            {
                var rows = Math.Min(bandRows, pixelsPerCell - row);
                var field = band.AsSpan(0, rows * pixelsPerCell);
                TopDownWaterField.FillRows(field, input, row, rows, ground, shade);
                any |= WriteTile(field, tile.AsSpan(row * pixelsPerCell * 4, rows * pixelsPerCell * 4));
            }
        }
        finally
        {
            ArrayPool<TopDownWaterPixel>.Shared.Return(band);
        }

        return any ? tile : null;
    }

    // The lowest height the cell draws (its whole LAND, hidden quadrants included): the native grid where it is not
    // the analysis grid (Morrowind's 65: a decimated minimum can miss a submerged vertex between its samples).
    private static float LowestDrawnHeight(DrawnTerrainSurface surface, float analysisMinimum)
    {
        if (surface.HeightSource == DrawnTerrainHeightSource.AnalysisGrid)
        {
            return analysisMinimum;
        }

        if (!surface.TryGetHeights(out var heights))
        {
            return float.NegativeInfinity;
        }

        var lowest = float.PositiveInfinity;
        foreach (var height in heights.Values)
        {
            if (!float.IsFinite(height))
            {
                return float.NegativeInfinity;
            }

            lowest = MathF.Min(lowest, height);
        }

        return lowest;
    }

    private static bool AnyUnderWater(float lowest, float waterHeight, bool tieIsWater)
    {
        return tieIsWater ? !(lowest > waterHeight) : !(lowest >= waterHeight);
    }

    private static byte ToByte(float value)
    {
        return (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
    }

    private void NoteOnce(string note)
    {
        if (_noted.TryAdd(note, 0))
        {
            Logger.Instance.Info("World map: {0}", note);
        }
    }
}
