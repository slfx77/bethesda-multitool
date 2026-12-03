using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Fixtures for the Game lens's spot and its turning background (design d20 D2, D4, D7, D8): a small asymmetric scene,
///     directions turned off a facing, lens frames and screen background requests, the column-coded floor picture and the
///     frames the game's compositor draws from it, worked out here from the pictures alone.
/// </summary>
/// <remarks>
///     <para>
///         <b>The scene</b> (<see cref="Scene" />): map 2 at scene origin (0, 0), 5 x 5 cells, rock at (3, 1), a person
///         at (1, 1) and every object bit but rock (<see cref="EveryObjectBit" />, 126) at (0, 3), art eye height
///         <see cref="EyeHeight" /> and picture <c>floor3.png</c>. Asymmetric on purpose: (1, 3) is open while (3, 1) is
///         rock, and (0, 3) holds objects while (3, 0) is open, so a transposed grid read is seen.
///     </para>
///     <para>
///         <b>Canonical eyes</b> (e = 112, scene cells (u, v)): facing north (144 u + 72, 112, 144 v + 119), east
///         (144 u + 25, 112, 144 v + 72), south (144 u + 72, 112, 144 v + 25): the cell's middle 72 - 25 = 47 units back
///         against the facing. Cell (2, 2) north is (360, 112, 407) (<see cref="CanonicalNorth" />).
///     </para>
///     <para>
///         <b>The column-coded floor</b> (<see cref="ColumnPictures" />): Stormhold's plain pictures with every
///         <c>floor3.png</c> pixel (x, y) replaced by (64 + 5 x, 250 - 7 x, 100 + 3 x, 255), so all 36 picture columns
///         differ and the channels straddle 128. The game's compositor draws a cell with every cell open as five copies
///         of the picture's columns 0 to 35 at x 0, 36, 72, 108 and 144 (the last cut to 32 columns), picture row y on
///         frame row y, and no wall: frame texel (x, y) is picture column x mod 36 (<see cref="ColumnFrame" />). Packed
///         texels R | G &lt;&lt; 8 | B &lt;&lt; 16 | 0xFF000000 at a fade of 4 steps (each channel c to
///         (1,020 c + 512) &gt;&gt; 10): column 0 0xFF64F940, 1 0xFF67F245, 2 0xFF6AEB4A, 5 0xFF73D659, 20 0xFF9F6EA3,
///         30 0xFFBD28D5, 31 0xFFC021DA, worked by hand.
///     </para>
/// </remarks>
internal static class TravelsGameSpotTestData
{
    /// <summary>The scene's art eye height: a quarter of it, the height's gone value, is 28 exactly.</summary>
    public const float EyeHeight = 112f;

    /// <summary>The shown map's id.</summary>
    public const int ShownMap = 2;

    /// <summary>The shown map's background picture, and the picture the column code replaces.</summary>
    public const string Floor = "floor3.png";

    /// <summary>Another background picture, for a map with other art.</summary>
    public const string Ice = "floorIce.png";

    /// <summary>What a strided fill's padding holds before and after: not a packed texel (its alpha byte is 0x12).</summary>
    public const uint SentinelTexel = 0x12345678u;

    /// <summary>The game's view width and height in texels, written here as the test's own numbers.</summary>
    public const int ViewWidth = 176;

    /// <inheritdoc cref="ViewWidth" />
    public const int ViewHeight = 156;

    /// <summary>
    ///     Every object bit of a cell but rock: monster 2, bag 4, warp 8, chest 16, person 32 and gate 64, value 126.
    /// </summary>
    public const TravelsCellBits EveryObjectBit =
        TravelsCellBits.Monster | TravelsCellBits.Bag | TravelsCellBits.Warp | TravelsCellBits.Chest |
        TravelsCellBits.Person | TravelsCellBits.Gate;

    /// <summary>Cell (2, 2)'s canonical eye facing north.</summary>
    public static Vector3 CanonicalNorth { get; } = new(360, 112, 407);

    /// <summary>The level direction north (-Z).</summary>
    public static Vector3 North { get; } = new(0, 0, -1);

    /// <summary>The level direction east (+X).</summary>
    public static Vector3 East { get; } = new(1, 0, 0);

    /// <summary>The level direction south (+Z).</summary>
    public static Vector3 South { get; } = new(0, 0, 1);

