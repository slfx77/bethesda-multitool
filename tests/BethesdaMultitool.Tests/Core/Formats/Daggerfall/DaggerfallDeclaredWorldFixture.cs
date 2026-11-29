using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Synthetic world rasters of a declared size (DF-DEMO-DETECT), written from the retail layouts restated here,
///     never by a production writer. WOODS.WLD: the 144-byte header (u32 4wh, w, h, 0, 144 + 4wh, 1, 22, 144 + 4wh +
///     0x400, then 28 zero words), the wh offsets (pixel i at the first record + 47 i), the 0x400-byte threshold block
///     (sets 0 to 2 as retail's), the w x h heightmap and one 47-byte record per pixel (seed 100 + i, set 0, byte 9 =
///     32, its grid all the pixel's height): the layout the 1996 demos' 28 x 25 file tiles to exactly. PAK: an h-entry
///     table of u32 row offsets, then per row (u16 count, u8 value) runs summing to the row's width, each row ending
///     where the next begins and the last at the end of the file.
/// </summary>
internal static class DaggerfallDeclaredWorldFixture
{
    /// <summary>A WOODS.WLD of <paramref name="width" /> x <paramref name="height" /> pixels.</summary>
    /// <param name="width">Pixels across.</param>
    /// <param name="height">Pixels down.</param>
    /// <param name="heightAt">The elevation byte of pixel (x, y).</param>
    /// <returns>The file.</returns>
    public static byte[] Woods(int width, int height, Func<int, int, byte> heightAt)
    {
        const int header = 144;
        var pixels = width * height;
        var thresholds = header + 4 * pixels;
        var heights = thresholds + 0x400;
        var records = heights + pixels;
        var bytes = new byte[records + 47 * pixels];
        uint[] words =
            [(uint)(4 * pixels), (uint)width, (uint)height, 0, (uint)thresholds, 1, 22, (uint)heights];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), words[i]);
        }

        byte[] sets = [3, 15, 75, 110, 3, 20, 90, 110, 3, 10, 20, 60];
        sets.CopyTo(bytes, thresholds);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = y * width + x;
                var record = records + 47 * pixel;
                var elevation = heightAt(x, y);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + 4 * pixel), (uint)record);
                bytes[heights + pixel] = elevation;
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(record), (uint)(100 + pixel));
                bytes[record + 9] = 32;
                bytes.AsSpan(record + 22, 25).Fill(elevation);
            }
        }

        return bytes;
    }

    /// <summary>
    ///     A PAK of <paramref name="height" /> rows of <paramref name="width" /> values, every value
    ///     <paramref name="fill" /> but the given stored cells (see the type remarks).
    /// </summary>
    /// <param name="width">Values per row.</param>
    /// <param name="height">Rows.</param>
    /// <param name="fill">The value of every other cell.</param>
    /// <param name="cells">Stored (column, row, value) cells.</param>
    /// <returns>The file.</returns>
    public static byte[] Pak(int width, int height, byte fill, params (int X, int Y, byte Value)[] cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        using var stream = new MemoryStream();
        stream.Write(new byte[height * 4]);
        var offsets = new int[height];
        for (var row = 0; row < height; row++)
        {
            offsets[row] = (int)stream.Position;
            var x = 0;
            foreach (var cell in cells.Where(cell => cell.Y == row).OrderBy(static cell => cell.X))
            {
                Run(stream, cell.X - x, fill);
                Run(stream, 1, cell.Value);
                x = cell.X + 1;
            }

            Run(stream, width - x, fill);
        }

        var bytes = stream.ToArray();
        for (var row = 0; row < height; row++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(row * 4), (uint)offsets[row]);
        }

        return bytes;
    }

    private static void Run(MemoryStream stream, int count, byte value)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> run = stackalloc byte[3];
        BinaryPrimitives.WriteUInt16LittleEndian(run, (ushort)count);
        run[2] = value;
        stream.Write(run);
    }
}
