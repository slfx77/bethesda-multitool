namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>A climate as 1194:3D91 resolves it: the index into the climate values, and how it was found.</summary>
/// <param name="Climate">0-5 a land climate, 6 water, 7 a TERRAIN.IMG value the table does not list.</param>
/// <param name="FallbackStep">0 when read directly; otherwise the ring of the water fallback that answered.</param>
internal readonly record struct ArenaClimateResult(int Climate, int FallbackStep);

/// <summary>
///     The world-map arithmetic of a location record: province-local to global coordinates, the
///     weather quadrant, the sky word and the climate read from <c>TERRAIN.IMG</c>.
/// </summary>
internal static class ArenaWorldMap
{
    /// <summary>Width of the world map and of TERRAIN.IMG's pixel rows.</summary>
    public const int MapWidth = 320;

    /// <summary>Height of the world map.</summary>
    public const int MapHeight = 200;

    /// <summary>The climate index of water (1194:3E25 compares against DGROUP:1926, the seventh value).</summary>
    public const int WaterClimate = 6;

    /// <summary>The climate 1194:32BB answers for a value its table does not hold.</summary>
    public const int UnlistedClimate = 7;

    /// <summary>
    ///     1194:3183: a province-local position (CITYDATA x, y on the 320x200 province screen) to the
    ///     global world map: <c>gx = x * (w * 100 / 320) / 100 + rx</c>,
    ///     <c>gy = y * (h * 100 / 200) / 100 + ry</c>, integer division throughout, with the CITYDATA
    ///     province rectangle (rx, ry, w, h). The executable's own province table (0x394F0) holds
    ///     only the clickable rectangles of the Tamriel map and is not what this routine reads
    ///     (settled 2026-10-07: 257 of 257 records agree only with the CITYDATA rectangle).
    /// </summary>
    public static (int X, int Y) ToGlobal(int x, int y, ArenaProvince province)
    {
        ArgumentNullException.ThrowIfNull(province);
        var scaleX = province.GlobalWidth * 100 / MapWidth;
        var scaleY = province.GlobalHeight * 100 / MapHeight;
        return (x * scaleX / 100 + province.GlobalX, y * scaleY / 100 + province.GlobalY);
    }

    /// <summary>
    ///     1194:3E7C: the weather quadrant, <c>4 * province + (x &gt;= 160) + 2 * (y &gt;= 100)</c>, from the
    ///     province-local position. It indexes the region weather bytes at DGROUP:0A5A.
    /// </summary>
    public static int WeatherQuadrant(int province, int x, int y)
    {
        return (4 * province + (x >= 160 ? 1 : 0) + (y >= 100 ? 2 : 0)) & 0xFF;
    }

    /// <summary>1194:3E9E: <c>(612 - gy) &amp; 0x1FF</c> (<c>sub bx, 0x64; neg bx; add bx, 0x200; and bx, 0x1ff</c>).</summary>
    public static int SkyWord(int globalY)
    {
        return (612 - globalY) & 0x1FF;
    }

    /// <summary>
    ///     1194:3D91 and 1194:3DF2: the climate at a global position.
    ///     <para>
    ///         The direct read seeks TERRAIN.IMG to FILE offset <c>(gy * 320 + gx) &amp; 0xFFFF</c> and
    ///         reads one byte (1194:3DA9..1194:3DD2) WITHOUT skipping the image's 12-byte header, so
    ///         it samples the pixel 12 places before the location. When that byte is water, 1194:3DF2
    ///         loads the WHOLE file, header included, into the frame segment and searches it at the
    ///         same offset, so the fallback is shifted by the same 12 bytes: rings r = 1, 2, ... test
    ///         +320r, -320r, +r, -r in that order and take the first that is not water
    ///         (1194:3E36..1194:3E53). Retail: 197 locations read directly, 59 through the fallback.
    ///     </para>
    /// </summary>
    /// <param name="globalX">Global x (<see cref="ToGlobal" />).</param>
    /// <param name="globalY">Global y.</param>
    /// <param name="terrainFile">The whole TERRAIN.IMG, header included.</param>
    /// <param name="climateValues">The executable's climate values (<see cref="ArenaGenerationTables.ClimateValues" />).</param>
    /// <exception cref="InvalidDataException">
    ///     A read falls outside the file (the game would read whatever follows it in the 64 KiB frame),
    ///     or the search finds no land.
    /// </exception>
    public static ArenaClimateResult LookupClimate(int globalX, int globalY, ReadOnlySpan<byte> terrainFile,
        IReadOnlyList<byte> climateValues)
    {
        ArgumentNullException.ThrowIfNull(climateValues);
        var at = (globalY * MapWidth + globalX) & 0xFFFF;
        var climate = Classify(ByteAt(terrainFile, at), climateValues);
        if (climate != WaterClimate)
        {
            return new ArenaClimateResult(climate, 0);
        }

        var water = climateValues[WaterClimate];
        for (int ring = 1, rowStep = MapWidth; ring <= MapHeight; ring++, rowStep += MapWidth)
        {
            for (var probe = 0; probe < 4; probe++)
            {
                var step = probe switch
                {
                    0 => rowStep,
                    1 => -rowStep,
                    2 => ring,
                    _ => -ring
                };
                var value = ByteAt(terrainFile, (at + step) & 0xFFFF);
                if (value != water)
                {
                    return new ArenaClimateResult(Classify(value, climateValues), ring);
                }
            }
        }

        throw new InvalidDataException($"No land around TERRAIN.IMG offset {at} within {MapHeight} rings.");
    }

    /// <summary>1194:32BB: the climate index of a TERRAIN.IMG value, or <see cref="UnlistedClimate" />.</summary>
    public static int Classify(byte value, IReadOnlyList<byte> climateValues)
    {
        ArgumentNullException.ThrowIfNull(climateValues);
        for (var i = 0; i < climateValues.Count; i++)
        {
            if (climateValues[i] == value)
            {
                return i;
            }
        }

        return UnlistedClimate;
    }

    private static byte ByteAt(ReadOnlySpan<byte> file, int offset)
    {
        if ((uint)offset >= (uint)file.Length)
        {
            throw new InvalidDataException(
                $"TERRAIN.IMG offset {offset} is past the {file.Length}-byte file; the game would read stale memory there.");
        }

        return file[offset];
    }
}
