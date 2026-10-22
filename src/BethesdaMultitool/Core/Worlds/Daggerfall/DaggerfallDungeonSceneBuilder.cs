using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>Which rule chose a dungeon's start (<see cref="DaggerfallDungeonSceneBuilder.Start" />).</summary>
internal enum DaggerfallDungeonStartKind
{
    /// <summary>TEXTURE.199 record 10 in the start slot's block, the marker FALL.EXE creates there.</summary>
    StartMarker,

    /// <summary>The center of the start slot's block (else the first slot's) at block height 0.</summary>
    BlockCenter
}

/// <summary>Where a dungeon's scene opens: the rule, the slot and object, the map point and the height.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="Slot">The block-table slot, or -1 when the dungeon has none.</param>
/// <param name="Ordinal">The object's ordinal in its block, or -1 for a block center.</param>
/// <param name="Position">The map point (block units).</param>
/// <param name="Height">The height in block units, positive up.</param>
internal readonly record struct DaggerfallDungeonStart(DaggerfallDungeonStartKind Kind, int Slot, int Ordinal,
    MapPoint Position, double Height)
{
    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        return Kind == DaggerfallDungeonStartKind.StartMarker
            ? string.Create(CultureInfo.InvariantCulture,
                $"the start marker (TEXTURE.199 record 10, object {Ordinal} of slot {Slot}'s block)")
            : string.Create(CultureInfo.InvariantCulture,
                $"the center of slot {Slot}'s block (no start marker resolves)");
    }
}

/// <summary>A dungeon's scene, the level it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record DaggerfallDungeonSceneResult(WorldSceneDocument Document, DaggerfallDungeonLevel Level,
    DaggerfallDungeonStart Start);

/// <summary>
///     Builds the scene document of one Daggerfall dungeon: its frame (shared with its map), one instance of the dungeon's
///     composed geometry, the start pose and FALL.EXE's frame clear. The geometry is the <c>ModelDocument</c> the dungeon
///     scene reader composes (<c>bmt.daggerfall.dungeon</c>, owner ruling D2: every model and flat of every block of the
///     grid, textured, the flats as the engine's billboards, the TEXTURE.199 editor flats as marker rows drawn as nothing,
///     B5), which the content provider loads by the instance's model key, the dungeon's identity, when a view first needs
///     it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="DaggerfallWorldFrame" />: the reader's document frame (native units under
///         Q = diag(1, -1, -1), +Y up), so the one instance is placed with the identity transform. Units: the reader's own,
///         <see cref="DaggerfallSceneUnits.Units" /> (1/10,240 m per native unit, Assumed, RE-2).
///     </para>
///     <para>
///         <b>Start.</b> The start marker, TEXTURE.199 record 10 in the start slot's block (FALL.EXE creates it only there,
///         RE-26; one on every retail dungeon, measured); else, a presentation fallback no retail dungeon reaches, the center
///         of the start slot's block (of the first slot's when no slot carries the start flag) at block height 0. The eye
///         opens at the marker's stored point, which FALL.EXE lifts into the sprite's center (RE-26 section 5): where the
///         player's feet stand relative to the marker is not established, so no eye height is added, and the marker stands in
///         the open room the player starts in. The marker has no heading, so the camera faces the map's top (native +z), a
///         presentation default.
///     </para>
///     <para>
///         <b>Walk.</b> No document collision: no walk rule of FALL.EXE has been read, so the shared presenter walks on the
///         shown geometry. <c>MotionOptions</c> stays null and the shared defaults apply at the reader's units (the World
///         tab's 1.6 m eye, about 64 block units at the Assumed 0.025 m a block unit); RE-26 records the engine's camera eye
///         at the player's Y minus 72 or 35 block units (0x10B59..0x10B85) only as support for an inference, so it is not
///         applied.
///     </para>
///     <para>
///         <b>Bounds.</b> Every block square and every object position the map places, widened by half a block (1,024 block
///         units) on every side, since positions are origins, not extents: approximate, for framing and the far plane only.
///     </para>
///     <para>
///         Not placed in the document: lights stay native rows of the model (the reader keeps them until Shared's
///         SceneLight), and the map's markers have no 3D element of their own (gap G2).
///     </para>
///     <para>
///         <b>Unloaded models</b> (owner ruling 2026-10-14): the geometry's default-off <see cref="EditorLayerSet" /> holds
///         the models FALL.EXE never loads (lists outside load_dungeon_block's walk) or deletes off the grid origin (the
///         70300 slots); the adapter opens the scene with it off, and the viewer's Layers settings show them.
///     </para>
///     <para>
///         <b>Background</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 2). The document's screen
///         background is FALL.EXE's frame clear (<see cref="FrameClear" />): in a building or a dungeon sub_50C23 stores
///         palette index <see cref="ClearIndex" /> (0xDF) by day or night, the main loop copies it to [0x12B504]
///         (0x10232..0x10237), and the span renderer fills every pixel no span covers with it (sub_12A98B, mode 0, which
///         sub_10B11 passes for every view but an exterior's; emulated: modes 0 and 1 fill every gap pixel, modes 2 and 3
///         none). The color is that entry of PAL.RAW, the palette FALL.EXE loads at 0x4FEC7 (that play never rewrites
///         entry 0xDF is Inferred from <see cref="DaggerfallPalRaw" />'s note that it rewrites entries 1 to 31 and 255),
///         promoted as every BMT palette is (bit replication, Assumed): (12, 12, 12) on retail, where ART_PAL.COL's entry
///         would give (15, 15, 15). An install without a readable PAL.RAW takes <see cref="RetailClearColor" />, retail
///         PAL.RAW's entry (the Steam and 1.0 CD files are identical), and the summary says so. Not modeled: under the
///         dungeon's water the game clears to index 0x6B, and the value is copied one frame late. Exteriors draw the sky
///         instead (mode 2 fills nothing) and keep the viewer's clear until the sky is modeled.
///     </para>
/// </remarks>
internal static class DaggerfallDungeonSceneBuilder
{
    /// <summary>Block units the bounds extend past every block and object position.</summary>
    public const double BoundsMargin = 1024;

