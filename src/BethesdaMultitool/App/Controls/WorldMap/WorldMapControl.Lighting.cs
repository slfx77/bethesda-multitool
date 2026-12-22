using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;
using Microsoft.Graphics.Canvas;

namespace BethesdaMultitool;

/// <summary>
///     The map's light, from the shared <see cref="LightingControlsPanel" />. Owner decision of December 2: the 2D map
///     is lit like the game at a chosen hour by default (noon until the user moves the slider), with each game's own
///     sun and ambient from the worldspace's weather at that hour (<see cref="MapDaylightResolver" />), for the Terrain
///     textures ground, the water on every layer (<see cref="MapWaterLook" />) and the Rendered models overlay.
///     Switching Lighting off draws the labelled diagnostic flat shade (<see cref="MapGroundLight.FlatDiagnostic" />,
///     the 3D shaders' lighting-off branch) and the water unlit. Shaded relief is this same light on steeper slopes
///     (<see cref="MapGroundLight.WithRelief" />). The Slope layer keeps a fixed light: it is an analysis view.
///     The Weather list (owner request of December 18) picks the weather all three are lit by: the climate default
///     (the worldspace's own, resolved per worldspace) until the user picks one (<see cref="CurrentMapWeather" />).
/// </summary>
public sealed partial class WorldMapControl
{
    private float _gameHour = MapDaylightResolver.DefaultHour;

    // ON by default: the game's light at the chosen hour. Off is the labelled diagnostic flat shade.
    private bool _gameLightingEnabled = true;

    // The weather picked from the Weather list; null is the climate default, resolved for each worldspace.
    private WeatherRecord? _gameWeather;

    // The last reason the ground was drawn unlit, so each new one is logged once.
    private string? _lastUnlitReason;

    // The water look and what it was built for: the data, the worldspace, the hour (-1 unlit), the switch and the
    // Weather choice (null the climate default).
    private (WorldViewData Data, uint? World, float Hour, bool Lit, WeatherRecord? Weather, bool Opaque,
        MapWaterLook Look)? _waterLook;

    /// <summary>Pixels a side of the uploaded open-sea texture period (<see cref="OpenSeaBrushSource" />).</summary>
    private const int OpenSeaPeriodPixels = 128;

    /// <summary>The open-sea period bitmap and the water look it was built from.</summary>
    private (MapWaterLook Look, CanvasBitmap Bitmap)? _openSeaBitmap;

    private void LightingPanel_LightingToggled(object? sender, bool isOn)
    {
        if (_initializing)
        {
            return;
        }

        _gameLightingEnabled = isOn;
        RebuildForLightingChange();
        // The rendered-models overlay bakes lighting from this toggle + time, so re-render it too.
        InvalidateTopDownOverlay();
    }

    private void LightingPanel_TimeChanged(object? sender, double hour)
    {
        if (_initializing)
        {
            return;
        }

        _gameHour = (float)hour;
        if (_gameLightingEnabled)
        {
            RebuildForLightingChange();
        }

        // The hour also drives the overlay's day/night reference states with lighting off, so it re-renders either way.
        InvalidateTopDownOverlay();
    }

    private void LightingPanel_WeatherChanged(object? sender, WeatherSelection selection)
    {
        if (_initializing)
        {
            return;
        }

        _gameWeather = selection.IsClimateDefault ? null : selection.Weather;
        if (_gameLightingEnabled)
        {
            RebuildForLightingChange();
        }

        // The overlay's references and water take the map's weather (ITopDownSceneRenderer mapWeather).
        InvalidateTopDownOverlay();
    }

    /// <summary>
    ///     The weather the map is lit by over the selected worldspace: the Weather list's pick, else the worldspace's
    ///     climate default (<see cref="MapDaylightResolver.ResolveWeather" />); null for Starfield or when none
    ///     resolves. The Rendered models overlay is given this weather so it matches the ground and water.
    /// </summary>
    private WeatherRecord? CurrentMapWeather() => MapWeatherFor(_gameWeather);

    /// <summary>The weather the map is lit by under the Weather choice <paramref name="chosenWeather" />.</summary>
    private WeatherRecord? MapWeatherFor(WeatherRecord? chosenWeather) =>
        _data is null ? null : MapDaylightResolver.ResolveWeather(_data, _state.SelectedWorldspace, chosenWeather);

