using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     What the world viewer's Inspection panel shows for a Daggerfall wilderness's scene instances and map markers.
/// </summary>
/// <remarks>
///     <para>
///         <b>Ground.</b> The arrival pixel and the scenario (its assumptions, approximation A1); the four resident pixels in
///         slot order with their WOODS.WLD seed, threshold set, amplitude and bias; the build order; the generator's draws and
///         final state; the plateaus; the city stamp; the ground and nature sets and where they came from; the nature table
///         (REGFLAT.BIN record, stored and used density); the drawn extent (approximations A2 and A7); the searches that read
///         past the region table (approximation A12); the approximations no other line states (A5, A6, A8, A10 and, where it
///         applies, A11); the Background line (<see cref="DaggerfallWorldSky.DescribeBackground" />).
///     </para>
///     <para>
///         <b>Native rows.</b> <see cref="GroundRow" /> is the ground document's <c>wilderness</c> payload (scenario, pixels,
///         build order, plateau, stamp, the terrain rules and every applicable approximation) and <see cref="SceneryRow" />
///         each scenery chunk's (the scenario and its approximations), so every wilderness model document states the arrival
///         history it shows (owner decision O-W2).
///     </para>
///     <para>
///         <b>Scenery chunk.</b> Its rows, columns and flats. <b>City block.</b> Its name, slot and height, and that it is
///         read objects only. <b>Markers.</b> A location (the world map's location lines,
///         <see cref="DaggerfallWorldInspection.LocationProperties" />), a pixel and a flattened rectangle.
///     </para>
/// </remarks>
internal static class DaggerfallWildernessInspection
{
    /// <summary>The ground's category.</summary>
    public const string GroundCategory = "Wilderness ground";

    /// <summary>A scenery chunk's category.</summary>
    public const string SceneryCategory = "Wilderness scenery";

    /// <summary>A city block's category.</summary>
    public const string CityBlockCategory = "City block";

    /// <summary>Approximation A1.</summary>
    public const string ApproximationA1 =
        "A1 the scenario S0: fresh process memory Assumed, the departure's climate the arrival's";

    /// <summary>Approximation A2.</summary>
    public const string ApproximationA2 =
        "A2 every resident quad and sprite drawn (FALL.EXE draws a 32 x 32 vertex window and at most 512 sprites a frame)";

    /// <summary>Approximation A3.</summary>
    public const string ApproximationA3 = "A3 no streaming while walking: the arrival's resident block only";

    /// <summary>Approximation A4.</summary>
    public const string ApproximationA4 =
        "A4 the city blocks at the plateau's level (FALL.EXE's height at every point it queries for a retail block's " +
        "content, all on whole plateau quads: measured, package receipt p01)";

    /// <summary>Approximation A5.</summary>
    public const string ApproximationA5 =
        "A5 the ground drawn with flat normals under the viewer's lighting (FALL.EXE's terrain shading was not read)";

    /// <summary>Approximation A6.</summary>
    public const string ApproximationA6 =
        "A6 the ground and nature textures through ART_PAL.COL: FALL.EXE shows texture indices 1 to 31 and 255 in the " +
        "sky's DAC colors, which BMT does not bake into them (which textures use them is Open)";

    /// <summary>Approximation A7.</summary>
    public const string ApproximationA7 =
        "A7 map row and column 255's quads not drawn or walked (their far corners are the bytes after the block)";

    /// <summary>Approximation A8.</summary>
    public const string ApproximationA8 =
        "A8 the 2D top view at most 64 pixels a terrain tile (a tile shows texels 1 to 63 of its 64 x 64 record, so a " +
        "pixel is within one texel)";

    /// <summary>Approximation A9.</summary>
    public const string ApproximationA9 = "A9 a despeckle index of 80 or more left as it is (counted)";

    /// <summary>Approximation A10.</summary>
    public const string ApproximationA10 =
        "A10 the arrival is the location's map pixel alone: the point inside the pixel the travel puts the player at is " +
        "not modeled";

    /// <summary>Approximation A11.</summary>
    public const string ApproximationA11 =
        "A11 a MAPTABLE rectangle with no positive side or a zero divisor left unflattened (FALL.EXE's loops do not " +
        "define it; none on retail)";

    /// <summary>Approximation A12.</summary>
    public const string ApproximationA12 = "A12 a region table search that reads past the table taken as no match";

