using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     Synthetic view pictures for the map model tests: every picture at its specified size, the wall sheets and the
///     gate opaque only in known rectangles, the floors opaque everywhere with a green band that marks the rows a cut
///     reads.
/// </summary>
/// <remarks>
///     <para>
///         <b>Opaque where (else alpha 0).</b> <c>wallsi.png</c>: x 0-35, y 10-140 except (5, 50); x 36-71,
///         y 20-110; x 72-89, y 30-93. <c>wallsr.png</c>: x 0-35, y 10-142; x 36-71, y 22-111; x 72, y 30-94;
///         x 73-89, y 31-94. <c>gate.png</c>: x 0-35, y 2-129. <c>newwallsnok.png</c>: x 0-17, y 0-175; x 18-35,
///         y 9-147 except (35, 147); x 36-52, y 16-118; x 53-70, y 30-94; x 71, y 40-60. The floors: every pixel.
///     </para>
///     <para>
///         <b>The far walls</b> (D9, rulings 1 and 18). Dawnstar's x 72-89 is the face four cells ahead (piece 3) as
///         the game cuts it; on <c>wallsr.png</c> x 72's row 30 is a stray row, as retail brick's row 24, which the
///         far-wall rule leaves out. Stormhold's block x 53-70 stands one column left of the game's cut x 54-71,
///         whose last column x 71 is a foreign column opaque only in rows 40-60, as the side kite's column of the
///         retail sheet. Piece 2's rows stay 16-118 (x 36-52) and 20-110 or 22-111, so the eye and the horizon do
///         not move.
///     </para>
///     <para>
///         <b>Named pixels</b> (the default): a wall sheet's or the gate's pixel (x, y) is (x, y, id, alpha); a floor's
///         is (x, Band(y, T, B), id, 255), with (T, B) = (10, 140) for <c>floorIce.png</c>, (10, 142) for Dawnstar's
///         <c>floor3.png</c> and (9, 147) for Stormhold's. Ids: floor3 1, floorIce 2, wallsr 3, wallsi 4, gate 5,
///         newwallsnok 6. <b>Plain pixels</b>, which compress small enough for a test lump: walls and gate
///         (60 + 20 id, 60, 60, alpha), darker in a wall sheet's far pieces so that each piece's brightness against
///         the reference tile is known by hand: piece 2's columns (Dawnstar x 36-71, Stormhold x 36-52) four fifths,
///         ((60 + 20 id) x 4 / 5, 48, 48), piece 3's (Dawnstar x 72-89, Stormhold x 53-71) one half,
///         ((60 + 20 id) / 2, 30, 30); floors (90, Band, 90, 255).
///     </para>
///     <para>
///         <b>The side walls</b> (<see cref="SideWall" /> and <see cref="IceSideWall" />, the wall tile design). The
///         pattern draws nothing in the side columns (Stormhold 72 to 143, Dawnstar 90 to 161), so a flattening
///         refuses it and the art keeps the game's cut; a test that wants a flattened side wall passes
///         <see cref="SideWall" /> (brick courses, on newwallsnok.png and wallsr.png) or <see cref="IceSideWall" />
///         (no courses, on wallsi.png) as the <c>change</c>, which leaves every column the older rules read as it is.
///     </para>
///     <para>
///         <b>Why not the view tests' pictures.</b> Those make a pixel transparent wherever (u + 2v) % 7 is 3, in every
///         row of every sheet column, so the opaque-row rule would find row 0 on them and refuse. The two helpers serve
///         different rules.
///     </para>
/// </remarks>
internal static class TravelsSceneTestPictures
{
    /// <summary>The id of <c>floor3.png</c> (either game).</summary>
    public const byte Floor3Id = 1;

    /// <summary>The id of <c>floorIce.png</c>.</summary>
    public const byte FloorIceId = 2;

    /// <summary>The id of <c>wallsr.png</c>.</summary>
    public const byte WallsRId = 3;