    /// <summary>
    ///     Per-game hillshade slope-emphasis scale derived from the active worldspace cell size
    ///     (Morrowind's 8192-unit cells get a gentler scale so the relief isn't harsh).
    /// </summary>
    private float CurrentHillshadeZScale() => WorldMapHillshadeRenderer.ZScaleForCellSize(_cellSize);

    /// <summary>
    ///     The light the Terrain textures ground is drawn under: the selected worldspace's game light at
    ///     <see cref="_gameHour" />, or the labelled diagnostic flat shade with Lighting off. Null (drawn unlit, the reason
    ///     logged) when no weather resolves for the worldspace: the map does not substitute a placeholder palette.
    /// </summary>
    private MapGroundLight? CurrentGroundLight() => GroundLightFor(_gameLightingEnabled, _gameHour, _gameWeather);

    /// <summary>
    ///     The ground light for a lighting switch, hour and Weather choice: the map's own (<see cref="CurrentGroundLight" />)
    ///     or the export panel's, which may differ while it is not previewed.
    /// </summary>
    private MapGroundLight? GroundLightFor(bool lightingEnabled, float hour, WeatherRecord? chosenWeather)
    {
        if (!lightingEnabled)
        {
            return MapGroundLight.FlatDiagnostic;
        }

        if (_data is null)
        {
            return null;
        }

        var light = MapDaylightResolver.Resolve(_data, _state.SelectedWorldspace, hour, chosenWeather,
            out var unlitReason);
        if (unlitReason is not null && !string.Equals(unlitReason, _lastUnlitReason, StringComparison.Ordinal))
        {
            Logger.Instance.Info("World map: {0}", unlitReason);
        }

        _lastUnlitReason = unlitReason;
        return light;
    }

    /// <summary>
    ///     The map's water at the current light (owner decisions of December 2): each game's own water seen from above,
    ///     lit by the selected worldspace's weather at <see cref="_gameHour" /> like the ground, reflections on;
    ///     unlit with Lighting off (the diagnostic) or when no weather resolves; Morrowind's sea from the install's
    ///     [Water] settings and frame 00; Fallout 4, Fallout 76 and Starfield none, with the reason the map states.
    ///     Built once per worldspace, light and opacity (<see cref="DrawsOpaqueWater" />).
    /// </summary>
    private MapWaterLook? CurrentWaterLook() =>
        WaterLookFor(_gameLightingEnabled, _gameHour, _gameWeather, _currentLayer);

    /// <summary>
    ///     Whether <paramref name="layer" /> draws its water opaque: the Heightmap layer alone (owner decision of December
    ///     21), where water that lets the ground through reads as more height. The live map, the opened cell and an
    ///     export ask the same rule.
    /// </summary>
    private static bool DrawsOpaqueWater(WorldMapLayer layer) => layer == WorldMapLayer.Heightmap;

    /// <summary>
    ///     The water look for a lighting switch, hour, Weather choice and layer (the map's own or the export panel's). The
    ///     live map's look is kept, so it is built once per worldspace, light and opacity; an export's other light is
    ///     built per run.
    /// </summary>
    private MapWaterLook? WaterLookFor(bool lightingEnabled, float gameHour, WeatherRecord? chosenWeather,
        WorldMapLayer layer)
    {
        if (_data is not { } data)
        {
            return null;
        }

        var world = _state.SelectedWorldspace?.FormId;
        var hour = lightingEnabled ? gameHour : -1f;
        var weather = lightingEnabled ? chosenWeather : null;
        var opaque = DrawsOpaqueWater(layer);
        if (_waterLook is { } cached && ReferenceEquals(cached.Data, data) && cached.World == world &&
            cached.Hour.Equals(hour) && cached.Lit == lightingEnabled && ReferenceEquals(cached.Weather, weather) &&
            cached.Opaque == opaque)
        {
            return cached.Look;
        }

        Func<string, DecodedTexture?>? loadTexture = null;
        if (LandscapeTexturePalette.GetOrCreate(data) is { } palette)
        {
            loadTexture = palette.LoadTexture;
        }

        var look = MapWaterLook.ForWorld(data, _state.SelectedWorldspace, gameHour, weather, lightingEnabled,
            loadTexture, opaque);
        if (look.NotDrawnReason is { } reason)
        {
            Logger.Instance.Info("World map: {0}", reason);
        }

        if (lightingEnabled == _gameLightingEnabled && gameHour.Equals(_gameHour) &&
            ReferenceEquals(chosenWeather, _gameWeather) && opaque == DrawsOpaqueWater(_currentLayer))
        {
            _waterLook = (data, world, hour, lightingEnabled, weather, opaque, look);
        }

        return look;
    }

