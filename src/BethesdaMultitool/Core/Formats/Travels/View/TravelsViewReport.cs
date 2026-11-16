using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     The report written beside a Stormhold or Dawnstar view area: what was drawn, column by column, what the game also
///     draws into that area and the picture leaves out, the player state and the assumptions.
/// </summary>
/// <remarks>
///     <para>
///         <b>Sources.</b> The view area and its rows: TRAVELS-3D S6 1.2 and 1.4. What is drawn: S6 3, 5.1, 8 item 3 and
///         [J] 6. The column lines are the frame's own record. The layers left out, with their rectangles where the
///         specification gives them: S6 1.4 rows 4 to 11, 9.3 and Open 7. The player states: S6 3 items 1 and 2, 9.1
///         and difference 15. The assumptions: S6 1.1, 1.3, 6.2, 7.1 item 3, Open 1, 3, 4, 9 and 10, and S5 1.4 item 7.
///         Its second line says what was compared with captures of the running games and what was not (TRAVELS-3D
///         emulator/COMPARE-VIEW.md, 2026-11-15).
///     </para>
///     <para>
///         <b>Objects.</b> With a plan the report lists every object it drew, with its slot, cell and parts, and
///         every object in a slot that is not drawn, with the reason (TRAVELS-3D S6-slots-dawnstar, S6-slots-stormhold).
///         In Dawnstar the slots after a not-drawn monster are still drawn, and the report says the game may draw none
///         of them (S6-slots-dawnstar 4 step 3, not settled). The object block's header says what of the object slots was
///         compared with the running game: captures of one Dawnstar monster (emulator/COMPARE-MAP.md
///         section 3) show a figure at the middle slot's position (62, 38) and, with the monster in the cell
///         ahead, the near figure from (43, 48) down to row 155; no other slot was compared. So the second
///         line's comparison covers the walls and gates only. Without a plan (<see cref="Lines(TravelsViewFrame)" />) the lines are the wall pass's alone.
///     </para>
/// </remarks>
internal static class TravelsViewReport
{
    /// <summary>The line after Dawnstar's first not-drawn slot entry that a later slot entry follows.</summary>
    private const string StopLine =
        "- the slots after it are drawn as if the game had drawn this monster; if the game fails on its picture, it " +
        "draws none of them (S6-slots-dawnstar 4 step 3, not settled).";

    /// <summary>The entry when no object of the map stands in a drawn slot.</summary>
    private const string NoneInView =
        "- none in view: nothing the game places stands where its object slots show it from here.";

    /// <summary>The report of a frame, one line per item, in order.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The lines: 28 for Dawnstar, 27 for Stormhold.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame's facing is not 1 to 4.</exception>
    public static ImmutableArray<string> Lines(TravelsViewFrame frame)
    {
        return Build(frame, null, false);
    }

    /// <summary>The report of a frame with its objects drawn (see the type remarks).</summary>
    /// <param name="frame">The frame of the wall pass.</param>
    /// <param name="objects">The object layer drawn over it, planned for the same game, map, cell and facing.</param>
    /// <returns>
    ///     The lines: Dawnstar 28, Stormhold 29 (one more assumption line), each plus the object entries (at least
    ///     one).
    /// </returns>
    /// <exception cref="ArgumentNullException">The frame or the plan is null.</exception>
    /// <exception cref="ArgumentException">The plan is not the frame's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame's facing is not 1 to 4.</exception>
    public static ImmutableArray<string> Lines(TravelsViewFrame frame, TravelsViewObjectPlan objects)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(objects);
        if (!ReferenceEquals(frame.Game, objects.Game) || frame.ViewerMapId != objects.ViewerMapId ||
            frame.X != objects.X || frame.Y != objects.Y || frame.Facing != objects.Facing)
        {
            throw new ArgumentException(
                "The object plan was made for another game, map, cell or facing than the frame.", nameof(objects));
        }

