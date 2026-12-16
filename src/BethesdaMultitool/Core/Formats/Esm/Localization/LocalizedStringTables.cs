using System.Buffers.Binary;
using System.Text;
using System.Text.Unicode;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Esm.Localization;

/// <summary>
///     The three external string tables (<c>.STRINGS</c> / <c>.DLSTRINGS</c> / <c>.ILSTRINGS</c>)
///     for a <b>localized</b> plugin (TES5+ with the TES4 header "Localized" flag, 0x80, set).
///     In a localized plugin, lstring subrecords (FULL, DESC, dialogue responses, …) store a
///     4-byte string ID instead of inline text; this class maps those IDs back to text.
///     <para>
///         Vanilla Skyrim SE ships the tables <i>inside</i> <c>Skyrim - Interface.bsa</c> (under
///         <c>strings\</c>), not as loose files; Fallout 76 ships them inside a <c>.ba2</c>
///         (<c>SeventySix - Localization.ba2</c>). So the loader checks loose <c>Data\Strings</c>
///         first, then the Data folder's BSAs, then its BA2s. The table byte layout is identical
///         across Skyrim/FO4/FO76, so only the container differs.
///     </para>
///     <para>
///         ⚑ The Xbox 360 Skyrim master is localized too, and its string IDs are BIG-endian like every
///         other number in a <c>4SET</c> plugin, while its tables (in <c>Skyrim - Interface.bsa</c>)
///         stay little-endian. Measured 2026-10-14: TES4 flags read big-endian are <c>0x00000091</c>
///         (PC 1.0: <c>0x81</c>); the 15 <c>strings\skyrim_*</c> tables tile little-endian
///         (8 + count x 8 + size == length) and none big-endian; and over the FULL names of six record
///         types 6,615 of 6,615 IDs resolve when read big-endian and 0 of 6,615 when read
///         little-endian (WEAP <c>0x00012EB7</c> stores <c>00 00 06 E3</c>, "Iron Sword"; read
///         little-endian it is <c>0xE3060000</c>, which no table holds). So the plugin's byte order
///         is recorded here (<see cref="PluginIsBigEndian" />) and every ID goes through
///         <see cref="ReadStringId" />. The Fallout 3 and New Vegas Xbox 360 masters carry
///         <c>0x00000011</c>, no localized bit, and stay inline.
///     </para>
///     <para>
///         Which table a field reads is the engine's loader class, not the signature (<see cref="LStringFieldKinds" />;
///         docs/formats/localized-strings-record-views-20261029.md). The tables are per plugin: Fallout4.exe resolves
///         .STRINGS and .ILSTRINGS ids at load against the file being read, keyed by its name, and .DLSTRINGS ids
///         against the form's last file, with no second lookup in a master (Read, verified). The dictionaries keep the
///         last entry of a duplicated id, which is the engine's .STRINGS rule; the engine binary-searches .DLSTRINGS
///         and .ILSTRINGS, and no retail table of the 11 Fallout 4, Fallout 76 and Skyrim plugins measured holds a
///         duplicate id, so the two cannot differ there (stated approximation). A .DLSTRINGS or .ILSTRINGS entry
///         whose length word is 0 or 1 reads as empty text, as the engine's reader does.
///     </para>
/// </summary>
public sealed class LocalizedStringTables
{
    private const uint LocalizedFlag = 0x80;

