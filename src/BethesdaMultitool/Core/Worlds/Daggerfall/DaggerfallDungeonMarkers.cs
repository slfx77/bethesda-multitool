using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>The markers and block outlines of one Daggerfall dungeon map, by layer.</summary>
/// <param name="Blocks">One marker per used slot, at its block's center.</param>
/// <param name="Outlines">One rectangle per used slot, the block's square.</param>
/// <param name="Objects">Models, flats, editor flats, lights, objects FALL.EXE never loads and models it deletes.</param>
/// <param name="Start">The start markers (one on every retail dungeon).</param>
internal sealed record DaggerfallDungeonMarkerSet(
    IReadOnlyList<MapMarker> Blocks,
    IReadOnlyList<MapShape> Outlines,
    IReadOnlyList<MapMarker> Objects,
    IReadOnlyList<MapMarker> Start);

/// <summary>
///     Turns a loaded dungeon's block table and its blocks' objects into structured map markers
///     (<see cref="DaggerfallDungeonLegend" />) at the positions the dungeon scene reader places them
///     (<see cref="DaggerfallWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>What is placed.</b> Every used slot: its block's square and a marker at its center, in the start-block category
///         when MAPS.BSA's start flag is set; and every object of a slot whose block resolves, in list order then chain order
///         (the scene's object ordinals), at its stored X and Z offset by the slot's grid cell. An object in an object list
///         FALL.EXE never loads (<see cref="DaggerfallSceneBlock.IsLoaded" />) is placed in its own category, off by default,
///         and so is a model FALL.EXE creates and deletes again because its block sits off the grid origin
///         (<see cref="DaggerfallScenePlacedBlock.IsDeleted" />), which the 3D scene does not draw by default either.
///     </para>
///     <para>
///         <b>The start marker.</b> TEXTURE.199 record 10 in the start slot's block: FALL.EXE creates it only in the dungeon's
///         start block (RE-26, 0x3651F..0x3657E, read from code), and every retail dungeon has exactly one in the start
///         block's loaded lists (4,232 of 4,232, 144 distinct start blocks with one each;
///         <c>receipts/dagger_start_markers.json</c>). A record-10 flat in any other block is an editor flat the game does not
///         create, and is placed with the other editor flats.
///     </para>
///     <para>
///         Models carry no footprint: their extents live in their ARCH3D meshes, which the map does not read.
///     </para>
/// </remarks>
internal static class DaggerfallDungeonMarkers
{
    /// <summary>The TEXTURE.199 record FALL.EXE creates as the start marker (RE-26).</summary>
    public const int StartMarkerRecord = 10;

    /// <summary>Builds every marker of a level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The markers by layer.</returns>
    public static DaggerfallDungeonMarkerSet Build(DaggerfallDungeonLevel level, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        var blocks = new List<MapMarker>(level.Blocks.Slots.Count);
        var outlines = new List<MapShape>(level.Blocks.Slots.Count);
        var objects = new List<MapMarker>();
        var start = new List<MapMarker>(1);
        foreach (var slot in level.Blocks.Slots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cell = slot.Cell;
            var bounds = DaggerfallWorldFrame.BlockBounds(cell.X, cell.Z);
            var category = cell.IsStartingBlock ? DaggerfallDungeonLegend.StartBlock : DaggerfallDungeonLegend.Block;
            var block = DaggerfallDungeonLevel.BlockOf(slot);
            blocks.Add(new MapMarker(DaggerfallDungeonLegend.Element(category, slot.Slot, 0), bounds.Center,
                BlockLabel(slot), category));
            outlines.Add(Outline(bounds, category, block is not null));
            if (block is null)
            {
                continue;
            }

            var placed = new DaggerfallScenePlacedBlock(slot.Slot, block, cell.X, cell.Z);
            foreach (var entry in block.Objects)
            {
                var kind = Category(placed, entry, cell.IsStartingBlock);
                var marker = new MapMarker(DaggerfallDungeonLegend.Element(kind, slot.Slot, entry.Ordinal),
                    DaggerfallWorldFrame.DungeonPoint(entry.Object.XPos, entry.Object.ZPos, cell.X, cell.Z),
                    ObjectLabel(block, entry, kind), kind);
                if (kind == DaggerfallDungeonLegend.StartMarker)
                {
                    start.Add(marker);
                }
                else
                {
                    objects.Add(marker);
                }
            }
        }

        return new DaggerfallDungeonMarkerSet(blocks, outlines, objects, start);
    }