        return Build(frame, objects, false);
    }

    /// <summary>The report of a frame drawn with <c>--no-objects</c>.</summary>
    /// <param name="frame">The frame of the wall pass.</param>
    /// <returns>The lines: 28 for each game.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame's facing is not 1 to 4.</exception>
    public static ImmutableArray<string> LinesWithoutObjects(TravelsViewFrame frame)
    {
        return Build(frame, null, true);
    }

    /// <summary>The lines of a frame: the wall pass's alone, with an object plan, or with the objects left out.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="objects">The object plan, or null.</param>
    /// <param name="left">Whether the objects were left out (--no-objects); read only without a plan.</param>
    /// <returns>The lines.</returns>
    private static ImmutableArray<string> Build(TravelsViewFrame frame, TravelsViewObjectPlan? objects, bool left)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var word = FacingWord(frame.Facing);
        var game = frame.Game;
        var id = frame.ViewerMapId;
        var dawnstar = ReferenceEquals(game, TravelsViewGame.Dawnstar);
        var lines = ImmutableArray.CreateBuilder<string>();

        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"{game.Title} map {id}, cell ({frame.X}, {frame.Y}), facing {word}: the view area of the game's screen, " +
            $"{TravelsViewTable.Width} x {TravelsViewTable.Height} pixels (x 0 to {TravelsViewTable.Width - 1}, y 0 to " +
            $"{TravelsViewTable.Height - 1})."));
        lines.Add("Drawn from a written specification of the game's code (clean room). Pictures that an independent " +
                  "implementation drew from that specification were compared with frames captured from the running " +
                  "games on 2026-11-15 at 41 positions (Dawnstar 20, Stormhold 21: the town or camp, and map 2): no " +
                  "pixel differs outside the game's overlays. Other maps and Dawnstar's side gates were not compared.");
        var gates = string.Empty;
        if (game.GatePicture is { } gatePicture)
        {
            gates = string.Create(CultureInfo.InvariantCulture,
                $" and {gatePicture} (gates, at y {TravelsViewTable.GateTop})");
        }

        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"Drawn: black, then five copies of {frame.FloorPicture} at x 0, 36, 72, 108 and 144, then ten 18-pixel " +
            $"wall columns from {game.WallPicture(id)}{gates}; every pixel is copied from the game's pictures, never " +
            $"scaled, blended or recolored."));

        foreach (var column in frame.Columns)
        {
            lines.Add(ColumnLine(frame, column));
        }

        if (objects is not null)
        {
            lines.AddRange(ObjectLines(objects));
        }
        else if (left)
        {
            lines.Add("Objects: not drawn (--no-objects); the game draws its monsters, chests and people into this " +
                      "area.");
        }

        lines.Add("Not drawn here; the game draws these into this area afterwards (mask them before comparing with a " +
                  "capture):");
        if (objects is not null)
        {
            if (dawnstar)
            {
                lines.Add("- bags, which the game makes only while it runs (none exists at the start);");
            }
            else
            {
                lines.Add("- bags and crystals, which the game makes only while it runs (none exists at the start);");
            }
        }
        else if (left)
        {
            if (dawnstar)
            {
                lines.Add("- monsters, chests and people in view, and the person ahead (left out: --no-objects);");
            }
            else
            {
                lines.Add("- floor objects, a person ahead and monsters in view (left out: --no-objects);");
            }
        }
        else if (dawnstar)
        {
            lines.Add("- objects and monsters in view, anywhere in the view (not specified yet);");
            lines.Add("- a further layer the game draws in some states (not specified yet);");
        }
        else
        {
            lines.Add("- floor objects, a person ahead and monsters in view, anywhere in the view (not specified yet);");
        }

        lines.Add("- three status bars: filled yellow rectangles 40 x 7 at (5, 130), (5, 138) and (5, 146), each with a " +
                  "red, green or blue bar 5 rows tall from (6, 131), (6, 139) and (6, 147);");
        lines.Add("- the message box while a message shows: a rounded rectangle 75 x 35 at (96, 118);");
        lines.Add("- hit pictures, one frame each after a hit, from (40, 50), (40, 50) and (50, 80) plus a random " +
                  "offset (the pictures' sizes and the offset's range are not read yet);");
        lines.Add("- a line of text centered on x 60 from y 10, while the game shows one;");
        lines.Add("- unless the player is Blind: the facing letter at (16, 10) and the small map in x 10 to 32, y 20 to " +
                  "42, or with the large map the letter at (58, 10) and the map in x 15 to 103, y 25 to 113.");
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"Player state: neither Blind nor {game.StatusFourName} is applied. Blind draws no background (the black " +
            $"stays); {game.StatusFourName} fills it dark red (0xA00000) instead of the floor."));
        lines.Add("Assumptions:");
        lines.Add("- the screen is 176 x 208 with the panel from row 156, the size every constant of the game fits; " +
                  "column 9 shows 14 of its 18 pixels, cut at x 175;");
        if (objects is not null)
        {
            lines.Add("- the objects stand where the game's rules put them (see Objects above); every map counts as " +
                      "ready;");
        }
        else
        {
            lines.Add("- the cells are the walls of a new game: no monsters, bags or chests (the game adds them in " +
                      "its object step and while it runs; this picture does not); every map counts as ready;");
        }
        if (dawnstar)
        {
            lines.Add("- a gate is drawn wherever its cell holds nothing; the game draws none where a monster or a bag " +
                      "stands on that cell;");
            lines.Add("- the frame starts with the whole screen unclipped (after its small map the game can start a " +
                      "frame clipped to that map's square).");
            lines.Add("- the game is showing its view, not its death screen, its camping screen or an overlay screen, " +
                      "each of which replaces the whole frame.");
        }
        else
        {
            lines.Add("- the left side walls are the right side strips mirrored about the picture, as the phone's flip " +
                      "is taken to work;");
            lines.Add("- a front face three or four cells ahead shows one column of the next art block at its right " +
                      "edge, as the game's 18-pixel cut gives it.");
            lines.Add("- the game is showing its view, not its death screen or its camping screen, each of which " +
                      "replaces the whole frame.");
            if (objects is not null)
            {
                lines.Add("- the .cus pictures' 4-bit channels are widened by 17 and the Warden is not visiting, as " +
                          "when the game starts (neither compared with a capture).");
            }
        }

        return lines.ToImmutable();
    }

    /// <summary>
    ///     The object block: the header, one entry per draw in drawing order, Dawnstar's stop line after its first
    ///     not-drawn slot entry that a later slot entry follows, a dungeon's refusal, or the line that nothing is in
    ///     view.
    /// </summary>
    /// <param name="plan">The object plan.</param>
    /// <returns>The lines, the header first.</returns>
    private static List<string> ObjectLines(TravelsViewObjectPlan plan)
    {
        var art = TravelsObjectArt.For(plan.Game.Game);
        var dawnstar = ReferenceEquals(plan.Game, TravelsViewGame.Dawnstar);
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture,
                $"Objects {TravelsObjectStates.Label(plan.Objects.State)}, drawn from the game's own pictures by the " +
                $"written slot rules; {TravelsObjectStates.AtStartSentence}. The object slots were compared with the " +
                $"running game only in captures of one Dawnstar monster: a figure 36 x 96 at (62, 38), the middle " +
                $"slot's position, and, with the monster in the cell ahead, a figure from (43, 48) down to row 155, " +
                $"the near figure's place:")
        };
        var stopped = false;
        for (var index = 0; index < plan.Draws.Length; index++)
        {
            var draw = plan.Draws[index];
            lines.Add(EntryLine(art, draw));
            if (dawnstar && !stopped && draw.Slot >= 0 && draw.NotDrawn is not null &&
                plan.Draws.Skip(index + 1).Any(static later => later.Slot >= 0))
            {
                lines.Add(StopLine);
                stopped = true;
            }
        }

        if (!plan.Objects.IsPlaced && plan.ViewerMapId != TravelsDungeonLayout.HubId)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"- the monsters and chests of map {plan.ViewerMapId} are not placed: " +
                $"{plan.Objects.Provenance.Refusal}."));
        }

        if (lines.Count == 1)
        {
            lines.Add(NoneInView);
        }

        return lines;
    }

    /// <summary>One entry of the object block: a slot's draw, the person ahead, or an object not drawn.</summary>
    /// <param name="art">The game's object art.</param>
    /// <param name="draw">The draw.</param>
    /// <returns>The line.</returns>
    private static string EntryLine(TravelsObjectArt art, TravelsObjectDraw draw)
    {
        var culture = CultureInfo.InvariantCulture;
        var item = draw.Object;
        string who;
        if (draw.Slot == TravelsObjectDraw.AheadSlot)
        {
            who = "- the person ahead (L 0, F 1): " + item.Label +
                  string.Create(culture, $" at cell ({item.X}, {item.Y})");
        }
        else
        {
            var (lateral, forward) = TravelsViewSlots.Cells[draw.Slot];
            who = string.Create(culture, $"- slot {draw.Slot} (L {lateral}, F {forward}): ") + What(item) +
                  string.Create(culture, $" at cell ({item.X}, {item.Y})");
        }

        if (draw.Parts.IsEmpty)
        {
            return who + " is not drawn: " + draw.NotDrawn + ".";
        }

        var parts = string.Join("; ", draw.Parts.Select(PartText));
        if (draw.NotDrawn is not null)
        {
            return who + ": " + parts + "; then not drawn: " + draw.NotDrawn + ".";
        }

        if (draw.Slot == TravelsObjectDraw.AheadSlot && art.PersonAhead(item.Row) is { } composed)
        {
            return who + string.Create(culture,
                $", drawn as monster type {composed.Type} with head frame {composed.Head}: ") + parts + ".";
        }

        return who + ": " + parts + ".";
    }

    /// <summary>What an entry names: a monster's type and name, "chest", or a person's name.</summary>
    /// <param name="item">The object.</param>
    /// <returns>The words.</returns>
    private static string What(TravelsSlotObject item)
    {
        return item.Kind switch
        {
            TravelsSlotKind.Monster => string.Create(CultureInfo.InvariantCulture,
                $"monster type {item.Type} ({item.Label})"),
            TravelsSlotKind.Chest => "chest",
            _ => item.Label
        };
    }

    /// <summary>
    ///     One picture copy: the picture and its point, with the frame and frame count when the picture is cut into
    ///     frames, "mirrored" when it is drawn mirrored, and "+ its width" where the picture's width is added to x.
    /// </summary>
    /// <param name="part">The copy.</param>
    /// <returns>The words.</returns>
    private static string PartText(TravelsObjectPart part)
    {
        var culture = CultureInfo.InvariantCulture;
        var x = part.X.ToString(culture);
        if (part.OffsetByWidth)
        {
            x += " + its width";
        }

        var text = part.Picture + string.Create(culture, $" at ({x}, {part.Y})");
        if (part.FrameCount != 1)
        {
            text = part.Picture +
                   string.Create(culture, $" frame {part.Frame} of {part.FrameCount} at ({x}, {part.Y})");
        }

        if (part.Mirrored)
        {
            text += " mirrored";
        }

        return text;
    }

    /// <summary>The line of one column of the wall pass.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="column">The column.</param>
    /// <returns>The line.</returns>
    private static string ColumnLine(TravelsViewFrame frame, TravelsViewColumnDraw column)
    {
        var last = column.X + column.VisibleWidth - 1;
        if (column.Hit is not { } hit)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Column {column.Column}, x {column.X} to {last}: nothing drawn; the background shows.");
        }

        var cell = TravelsViewWindow.Cell(frame.X, frame.Y, frame.Facing, hit.Row.Lateral, hit.Row.Forward);
        var face = "side";
        if (hit.Row.Front)
        {
            face = "front";
        }

        var width = frame.Game.Spec(hit.Picture).Width;
        if (hit.SourceStart >= width)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Column {column.Column}, x {column.X} to {last}: gate piece {hit.Piece} of {hit.Picture}, which has " +
                $"no column {hit.SourceStart} (it is {width} wide): nothing is drawn and the cells behind it stay " +
                $"hidden; from cell ({cell.X}, {cell.Y}) (L {hit.Row.Lateral}, F {hit.Row.Forward}, {face} face).");
        }

        var kind = "wall";
        var atTop = string.Empty;
        if (hit.Gate)
        {
            kind = "gate";
            atTop = string.Create(CultureInfo.InvariantCulture, $" at y {hit.Top}");
        }

        var to = "to";
        var end = hit.SourceStart + column.VisibleWidth - 1;
        if (hit.Mirrored)
        {
            to = "down to";
            end = hit.SourceStart - column.VisibleWidth + 1;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"Column {column.Column}, x {column.X} to {last}: {kind} piece {hit.Piece} of {hit.Picture}{atTop}, " +
            $"picture columns {hit.SourceStart} {to} {end}, from cell ({cell.X}, {cell.Y}) (L {hit.Row.Lateral}, " +
            $"F {hit.Row.Forward}, {face} face).");
    }

    /// <summary>The word of a facing.</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>north, east, south or west.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    private static string FacingWord(int facing)
    {
        return facing switch
        {
            1 => "north",
            2 => "east",
            3 => "south",
            4 => "west",
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing,
                "A facing is 1 to 4 (north, east, south, west).")
        };
    }
}
