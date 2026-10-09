using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     ARENA2\FLATS.CFG, the flat property table FALL.EXE loads at start (sub_503ad; B5, read from FALL.EXE 1.07 and the
///     1.0 CD and independently verified, 2026-10-09): per flat texture a caption and a flag string, whose leading '?' sets
///     the property bit the person gate tests (<see cref="DaggerfallFlatsConfigEntry.Parental" />).
/// </summary>
/// <remarks>
///     <para>
///         The game's loader (0x503AD..0x504D7, read) takes, until its integer reader reports the end (100000): an archive
///         and a record (the entry's key, archive &lt;&lt; 7 | record, at +0), a caption line (at +9), a flag line (a first
///         character '?' sets bit 1 of the entry's byte +6; then the next character, or the first when there is no '?', set
///         to '2' sets bit 0), and three integers (byte +7, byte +8, word +4). Its line and integer readers (sub_50540,
///         sub_505a3) were not read, so this parser takes the layout the retail file has and refuses any other: entries of
///         six lines between blank lines (measured: 214 entries, every one six lines, 21 flag strings starting with '?').
///     </para>
///     <para>
///         The lookup (sub_504d8, 0x504D8..0x5053F, read) is a linear search returning the FIRST entry whose key matches, or
///         0 when none does; <see cref="TryGet" /> takes the first as the game does. Seven retail keys are listed more than
///         once (178#1, 178#4, 180#0, 182#46, 183#14 and 183#19 twice, 199#16 three times), so the retail table answers
///         206 keys (the verifier's count; no person texture is among the repeats).
///     </para>
/// </remarks>
internal sealed class DaggerfallFlatsConfig
{
    /// <summary>The file's name in ARENA2.</summary>
    public const string FileName = "FLATS.CFG";

    /// <summary>The largest file the parser takes: 64 KiB (Assumed; the retail file is 8,738 bytes).</summary>
    public const int MaximumBytes = 64 * 1024;

    /// <summary>The lines of one entry.</summary>
    public const int LinesPerEntry = 6;

    private readonly Dictionary<int, DaggerfallFlatsConfigEntry> _first;

    private DaggerfallFlatsConfig(IReadOnlyList<DaggerfallFlatsConfigEntry> entries)
    {
        Entries = entries;
        _first = new Dictionary<int, DaggerfallFlatsConfigEntry>();
        foreach (var entry in entries)
        {
            _first.TryAdd(entry.Key, entry);
        }
    }

    /// <summary>Every entry in file order (a key listed twice appears twice).</summary>
    public IReadOnlyList<DaggerfallFlatsConfigEntry> Entries { get; }

    /// <summary>The distinct keys the table answers.</summary>
    public int DistinctKeys => _first.Count;

    /// <summary>Parses the file (see the type remarks).</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="config">The table, or null.</param>
    /// <param name="reason">Why the bytes are not a table, or null.</param>
    /// <returns>True for a table.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, [NotNullWhen(true)] out DaggerfallFlatsConfig? config,
        [NotNullWhen(false)] out string? reason)
    {
        config = null;
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length > MaximumBytes)
        {
            reason = string.Create(culture, $"{FileName} holds {bytes.Length} bytes, more than the {MaximumBytes}-byte bound");
            return false;
        }

        var lines = Encoding.Latin1.GetString(bytes).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var entries = new List<DaggerfallFlatsConfigEntry>();
        var group = new List<string>(LinesPerEntry);
        var first = 0;
        for (var index = 0; index <= lines.Length; index++)
        {
            var line = index < lines.Length ? lines[index] : string.Empty;
            if (line.Trim().Length != 0)
            {
                if (group.Count == 0)
                {
                    first = index + 1;
                }

                group.Add(line);
                continue;
            }

            if (group.Count == 0)
            {
                continue;
            }

            if (!TryEntry(group, first, out var entry, out reason))
            {
                return false;
            }

            entries.Add(entry);
            group.Clear();
        }

        if (entries.Count == 0)
        {
            reason = FileName + " holds no entry";
            return false;
        }

        config = new DaggerfallFlatsConfig(entries);
        reason = null;
        return true;
    }

    /// <summary>The entry the game's lookup finds for a texture: the first whose key matches.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <param name="entry">The entry, or null when the texture is not listed.</param>
    /// <returns>True when the texture is listed.</returns>
    public bool TryGet(int archive, int record, [NotNullWhen(true)] out DaggerfallFlatsConfigEntry? entry)
    {
        return _first.TryGetValue((archive << 7) | record, out entry);
    }

    private static bool TryEntry(List<string> group, int line, [NotNullWhen(true)] out DaggerfallFlatsConfigEntry? entry,
        [NotNullWhen(false)] out string? reason)
    {
        var culture = CultureInfo.InvariantCulture;
        entry = null;
        if (group.Count != LinesPerEntry)
        {
            reason = string.Create(culture,
                $"{FileName} line {line}: an entry of {group.Count} line(s), not {LinesPerEntry} (texture, caption, flags and three values)");
            return false;
        }

        var key = group[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (key.Length != 2 || !TryInteger(key[0], out var archive) || !TryInteger(key[1], out var record) ||
            archive is < 0 or > 511 || record is < 0 or > 127)
        {
            reason = string.Create(culture, $"{FileName} line {line}: '{group[0]}' is not an archive and a record");
            return false;
        }

        var values = new int[3];
        for (var k = 0; k < values.Length; k++)
        {
            if (!TryInteger(group[3 + k].Trim(), out values[k]))
            {
                reason = string.Create(culture, $"{FileName} line {line + 3 + k}: '{group[3 + k]}' is not an integer");
                return false;
            }
        }

        entry = new DaggerfallFlatsConfigEntry(archive, record, group[1].TrimEnd(), group[2].TrimEnd(), values);
        reason = null;
        return true;
    }

    private static bool TryInteger(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>One FLATS.CFG entry (<see cref="DaggerfallFlatsConfig" />).</summary>
/// <param name="Archive">The TEXTURE file number.</param>
/// <param name="Record">The record.</param>
/// <param name="Caption">The caption line.</param>
/// <param name="Flags">The flag line, as stored (trailing white space removed).</param>
/// <param name="Values">The three integers after the flag line (the engine's byte +7, byte +8 and word +4; undecoded).</param>
internal sealed record DaggerfallFlatsConfigEntry(int Archive, int Record, string Caption, string Flags,
    IReadOnlyList<int> Values)
{
    /// <summary>The engine's key, archive &lt;&lt; 7 | record.</summary>
    public int Key => (Archive << 7) | Record;

    /// <summary>
    ///     Whether the flag line starts with '?': property bit 1 (0x50444), which sub_845f1 tests to hide a person while the
    ///     options word has bit 2 (DAGGER.GRD, or a location built while a save loads).
    /// </summary>
    public bool Parental => Flags.StartsWith('?');

    /// <summary>
    ///     Whether the flag character after the optional '?' is '2': property bit 0 (0x5047C), which the person gate does not
    ///     test (the verifier's control: a gate on it would hide 162 city persons, and 0 of the 121 such persons without '?'
    ///     are hidden). Read as "female" from the captions (INFERRED).
    /// </summary>
    public bool FlagTwo => (Parental ? Flags.AsSpan(1) : Flags.AsSpan()).StartsWith("2", StringComparison.Ordinal);
}
