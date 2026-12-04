using System.Globalization;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The light a Redguard world document's terrain is drawn under in the world view (B6, 2026-10-10,
///     docs/formats/redguard-rg-exe-scape-shading-20261010.md): the document's own WORLD.INI world, because RG.EXE keys the
///     scape's light by the world, not by the WLD (ISLAND.WLD serves worlds 1, 27, 28 and 30 under three lights).
/// </summary>
/// <remarks>
///     <para>
///         A map's own entry opens it under the first world that registers it (its plan world), so that world is the
///         default and the scene notes say so; each other registering world's child entry draws the map under its own
///         light. A map no world registers has no world and so no sun: its terrain keeps the raw texels, as does a map
///         without terrain.
///     </para>
///     <para>
///         The request is passed to the scene reader (<see cref="RedguardSceneTerrainLight" />), which shades the terrain
///         on the world view's Preview read only (an export of a document reads through <see cref="ExportReader" />);
///         flats are full-bright in every read, and statics and objects are drawn as before (RG.EXE's model lighting was
///         not traced). The haze is drawn on the terrain only when the source is attached to a palette light registry
///         (<see cref="RedguardWorldSource.AttachPaletteLights" />: Explore &gt; Maps and the capture), by Shared palette
///         light programs. RG.EXE hazes every span (Read); BMT does not haze flats, statics and objects yet
///         (approximation).
///     </para>
/// </remarks>
internal static class RedguardWorldTerrainLight
{
    /// <summary>The Inspection panel's property name for the terrain's light.</summary>
    public const string PropertyName = "Terrain light";

    /// <summary>The light request for a document's model, or null when its terrain keeps the raw texels.</summary>
    /// <param name="document">The document.</param>
    /// <param name="map">The document's map.</param>
    /// <returns>The request, or null for an unregistered map or a map without terrain.</returns>
    public static RedguardSceneTerrainLight? Request(RedguardWorldDocument document, RedguardWorldMapSummary map)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(map);
        return document.WorldIndex is { } world && map.Plan.TerrainCandidate is not null
            ? new RedguardSceneTerrainLight(world, Basis(world, map))
            : null;
    }

    /// <summary>
    ///     The scene reader an export of a document reads its map with (LIT-EXPORT stage 1, design 2.3, the world rule): a
    ///     document under a WORLD.INI world exports under that world (a world's child entry under its own, the map's entry
    ///     under its plan world), its light marked as an export request; an unregistered map, or a map without terrain,
    ///     gets the registered reader, whose export states why nothing is lit (no WORLD.INI world registers the map, or the
    ///     map places no terrain). The light follows the read's <c>bmt.light</c> option as every export does.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="map">The document's map.</param>
    /// <returns>The reader.</returns>
    public static RedguardSceneModelReader ExportReader(RedguardWorldDocument document, RedguardWorldMapSummary map)
    {
        return Request(document, map) is { } light
            ? RedguardSceneModelReader.ForExport(light)
            : new RedguardSceneModelReader();
    }

    /// <summary>Why a document is lit by its world, as a clause: the first registering world, or the entry's own.</summary>
    /// <param name="world">The document's world.</param>
    /// <param name="map">The document's map.</param>
    /// <returns>The clause.</returns>
    public static string Basis(int world, RedguardWorldMapSummary map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var culture = CultureInfo.InvariantCulture;
        if (world != map.PlanWorld)
        {
            return string.Create(culture, $"the world of this entry, one of the worlds that register {map.Stem}");
        }

        if (map.Registrations.Count < 2)
        {
            return string.Create(culture, $"the world that registers {map.Stem}");
        }

        var worlds = string.Join(", ",
            map.Registrations.Select(static registered => registered.Index.ToString(CultureInfo.InvariantCulture)));
        return string.Create(culture,
            $"the first of the worlds that register {map.Stem} ({worlds}), the default; each other world's entry draws " +
            $"the map under its own light");
    }

    /// <summary>The Inspection panel's description of a level's terrain light, or null when the level has no terrain.</summary>
    /// <param name="level">The level.</param>
    /// <param name="paletteLights">Whether the terrain is drawn by palette light programs (the haze drawn).</param>
    /// <returns>The description, or null.</returns>
    public static string? Describe(RedguardWorldLevel level, bool paletteLights = false)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (level.Map.Plan.TerrainCandidate is null)
        {
            return null;
        }

        if (level.Map.FxArtDirectory is not null)
        {
            return "3dfx TEXBSI frame zero in the active palette. Hardware lighting and fog are unmeasured.";
        }

        if (level.World is not { } world)
        {
            return "raw texels: no WORLD.INI world registers the map, so it has no sun";
        }

        if (RedguardScapeLight.TryRead(world, out var reason) is not { } light)
        {
            return "raw texels: " + reason;
        }

        return paletteLights
            ? string.Create(CultureInfo.InvariantCulture,
                $"{light.Describe()} ({Basis(world.Index, level.Map)}); one SHADE row per polygon as RG.EXE shades the " +
                $"scape, then the world's HAZE by each pixel's view depth from {RedguardScenePaletteLight.HazeStart:N0} " +
                $"to {RedguardScenePaletteLight.HazeEnd:N0} world units (palette light programs; RG.EXE's span rule and " +
                $"the HAZE row alignment approximated); flats full-bright; RG.EXE hazes every span (Read), but BMT does " +
                $"not haze flats, statics and objects yet (approximation)")
            : string.Create(CultureInfo.InvariantCulture,
                $"{light.Describe()} ({Basis(world.Index, level.Map)}); one SHADE row per polygon as RG.EXE shades the " +
                $"scape; flats full-bright; the haze is not drawn");
    }
}
