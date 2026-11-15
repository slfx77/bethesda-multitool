using System.Collections.Immutable;
using System.Globalization;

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
/// </remarks>
internal static class TravelsViewReport
{
    /// <summary>The report of a frame, one line per item, in order.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The lines: 28 for Dawnstar, 27 for Stormhold.</returns>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame's facing is not 1 to 4.</exception>
    public static ImmutableArray<string> Lines(TravelsViewFrame frame)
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

        lines.Add("Not drawn here; the game draws these into this area afterwards (mask them before comparing with a " +
                  "capture):");
        if (dawnstar)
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
        lines.Add("- the cells are the walls of a new game: no monsters, bags or chests (the game adds them in its " +
                  "object step and while it runs; this picture does not); every map counts as ready;");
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
        }

        return lines.ToImmutable();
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