    /// <summary>The palette index FALL.EXE fills a dungeon's uncovered pixels with (sub_50C23): 0xDF.</summary>
    public const byte ClearIndex = 0xDF;

    /// <summary>
    ///     The clear's color when the install holds no readable PAL.RAW: retail PAL.RAW's entry 0xDF, (3, 3, 3) promoted
    ///     by bit replication (measured on the Steam and 1.0 CD files, which are identical).
    /// </summary>
    public static readonly (byte Red, byte Green, byte Blue) RetailClearColor = (12, 12, 12);

    /// <summary>
    ///     The geometry's default-off layer set that holds the models FALL.EXE never loads or deletes off the grid origin
    ///     (<see cref="DaggerfallSceneBlock.EditorLayerSet" />, owner ruling 2026-10-14); the Daggerfall adapter opens its
    ///     scenes with it turned off (<see cref="DaggerfallWorldDocumentSource.HiddenLayerSets" />).
    /// </summary>
    public const string EditorLayerSet = DaggerfallSceneBlock.EditorLayerSet;

    /// <summary>Builds the scene of a loaded dungeon.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <param name="frameClear">The dungeon's frame clear (<see cref="FrameClear" /> of the install's PAL.RAW).</param>
    /// <returns>The scene and its start.</returns>
    public static DaggerfallDungeonSceneResult Build(DaggerfallDungeonLevel level, IWorldSceneContentProvider content,
        ClassicSolidScreenBackground frameClear)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(frameClear);
        var start = Start(level);
        var geometry = new WorldSceneInstance(DaggerfallDungeonLegend.GeometryElement, level.Document.ModelKey,
            Matrix4x4.Identity);
        var document = new WorldSceneDocument(DaggerfallWorldFrame.DungeonCoordinates(level.Document.Id),
            DaggerfallWorldFrame.WorldUp, DaggerfallSceneUnits.Units, Bounds(level))
        {
            Instances = [geometry],
            StartPose = StartPose(start),
            Content = content,
            ScreenBackground = frameClear
        };
        return new DaggerfallDungeonSceneResult(document, level, start);
    }

    /// <summary>
    ///     A dungeon's frame clear as the document's screen background: entry <see cref="ClearIndex" /> of the install's
    ///     PAL.RAW (<see cref="DaggerfallPalRaw" />, promoted as it parses), else <see cref="RetailClearColor" /> with the
    ///     reason the install's PAL.RAW does not read (see the type remarks).
    /// </summary>
    /// <param name="palRaw">The install's PAL.RAW, or null when it holds none readable.</param>
    /// <param name="palRawReason">Why there is no PAL.RAW, or null.</param>
    /// <returns>The background.</returns>
    public static ClassicSolidScreenBackground FrameClear(Palette? palRaw, string? palRawReason)
    {
        var culture = CultureInfo.InvariantCulture;
        var (red, green, blue) = RetailClearColor;
        string source;
        if (palRaw is not null)
        {
            (red, green, blue, _) = palRaw.GetEntry(ClearIndex);
            source = string.Create(culture, $"the install's PAL.RAW entry 0x{ClearIndex:X2}");
        }
        else
        {
            source = string.Create(culture,
                $"retail PAL.RAW's entry 0x{ClearIndex:X2}, (3, 3, 3), because this install's does not read: ") +
                (palRawReason ?? "the install holds no " + DaggerfallPalRaw.FileName);
        }

        return new ClassicSolidScreenBackground(red, green, blue, string.Create(culture,
            $"({red}, {green}, {blue}), FALL.EXE's frame clear in buildings and dungeons: palette index " +
            $"0x{ClearIndex:X2} (sub_50C23, day or night), which the span renderer fills into every pixel no span " +
            $"covers (sub_12A98B, mode 0), through ") + source + "; 6-bit components promoted by bit replication " +
            "(Assumed). Not modeled: under the dungeon's water the game clears to index 0x6B");
    }

    /// <summary>Where a dungeon's scene opens (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The start.</returns>
    public static DaggerfallDungeonStart Start(DaggerfallDungeonLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var slot = level.StartSlot;
        if (slot is not null && DaggerfallDungeonLevel.BlockOf(slot) is { } block)
        {
            foreach (var entry in block.Objects)
            {
                if (DaggerfallDungeonMarkers.Category(block, entry, true) == DaggerfallDungeonLegend.StartMarker)
                {
                    var value = entry.Object;
                    return new DaggerfallDungeonStart(DaggerfallDungeonStartKind.StartMarker, slot.Slot, entry.Ordinal,
                        DaggerfallWorldFrame.DungeonPoint(value.XPos, value.ZPos, slot.Cell.X, slot.Cell.Z),
                        DaggerfallWorldFrame.Height(value.YPos));
                }
            }
        }

        slot ??= level.Blocks.Slots.Count > 0 ? level.Blocks.Slots[0] : null;
        if (slot is null)
        {
            return new DaggerfallDungeonStart(DaggerfallDungeonStartKind.BlockCenter, -1, -1,
                DaggerfallWorldFrame.BlockBounds(0, 0).Center, 0);
        }

        return new DaggerfallDungeonStart(DaggerfallDungeonStartKind.BlockCenter, slot.Slot, -1,
            DaggerfallWorldFrame.BlockBounds(slot.Cell.X, slot.Cell.Z).Center, 0);
    }

    /// <summary>The start pose: the eye at the start's point, facing the map's top (see the type remarks).</summary>
    /// <param name="start">The start.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(DaggerfallDungeonStart start)
    {
        return new CameraPose(DaggerfallWorldFrame.ToDocument(start.Position, start.Height), DaggerfallWorldFrame.MapUp,
            DaggerfallWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(DaggerfallDungeonLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var positions = new List<Vector3>();
        foreach (var slot in level.Blocks.Slots)
        {
            var square = DaggerfallWorldFrame.BlockBounds(slot.Cell.X, slot.Cell.Z);
            positions.Add(DaggerfallWorldFrame.ToDocument(new MapPoint(square.X, square.Y), 0));
            positions.Add(DaggerfallWorldFrame.ToDocument(
                new MapPoint(square.X + square.Width, square.Y + square.Height), 0));
            if (DaggerfallDungeonLevel.BlockOf(slot) is not { } block)
            {
                continue;
            }

            foreach (var entry in block.Objects)
            {
                var value = entry.Object;
                positions.Add(DaggerfallWorldFrame.ToDocument(
                    DaggerfallWorldFrame.DungeonPoint(value.XPos, value.ZPos, slot.Cell.X, slot.Cell.Z),
                    DaggerfallWorldFrame.Height(value.YPos)));
            }
        }

        var minimum = Vector3.Zero;
        var maximum = Vector3.Zero;
        if (positions.Count > 0)
        {
            minimum = positions[0];
            maximum = positions[0];
            foreach (var position in positions)
            {
                minimum = Vector3.Min(minimum, position);
                maximum = Vector3.Max(maximum, position);
            }
        }

        var margin = new Vector3((float)(BoundsMargin * DaggerfallWorldFrame.NativeUnitsPerBlockUnit));
        return new Bounds3(minimum - margin, maximum + margin);
    }
}