    /// <summary>
    ///     Morrowind's open sea past the last cells at the overview zoom: one texture period of the sea
    ///     (<see cref="MapWaterLook.BuildOpenSeaPeriodTile" />), uploaded once per water look, with its period and its
    ///     origin on the map anchor's lattice, for a wrap-addressed brush; null in every other game or when the sea is not
    ///     drawn.
    /// </summary>
    private (CanvasBitmap Bitmap, float Period, Vector2 Origin)? OpenSeaBrushSource()
    {
        var look = CurrentWaterLook();
        if (look?.MorrowindSea is not { } sea)
        {
            return null;
        }

        var origin = MorrowindSeaLattice.Origin(MorrowindSeaLattice.MapAnchorCellX, MorrowindSeaLattice.MapAnchorCellY);
        if (_openSeaBitmap is { } cached && ReferenceEquals(cached.Look, look))
        {
            return (cached.Bitmap, sea.Lattice.TexturePeriod, origin);
        }

        DropOpenSeaBitmap();
        if (look.BuildOpenSeaPeriodTile(OpenSeaPeriodPixels) is not { } pixels)
        {
            return null;
        }

        var bitmap = CanvasBitmap.CreateFromBytes(MapCanvas, pixels, OpenSeaPeriodPixels, OpenSeaPeriodPixels,
            Windows.Graphics.DirectX.DirectXPixelFormat.R8G8B8A8UIntNormalized);
        _openSeaBitmap = (look, bitmap);
        return (bitmap, sea.Lattice.TexturePeriod, origin);
    }

    /// <summary>Releases the open-sea period bitmap (a new water look or a dropped world builds it again).</summary>
    private void DropOpenSeaBitmap()
    {
        _openSeaBitmap?.Bitmap.Dispose();
        _openSeaBitmap = null;
    }

    /// <summary>
    ///     What the map says where the water would be: the 2D water look's reason, also while the Rendered models
    ///     overlay is on but draws no water (the 2D water then stands in for it, WorldMapOverviewRenderer step 2b);
    ///     null when the overlay draws the water, when the water is drawn, or when it is switched off.
    /// </summary>
    private string? WaterNotDrawnNote()
    {
        if (!_showWater || _data is null)
        {
            return null;
        }

        return _showRenderedObjects && _topDownOverlay is not null && _lastTopDownWaterNote is null
            ? null
            : CurrentWaterLook()?.NotDrawnReason;
    }

    /// <summary>
    ///     Re-bakes after a light change (the switch or the hour). The water is lit on every layer, so the world water
    ///     layer is rebuilt under the new light (the old one stays drawn until the new one lands) and the cell detail's
    ///     water with it; the Terrain textures ground re-bakes its cell bitmaps, aggregate and water tiles.
    /// </summary>
    private void RebuildForLightingChange()
    {
        DropWorldWaterBuild();
        if (_currentLayer == WorldMapLayer.TerrainTextures)
        {
            RebuildForShadingChange();
            return;
        }

        if (_state.SelectedCell is { } cell && (_cellHeightmapBitmap is not null || _cellWaterBitmap is not null))
        {
            RebuildCellDetailBitmaps(cell);
        }

        MapCanvas?.Invalidate();
    }

    /// <summary>
    ///     Has the world water layer built again at the next draw (another light, or a layer whose water is opaque or no
    ///     longer is); the old one stays drawn until the new one lands.
    /// </summary>
    private void DropWorldWaterBuild()
    {
        _worldWaterWorldspaceFormId = null;
        _worldWaterVersion++;
    }
}
