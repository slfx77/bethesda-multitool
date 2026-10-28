using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The 56-byte record 1194:3B84 builds for a city location (the current location lives at
///     DGROUP:0A22). Field by field, as the routine writes it:
///     <code>
///     +00 name[20]   CITYDATA name (0000:9CA0)       +14 skeleton .MIF (13 bytes, 1194:423B sprintf)
///     +21 dimension  6 - type                        +22 start word, column * 2 + (row &lt;&lt; 8)
///     +24 province   +25 type 0/1/2                  +26 x, +28 y (CITYDATA, province-local)
///     +2A id byte    (province &lt;&lt; 5) | local, 0 for the Imperial City
///     +2B CITYDATA visibility byte                   +2C sky word (1194:3E9E)
///     +2E climate    (1194:3D91)                     +2F weather quadrant (1194:3E7C)
///     +30 gx &lt;&lt; s, +32 gy &lt;&lt; s with s = 2 * (visibility &gt;&gt; 4)  (1194:3C9E..1194:3CB4)
///     +34 gy * province (u16)                        +36 (gx &amp; 0xFF) * province (u16)
///     </code>
///     The routine does not clear the record first, so bytes after the skeleton name's terminator
///     keep whatever an earlier location left; this builder zero-fills them, which is the state
///     of a freshly started game (and of the emulated records the vectors were taken from).
/// </summary>
internal sealed class ArenaLocationRecord
{
    /// <summary>Bytes in the record.</summary>
    public const int Length = 0x38;

    /// <summary>Bytes of the name field (CITYDATA's).</summary>
    public const int NameFieldLength = 20;

    /// <summary>Offset of the skeleton name.</summary>
    public const int SkeletonNameOffset = 0x14;

    /// <summary>Bytes the skeleton name field holds, terminator included.</summary>
    public const int SkeletonNameFieldLength = 13;

    private readonly byte[] _bytes;

    private ArenaLocationRecord(byte[] bytes, ArenaCityTemplate template, int globalX, int globalY, int climateFallbackStep)
    {
        _bytes = bytes;
        Template = template;
        GlobalX = globalX;
        GlobalY = globalY;
        ClimateFallbackStep = climateFallbackStep;
    }

    /// <summary>The skeleton selection the record was built from.</summary>
    public ArenaCityTemplate Template { get; }

    /// <summary>The 56 bytes, as the game holds them.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>The location name (the name field up to its terminator).</summary>
    public string Name
    {
        get
        {
            var nameField = Bytes[..NameFieldLength];
            var end = nameField.IndexOf((byte)0);
            return Encoding.Latin1.GetString(end < 0 ? nameField : nameField[..end]);
        }
    }

    /// <summary>Province-local x (+0x26).</summary>
    public int X => BinaryPrimitives.ReadUInt16LittleEndian(Bytes[0x26..]);

    /// <summary>Province-local y (+0x28).</summary>
    public int Y => BinaryPrimitives.ReadUInt16LittleEndian(Bytes[0x28..]);

    /// <summary>The province (+0x24), which the exterior sky reads as [A46] (Morrowind's volcano, 292B:029A).</summary>
    public int Province => Bytes[0x24];

    /// <summary>The CITYDATA visibility byte (+0x2B).</summary>
    public int Visibility => Bytes[0x2B];

    /// <summary>The climate (+0x2E).</summary>
    public int Climate => Bytes[0x2E];

    /// <summary>The weather quadrant (+0x2F).</summary>
    public int WeatherQuadrant => Bytes[0x2F];

    /// <summary>The sky word (+0x2C).</summary>
    public int SkyWord => BinaryPrimitives.ReadUInt16LittleEndian(Bytes[0x2C..]);

    /// <summary>The global x before the visibility shift.</summary>
    public int GlobalX { get; }

    /// <summary>The global y before the visibility shift.</summary>
    public int GlobalY { get; }

    /// <summary>0 when the climate was read directly, else the ring of the water fallback.</summary>
    public int ClimateFallbackStep { get; }

    /// <summary>
    ///     The city seed, <c>(x &lt;&lt; 16) | y</c> (1194:02B1..1194:02B9 for the plan; 1194:3EFC..1194:3F08
    ///     for the building pass).
    /// </summary>
    public uint CitySeed => ((uint)X << 16) | (uint)Y;

    /// <summary>
    ///     The wilderness seed: the record's first four bytes, the start of the location NAME, as a
    ///     little-endian u32 (217B:00AC <c>mov eax, [0xa22]</c>).
    /// </summary>
    public uint WildernessSeed => BinaryPrimitives.ReadUInt32LittleEndian(Bytes);

    /// <summary>
    ///     The word at +0x31 (the high byte of the shifted global x and the low byte of the shifted
    ///     global y), which the palace door handler divides by 3 (0000:428B <c>mov ax, [0xa53]</c>).
    /// </summary>
    public ushort PalaceWord => BinaryPrimitives.ReadUInt16LittleEndian(Bytes[0x31..]);

    /// <summary>A copy of the record bytes.</summary>
    public byte[] ToArray()
    {
        return Bytes.ToArray();
    }

    /// <summary>Builds the record for a city location (1194:3B84).</summary>
    /// <param name="tables">The executable's tables.</param>
    /// <param name="cityData">CITYDATA (the game reads CITYDATA.00 through 1194:2E18).</param>
    /// <param name="terrainFile">The whole TERRAIN.IMG.</param>
    /// <param name="province">Province 0-8.</param>
    /// <param name="local">Local 0-31 (0 for the Imperial City).</param>
    public static ArenaLocationRecord Build(ArenaGenerationTables tables, ArenaCityDataFile cityData,
        ReadOnlySpan<byte> terrainFile, int province, int local)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(cityData);

        var template = ArenaCityTemplate.Select(tables, province, local);
        var provinceRecord = cityData.Provinces[province];
        var location = provinceRecord.Locations[local];
        var record = new byte[Length];

        // +00: the name, copied from CITYDATA by 0000:9CA0. ArenaCityDataFile exposes the field
        // trimmed at its terminator; the retail fields are NUL-padded with nothing after the
        // terminator and no surrounding spaces (all 432 measured 2026-10-07), so the Latin-1 name
        // zero-padded to 20 bytes is the field byte for byte.
        var name = Encoding.Latin1.GetBytes(location.Name);
        name.AsSpan(0, Math.Min(name.Length, NameFieldLength)).CopyTo(record);

        var skeleton = Encoding.Latin1.GetBytes(template.SkeletonName);
        if (skeleton.Length >= SkeletonNameFieldLength)
        {
            throw new InvalidDataException($"Skeleton name '{template.SkeletonName}' does not fit the record.");
        }

        skeleton.CopyTo(record.AsSpan(SkeletonNameOffset));
        record[0x21] = (byte)template.Dimension;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x22), template.StartWord);
        record[0x24] = (byte)province;
        record[0x25] = (byte)template.Type;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x26), (ushort)location.X);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x28), (ushort)location.Y);
        record[0x2A] = (byte)template.LocationIdByte;
        record[0x2B] = location.Visibility;

        var (globalX, globalY) = ArenaWorldMap.ToGlobal(location.X, location.Y, provinceRecord);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x2C), (ushort)ArenaWorldMap.SkyWord(globalY));
        var climate = ArenaWorldMap.LookupClimate(globalX, globalY, terrainFile, tables.ClimateValues);
        record[0x2E] = (byte)climate.Climate;
        record[0x2F] = (byte)ArenaWorldMap.WeatherQuadrant(province, location.X, location.Y);

        var shift = 2 * (location.Visibility >> 4);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x30), (ushort)(globalX << shift));
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x32), (ushort)(globalY << shift));
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x34), (ushort)(globalY * province));
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x36), (ushort)((globalX & 0xFF) * province));

        return new ArenaLocationRecord(record, template, globalX, globalY, climate.FallbackStep);
    }
}