    /// <summary>The id of <c>wallsi.png</c>.</summary>
    public const byte WallsIId = 4;

    /// <summary>The id of <c>gate.png</c>.</summary>
    public const byte GateId = 5;

    /// <summary>The id of <c>newwallsnok.png</c>.</summary>
    public const byte NewWallsNokId = 6;

    /// <summary>The view area's rows, written here as the test's own number.</summary>
    private const int ViewRows = 156;

    // The synthetic side walls (SideWall, IceSideWall): their columns on newwallsnok.png, how far Dawnstar's lie to the
    // right, and the ice's notched column in Stormhold's numbering.
    private const int SideWallFirst = 72;

    private const int SideWallLast = 143;

    private const int DawnstarSideShift = 18;

    private const int IceNotchColumn = 100;

    /// <summary>Dawnstar's five pictures.</summary>
    /// <param name="named">Named pixels (true) or plain pixels (false).</param>
    /// <param name="change">When it returns a pixel for (picture, x, y), that pixel replaces the pattern's.</param>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures Dawnstar(bool named = true,
        Func<string, int, int, (byte, byte, byte, byte)?>? change = null)
    {
        return For(TravelsViewGame.Dawnstar, named, change);
    }

    /// <summary>Stormhold's two pictures.</summary>
    /// <param name="named">Named pixels (true) or plain pixels (false).</param>
    /// <param name="change">When it returns a pixel for (picture, x, y), that pixel replaces the pattern's.</param>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures Stormhold(bool named = true,
        Func<string, int, int, (byte, byte, byte, byte)?>? change = null)
    {
        return For(TravelsViewGame.Stormhold, named, change);
    }

    /// <summary>The green of a floor row: 40 above T, 250 at T, at B and from row 156, 120 between, 200 below B.</summary>
    /// <param name="y">The row.</param>
    /// <param name="top">T.</param>
    /// <param name="bottom">B.</param>
    /// <returns>The green.</returns>
    public static byte Band(int y, int top, int bottom)
    {
        if (y < top)
        {
            return 40;
        }

        if (y == top || y == bottom || y >= ViewRows)
        {
            return 250;
        }

        if (y < bottom)
        {
            return 120;
        }

        return 200;
    }

    /// <summary>A picture as an RGBA PNG (color type 6), its pixels unchanged.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The PNG file.</returns>
    public static byte[] Png(TravelsPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return TruecolorPngEncoder.Encode(picture.Width, picture.Height, picture.Rgba, alpha: true);
    }

    /// <summary>
    ///     The synthetic brick side wall (wall tile design 5.2, the drawing of <c>TravelsSceneSideWallTests</c>) as a
    ///     <c>change</c> callback: on <c>newwallsnok.png</c> columns 72 to 143, on <c>wallsr.png</c> the same drawing
    ///     18 columns to the right (90 to 161, Dawnstar's side columns); null for every other picture and column, so
    ///     every rule that reads the front pieces sees the pattern. With u the Stormhold column, column u is opaque
    ///     from max(0, ceil(36 - 0.47 e)) to min(175, floor(36 + 1.8 e)), e = u + 0.5 - 61; mortar (40, 30, 30) within
    ///     0.02 of the slopes -0.4 + 0.45 c (c = 0 to 4) from (58, 42); a joint (40, 30, 30) every 0.5 log units of the
    ///     distance from that point, the odd courses shifted half a period; brick (160 + u % 7, 120, 110) elsewhere.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The side wall's pixel, or null to keep the pattern's.</returns>
    public static (byte, byte, byte, byte)? SideWall(string name, int x, int y)
    {
        var shift = -1;
        if (name == "newwallsnok.png")
        {
            shift = 0;
        }
        else if (name == "wallsr.png")
        {
            shift = DawnstarSideShift;
        }

        var u = x - shift;
        if (shift < 0 || u < SideWallFirst || u > SideWallLast)
        {
            return null;
        }

        var k = 2 * u - 121;
        var top = Math.Max(0, (int)Math.Ceiling((7200 - 47 * k) / 200.0));
        var bottom = Math.Min(175, (int)Math.Floor((360 + 9 * k) / 10.0));
        if (y < top || y > bottom)
        {
            return (0, 0, 0, 0);
        }

        if (IsSideMortar(u, y) || IsSideJoint(u, y))
        {
            return (40, 30, 30, 255);
        }

        return ((byte)(160 + u % 7), 120, 110, 255);
    }

    /// <summary>
    ///     The synthetic courseless side wall on the ice as a <c>change</c> callback: the drawing of
    ///     <see cref="SideWall" /> with its column 100 (Stormhold's numbering) drawn on rows 61 to 65 only, the notch
    ///     that brings its whole-wall share at the brick search's point under one half (the notched drawing of
    ///     <c>TravelsSceneIceWallTests</c>, which the ice rule flattens and the brick rule refuses), drawn on
    ///     <c>wallsi.png</c> 18 columns to the right (90 to 161, the notch at 118); null for every other picture and
    ///     column.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The side wall's pixel, or null to keep the pattern's.</returns>
    public static (byte, byte, byte, byte)? IceSideWall(string name, int x, int y)
    {
        var u = x - DawnstarSideShift;
        if (name != "wallsi.png" || u < SideWallFirst || u > SideWallLast)
        {
            return null;
        }

        if (u == IceNotchColumn && y is < 61 or > 65)
        {
            return (0, 0, 0, 0);
        }

        return SideWall("newwallsnok.png", u, y);
    }

    /// <summary>The slope from (58, 42) to the center of the side wall's pixel (u, y).</summary>
    private static double SideSlope(int u, int y)
    {
        return (2 * y - 83) / (double)(2 * u - 115);
    }

    /// <summary>Whether a side wall pixel lies within 0.02 of slope of one of the five mortar lines.</summary>
    private static bool IsSideMortar(int u, int y)
    {
        var slope = SideSlope(u, y);
        for (var c = 0; c <= 4; c++)
        {
            if (Math.Abs(slope - (-0.4 + 0.45 * c)) <= 0.02)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a side wall pixel lies on a joint of its course: one every 0.5 log units, odd courses shifted.</summary>
    private static bool IsSideJoint(int u, int y)
    {
        var course = (int)Math.Floor((SideSlope(u, y) + 0.4) / 0.45);
        var shift = 0.0;
        if ((course & 1) == 1)
        {
            shift = 0.5;
        }

        var phase = Math.Log(86.5 / (u + 0.5 - 58)) / 0.5 + shift;
        return phase - Math.Floor(phase) < 0.06;
    }

    /// <summary>Every picture of a game in the pattern (see the type remarks).</summary>
    private static TravelsViewPictures For(TravelsViewGame game, bool named,
        Func<string, int, int, (byte, byte, byte, byte)?>? change)
    {
        var pictures = new List<TravelsPicture>();
        foreach (var spec in game.Pictures)
        {
            var rgba = new byte[4 * spec.Width * spec.Height];
            for (var y = 0; y < spec.Height; y++)
            {
                for (var x = 0; x < spec.Width; x++)
                {
                    var (r, g, b, a) = Pixel(game, spec.Name, x, y, named);
                    if (change?.Invoke(spec.Name, x, y) is { } replaced)
                    {
                        (r, g, b, a) = replaced;
                    }

                    var at = 4 * (y * spec.Width + x);
                    rgba[at] = r;
                    rgba[at + 1] = g;
                    rgba[at + 2] = b;
                    rgba[at + 3] = a;
                }
            }

            pictures.Add(new TravelsPicture(spec.Name, spec.Width, spec.Height, rgba));
        }

        return new TravelsViewPictures(game, pictures);
    }

    /// <summary>One pixel of the pattern.</summary>
    private static (byte R, byte G, byte B, byte A) Pixel(TravelsViewGame game, string name, int x, int y, bool named)
    {
        var id = Id(game, name);
        if (IsFloor(name))
        {
            var (top, bottom) = FloorBand(game, name);
            var band = Band(y, top, bottom);
            if (named)
            {
                return ((byte)x, band, id, 255);
            }

            return (90, band, 90, 255);
        }

        byte alpha = 0;
        if (IsOpaque(name, x, y))
        {
            alpha = 255;
        }

        if (named)
        {
            return ((byte)x, (byte)y, id, alpha);
        }

        var red = 60 + 20 * id;
        var piece = PlainPiece(name, x);
        if (piece == 3)
        {
            return ((byte)(red / 2), 30, 30, alpha);
        }

        if (piece == 2)
        {
            return ((byte)(red * 4 / 5), 48, 48, alpha);
        }

        return ((byte)red, 60, 60, alpha);
    }

    /// <summary>
    ///     Which piece's shade a wall sheet's plain pixel takes (see the type remarks): 3 in piece 3's columns, 2 in
    ///     piece 2's, else 1.
    /// </summary>
    private static int PlainPiece(string name, int x)
    {
        return name switch
        {
            "wallsi.png" or "wallsr.png" when x is >= 72 and <= 89 => 3,
            "wallsi.png" or "wallsr.png" when x is >= 36 and <= 71 => 2,
            "newwallsnok.png" when x is >= 53 and <= 71 => 3,
            "newwallsnok.png" when x is >= 36 and <= 52 => 2,
            _ => 1
        };
    }

    /// <summary>Whether a picture is a floor.</summary>
    private static bool IsFloor(string name)
    {
        return name is "floor3.png" or "floorIce.png";
    }

    /// <summary>The id of a picture (see the type remarks).</summary>
    private static byte Id(TravelsViewGame game, string name)
    {
        return name switch
        {
            "floor3.png" => Floor3Id,
            "floorIce.png" => FloorIceId,
            "wallsr.png" => WallsRId,
            "wallsi.png" => WallsIId,
            "gate.png" => GateId,
            "newwallsnok.png" => NewWallsNokId,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a " + game.Title + " view picture.")
        };
    }

    /// <summary>The (T, B) of a floor's band.</summary>
    private static (int Top, int Bottom) FloorBand(TravelsViewGame game, string name)
    {
        if (name == "floorIce.png")
        {
            return (10, 140);
        }

        if (ReferenceEquals(game, TravelsViewGame.Dawnstar))
        {
            return (10, 142);
        }

        return (9, 147);
    }

    /// <summary>Whether a wall sheet's or the gate's pixel is opaque (see the type remarks).</summary>
    private static bool IsOpaque(string name, int x, int y)
    {
        return name switch
        {
            "wallsi.png" => (x <= 35 && y is >= 10 and <= 140 && !(x == 5 && y == 50)) ||
                            (x is >= 36 and <= 71 && y is >= 20 and <= 110) ||
                            (x is >= 72 and <= 89 && y is >= 30 and <= 93),
            "wallsr.png" => (x <= 35 && y is >= 10 and <= 142) ||
                            (x is >= 36 and <= 71 && y is >= 22 and <= 111) ||
                            (x == 72 && y is >= 30 and <= 94) ||
                            (x is >= 73 and <= 89 && y is >= 31 and <= 94),
            "gate.png" => x <= 35 && y is >= 2 and <= 129,
            "newwallsnok.png" => (x <= 17 && y <= 175) ||
                                 (x is >= 18 and <= 35 && y is >= 9 and <= 147 && !(x == 35 && y == 147)) ||
                                 (x is >= 36 and <= 52 && y is >= 16 and <= 118) ||
                                 (x is >= 53 and <= 70 && y is >= 30 and <= 94) ||
                                 (x == 71 && y is >= 40 and <= 60),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a wall sheet or gate.")
        };
    }
}