    /// <summary>A square grid of open cells with the given cells set, byte <c>size * x + y</c> being cell (x, y).</summary>
    /// <param name="size">The cells along each side.</param>
    /// <param name="cells">The cells to set and their values.</param>
    /// <returns>The grid.</returns>
    public static TravelsInteriorGrid Grid(int size, params (int X, int Y, TravelsCellBits Bits)[] cells)
    {
        var bytes = new byte[size * size];
        foreach (var (x, y, bits) in cells)
        {
            bytes[TravelsInteriorGrid.Offset(size, x, y)] = (byte)bits;
        }

        return new TravelsInteriorGrid(size, bytes);
    }

    /// <summary>The shown map of <see cref="Scene" />: map 2 at (0, 0), 5 x 5, with its rock, person and objects.</summary>
    /// <param name="eyeHeight">Its art eye height.</param>
    /// <returns>The part.</returns>
    public static TravelsSnapshotPart Shown(float eyeHeight = EyeHeight)
    {
        var grid = Grid(5, (3, 1, TravelsCellBits.Rock), (1, 1, TravelsCellBits.Person), (0, 3, EveryObjectBit));
        return new TravelsSnapshotPart(new TravelsSnapPart(ShownMap, 0, 0, 5), grid, eyeHeight, Floor);
    }

    /// <summary>One more 5 x 5 map of a scene.</summary>
    /// <param name="mapId">Its id.</param>
    /// <param name="originX">The scene column of its cell (0, 0).</param>
    /// <param name="originY">The scene row of its cell (0, 0).</param>
    /// <param name="eyeHeight">Its art eye height.</param>
    /// <param name="picture">Its background picture.</param>
    /// <param name="cells">Its cells that are not open.</param>
    /// <returns>The part.</returns>
    public static TravelsSnapshotPart Part(int mapId, int originX, int originY, float eyeHeight, string picture,
        params (int X, int Y, TravelsCellBits Bits)[] cells)
    {
        return new TravelsSnapshotPart(new TravelsSnapPart(mapId, originX, originY, 5), Grid(5, cells), eyeHeight,
            picture);
    }

    /// <summary>The spots of the test scene: <see cref="Shown" />, then more maps in claiming order.</summary>
    /// <param name="eyeHeight">The shown map's art eye height.</param>
    /// <param name="more">The maps after it.</param>
    /// <returns>The spots.</returns>
    public static TravelsGameSpot Scene(float eyeHeight = EyeHeight, params TravelsSnapshotPart[] more)
    {
        var parts = new List<TravelsSnapshotPart>(more.Length + 1) { Shown(eyeHeight) };
        parts.AddRange(more);
        return TravelsGameSpot.Of(parts);
    }

    /// <summary>Degrees in radians.</summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    public static double Degrees(double degrees)
    {
        return degrees * Math.PI / 180;
    }