    /// <summary>
    ///     Maps a full language name to its 2-letter file-suffix code. Skyrim names its tables with the
    ///     full word (<c>Skyrim_English.STRINGS</c>); Fallout 4 / Fallout 76 use the 2-letter code
    ///     (<c>Fallout4_en.STRINGS</c>, <c>seventysix_en.strings</c>). The loader tries both.
    /// </summary>
    private static readonly Dictionary<string, string> TwoLetterLanguageCodes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["English"] = "en",
            ["German"] = "de",
            ["French"] = "fr",
            ["Spanish"] = "es",
            ["Italian"] = "it",
            ["Polish"] = "pl",
            ["Russian"] = "ru",
            ["Portuguese"] = "pt",
            ["Czech"] = "cs",
            ["Japanese"] = "ja",
            ["Chinese"] = "zh"
        };

    private readonly IReadOnlyDictionary<uint, string> _dlStrings;
    private readonly IReadOnlyDictionary<uint, string> _ilStrings;

    private readonly IReadOnlyDictionary<uint, string> _strings;

    private LocalizedStringTables(
        IReadOnlyDictionary<uint, string> strings,
        IReadOnlyDictionary<uint, string> dlStrings,
        IReadOnlyDictionary<uint, string> ilStrings,
        bool pluginIsBigEndian)
    {
        _strings = strings;
        _dlStrings = dlStrings;
        _ilStrings = ilStrings;
        PluginIsBigEndian = pluginIsBigEndian;
    }

    /// <summary>
    ///     Tables built from already-parsed dictionaries, for synthetic tests that need no plugin or archive on disk.
    /// </summary>
    internal static LocalizedStringTables Create(
        IReadOnlyDictionary<uint, string> strings,
        IReadOnlyDictionary<uint, string> dlStrings,
        IReadOnlyDictionary<uint, string> ilStrings,
        bool pluginIsBigEndian)
    {
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(dlStrings);
        ArgumentNullException.ThrowIfNull(ilStrings);
        return new LocalizedStringTables(strings, dlStrings, ilStrings, pluginIsBigEndian);
    }

    /// <summary>
    ///     True when the plugin these tables serve is a big-endian (<c>4SET</c>, Xbox 360) file, whose
    ///     lstring subrecords store their IDs big-endian. The tables themselves are little-endian either way.
    /// </summary>
    public bool PluginIsBigEndian { get; }

    /// <summary>
    ///     Load the owning plugin's string tables. When <paramref name="keepEmptyLocalizedTables" />
    ///     is true, a localized plugin with no tables still resolves a missing ID as empty text. Returns <c>null</c> for non-localized plugins (FNV/FO3/
    ///     Oblivion, including their Xbox 360 masters) so callers fall back to reading inline zstrings
    ///     unchanged. The Xbox 360 Skyrim master IS localized (see the type remarks).
    /// </summary>
    public static LocalizedStringTables? TryLoad(string esmPath, string language = "English",
        bool keepEmptyLocalizedTables = false)
    {
        if (!IsLocalizedPlugin(esmPath, out var bigEndian))
        {
            return null;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(esmPath));
        if (dir == null)
        {
            return null;
        }

        var baseName = Path.GetFileNameWithoutExtension(esmPath);

        // One lazy Data-folder mount serves all table lookups with the exact precedence
        // the hand-rolled loose→BSA→BA2 chain implemented: loose Data\Strings first (zero archive
        // opens on a hit), then *.bsa alphabetical, then *.ba2, first hit wins, per-source failures
        // falling through. Alternate language suffixes are resolved within each layer, so a later
        // archive's preferred spelling cannot beat an earlier layer's fallback spelling. Lazy
        // layers keep each table lookup's early-exit (archives past its first suffix hit are not
        // touched by that lookup), and
        // one mounted folder reuses each opened layer across its table lookups. Disposing this mount
        // releases its leases; cross-plugin reuse requires a deliberately bounded warm/cache scope.
        using var dataFolder = GameFileSystem.OpenDataFolder(dir, registry: ArchiveHandleRegistry.Shared);
        var strings = LoadTable(dataFolder, baseName, language, "STRINGS", false);
        var dlStrings = LoadTable(dataFolder, baseName, language, "DLSTRINGS", true);
        var ilStrings = LoadTable(dataFolder, baseName, language, "ILSTRINGS", true);

        if (!keepEmptyLocalizedTables && strings.Count == 0 && dlStrings.Count == 0 && ilStrings.Count == 0)
        {
            // Localized plugin but no tables present — leave resolution to the zstring fallback
            // rather than blanking every name.
            return null;
        }

        return new LocalizedStringTables(strings, dlStrings, ilStrings, bigEndian);
    }

    /// <summary>
    ///     The string ID an lstring subrecord stores in its first four bytes, in the plugin's byte order
    ///     (<see cref="PluginIsBigEndian" />).
    /// </summary>
    public uint ReadStringId(ReadOnlySpan<byte> subrecordData)
    {
        return PluginIsBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(subrecordData)
            : BinaryPrimitives.ReadUInt32LittleEndian(subrecordData);
    }

    /// <summary>
    ///     Resolve a string ID against the requested table. Returns <c>null</c> when the ID is
    ///     unknown (caller decides the fallback); ID 0 is Bethesda's "no string" and maps to empty.
    /// </summary>
    public string? Resolve(uint stringId, LStringKind kind)
    {
        if (stringId == 0)
        {
            return string.Empty;
        }

        var table = kind switch
        {
            LStringKind.DlStrings => _dlStrings,
            LStringKind.IlStrings => _ilStrings,
            _ => _strings
        };
        return table.TryGetValue(stringId, out var value) ? value : null;
    }

    private static bool IsLocalizedPlugin(string esmPath, out bool bigEndian)
    {
        bigEndian = false;
        try
        {
            using var fs = new FileStream(esmPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> header = stackalloc byte[12];
            if (fs.Read(header) < 12)
            {
                return false;
            }

            // TES4/TES5 file header record: type[4] "TES4", dataSize[4], flags[4]. Bit 0x80 = "Localized".
            // A PC plugin spells the type "TES4" and stores the flags little-endian; an Xbox 360 plugin
            // stores the type reversed ("4SET") and the flags big-endian, so the same bit is read in the
            // file's own byte order.
            bigEndian = EsmParser.IsBigEndian(header);
            if (!bigEndian &&
                (header[0] != (byte)'T' || header[1] != (byte)'E' || header[2] != (byte)'S' || header[3] != (byte)'4'))
            {
                return false;
            }

            var flags = bigEndian
                ? BinaryPrimitives.ReadUInt32BigEndian(header[8..12])
                : BinaryPrimitives.ReadUInt32LittleEndian(header[8..12]);
            return (flags & LocalizedFlag) != 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static Dictionary<uint, string> LoadTable(
        LayeredGameFileSystem dataFolder, string baseName, string language, string extension, bool lengthPrefixed)
    {
        // Within each loose/archive layer, prefer the full Skyrim language name and then the
        // FO4/FO76 two-letter code. Evaluating the pair layer-by-layer preserves source precedence
        // and avoids opening every archive for a guaranteed full-name miss before trying the code.
        var candidatePaths = LanguageTokens(language)
            .Select(token => $"Strings\\{baseName}_{token}.{extension}")
            .ToArray();
        var bytes = dataFolder.TryReadFirstAvailable(candidatePaths);
        return bytes == null
            ? new Dictionary<uint, string>()
            : ParseTable(bytes, lengthPrefixed);
    }

    private static IEnumerable<string> LanguageTokens(string language)
    {
        yield return language;
        if (TwoLetterLanguageCodes.TryGetValue(language, out var code) &&
            !string.Equals(code, language, StringComparison.OrdinalIgnoreCase))
        {
            yield return code;
        }
    }

    /// <summary>
    ///     Parse a Bethesda string table. Layout: <c>count</c> (u32), <c>dataSize</c> (u32), a
    ///     directory of <c>count</c> × { id (u32), offset (u32) }, then the data section. For
    ///     <c>.STRINGS</c> each entry is a null-terminated string at its offset; for
    ///     <c>.DL/.ILSTRINGS</c> each entry is a u32 length (incl. terminator) followed by the bytes; a length of 0
    ///     or 1 is the empty string, as Fallout4.exe's StringFileInfo reader treats it (claim R6).
    /// </summary>
    internal static Dictionary<uint, string> ParseTable(byte[] data, bool lengthPrefixed)
    {
        var result = new Dictionary<uint, string>();
        if (data.Length < 8)
        {
            return result;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4));
        var directoryBytes = checked((long)count * 8);
        var dataStart = 8 + directoryBytes;
        if (dataStart > data.Length)
        {
            return result;
        }

        for (var i = 0; i < count; i++)
        {
            var entry = 8 + i * 8;
            var stringId = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry, 4));
            var relOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry + 4, 4));
            var start = dataStart + relOffset;
            if (start < dataStart || start >= data.Length)
            {
                continue;
            }

            var value = lengthPrefixed
                ? ReadLengthPrefixed(data, (int)start)
                : ReadNullTerminated(data, (int)start);
            if (value != null)
            {
                result[stringId] = value;
            }
        }

        return result;
    }

    private static string? ReadNullTerminated(byte[] data, int start)
    {
        var end = start;
        while (end < data.Length && data[end] != 0)
        {
            end++;
        }

        return DecodeText(data.AsSpan(start, end - start));
    }

    private static string? ReadLengthPrefixed(byte[] data, int start)
    {
        if (start + 4 > data.Length)
        {
            return null;
        }

        var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(start, 4));
        if (length < 0 || (long)start + 4 + length > data.Length)
        {
            return null;
        }

        // Fallout4.exe's StringFileInfo::ResolveID hands back its empty global for a length of 1 or less
        // (0x1401b7adf in the 2019 symbol exe; Read and verified), whatever the byte after the length word holds.
        if (length <= 1)
        {
            return string.Empty;
        }

        // Length includes the trailing null terminator.
        var textLength = data[start + 4 + length - 1] == 0 ? length - 1 : length;
        return DecodeText(data.AsSpan(start + 4, textLength));
    }

    /// <summary>
    ///     An entry whose bytes are UTF-8 is UTF-8, every other one Windows-1252. No table says which it uses, and
    ///     no string measured leaves it open: every table of Fallout 76 and every translation of Fallout 4 and
    ///     Starfield is UTF-8, and of the English text of those two and Skyrim no accented Windows-1252 string
    ///     happens to be valid UTF-8 (docs/formats/localized-strings-record-views-20261029.md).
    /// </summary>
    private static string DecodeText(ReadOnlySpan<byte> text)
    {
        return !Ascii.IsValid(text) && Utf8.IsValid(text)
            ? Encoding.UTF8.GetString(text)
            : EsmStringUtils.DecodeGameText(text);
    }
}
