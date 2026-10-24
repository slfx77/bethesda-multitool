using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     An AdLib instrument bank (<c>.BNK</c>: Daggerfall's <c>MELODIC.BNK</c> and <c>DRUM.BNK</c>) as fmmidi.com, the
///     A002 FM driver inside <c>HMIMDRV.386</c>, holds it once loaded: its 30-byte records, the first
///     <c>used - 2</c> of them converted in place into register bytes. Read from the driver
///     (TestOutput/re-batch-20261022/fm-driver-rules/REPORT.md rule 1.1, verified; addresses are A002 image
///     offsets):
///     <list type="bullet">
///         <item>
///             <b>Header</b>: "ADLIB-" at +2, the declared record count (<c>used</c>) as a u16 at +8, the header's
///             second count at +10, the name list's offset at +12 and the record area's at +16 (u32, little-endian).
///             Name entries are 12 bytes; byte +2 of a drum key's entry is the pitch the driver plays that key at
///             (rule 1.8).
///         </item>
///         <item>
///             <b>Conversion</b> (the bank load, fn4 at 0x60C, converting at 0xD37): records 0 to <c>used - 3</c>
///             (the loop stops at <c>k &lt; used - 2</c>, 0xD68..0xD7A) are rewritten in place, each field written back
///             over its first byte, UNMASKED (a field wider than its register bits spills into its neighbors, the byte
///             kept): +0x0B = AM &lt;&lt; 7 | VIB &lt;&lt; 6 | EG &lt;&lt; 5 | KSR &lt;&lt; 4 | MULT, +0x02 = KSL
///             &lt;&lt; 6 | TL, +0x05 = AR &lt;&lt; 4 | DR, +0x06 = SL &lt;&lt; 4 | RR, +0x0E = FB &lt;&lt; 1 | CON
///             (0xE4A..0xE6C; the C0 byte), the modulator's; the carrier's at +0x18, +0x0F, +0x12, +0x13; the wave
///             selects stay raw at +0x1C and +0x1D. Every field is computed from bytes no earlier step of the
///             conversion overwrote.
///         </item>
///         <item>
///             <b>The quirk</b>: both shipped banks declare 127 records and hold 128, so records 125 and 126 stay raw
///             AdLib fields that the driver writes as register bytes, and program or key 127 reads the 30 bytes after
///             the declared records (the file's record 127, raw). No FM song uses any of the three.
///         </item>
///     </list>
///     Banks come from the user's install behind <see cref="FromInstallFile" />'s SHA-256 allowlist and are never
///     embedded (DESIGN.md R4); <see cref="Parse" /> takes any bank, for tests of the driver rules on made-up banks.
/// </summary>
internal sealed class AdlibBank
{
    /// <summary>The installed MELODIC.BNK (Steam 1.07, equal to the 1.0 CD's).</summary>
    public const string MelodicInstallSha256 = "7638fe6d3cc4ff5ee137084f39c9316e71adb1512e8f3900fedb1ad9d79d3806";

    /// <summary>The installed DRUM.BNK (Steam 1.07, equal to the 1.0 CD's).</summary>
    public const string DrumInstallSha256 = "b37a3d9c29609a0ba5d0c35ea96a723bbd2fc3aed78556ee64f31f20b41b336e";

    /// <summary>The melodic bank's file name in DAGGER.</summary>
    public const string MelodicFileName = "MELODIC.BNK";

    /// <summary>The drum bank's file name in DAGGER.</summary>
    public const string DrumFileName = "DRUM.BNK";

    /// <summary>One instrument record.</summary>
    public const int RecordLength = 30;

    /// <summary>One name entry: u16 index, a byte the drum bank uses as the key's pitch, a 9-byte name.</summary>
    public const int NameEntryLength = 12;

    /// <summary>Converted record: the modulator's 0x20 byte (AM, VIB, EG, KSR, MULT).</summary>
    public const int Modulator20 = 0x0B;

    /// <summary>Converted record: the modulator's 0x40 byte (KSL, TL).</summary>
    public const int Modulator40 = 0x02;

    /// <summary>Converted record: the modulator's 0x60 byte (AR, DR).</summary>
    public const int Modulator60 = 0x05;

    /// <summary>Converted record: the modulator's 0x80 byte (SL, RR).</summary>
    public const int Modulator80 = 0x06;

    /// <summary>Converted record: the C0 byte (feedback &lt;&lt; 1 | connection).</summary>
    public const int FeedbackConnection = 0x0E;

    /// <summary>The modulator's wave select, raw.</summary>
    public const int ModulatorE0 = 0x1C;

    /// <summary>Converted record: the carrier's 0x20 byte.</summary>
    public const int Carrier20 = 0x18;

    /// <summary>Converted record: the carrier's 0x40 byte.</summary>
    public const int Carrier40 = 0x0F;

    /// <summary>Converted record: the carrier's 0x60 byte.</summary>
    public const int Carrier60 = 0x12;

    /// <summary>Converted record: the carrier's 0x80 byte.</summary>
    public const int Carrier80 = 0x13;

    /// <summary>The carrier's wave select, raw.</summary>
    public const int CarrierE0 = 0x1D;

    private const int HeaderLength = 0x1C;
    private static readonly byte[] Magic = "ADLIB-"u8.ToArray();

    private readonly byte[] _file;
    private readonly byte[] _records;

    private AdlibBank(byte[] file, byte[] records, int declaredRecords, int headerCount, uint namesOffset,
        uint recordsOffset)
    {
        _file = file;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(file));
        _records = records;
        DeclaredRecords = declaredRecords;
        HeaderCount = headerCount;
        NamesOffset = namesOffset;
        RecordsOffset = recordsOffset;
    }

    /// <summary>The header's record count at +8 (<c>used</c>): 127 in both shipped banks.</summary>
    public int DeclaredRecords { get; }

    /// <summary>
    ///     The header's second count at +10 (127 in both shipped banks; the driver's conversion does not read it).
    /// </summary>
    public int HeaderCount { get; }

    /// <summary>SHA-256 of the original bank bytes, before the driver's in-memory field conversion.</summary>
    public string Sha256 { get; }

    /// <summary>The name list's offset.</summary>
    public uint NamesOffset { get; }

    /// <summary>The record area's offset.</summary>
    public uint RecordsOffset { get; }

    /// <summary>
    ///     The whole records the file holds after <see cref="RecordsOffset" /> (128 in both shipped banks).
    /// </summary>
    public int RecordCount => _records.Length / RecordLength;

    /// <summary>The records the load converts: 0 to <c>used - 3</c>.</summary>
    public int ConvertedRecords => Math.Min(DeclaredRecords - 2, RecordCount);

    /// <summary>
    ///     Parses a bank and converts it as the driver's load does. Refuses a file that is not an AdLib bank or whose
    ///     offsets leave it (<see cref="InvalidDataException" />), and a bank declaring fewer than 2 records
    ///     (<see cref="NotSupportedException" />: the conversion bound <c>used - 2</c> would be negative, and whether
    ///     the driver compares it signed was not read).
    /// </summary>
    public static AdlibBank Parse(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderLength || !file.Slice(2, Magic.Length).SequenceEqual(Magic))
        {
            throw new InvalidDataException("Not an AdLib instrument bank: no \"ADLIB-\" signature at offset 2.");
        }

        int declared = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]);
        int headerCount = BinaryPrimitives.ReadUInt16LittleEndian(file[10..]);
        var namesOffset = BinaryPrimitives.ReadUInt32LittleEndian(file[12..]);
        var recordsOffset = BinaryPrimitives.ReadUInt32LittleEndian(file[16..]);
        if (recordsOffset > (uint)file.Length || namesOffset > (uint)file.Length)
        {
            throw new InvalidDataException(
                $"AdLib bank offsets leave the file: names at 0x{namesOffset:X}, records at 0x{recordsOffset:X}, " +
                $"length {file.Length}.");
        }

        if (declared < 2)
        {
            throw new NotSupportedException(
                $"AdLib bank declares {declared} records: the driver converts records below used - 2, which would be " +
                "negative, and whether its compare is signed was not read.");
        }

        var count = (file.Length - (int)recordsOffset) / RecordLength;
        var records = file.Slice((int)recordsOffset, count * RecordLength).ToArray();
        var converted = Math.Min(declared - 2, count);
        for (var index = 0; index < converted; index++)
        {
            ConvertRecord(records.AsSpan(index * RecordLength, RecordLength));
        }

        return new AdlibBank(file.ToArray(), records, declared, headerCount, namesOffset, recordsOffset);
    }

    /// <summary>
    ///     Parses an installed bank, refusing any whose SHA-256 is not the allowlisted one for its name
    ///     (<see cref="MelodicFileName" /> or <see cref="DrumFileName" />): an unknown bank is refused, not guessed at.
    /// </summary>
    public static AdlibBank FromInstallFile(ReadOnlySpan<byte> file, string fileName)
    {
        var expected = fileName.ToUpperInvariant() switch
        {
            MelodicFileName => MelodicInstallSha256,
            DrumFileName => DrumInstallSha256,
            _ => throw new NotSupportedException($"{fileName} is not one of the driver's banks ({MelodicFileName}, " +
                                                 $"{DrumFileName})."),
        };
        var actual = Convert.ToHexStringLower(SHA256.HashData(file));
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"{fileName} has SHA-256 {actual}, not the allowlisted {expected}: an unknown bank is refused.");
        }

        return Parse(file);
    }

    /// <summary>Whether record <paramref name="index" /> was converted (below <c>used - 2</c>).</summary>
    public bool IsConverted(uint index)
    {
        return index < (uint)ConvertedRecords;
    }

    /// <summary>
    ///     Record <paramref name="index" /> as the driver holds it (converted or raw). A record past the file is
    ///     refused (<see cref="NotSupportedException" />): it would read past the bank the driver loaded.
    /// </summary>
    public ReadOnlySpan<byte> Record(uint index)
    {
        if (index >= (uint)RecordCount)
        {
            throw new NotSupportedException(
                $"Instrument record {index} is past the bank's {RecordCount} records: what the driver reads there " +
                "was not read.");
        }

        return _records.AsSpan((int)index * RecordLength, RecordLength);
    }

    /// <summary>
    ///     Byte <paramref name="field" /> of name entry <paramref name="index" /> (the drum pitch is byte 2, rule 1.8).
    ///     An entry past the file is refused (<see cref="NotSupportedException" />).
    /// </summary>
    public byte NameEntryByte(uint index, int field)
    {
        var offset = (long)NamesOffset + (long)NameEntryLength * index + field;
        if (offset < 0 || offset >= _file.Length)
        {
            throw new NotSupportedException(
                $"Name entry {index} is past the bank: what the driver reads there was not read.");
        }

        return _file[offset];
    }

    // fmmidi.com 0xD37: one record, each field written back over its first byte, unmasked
    private static void ConvertRecord(Span<byte> r)
    {
        r[Modulator20] = (byte)((r[0x0B] << 7) | (r[0x0C] << 6) | (r[0x07] << 5) | (r[0x0D] << 4) | r[0x03]);
        r[Modulator40] = (byte)((r[0x02] << 6) | r[0x0A]);
        r[Modulator60] = (byte)((r[0x05] << 4) | r[0x08]);
        r[Modulator80] = (byte)((r[0x06] << 4) | r[0x09]);
        r[FeedbackConnection] = (byte)((r[0x04] * 2) | r[0x0E]);
        r[Carrier20] = (byte)((r[0x18] << 7) | (r[0x19] << 6) | (r[0x14] << 5) | (r[0x1A] << 4) | r[0x10]);
        r[Carrier40] = (byte)((r[0x0F] << 6) | r[0x17]);
        r[Carrier60] = (byte)((r[0x12] << 4) | r[0x15]);
        r[Carrier80] = (byte)((r[0x13] << 4) | r[0x16]);
    }
}