    /// <summary>
    ///     A unit direction turned off a facing: cos(pitch) (facing cos(yaw) + right sin(yaw)) + up sin(pitch), with the
    ///     facing's right its direction crossed with up (north's east, east's south, south's west, west's north), from
    ///     this file's own table of the four directions.
    /// </summary>
    /// <param name="facing">1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="yaw">The turn to the right, in radians.</param>
    /// <param name="pitch">The turn up, in radians.</param>
    /// <returns>The direction, rounded to single precision.</returns>
    public static Vector3 Turned(int facing, double yaw, double pitch)
    {
        var (aheadX, aheadZ) = facing switch
        {
            1 => (0d, -1d),
            2 => (1d, 0d),
            3 => (0d, 1d),
            4 => (-1d, 0d),
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "A facing is 1 to 4.")
        };
        var rightX = -aheadZ;
        var rightZ = aheadX;
        var level = Math.Cos(pitch);
        return new Vector3((float)(level * (aheadX * Math.Cos(yaw) + rightX * Math.Sin(yaw))), (float)Math.Sin(pitch),
            (float)(level * (aheadZ * Math.Cos(yaw) + rightZ * Math.Sin(yaw))));
    }

    /// <summary>A level direction turned right off a facing: <see cref="Turned" /> with no pitch.</summary>
    /// <param name="facing">1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="radians">The turn to the right, in radians.</param>
    /// <returns>The direction.</returns>
    public static Vector3 Yawed(int facing, double radians)
    {
        return Turned(facing, radians, 0);
    }

    /// <summary>A lens frame of an eye and a direction.</summary>
    /// <param name="eye">The eye.</param>
    /// <param name="forward">The forward direction.</param>
    /// <param name="perspective">Whether the projection is a perspective one.</param>
    /// <returns>The frame.</returns>
    public static TravelsLensFrame Frame(Vector3 eye, Vector3 forward, bool perspective = true)
    {
        return new TravelsLensFrame("travels.test", eye, forward, perspective);
    }

    /// <summary>
    ///     A screen background request for an eye and a direction: up hint world up, the scene camera's field of view,
    ///     frame 0.
    /// </summary>
    /// <param name="eye">The eye.</param>
    /// <param name="forward">The forward direction.</param>
    /// <param name="width">The viewport width.</param>
    /// <param name="height">The viewport height.</param>
    /// <returns>The request.</returns>
    public static ScreenBackgroundRequest Request(Vector3 eye, Vector3 forward, int width = 1760, int height = 1560)
    {
        var camera = new CameraFrame(new CameraPose(eye, forward, Vector3.UnitY),
            CameraLens.Perspective(TravelsSceneCamera.VerticalFieldOfViewRadians, 1f, 10_000f), width / (float)height);
        return new ScreenBackgroundRequest(width, height, camera, 0);
    }

    /// <summary>Stormhold's plain pictures with the column-coded floor (see the type remarks).</summary>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures ColumnPictures()
    {
        return TravelsSceneTestPictures.Stormhold(named: false, change: static (name, x, _) => ColumnPixel(name, x));
    }

    /// <summary>The column-coded floor's color of picture column p: (64 + 5 p, 250 - 7 p, 100 + 3 p).</summary>
    /// <param name="column">The picture column, 0 to 35.</param>
    /// <returns>The color.</returns>
    public static (byte R, byte G, byte B) ColumnColor(int column)
    {
        return ((byte)(64 + 5 * column), (byte)(250 - 7 * column), (byte)(100 + 3 * column));
    }

    /// <summary>
    ///     The frame the game's compositor draws from <see cref="ColumnPictures" /> with every cell open, and its content
    ///     key (see the type remarks): texel (x, y) the color of picture column x mod 36.
    /// </summary>
    /// <returns>The packed texels, row-major, and the key.</returns>
    public static (uint[] Pixels, ulong Key) ColumnFrame()
    {
        return ExpectedFrame(static (x, _) => ColumnColor(x % 36));
    }

    /// <summary>
    ///     Stormhold's plain pictures with the synthetic side wall (<see cref="TravelsSceneTestPictures.SideWall" />),
    ///     as <c>TravelsGameLensSceneTests</c> writes them: the side wall changes only <c>newwallsnok.png</c>'s side
    ///     columns 72 to 143, so the floor stays the plain one.
    /// </summary>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures SideWallPictures()
    {
        return TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
    }

    /// <summary>
    ///     A Stormhold install over the two-arm rows with <see cref="SideWallPictures" />, as the unpacked directory: the
    ///     install every lens scene test loads, since the lens measures the game's depth rule on the side walls its
    ///     corridor draws (<c>TravelsGameLensSceneTests</c>).
    /// </summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TravelsWorldTestData.Install StormholdWithSideWall()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        var pictures = SideWallPictures();
        foreach (var spec in TravelsViewGame.Stormhold.Pictures)
        {
            files[spec.Name] = TravelsSceneTestPictures.Png(pictures[spec.Name]);
        }

        return TravelsWorldTestData.WriteDirectory(files);
    }

    /// <summary>
    ///     The frame the game's compositor draws from <see cref="SideWallPictures" /> (and from the plain pictures, whose
    ///     floor is the same) with every cell open, and its content key: the plain floor's pixel (90, band, 90) of
    ///     <see cref="TravelsSceneTestPictures" />, its band read from the picture's row with Stormhold's
    ///     (T, B) = (9, 147), on every column.
    /// </summary>
    /// <returns>The packed texels, row-major, and the key.</returns>
    public static (uint[] Pixels, ulong Key) PlainFrame()
    {
        return ExpectedFrame(static (_, y) => (90, TravelsSceneTestPictures.Band(y, 9, 147), 90));
    }

    /// <summary>
    ///     A 176 x 156 frame from a color of each texel, and its content key as the class remarks of
    ///     <see cref="TravelsGameBackground" /> state it: the first eight bytes, little-endian, of the SHA-256 of the
    ///     RGBA bytes (alpha 255), row-major.
    /// </summary>
    /// <param name="color">The color of texel (x, y).</param>
    /// <returns>The packed texels, row-major, and the key.</returns>
    public static (uint[] Pixels, ulong Key) ExpectedFrame(Func<int, int, (byte R, byte G, byte B)> color)
    {
        var rgba = new byte[4 * ViewWidth * ViewHeight];
        var pixels = new uint[ViewWidth * ViewHeight];
        for (var y = 0; y < ViewHeight; y++)
        {
            for (var x = 0; x < ViewWidth; x++)
            {
                var (r, g, b) = color(x, y);
                var at = y * ViewWidth + x;
                rgba[4 * at] = r;
                rgba[4 * at + 1] = g;
                rgba[4 * at + 2] = b;
                rgba[4 * at + 3] = 255;
                pixels[at] = Texel(r, g, b);
            }
        }

        return (pixels, BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(rgba)));
    }

    /// <summary>One opaque packed texel: red in bits 0 to 7, green 8 to 15, blue 16 to 23, alpha 255.</summary>
    /// <param name="red">The red byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="blue">The blue byte.</param>
    /// <returns>The texel.</returns>
    public static uint Texel(byte red, byte green, byte blue)
    {
        return red | ((uint)green << 8) | ((uint)blue << 16) | 0xFF000000u;
    }

    /// <summary>Fills a described image into packed rows of its own width.</summary>
    /// <param name="background">The background.</param>
    /// <param name="request">The request it was described for.</param>
    /// <param name="image">The image it described.</param>
    /// <returns>The texels, row-major.</returns>
    public static uint[] Fill(TravelsGameBackground background, in ScreenBackgroundRequest request,
        in ScreenBackgroundImage image)
    {
        var buffer = new uint[image.Width * image.Height];
        background.Fill(request, image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
        return buffer;
    }

    /// <summary>A buffer every texel of which is <see cref="SentinelTexel" />.</summary>
    /// <param name="length">The texels.</param>
    /// <returns>The buffer.</returns>
    public static uint[] Sentinel(int length)
    {
        var buffer = new uint[length];
        Array.Fill(buffer, SentinelTexel);
        return buffer;
    }

    /// <summary>Asserts that one texel column holds a value in every row of rows a stride apart.</summary>
    /// <param name="buffer">The texels.</param>
    /// <param name="height">The rows.</param>
    /// <param name="stride">The distance between the starts of two rows.</param>
    /// <param name="column">The column.</param>
    /// <param name="expected">The value.</param>
    public static void AssertColumn(uint[] buffer, int height, int stride, int column, uint expected)
    {
        for (var row = 0; row < height; row++)
        {
            var actual = buffer[stride * row + column];
            if (actual != expected)
            {
                Assert.Fail(string.Create(CultureInfo.InvariantCulture,
                    $"Texel ({column}, {row}) is 0x{actual:X8}; expected 0x{expected:X8} in every row."));
            }
        }
    }

    /// <summary>Asserts that the texels past each row's width, up to the next row's start, still hold the sentinel.</summary>
    /// <param name="buffer">The texels.</param>
    /// <param name="width">The row width.</param>
    /// <param name="height">The rows.</param>
    /// <param name="stride">The distance between the starts of two rows.</param>
    public static void AssertPaddingKept(uint[] buffer, int width, int height, int stride)
    {
        for (var row = 0; row < height; row++)
        {
            for (var column = width; column < stride; column++)
            {
                var actual = buffer[stride * row + column];
                if (actual != SentinelTexel)
                {
                    Assert.Fail(string.Create(CultureInfo.InvariantCulture,
                        $"Padding texel {column} of row {row} was written: 0x{actual:X8}."));
                }
            }
        }
    }

    /// <summary>The column-coded floor's pixel, or null to keep the plain pattern's (see the type remarks).</summary>
    private static (byte, byte, byte, byte)? ColumnPixel(string name, int x)
    {
        if (name != Floor)
        {
            return null;
        }

        var (r, g, b) = ColumnColor(x);
        return (r, g, b, 255);
    }
}