    /// <summary>Approximation A13.</summary>
    public const string ApproximationA13 =
        "A13 without a plateau (no retail location) a city block at the terrain's height under its center";

    /// <summary>
    ///     The stated approximations that apply to a wilderness (docs/formats/daggerfall-fall-exe-wilderness-20261027.md
    ///     section 14): A1 to A3, A5 to A8 and A10 always; A4 and A13 by the city blocks' heights; A9, A11 and A12 when the
    ///     arrival met them.
    /// </summary>
    /// <param name="level">The wilderness.</param>
    /// <returns>The approximations, in order.</returns>
    public static IReadOnlyList<string> Approximations(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var arrival = level.Arrival;
        var list = new List<string>(13) { ApproximationA1, ApproximationA2, ApproximationA3 };
        if (level.CityBlocks.Any(static block => block.OnPlateau))
        {
            list.Add(ApproximationA4);
        }

        list.Add(ApproximationA5);
        list.Add(ApproximationA6);
        list.Add(ApproximationA7);
        list.Add(ApproximationA8);
        if (arrival.Order.UnknownDespeckleReads > 0)
        {
            list.Add(ApproximationA9);
        }

        list.Add(ApproximationA10);
        if (RefusesARectangle(level))
        {
            list.Add(ApproximationA11);
        }

        if (arrival.AnySearchReadPastEnd)
        {
            list.Add(ApproximationA12);
        }

        if (level.Plateau is null || level.CityBlocks.Any(static block => !block.OnPlateau))
        {
            list.Add(ApproximationA13);
        }

        return list;
    }

    /// <summary>
    ///     The ground document's <c>wilderness</c> native payload (review PB-01): the scenario and where it came from, the
    ///     four resident pixels (slot, pixel, WOODS.WLD seed and threshold set), the build order, the generator's draws, the
    ///     arrival plateau, the city stamp, the terrain rules with their evidence and every applicable approximation.
    /// </summary>
    /// <param name="level">The wilderness.</param>
    /// <returns>The payload.</returns>
    public static JsonObject GroundRow(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var arrival = level.Arrival;
        var pixels = new JsonArray();
        for (var slot = 0; slot < DaggerfallTerrainMaps.Slots; slot++)
        {
            var pixel = level.Maps.Resident[slot];
            var (column, row) = level.PixelOf(slot);
            var record = level.Woods.ReadRecord(pixel);
            pixels.Add(new JsonObject
            {
                ["slot"] = slot,
                ["pixel"] = pixel,
                ["column"] = column,
                ["row"] = row,
                ["seed"] = record.Seed,
                ["thresholdSet"] = record.ThresholdSetIndex
            });
        }

        var payload = ScenarioPayload(level);
        payload["pixels"] = pixels;
        payload["buildOrder"] = new JsonArray(arrival.Order.Order.Select(static pair =>
            (JsonNode?)new JsonObject { ["slot"] = pair.Slot, ["pixel"] = pair.Pixel }).ToArray());
        payload["generator"] = new JsonObject
        {
            ["loadDraws"] = arrival.LoadDraws,
            ["passDraws"] = arrival.PassDraws,
            ["finalState"] = arrival.FinalState
        };
        payload["plateau"] = level.Plateau is { } plateau ? PlateauPayload(plateau) : null;
        payload["stamps"] = new JsonArray(arrival.StampCounts.Select(static count => (JsonNode?)new JsonObject
        {
            ["slot"] = count.Slot,
            ["shifted"] = count.Shifted,
            ["tiles"] = count.Tiles,
            ["scenery"] = count.Scenery,
            ["cleared"] = count.Cleared
        }).ToArray());
        payload["rules"] = new JsonArray(
            Rule(DaggerfallTerrainBuilder.RuleId, DaggerfallTerrainBuilder.Evidence),
            Rule(DaggerfallTerrainLocations.RuleId, DaggerfallTerrainLocations.Evidence),
            Rule(DaggerfallTerrainArrival.RuleId, DaggerfallTerrainArrival.Evidence),
            Rule(DaggerfallTerrainQuery.RuleId, DaggerfallTerrainQuery.Evidence));
        payload["stampEvidence"] = DaggerfallTerrainLocations.StampEvidence;
        payload["approximations"] =
            new JsonArray(Approximations(level).Select(static text => (JsonNode?)text).ToArray());
        return payload;
    }

