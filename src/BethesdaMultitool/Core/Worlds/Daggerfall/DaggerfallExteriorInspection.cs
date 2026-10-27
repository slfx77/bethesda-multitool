using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     What the world viewer's Inspection panel shows for a Daggerfall exterior's map markers and scene instances (slice
///     S6, exteriors).
/// </summary>
/// <remarks>
///     <para>
///         <b>Block markers and block instances.</b> Read back from the loaded exterior through the identity's slot: the
///         block's name, its slot and grid place, the MAPS.BSA bytes and how FALL.EXE's namer turns them into the name
///         (<see cref="DaggerfallRmbBlockName" />), the block's placement origin in the engine's units, its contents or
///         why it does not resolve, and what the game's town automap draws of it by color, the key to the map's game automap
///         layer (<see cref="DaggerfallExteriorAutomap.DescribeGameColors" />). A block instance also shows the scene's
///         Background line: the exterior's sky as FALL.EXE draws it and from which state, or why the viewer's clear color
///         shows (<see cref="DaggerfallWorldSky.Describe" />).
///     </para>
///     <para>
///         <b>Building markers.</b> The sub-block's block, index and stored slot, its yaw, the building entry its block
///         states for it (type, the town automap color class the marker takes from the code drawn at the sub-block's origin
///         or from the type, and why the map draws that class in BMT's hue where it does, quality, faction, name seed;
///         <see cref="DaggerfallExteriorLegend.DescribeClass" />), its exterior and interior model counts, and why no
///         MAPS.BSA building record is paired with it (<see cref="DaggerfallExteriorMarkers.BuildingPairing" />).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorInspection
{
    /// <summary>The category a block instance is described under.</summary>
    public const string BlockInstanceCategory = "Exterior block";

    /// <summary>A map marker's details (see the type remarks).</summary>
    /// <param name="level">The exterior the map was built from.</param>
    /// <param name="document">The map document holding the marker.</param>
    /// <param name="marker">The marker.</param>
    /// <param name="classColorsReason">
    ///     Why the map draws the building classes in BMT's hues (<see cref="DaggerfallExteriorMapResult.ClassColorsReason" />),
    ///     or null when it draws PAL.RAW's entries.
    /// </param>
    /// <returns>The details.</returns>
    public static MapInspectionDetails DescribeMarker(DaggerfallExteriorLevel level, MapDocument document,
        MapMarker marker, string? classColorsReason)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(document);
        var properties = new List<KeyValuePair<string, string>>(16);
        var category = DaggerfallWorldInspection.CategoryLabel(document, marker);
        if (category is not null)
        {
            properties.Add(DaggerfallWorldInspection.Property("Category", category));
        }

        if (DaggerfallExteriorLegend.TryDecode(marker.Id, out var kind, out var slotIndex, out var ordinal) &&
            slotIndex < level.Blocks.Count)
        {
            var block = level.Blocks[slotIndex];
            if (kind is DaggerfallExteriorLegend.Block or DaggerfallExteriorLegend.MissingBlock)
            {
                AddBlock(properties, level, block);
            }
            else if (block.Block is { } parsed && ordinal < parsed.Block.SubRecords.Count)
            {
                AddBuilding(properties, block, parsed, parsed.Block.SubRecords[ordinal], kind, classColorsReason);
            }
        }

        var (x, z) = DaggerfallExteriorFrame.EnginePosition(level.Layout, marker.Position);
        properties.Add(DaggerfallWorldInspection.Property("Map position (x, y)",
            DaggerfallWorldInspection.Number(marker.Position.X) + ", " + DaggerfallWorldInspection.Number(marker.Position.Y)));
        properties.Add(DaggerfallWorldInspection.Property("Engine position (X, Z)",
            DaggerfallWorldInspection.Number(x) + ", " + DaggerfallWorldInspection.Number(z) + " (+X east, +Z north)"));
        properties.Add(DaggerfallWorldInspection.Property("Element ID", DaggerfallWorldInspection.ElementId(marker.Id)));
        return new MapInspectionDetails(marker.Label.Length > 0 ? marker.Label : category ?? "Marker", properties);
    }

    /// <summary>A scene instance's details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The block's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, DaggerfallExteriorSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        var level = scene.Level;
        if (!DaggerfallExteriorLegend.TryDecode(elementId, out var kind, out var slotIndex, out var ordinal) ||
            kind != DaggerfallExteriorLegend.Block || ordinal != 0 || slotIndex >= level.Blocks.Count ||
            level.Blocks[slotIndex] is not { IsResolved: true } block)
        {
            return null;
        }

        var properties = new List<KeyValuePair<string, string>>(12)
        {
            DaggerfallWorldInspection.Property("Category", BlockInstanceCategory)
        };
        AddBlock(properties, level, block);
        properties.Add(DaggerfallWorldInspection.Property("Scene reader", string.Create(CultureInfo.InvariantCulture,
            $"{DaggerfallRmbSceneFormat.FormatId}, the block read alone, placed at 256 x ({DaggerfallExteriorFrame.BlockSide * block.Slot.Column}, 0, {-DaggerfallExteriorFrame.BlockSide * block.Slot.Row}) document units")));
        properties.Add(DaggerfallWorldInspection.Property("Ground and scenery",
            level.Climate.Describe() + " (" + level.ClimateSource + ")"));
        properties.Add(DaggerfallWorldInspection.Property(DaggerfallWorldSky.PropertyName,
            DaggerfallWorldSky.Describe(scene)));
        properties.Add(DaggerfallWorldInspection.Property("Opens at", scene.Start.Describe()));
        properties.Add(DaggerfallWorldInspection.Property("Element ID", DaggerfallWorldInspection.ElementId(elementId)));
        return new MapInspectionDetails(entry.Label + ": " + level.Location.Name + ", " + block.Slot.EntryName,
            properties);
    }

    /// <summary>How FALL.EXE's namer builds a slot's name from its bytes (<see cref="DaggerfallRmbBlockName" />).</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="letter">The location's exterior byte +46.</param>
    /// <returns>The explanation, or the refusal.</returns>
    public static string NameRule(DaggerfallExteriorSlot slot, byte letter)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (DaggerfallRmbBlockName.Refusal(slot.BlockIndex, slot.BlockCharacter, letter) is { } refusal)
        {
            return refusal;
        }

        var culture = CultureInfo.InvariantCulture;
        var character = slot.BlockCharacter;
        var fifth = (character & DaggerfallRmbBlockName.LetterBit) != 0
            ? string.Create(culture, $"'{(char)letter}' (character bit 4 set: the location's exterior byte +46)")
            : string.Create(culture, $"'{DaggerfallRmbBlockName.DefaultLetter}' (character bit 4 clear)");
        var size = DaggerfallRmbBlockName.SizeIndex(character);
        var digits = DaggerfallRmbBlockName.IsTemple(slot.BlockIndex)
            ? string.Create(culture,
                $"'{(char)('A' + (character & 0xF))}' and the number's first digit (the temple rule, index {slot.BlockIndex})")
            : "the number as two digits (0 and the digit below 10, else its first two)";
        return string.Create(culture,
            $"{DaggerfallRmbBlockName.Prefixes[slot.BlockIndex]} (index {slot.BlockIndex}), then {fifth}, then '{DaggerfallRmbBlockName.SizeLetters[size]}' (size {size} = (character >> 5) & 3), then {digits}");
    }

    private static void AddBlock(List<KeyValuePair<string, string>> properties, DaggerfallExteriorLevel level,
        DaggerfallExteriorBlock block)
    {
        var layout = level.Layout;
        var slot = block.Slot;
        var culture = CultureInfo.InvariantCulture;
        properties.Add(DaggerfallWorldInspection.Property("Block", slot.EntryName ?? slot.Name ?? "(no name)"));
        properties.Add(DaggerfallWorldInspection.Property("Slot", string.Create(culture,
            $"{slot.Slot} of {layout.Width} x {layout.Height}: column {slot.Column} (0 west), row {slot.Row} (0 south)")));
        properties.Add(DaggerfallWorldInspection.Property("MAPS.BSA bytes", string.Create(culture,
            $"index {slot.BlockIndex}, number {slot.BlockNumber}, character 0x{slot.BlockCharacter:X2}; exterior byte +46 0x{layout.Letter:X2}")));
        properties.Add(DaggerfallWorldInspection.Property("Name rule", NameRule(slot, layout.Letter)));
        var (originX, originZ) = layout.BlockOrigin(slot.Column, slot.Row);
        properties.Add(DaggerfallWorldInspection.Property("Origin (X0, Z0)", string.Create(culture,
            $"{originX}, {originZ} (the block's north-west corner, where FALL.EXE places its contents)")));
        if (block.Block is { } parsed)
        {
            var rmb = parsed.Block;
            var exterior = rmb.SubRecords.Sum(static sub => sub.Exterior.Models.Count);
            properties.Add(DaggerfallWorldInspection.Property("Contents", string.Create(culture,
                $"{rmb.SubRecords.Count} sub-block(s) with {exterior} exterior model(s); {rmb.Misc3dObjects.Count} block model(s); {rmb.MiscFlats.Count} block flat(s)")));
        }
        else
        {
            properties.Add(DaggerfallWorldInspection.Property("Resolution", block.Reason ?? "not read"));
        }

        properties.Add(DaggerfallWorldInspection.Property("Automap (game colors)",
            DaggerfallExteriorAutomap.DescribeGameColors(level, block)));
    }

    private static void AddBuilding(List<KeyValuePair<string, string>> properties, DaggerfallExteriorBlock block,
        DaggerfallRmbSceneBlock parsed, DaggerfallRmbSubRecord sub, int category, string? classColorsReason)
    {
        var culture = CultureInfo.InvariantCulture;
        var slot = block.Slot;
        var building = parsed.Block.Buildings[sub.Index];
        properties.Add(DaggerfallWorldInspection.Property("Block", string.Create(culture,
            $"{slot.EntryName} (slot {slot.Slot}, column {slot.Column}, row {slot.Row})")));
        properties.Add(DaggerfallWorldInspection.Property("Sub-block", string.Create(culture,
            $"{sub.Index} of {parsed.Block.SubRecords.Count}, stored at ({sub.XPos}, {sub.ZPos}), placed at (X0 + x, Z0 - z)")));
        properties.Add(DaggerfallWorldInspection.Property("Yaw", string.Create(culture,
            $"{sub.YRotation} (2,048 a turn)")));
        properties.Add(DaggerfallWorldInspection.Property("Building type",
            DaggerfallExteriorMarkers.TypeLabel(building.BuildingType)));
        var classText = DaggerfallExteriorLegend.DescribeClass(building.BuildingType,
            DaggerfallExteriorLegend.OriginCode(parsed.Block, sub));
        properties.Add(DaggerfallWorldInspection.Property("Town automap class",
            classColorsReason is not null && DaggerfallExteriorLegend.ClassPaletteIndex(category) is not null
                ? classText + "; drawn here in BMT's hue (" + classColorsReason + ")"
                : classText));
        properties.Add(DaggerfallWorldInspection.Property("Quality", building.Quality.ToString(culture)));
        properties.Add(DaggerfallWorldInspection.Property("Faction", building.FactionId.ToString(culture)));
        properties.Add(DaggerfallWorldInspection.Property("Name seed", building.NameSeed.ToString(culture)));
        properties.Add(DaggerfallWorldInspection.Property("Models", string.Create(culture,
            $"{sub.Exterior.Models.Count} exterior, {sub.Interior.Models.Count} interior (the interior is not drawn)")));
        properties.Add(DaggerfallWorldInspection.Property("MAPS.BSA building", DaggerfallExteriorMarkers.BuildingPairing));
    }
}