    /// <summary>
    ///     The legend category of an object of a placed block: <see cref="DaggerfallDungeonLegend.Deleted" /> for a model
    ///     FALL.EXE deletes off the grid origin (<see cref="DaggerfallScenePlacedBlock.IsDeleted" />), else the block's own
    ///     category (<see cref="Category(DaggerfallSceneBlock, DaggerfallSceneObject, bool)" />).
    /// </summary>
    /// <param name="placed">The object's block as its slot places it.</param>
    /// <param name="entry">The object.</param>
    /// <param name="startBlock">Whether the block sits in the start slot.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(DaggerfallScenePlacedBlock placed, DaggerfallSceneObject entry, bool startBlock)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(entry);
        return placed.IsDeleted(entry) ? DaggerfallDungeonLegend.Deleted : Category(placed.Block, entry, startBlock);
    }

    /// <summary>
    ///     The legend category of an object wherever its block sits (see the type remarks); the grid deletion needs the
    ///     slot's cell (<see cref="Category(DaggerfallScenePlacedBlock, DaggerfallSceneObject, bool)" />).
    /// </summary>
    /// <param name="block">The object's block.</param>
    /// <param name="entry">The object.</param>
    /// <param name="startBlock">Whether the block sits in the start slot.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(DaggerfallSceneBlock block, DaggerfallSceneObject entry, bool startBlock)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(entry);
        if (!block.IsLoaded(entry))
        {
            return DaggerfallDungeonLegend.Unloaded;
        }

        var value = entry.Object;
        if (value.Model is { } model)
        {
            return model.Action is null ? DaggerfallDungeonLegend.Model : DaggerfallDungeonLegend.ActionModel;
        }

        if (value.Flat is not { } flat)
        {
            return DaggerfallDungeonLegend.Light;
        }

        if (flat.TextureArchive != DaggerfallSceneFlats.EditorArchive)
        {
            return DaggerfallDungeonLegend.Flat;
        }

        return startBlock && flat.TextureRecord == StartMarkerRecord
            ? DaggerfallDungeonLegend.StartMarker
            : DaggerfallDungeonLegend.EditorFlat;
    }

    /// <summary>A slot's label: its block name, whether it is the start, and whether it resolves.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The label.</returns>
    public static string BlockLabel(DaggerfallSceneDungeonSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var name = slot.Name ?? "(no block family)";
        var start = slot.Cell.IsStartingBlock ? " (start)" : string.Empty;
        var resolved = slot.Resolution is { IsResolved: true } ? string.Empty : " (not found)";
        return name + start + resolved;
    }

    /// <summary>An object's label: the model's ARCH3D id and description, the flat's texture, or the light's radius.</summary>
    /// <param name="block">The object's block.</param>
    /// <param name="entry">The object.</param>
    /// <param name="category">The object's legend ordinal.</param>
    /// <returns>The label.</returns>
    public static string ObjectLabel(DaggerfallSceneBlock block, DaggerfallSceneObject entry, int category)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(entry);
        var value = entry.Object;
        string label;
        if (value.Model is { } model)
        {
            label = ModelLabel(block, model);
        }
        else if (value.Flat is { } flat)
        {
            label = category == DaggerfallDungeonLegend.StartMarker
                ? "Start marker"
                : TextureLabel(flat.TextureArchive, flat.TextureRecord);
        }
        else
        {
            label = string.Create(CultureInfo.InvariantCulture, $"Light, radius {value.Light?.Radius ?? 0}");
        }

        return category switch
        {
            DaggerfallDungeonLegend.Unloaded => "Not loaded: " + label,
            DaggerfallDungeonLegend.Deleted => "Deleted off the grid origin: " + label,
            _ => label
        };
    }

    /// <summary>A flat texture as TEXTURE.nnn and record.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <returns>The label.</returns>
    public static string TextureLabel(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3} record {record}");
    }

    /// <summary>A model's ARCH3D id with its reference slot's description, or its slot when no id resolves.</summary>
    private static string ModelLabel(DaggerfallSceneBlock block, DaggerfallRdbModelResource model)
    {
        if (block.ModelId(model, out _) is not { } id)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Model slot {model.ModelIndex} (no ARCH3D id)");
        }

        var description = block.Block.ModelReferences[model.ModelIndex].Description;
        return description.Length == 0
            ? string.Create(CultureInfo.InvariantCulture, $"Model {id}")
            : string.Create(CultureInfo.InvariantCulture, $"Model {id} ({description})");
    }

    /// <summary>A block's square, stroked in its category's color and filled faintly (fainter when it does not resolve).</summary>
    private static MapShape Outline(MapRectangle bounds, int category, bool resolved)
    {
        var color = DaggerfallDungeonLegend.Legend.Categories[category].Color;
        var fill = color with { W = resolved ? 0.14f : 0.05f };
        return new MapShape(MapShapeKind.Rectangle,
            [new MapPoint(bounds.X, bounds.Y), new MapPoint(bounds.X + bounds.Width, bounds.Y + bounds.Height)],
            color with { W = 0.9f }, fill, 1.5f);
    }
}