    /// <summary>
    ///     A scenery chunk's <c>wilderness</c> native payload (review PB-01): the scenario and where it came from, and the
    ///     approximations that apply to the scenery (A1, A2, A3, A6, A10).
    /// </summary>
    /// <param name="level">The wilderness.</param>
    /// <returns>The payload.</returns>
    public static JsonObject SceneryRow(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var payload = ScenarioPayload(level);
        payload["approximations"] = new JsonArray(ApproximationA1, ApproximationA2, ApproximationA3, ApproximationA6,
            ApproximationA10);
        return payload;
    }

    private static JsonObject ScenarioPayload(DaggerfallWildernessLevel level)
    {
        return new JsonObject
        {
            ["scenario"] = level.Scenario.Describe(),
            ["scenarioProvenance"] = level.Scenario.Provenance,
            ["scenarioToken"] = level.Scenario.Token,
            ["climate"] = level.Climate.Describe(),
            ["climateSource"] = level.ClimateSource
        };
    }

    private static JsonObject PlateauPayload(DaggerfallTerrainPlateau plateau)
    {
        return new JsonObject
        {
            ["location"] = plateau.Location.Name,
            ["slot"] = plateau.Slot,
            ["variant"] = plateau.Variant,
            ["column"] = plateau.Column,
            ["row"] = plateau.Row,
            ["width"] = plateau.Width,
            ["height"] = plateau.Height,
            ["flattened"] = plateau.IsFlattened,
            ["level"] = plateau.Level,
            ["levelUnits"] = plateau.LevelUnits,
            ["refusedReason"] = plateau.RefusedReason
        };
    }

    private static JsonObject Rule(string id, string evidence)
    {
        return new JsonObject { ["rule"] = id, ["evidence"] = evidence };
    }

    private static bool RefusesARectangle(DaggerfallWildernessLevel level)
    {
        return level.Arrival.Passes.Any(static pass => pass.Plateau is { IsFlattened: false });
    }

