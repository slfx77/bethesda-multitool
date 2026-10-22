using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>The markers and block outlines of one Daggerfall exterior map, by layer.</summary>
/// <param name="Blocks">One marker per slot, at its block's center.</param>
/// <param name="Outlines">One rectangle per slot, the block's square.</param>
/// <param name="Buildings">One marker per sub-block of every resolved block, at its slot.</param>
internal sealed record DaggerfallExteriorMarkerSet(
    IReadOnlyList<MapMarker> Blocks,
    IReadOnlyList<MapShape> Outlines,
    IReadOnlyList<MapMarker> Buildings);

/// <summary>
///     Turns a loaded exterior's slots and their blocks' sub-blocks into structured map markers
///     (<see cref="DaggerfallExteriorLegend" />) at FALL.EXE's positions (<see cref="DaggerfallExteriorFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Blocks.</b> Every slot: its 4,096-unit square and a marker at its center labeled with the block's name, in the
///         missing-block category when BLOCKS.BSA does not resolve it.
///     </para>
///     <para>
///         <b>Buildings.</b> Every sub-block of a resolved block at (X0 + slot.x, Z0 - slot.z) (sub_1E854, RE-26), in the
///         town automap color class the game draws at the sub-block's origin, else the class of the building type the
///         block's own FLD header states for that sub-block (<see cref="DaggerfallExteriorLegend.MarkerCategory" />: shops
///         and services, guilds and temples, taverns, houses and the palace), labeled with that type and quality; the map's
///         legend colors the classes with PAL.RAW's entries where the game shows them
///         (<see cref="DaggerfallExteriorLegend.Create" />). MAPS.BSA's own building records are not paired with
///         sub-blocks: FALL.EXE checks a sub-block against the record a word of its in-memory object indexes
///         (0x1EDF8..0x1EE36), a word whose source RE-30 did not read, and the obvious sequential pairing is refuted
///         (<see cref="BuildingPairing" />).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorMarkers
{
    /// <summary>Why a sub-block names no MAPS.BSA building record here (measured, receipt <c>exterior_census.json</c>).</summary>
    public const string BuildingPairing =
        "not paired: FALL.EXE checks each sub-block against the MAPS.BSA record a word of its in-memory object indexes " +
        "(0x1EDF8..0x1EE36), whose source was not read; pairing them in slot order then sub-block order is refuted (the " +
        "counts agree on 11,518 of 15,251 locations, and the RMB entry's dword at +20 is 0 on all 6,526 entries of the " +
        "referenced blocks, so it matches MAPS.BSA's on 0 of 328,475 pairs)";

    /// <summary>Builds every marker of a level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The markers by layer.</returns>
    public static DaggerfallExteriorMarkerSet Build(DaggerfallExteriorLevel level, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        var blocks = new List<MapMarker>(level.Blocks.Count);
        var outlines = new List<MapShape>(level.Blocks.Count);
        var buildings = new List<MapMarker>();
        foreach (var block in level.Blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slot = block.Slot;
            var bounds = DaggerfallExteriorFrame.BlockBounds(slot.Column, slot.Row);
            var category = block.IsResolved ? DaggerfallExteriorLegend.Block : DaggerfallExteriorLegend.MissingBlock;
            blocks.Add(new MapMarker(DaggerfallExteriorLegend.Element(category, slot.Slot, 0), bounds.Center,
                BlockLabel(block), category));
            outlines.Add(Outline(bounds, category));
            if (block.Block is not { } parsed)
            {
                continue;
            }

            foreach (var sub in parsed.Block.SubRecords)
            {
                var building = parsed.Block.Buildings[sub.Index];
                var kind = DaggerfallExteriorLegend.MarkerCategory(building.BuildingType,
                    DaggerfallExteriorLegend.OriginCode(parsed.Block, sub));
                buildings.Add(new MapMarker(DaggerfallExteriorLegend.Element(kind, slot.Slot, sub.Index),
                    DaggerfallExteriorFrame.SubBlockPoint(slot.Column, slot.Row, sub.XPos, sub.ZPos),
                    BuildingLabel(building), kind));
            }
        }

        return new DaggerfallExteriorMarkerSet(blocks, outlines, buildings);
    }

    /// <summary>A slot's label: its block's name, and whether BLOCKS.BSA resolves it.</summary>
    /// <param name="block">The slot's block.</param>
    /// <returns>The label.</returns>
    public static string BlockLabel(DaggerfallExteriorBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var name = block.Slot.EntryName ?? block.Slot.Name ?? "(no name)";
        return block.IsResolved ? name : name + " (not found)";
    }

    /// <summary>A building's label: its type and quality as the block's record states them.</summary>
    /// <param name="building">The block's building entry for the sub-block.</param>
    /// <returns>The label.</returns>
    public static string BuildingLabel(DaggerfallBuilding building)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{TypeLabel(building.BuildingType)}, quality {building.Quality}");
    }

    /// <summary>A building type's name as the parser's enum spells it, or its value when the enum does not name it.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    public static string TypeLabel(DaggerfallBuildingType type)
    {
        return Enum.IsDefined(type)
            ? type.ToString()
            : string.Create(CultureInfo.InvariantCulture, $"Building type 0x{(byte)type:X2}");
    }

    /// <summary>A block's square, stroked in its category's color with a faint fill.</summary>
    private static MapShape Outline(MapRectangle bounds, int category)
    {
        var color = DaggerfallExteriorLegend.BlockColor(category);
        return new MapShape(MapShapeKind.Rectangle,
            [new MapPoint(bounds.X, bounds.Y), new MapPoint(bounds.X + bounds.Width, bounds.Y + bounds.Height)],
            color with { W = 0.9f }, DaggerfallExteriorLegend.BlockFill(category), 1.5f);
    }
}
