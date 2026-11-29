using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The size of a Daggerfall world in map pixels: retail's 1,000 x 500, or the size an install's WOODS.WLD
///     declares and tiles to exactly (the 1996 demos' 28 x 25). Every world raster and map pixel of an install is read
///     in this frame: WOODS.WLD's heightmap is <see cref="Width" /> x <see cref="Height" />, a PAK overlay
///     <see cref="PakWidth" /> x <see cref="Height" />, and a MAPS.BSA location's row is <see cref="Height" /> - 1
///     minus its latitude / 128.
///     <para>
///         The 1996 demos' world is its own 28 x 25 world, by five independent agreements measured on DAGDEMO and
///         DAGLITE (DF-DEMO-DETECT): their WOODS.WLD tiles exactly at 28 x 25 under the retail layout (u32 2,800, 28,
///         25, 0, 2,944, 1, 22, 3,968; 37,568 bytes; every offset the first record + 47 i; every grid byte 0 equal to
///         the heightmap); both PAKs hold 25 rows of 29 values; every MAPS.BSA pixel id is y x 28 + x with
///         y = 24 - latitude / 128 (27 of 27 and 1 of 1, none at 1,000 x 500); every exterior header's X &gt;&gt; 15
///         is x and 24 - (Z &gt;&gt; 15) is y; and POLITIC.PAK holds the location's region + 128 at stored column
///         x + 1 (27 of 27). ⚠ Assumed: the demo FALL.EXE's WOODS.WLD and PAK loaders were not read; the size is the
///         data's.
///     </para>
///     <para>
///         <see cref="ForDataRoot" /> reads WOODS.WLD's 144-byte header and its length only; any file that does not
///         tile exactly, and an install without one, is <see cref="Retail" />, as every install was read before.
///     </para>
/// </summary>
/// <param name="Width">Map pixels across, west to east.</param>
/// <param name="Height">Map pixels down, north to south.</param>
internal readonly record struct DaggerfallWorldDimensions(int Width, int Height)
{
    /// <summary>The heightmap's file name in the data directory.</summary>
    private const string WoodsFileName = "WOODS.WLD";

    /// <summary>The retail world: 1,000 x 500 map pixels.</summary>
    public static DaggerfallWorldDimensions Retail { get; } = new(1000, 500);

    /// <summary>The map pixels of the world.</summary>
    public int PixelCount => Width * Height;

    /// <summary>
    ///     A PAK overlay's values per row: one more than the heightmap's width (stored column c is map column c - 1).
    /// </summary>
    public int PakWidth => Width + 1;

    /// <summary>Whether this is the retail 1,000 x 500 world.</summary>
    public bool IsRetail => this == Retail;

    /// <summary>The size as text: "28 x 25".</summary>
    /// <returns>The size as text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Width} x {Height}");
    }

    /// <summary>
    ///     The world of the data directory (ARENA2): the size its WOODS.WLD declares when that file tiles exactly
    ///     (<see cref="ReadDeclared" />), else <see cref="Retail" />.
    /// </summary>
    /// <param name="dataRoot">The data directory.</param>
    /// <returns>The world's size.</returns>
    public static DaggerfallWorldDimensions ForDataRoot(string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        if (HostPath.TryResolveExisting(dataRoot, WoodsFileName) is not { } path || !File.Exists(path))
        {
            return Retail;
        }

        return ReadDeclared(path, out _) ?? Retail;
    }

    /// <summary>
    ///     The size a WOODS.WLD declares (its header's u32[1] and u32[2]) when the file tiles exactly under the retail
    ///     layout at that size (<see cref="DaggerfallWoodsFile.TilingFailure" />), else null with the reason.
    /// </summary>
    /// <param name="path">The WOODS.WLD file.</param>
    /// <param name="reason">Why the file gives no size, or null.</param>
    /// <returns>The declared size, or null.</returns>
    public static DaggerfallWorldDimensions? ReadDeclared(string path, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!TryReadHeader(path, out var header, out var length, out reason))
        {
            return null;
        }

        reason = DaggerfallWoodsFile.TilingFailure(header, length);
        if (reason is not null)
        {
            return null;
        }

        return new DaggerfallWorldDimensions((int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8)));
    }

    /// <summary>
    ///     The size a WOODS.WLD's header declares (u32[1] x u32[2]), whether or not the file tiles; null with the
    ///     reason when the header does not read.
    /// </summary>
    /// <param name="path">The WOODS.WLD file.</param>
    /// <param name="reason">Why the header does not read, or null.</param>
    /// <returns>The declared width and height, or null.</returns>
    public static (uint Width, uint Height)? ReadHeaderSize(string path, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!TryReadHeader(path, out var header, out _, out reason))
        {
            return null;
        }

        return (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)),
            BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8)));
    }

    /// <summary>Reads a WOODS.WLD's 144-byte header and its length; false with the reason when it cannot.</summary>
    private static bool TryReadHeader(string path, out byte[] header, out long length, out string? reason)
    {
        header = new byte[DaggerfallWoodsFile.HeaderLength];
        length = 0;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            length = stream.Length;
            if (stream.ReadAtLeast(header, header.Length, false) < header.Length)
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"'{Path.GetFileName(path)}' is {length} bytes, shorter than its {header.Length}-byte header");
                return false;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            reason = Path.GetFileName(path) + " does not read: " + error.Message;
            return false;
        }

        reason = null;
        return true;
    }
}