    /// <summary>A scene instance's details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, DaggerfallWildernessSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (!DaggerfallWildernessLegend.TryDecode(elementId, out var category, out var index, out var ordinal) ||
            ordinal != 0)
        {
            return null;
        }

        var level = scene.Level;
        var properties = new List<KeyValuePair<string, string>>(24);
        string title;
        switch (category)
        {
            case DaggerfallWildernessLegend.Ground when index == 0:
                properties.Add(DaggerfallWorldInspection.Property("Category", GroundCategory));
                AddGround(properties, level);
                properties.Add(DaggerfallWorldInspection.Property(DaggerfallWorldSky.PropertyName,
                    DaggerfallWorldSky.DescribeBackground(scene.Sky, scene.SkyReason)));
                properties.Add(DaggerfallWorldInspection.Property("Opens at", scene.Start.Describe()));
                title = entry.Label + ": " + level.Location.Name + ", ground";
                break;
            case DaggerfallWildernessLegend.Scenery when index < DaggerfallWildernessScenery.ChunkCount:
                properties.Add(DaggerfallWorldInspection.Property("Category", SceneryCategory));
                AddChunk(properties, level, index);
                title = string.Create(CultureInfo.InvariantCulture, $"{entry.Label}: {level.Location.Name}, scenery {index}");
                break;
            case DaggerfallWildernessLegend.CityBlock:
                var block = level.CityBlocks.FirstOrDefault(candidate => candidate.Block.Slot.Slot == index);
                if (block is null)
                {
                    return null;
                }

                properties.Add(DaggerfallWorldInspection.Property("Category", CityBlockCategory));
                AddCityBlock(properties, level, block);
                title = entry.Label + ": " + level.Location.Name + ", " + block.Block.Slot.EntryName;
                break;
            default:
                return null;
        }

        properties.Add(DaggerfallWorldInspection.Property("Element ID", DaggerfallWorldInspection.ElementId(elementId)));
        return new MapInspectionDetails(title, properties);
    }

    /// <summary>A map marker's details: a location, a pixel or a flattened rectangle.</summary>
    /// <param name="map">The wilderness map.</param>
    /// <param name="marker">The marker.</param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(DaggerfallWildernessMapResult map, MapMarker marker)
    {
        ArgumentNullException.ThrowIfNull(map);
        var level = map.Level;
        var properties = new List<KeyValuePair<string, string>>(16);
        var category = DaggerfallWorldInspection.CategoryLabel(map.Document, marker);
        if (category is not null)
        {
            properties.Add(DaggerfallWorldInspection.Property("Category", category));
        }

        if (DaggerfallWorldLegend.TryDecode(marker.Id, out var regionIndex, out var locationIndex))
        {
            foreach (var (region, location) in map.Locations)
            {
                if (region.Index == regionIndex && location.Index == locationIndex)
                {
                    properties.AddRange(DaggerfallWorldInspection.LocationProperties(region, location));
                    var slot = Array.IndexOf(level.Maps.Resident, location.WorldPixelId);
                    properties.Add(DaggerfallWorldInspection.Property("In this wilderness", slot < 0
                        ? "its pixel is not resident"
                        : string.Create(CultureInfo.InvariantCulture,
                            $"slot {slot}; {Plateau(level, slot)}")));
                    break;
                }
            }
        }
        else if (DaggerfallWildernessLegend.TryDecode(marker.Id, out var kind, out var index, out _))
        {
            if (kind == DaggerfallWildernessLegend.Pixel && index < DaggerfallTerrainMaps.Slots)
            {
                AddPixel(properties, level, index);
            }
            else if (kind == DaggerfallWildernessLegend.Plateau && index < DaggerfallTerrainMaps.Slots)
            {
                properties.Add(DaggerfallWorldInspection.Property("Rectangle", Plateau(level, index)));
            }
        }

        var (x, z) = DaggerfallWildernessFrame.EnginePosition(marker.Position, level.X0, level.Ztop0);
        properties.Add(DaggerfallWorldInspection.Property("Map position (x, y)",
            DaggerfallWorldInspection.Number(marker.Position.X) + ", " + DaggerfallWorldInspection.Number(marker.Position.Y)));
        properties.Add(DaggerfallWorldInspection.Property("Engine position (X, Z)",
            DaggerfallWorldInspection.Number(x) + ", " + DaggerfallWorldInspection.Number(z) + " (+X east, +Z north)"));
        properties.Add(DaggerfallWorldInspection.Property("Element ID", DaggerfallWorldInspection.ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : category ?? "Marker", properties);
    }

    private static void AddGround(List<KeyValuePair<string, string>> properties, DaggerfallWildernessLevel level)
    {
        var culture = CultureInfo.InvariantCulture;
        var arrival = level.Arrival;
        properties.Add(DaggerfallWorldInspection.Property("Scenario", level.Scenario.Describe()));
        properties.Add(DaggerfallWorldInspection.Property("Assumed (A1)",
            "fresh process memory (heights 0xFF from sub_C310F, Read; scenery, tiles and wet 0, the allocator's, Assumed); " +
            "a departure of the same climate; the calls FALL.EXE makes for location types 4, 7, 10 and 12 touch no terrain " +
            "(V-6; their only static path to the generator needs environment 3, which an arrival does not set: Inferred)"));
        properties.Add(DaggerfallWorldInspection.Property("Block", string.Create(culture,
            $"engine X {level.X0} to {level.X0 + DaggerfallWildernessUnits.BlockSide}, Z {level.Ztop0 - DaggerfallWildernessUnits.BlockSide} to {level.Ztop0}")));
        for (var slot = 0; slot < DaggerfallTerrainMaps.Slots; slot++)
        {
            properties.Add(DaggerfallWorldInspection.Property(string.Create(culture, $"Slot {slot}"),
                PixelLine(level, slot)));
        }

        properties.Add(DaggerfallWorldInspection.Property("Build order", string.Join(", ", arrival.Order.Order.Select(
            static pair => string.Create(CultureInfo.InvariantCulture, $"slot {pair.Slot} (pixel {pair.Pixel})"))) +
            " (sub_C2FF5: the arrival pixel first), then the autotiler and the planarity pass"));
        properties.Add(DaggerfallWorldInspection.Property("Generator", string.Create(culture,
            $"0x153990: {arrival.LoadDraws:N0} draws to build, {arrival.PassDraws:N0} for the location pass, final state {arrival.FinalState}")));
        properties.Add(DaggerfallWorldInspection.Property("Location pass", string.Join("; ",
            arrival.Passes.Select(PassLine))));
        var plateau = level.Plateau;
        properties.Add(DaggerfallWorldInspection.Property("Plateau", plateau is null
            ? "none: the region table holds no location at the arrival pixel (never on retail); the city stands at the " +
              "terrain under each block's center (approximation A13)"
            : Describe(plateau)));
        properties.Add(DaggerfallWorldInspection.Property("City stamp", arrival.StampCounts.Count == 0
            ? "none (the location has no exterior block)"
            : string.Create(culture,
                $"{arrival.StampCounts.Count} block(s): {arrival.StampCounts.Sum(static count => count.Tiles)} tile and {arrival.StampCounts.Sum(static count => count.Scenery)} scenery byte(s) written, {arrival.StampCounts.Sum(static count => count.Cleared)} cleared to their flip bits, {arrival.StampCounts.Count(static count => count.Shifted)} one row south (sub_88551; the autotiler does not run after it)")));
        properties.Add(DaggerfallWorldInspection.Property("Ground and nature",
            level.Climate.Describe() + " (" + level.ClimateSource + ")"));
        properties.Add(DaggerfallWorldInspection.Property("Nature table", string.Create(culture,
            $"REGFLAT.BIN record {level.NatureRecord} (the departure's climate index): density {level.StoredDensity} stored, {Math.Min((int)level.StoredDensity, DaggerfallRegFlatFile.DensityLimit)} used (sub_88A68's clamp)")));
        properties.Add(DaggerfallWorldInspection.Property("Drawn", string.Create(culture,
            $"every resident quad of map rows and columns 0 to 254 ({DaggerfallWildernessGround.QuadsPerSide * DaggerfallWildernessGround.QuadsPerSide:N0}) and every resident sprite (FALL.EXE draws a 32 x 32 vertex window and at most 512 sprites a frame: approximations A2 and A7); no streaming while walking (A3)")));
        if (level.Ground is { } ground)
        {
            properties.Add(DaggerfallWorldInspection.Property("Ground records", string.Join(", ", ground.Records) +
                (ground.TextureReason is { } reason ? "; untextured: " + reason : string.Empty)));
        }

        if (arrival.AnySearchReadPastEnd)
        {
            properties.Add(DaggerfallWorldInspection.Property("Searches past the table (A12)",
                "sub_8649F's final compare read the entry one past the region table for slot(s) " +
                string.Join(", ", arrival.Passes.Where(static pass => pass.SearchReadPastEnd)
                    .Select(static pass => pass.Slot.ToString(CultureInfo.InvariantCulture))) +
                ", heap memory taken to hold no match"));
        }

        if (arrival.Order.UnknownDespeckleReads > 0)
        {
            properties.Add(DaggerfallWorldInspection.Property("Despeckle reads past the tables (A9)",
                arrival.Order.UnknownDespeckleReads.ToString(culture)));
        }

        var stated = new List<string> { ApproximationA5, ApproximationA6, ApproximationA8, ApproximationA10 };
        if (RefusesARectangle(level))
        {
            stated.Add(ApproximationA11);
        }

        properties.Add(DaggerfallWorldInspection.Property("Approximations", string.Join("; ", stated)));
    }

    private static void AddChunk(List<KeyValuePair<string, string>> properties, DaggerfallWildernessLevel level,
        int chunk)
    {
        var culture = CultureInfo.InvariantCulture;
        var (row, column) = DaggerfallWildernessScenery.ChunkOrigin(chunk);
        properties.Add(DaggerfallWorldInspection.Property("Vertices", string.Create(culture,
            $"map rows {row} to {row + DaggerfallWildernessScenery.ChunkSide - 1}, columns {column} to {column + DaggerfallWildernessScenery.ChunkSide - 1}")));
        properties.Add(DaggerfallWorldInspection.Property("Nature set", string.Create(culture,
            $"TEXTURE.{level.Climate.NatureArchive:D3} ({level.Climate.Describe()})")));
        if (level.Scenery is { } scenery)
        {
            properties.Add(DaggerfallWorldInspection.Property("Flats", scenery.SpritesPerChunk[chunk].ToString(culture)));
            if (scenery.Unresolved.Count > 0)
            {
                properties.Add(DaggerfallWorldInspection.Property("Not drawn",
                    string.Join("; ", scenery.Unresolved.Take(8))));
            }
        }

        properties.Add(DaggerfallWorldInspection.Property("Rule", DaggerfallWildernessScenery.SceneryRuleId + ": " +
            DaggerfallWildernessScenery.SceneryEvidence));
    }

    private static void AddCityBlock(List<KeyValuePair<string, string>> properties, DaggerfallWildernessLevel level,
        DaggerfallWildernessCityBlock block)
    {
        var culture = CultureInfo.InvariantCulture;
        var slot = block.Block.Slot;
        properties.Add(DaggerfallWorldInspection.Property("Block", slot.EntryName ?? slot.Name ?? "(no name)"));
        properties.Add(DaggerfallWorldInspection.Property("Slot", string.Create(culture,
            $"{slot.Slot}: column {slot.Column} (0 west), row {slot.Row} (0 south)")));
        properties.Add(DaggerfallWorldInspection.Property("Height", block.OnPlateau
            ? string.Create(culture,
                $"{block.GroundUnits} block units, the plateau's level (A4: FALL.EXE's height at every point it queries for a retail block's content, all on whole plateau quads: measured, package receipt p01)")
            : string.Create(culture,
                $"{block.GroundUnits} block units, the terrain under the block's center (no plateau: approximation A13)")));
        properties.Add(DaggerfallWorldInspection.Property("Objects only",
            "the block's models and flats; the terrain carries its stamped ground and scenery (sub_88551)"));
        properties.Add(DaggerfallWorldInspection.Property("Scene reader", string.Create(culture,
            $"{DaggerfallRmbSceneFormat.FormatId}, the block read alone and objects only, keyed {block.ModelKey}")));
        properties.Add(DaggerfallWorldInspection.Property("Climate", level.Climate.Describe()));
    }

    private static void AddPixel(List<KeyValuePair<string, string>> properties, DaggerfallWildernessLevel level, int slot)
    {
        properties.Add(DaggerfallWorldInspection.Property("Pixel", PixelLine(level, slot)));
        var position = level.Arrival.Order.Order.ToList().FindIndex(pair => pair.Slot == slot);
        properties.Add(DaggerfallWorldInspection.Property("Built", string.Create(CultureInfo.InvariantCulture,
            $"{position + 1} of 4 by the full reload{(position == 0 ? " (the arrival pixel)" : string.Empty)}")));
        var pass = level.Arrival.Passes.FirstOrDefault(candidate => candidate.Slot == slot);
        if (pass is not null)
        {
            properties.Add(DaggerfallWorldInspection.Property("Location pass", PassLine(pass)));
        }
    }

    private static string PixelLine(DaggerfallWildernessLevel level, int slot)
    {
        var pixel = level.Maps.Resident[slot];
        var (column, row) = level.PixelOf(slot);
        var record = level.Woods.ReadRecord(pixel);
        return string.Create(CultureInfo.InvariantCulture,
            $"pixel ({column}, {row}), index {pixel}: WOODS.WLD seed {record.Seed}, threshold set {record.ThresholdSetIndex}, amplitude {record.Amplitude}, bias {record.Bias}");
    }

    private static string PassLine(DaggerfallTerrainSlotPass pass)
    {
        var culture = CultureInfo.InvariantCulture;
        string found;
        if (pass.Plateau is { } plateau)
        {
            found = "found " + plateau.Location.Name + ", " + Flattening(plateau);
        }
        else if (pass.SearchReadPastEnd)
        {
            found = "no location (the search read one entry past the table, A12)";
        }
        else
        {
            found = "no location";
        }

        return string.Create(culture, $"slot {pass.Slot}: {found}, {pass.Sprites} sprite(s)");
    }

    private static string Flattening(DaggerfallTerrainPlateau plateau)
    {
        return plateau.IsFlattened
            ? string.Create(CultureInfo.InvariantCulture, $"flattened to level {plateau.Level}")
            : "not flattened";
    }

    private static string Plateau(DaggerfallWildernessLevel level, int slot)
    {
        var pass = level.Arrival.Passes.FirstOrDefault(candidate => candidate.Slot == slot);
        return pass?.Plateau is { } plateau ? Describe(plateau) : "no flattened rectangle";
    }

    private static string Describe(DaggerfallTerrainPlateau plateau)
    {
        var culture = CultureInfo.InvariantCulture;
        return plateau.IsFlattened
            ? string.Create(culture,
                $"{plateau.Location.Name}: slot {plateau.Slot}, columns {plateau.Column} to {plateau.Column + plateau.Width - 1}, rows {plateau.Row} to {plateau.Row + plateau.Height - 1} ({plateau.Width} x {plateau.Height}, variant {plateau.Variant}), level {plateau.Level} = {plateau.LevelUnits} units (floor of the border mean + 1, sub_88281)")
            : plateau.Location.Name + ": " + plateau.RefusedReason;
    }
}
