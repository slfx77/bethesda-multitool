using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     A synthetic Oblivion mobile install for the world adapter, written from literal BIG-endian layouts (the readers'
///     documented formats; no production writer produces a byte of it apart from the PNG encoder that draws the sheets),
///     either as a JAR or as the directory it was unpacked into.
/// </summary>
/// <remarks>
///     <para>
///         Files: <c>eso.ver</c>, <c>startup.scr</c> and <c>lang_0.txt</c> (the install markers); the scripts
///         <c>alpha.scr</c> (<c>LOADMAP /alpha.jtm /alpha.cml</c>), <c>delta.scr</c> (<c>LOADMAP /delta.jtm /missing.cml</c>)
///         and <c>broken.scr</c> (one zero byte, which does not read); the levels <c>alpha.jtm</c>, <c>beta.jtm</c> (no
///         script loads it), <c>delta.jtm</c> (its atlas is absent) and <c>gamma.jtm</c> (a 0 x 3 header, which does not
///         read); the atlas <c>alpha.cml</c>; and the sheets <c>floor.png</c>, <c>stone.png</c> and, in a folder,
///         <c>res/wall.png</c> (the atlas names it <c>/wall.png</c>, so it resolves by bare name).
///     </para>
///     <para>
///         alpha is 3 x 2 cells (W = 3 along i, H = 2 along j) of three layers, written j-major (row j = 0, then row 1):
///         passability 0 1 0 / 3 0 0 (cell (1, 0) blocked, cell (0, 1) a half-cell blocker of value 3); background tiles
///         1 1 1 / 1 1 2 (stone, tile 2, at (2, 1)); live object tiles 0 0 7 / 9 0 0 (a wall, tile 7, at (2, 0) and tile 9,
///         which the atlas does not define, at (0, 1)). Atlas: tile 1 the floor sheet and tile 2 the stone sheet, both
///         32 x 16 diamonds; tile 7 the 32 x 40 wall drawn at dy -24. beta is 1 x 1 with passability 0 and one tile layer
///         holding tile 8; delta is 2 x 2, all open, background tile 1 everywhere and live tile 5 at (1, 1).
///     </para>
/// </remarks>
internal static class OblivionMobileWorldTestData
{
    /// <summary>alpha's grid width (cells along i).</summary>
    public const int AlphaWidth = 3;

    /// <summary>alpha's grid height (cells along j).</summary>
    public const int AlphaHeight = 2;

    /// <summary>The floor sheet's color.</summary>
    public static readonly (byte R, byte G, byte B) Floor = (20, 160, 20);

    /// <summary>The stone sheet's color.</summary>
    public static readonly (byte R, byte G, byte B) Stone = (128, 128, 128);

    /// <summary>The wall sheet's color.</summary>
    public static readonly (byte R, byte G, byte B) Wall = (200, 30, 30);

    /// <summary><c>startup.scr</c>: one label whose chunk is a lone <c>RET</c>.</summary>
    private static readonly byte[] StartupScript = [1, 1, 0, 7, 0, 1, 1, 2];

    /// <summary><c>broken.scr</c>: one zero byte, too short for a label table.</summary>
    private static readonly byte[] BrokenScript = [0];

    /// <summary>alpha.jtm: W, H, then passability, background and live layers, each row j = 0 then row 1.</summary>
    private static readonly byte[] AlphaMap =
        [AlphaWidth, AlphaHeight, 0, 1, 0, 3, 0, 0, 1, 1, 1, 1, 1, 2, 0, 0, 7, 9, 0, 0];

    /// <summary>beta.jtm: 1 x 1, passability 0, one tile layer holding tile 8.</summary>
    private static readonly byte[] BetaMap = [1, 1, 0, 8];

    /// <summary>delta.jtm: 2 x 2, all open, background tile 1 everywhere, live tile 5 at (1, 1).</summary>
    private static readonly byte[] DeltaMap = [2, 2, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 5];

    /// <summary>gamma.jtm: a 0 x 3 header, which declares no cells.</summary>
    private static readonly byte[] GammaMap = [0, 3];

    /// <summary>Every file of the install by relative path (slashes).</summary>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files()
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["eso.ver"] = Encoding.ASCII.GetBytes("2.424"),
            ["lang_0.txt"] = Encoding.ASCII.GetBytes("1 Language|"),
            ["startup.scr"] = StartupScript,
            ["alpha.scr"] = LoadMapScript("/alpha.jtm", "/alpha.cml"),
            ["delta.scr"] = LoadMapScript("/delta.jtm", "/missing.cml"),
            ["broken.scr"] = BrokenScript,
            ["alpha.jtm"] = AlphaMap,
            ["beta.jtm"] = BetaMap,
            ["delta.jtm"] = DeltaMap,
            ["gamma.jtm"] = GammaMap,
            ["alpha.cml"] = Cml(
                Entry(1, "/floor.png", Tile(1, 0, 0, 32, 16)),
                Entry(2, "/stone.png", Tile(2, 0, 0, 32, 16)),
                Entry(7, "/wall.png", Tile(7, 0, 0, 32, 40, dy: -24))),
            ["floor.png"] = DiamondPng(Floor),
            ["stone.png"] = DiamondPng(Stone),
            ["res/wall.png"] = SolidPng(32, 40, Wall)
        };
    }

    /// <summary>Writes the install as a directory (the JAR unpacked).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-oblivion-mobile-world-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        foreach (var (relative, bytes) in Files())
        {
            var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        return new Install(root, true);
    }

    /// <summary>Writes the install as a JAR (a plain PKZIP, each entry deflated).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateJar()
    {
        var path = Path.Combine(Path.GetTempPath(), "bmt-oblivion-mobile-world-" + Guid.NewGuid().ToString("N") + ".jar");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (relative, bytes) in Files())
            {
                using var stream = zip.CreateEntry(relative, CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        }

        return new Install(path, false);
    }

    /// <summary>A one-label script: <c>LOADMAP tileMap atlas</c> then <c>RET</c>.</summary>
    /// <param name="tileMap">The tile map path.</param>
    /// <param name="atlas">The atlas path.</param>
    /// <returns>
    ///     The bytes: label count 1; the table entry {id 1, BIG-endian offset 7}; the marker 00 01 01; opcode 8 with two
    ///     u8-length strings; opcode 2.
    /// </returns>
    public static byte[] LoadMapScript(string tileMap, string atlas)
    {
        var code = new List<byte> { 8 };
        AddText8(code, tileMap);
        AddText8(code, atlas);
        code.Add(2);
        return [1, 1, 0, 7, 0, 1, 1, .. code];
    }

    /// <summary>A presence-mask attribute block: a BIG-endian u16 mask, then the flagged fields from bit 9 down.</summary>
    public static byte[] Attributes(params (int Bit, int[] Bytes)[] fields)
    {
        var mask = 0;
        var payload = new List<byte>();
        foreach (var (bit, value) in fields.OrderByDescending(static field => field.Bit))
        {
            mask |= 1 << bit;
            payload.AddRange(value.Select(static b => (byte)b));
        }

        return [(byte)(mask >> 8), (byte)(mask & 0xFF), .. payload];
    }

    /// <summary>An image-attribute block describing one whole-sheet tile (id, sx, sy, w, h, dx, dy).</summary>
    public static byte[] Tile(int id, int sx, int sy, int w, int h, int dx = 0, int dy = 0)
    {
        return Attributes(
            (9, [id]),
            (8, [sx >> 8, sx & 0xFF]),
            (7, [sy >> 8, sy & 0xFF]),
            (6, [w]),
            (5, [h]),
            (4, [dx & 0xFF]),
            (3, [dy & 0xFF]));
    }

    /// <summary>A whole-image atlas entry: default id, the name, its attribute block, no pairs, no sprites.</summary>
    public static byte[] Entry(int defaultId, string path, byte[] imageAttributes)
    {
        var name = Encoding.ASCII.GetBytes(path);
        return [(byte)defaultId, (byte)name.Length, .. name, .. imageAttributes, 0, 0];
    }

    /// <summary>An atlas with an empty prefix and the given entries.</summary>
    public static byte[] Cml(params byte[][] entries)
    {
        return [0, .. entries.SelectMany(static entry => entry)];
    }

    /// <summary>
    ///     A 32 x 16 tile whose 2:1 diamond is opaque and whose corners are transparent, row r covering the columns
    ///     16 - half to 16 + half with half = 16 - 2 |r - 8| (the passability picture's own diamond rule).
    /// </summary>
    public static byte[] DiamondPng((byte R, byte G, byte B) color)
    {
        const int width = 32;
        const int height = 16;
        var rgba = new byte[width * height * 4];
        for (var row = 0; row < height; row++)
        {
            var half = width / 2 - Math.Abs(row - height / 2) * 2;
            for (var column = width / 2 - half; column < width / 2 + half; column++)
            {
                var offset = (row * width + column) * 4;
                rgba[offset] = color.R;
                rgba[offset + 1] = color.G;
                rgba[offset + 2] = color.B;
                rgba[offset + 3] = 255;
            }
        }

        return PngWriter.EncodeRgba(rgba, width, height);
    }

    /// <summary>An opaque single-color sheet.</summary>
    public static byte[] SolidPng(int width, int height, (byte R, byte G, byte B) color)
    {
        var rgba = new byte[width * height * 4];
        for (var pixel = 0; pixel < width * height; pixel++)
        {
            rgba[pixel * 4] = color.R;
            rgba[pixel * 4 + 1] = color.G;
            rgba[pixel * 4 + 2] = color.B;
            rgba[pixel * 4 + 3] = 255;
        }

        return PngWriter.EncodeRgba(rgba, width, height);
    }

    private static void AddText8(List<byte> into, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        into.Add((byte)bytes.Length);
        into.AddRange(bytes);
    }

    /// <summary>A written install: a temporary directory or JAR, deleted on disposal.</summary>
    /// <param name="Root">The directory or the JAR.</param>
    /// <param name="IsDirectory">Whether it is the directory form.</param>
    internal sealed record Install(string Root, bool IsDirectory) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                if (IsDirectory)
                {
                    Directory.Delete(Root, recursive: true);
                }
                else
                {
                    File.Delete(Root);
                }
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the path is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
