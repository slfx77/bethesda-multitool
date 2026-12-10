using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     Reads MIDP record stores from the containers a phone or emulator leaves on disk, and picks the store a Travels
///     game would load. Only containers with a sample are read (<see cref="J2meStoreContainer" />): any other layout is
///     not recognized, never guessed.
///     <para>
///         The game's choice (both games, from their load paths): among the stores it lists, the one with the LARGEST
///         last-modified time strictly above 0; equal times keep the first listed; a store that fails to open is
///         skipped. Stormhold lists every store of its suite; Dawnstar lists only names starting with
///         <see cref="SaveStorePrefix" /> (it also writes <c>elder_firsttime</c>). A container on disk has no listing
///         order, so "first listed" is taken as the first by store name, ordinal (an assumption, stated in the docs).
///     </para>
/// </summary>
internal static class J2meRecordStoreFiles
{
    /// <summary>The name both games give a save store, followed by a number from 1 to 10000.</summary>
    public const string SaveStorePrefix = "es_gamestate";

    /// <summary>The FreeJ2ME-Plus metadata file of one store.</summary>
    public const string FreeJ2meExtension = ".rms";

    private const string NumberedRecordExtension = ".bin";
    private const int MaxMetadataBytes = 1 << 20;
    private const int MaxRecordBytes = 1 << 20;
    private const long MaxStoreBytes = 16L << 20;

    /// <summary>Whether <paramref name="game" />'s own listing includes a store of this name.</summary>
    public static bool IsListedBy(BethesdaGame game, string storeName) => game switch
    {
        BethesdaGame.Stormhold => true,
        BethesdaGame.Dawnstar => storeName.StartsWith(SaveStorePrefix, StringComparison.Ordinal),
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar saves are read.")
    };

    /// <summary>The store <paramref name="game" /> would load from these, or null when it would load none.</summary>
    public static J2meRecordStoreInfo? ChooseAsGame(IEnumerable<J2meRecordStoreInfo> stores, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(stores);
        J2meRecordStoreInfo? chosen = null;
        var newest = 0L;
        foreach (var store in stores.OrderBy(store => store.Name, StringComparer.Ordinal))
        {
            // Strictly greater: a later store with the same time never replaces the first.
            if (IsListedBy(game, store.Name) && store.LastModified is { } time && time > newest)
            {
                newest = time;
                chosen = store;
            }
        }

        return chosen;
    }

    /// <summary>
    ///     The stores of a FreeJ2ME-Plus suite folder (<c>save/rms/&lt;MIDlet-Name&gt;</c>), by store name. A metadata
    ///     file that does not read is skipped, as the game skips a store that fails to open.
    /// </summary>
    public static IReadOnlyList<J2meRecordStoreInfo> ListFreeJ2mePlus(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var stores = new List<J2meRecordStoreInfo>();
        foreach (var path in HostPath.EnumerateFiles(folder, "*" + FreeJ2meExtension))
        {
            if (TryReadFreeJ2meMetadata(path) is { } store)
            {
                stores.Add(store);
            }
        }

        return stores.OrderBy(store => store.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    ///     The store a file names: a FreeJ2ME-Plus <c>.rms</c>, one of its <c>&lt;base&gt;.&lt;id&gt;</c> record files,
    ///     or a record file of a numbered folder. Null for any other file.
    /// </summary>
    public static J2meRecordStoreInfo? TryDescribeFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var name = Path.GetFileName(fullPath);
        var folder = Path.GetDirectoryName(fullPath)!;
        if (name.EndsWith(FreeJ2meExtension, StringComparison.OrdinalIgnoreCase))
        {
            return TryReadFreeJ2meMetadata(fullPath);
        }

        // <base>.<id> beside <base>.rms: the record file names its store.
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Length > 0 && TryParseId(Path.GetExtension(name).TrimStart('.'), out var id) &&
            HostPath.TryResolveExisting(folder, stem + FreeJ2meExtension) is { } metadata && File.Exists(metadata) &&
            TryReadFreeJ2meMetadata(metadata) is { } store)
        {
            return store.Ids.Contains(id) ? store : null;
        }

        return TryParseNumberedName(name, out _) ? TryDescribeNumberedFolder(folder) : null;
    }

    /// <summary>
    ///     A folder holding one file per record named by its id. Null unless every file that looks like a record
    ///     is named once and the ids run from 1 without a gap: a loose folder of numbered files is not a store.
    /// </summary>
    public static J2meRecordStoreInfo? TryDescribeNumberedFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!Directory.Exists(fullPath))
        {
            return null;
        }

        var ids = new SortedSet<int>();
        foreach (var file in Directory.EnumerateFiles(fullPath))
        {
            if (TryParseNumberedName(Path.GetFileName(file), out var id) && !ids.Add(id))
            {
                return null; // "7" and "7.bin" both: which one holds record 7 is not known.
            }
        }

        if (ids.Count == 0 || ids.Min != 1 || ids.Max != ids.Count)
        {
            return null;
        }

        return new J2meRecordStoreInfo(Path.GetFileName(fullPath), null, null, J2meStoreContainer.NumberedFolder,
            fullPath, [.. ids]);
    }

    /// <summary>
    ///     The save store a folder holds: in a FreeJ2ME-Plus suite folder, the newest <see cref="SaveStorePrefix" />
    ///     store above time 0 (the rule both games share before their listings differ); else a numbered folder.
    ///     Null when the folder holds no save store at all.
    /// </summary>
    /// <exception cref="InvalidDataException">The folder holds save stores but the game would load none of them.</exception>
    public static J2meRecordStoreInfo? TryResolveFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var saves = ListFreeJ2mePlus(folder)
            .Where(store => store.Name.StartsWith(SaveStorePrefix, StringComparison.Ordinal)).ToList();
        if (saves.Count == 0)
        {
            return TryDescribeNumberedFolder(folder);
        }

        // Dawnstar's listing is exactly the save stores, so its choice is the shared rule over them.
        return ChooseAsGame(saves, BethesdaGame.Dawnstar) ?? throw new InvalidDataException(
            $"'{folder}': none of its save stores ({string.Join(", ", saves.Select(store => store.Name))}) has a " +
            "last-modified time above 0, so the game would load none of them. Open one store's .rms file to read it.");
    }

    /// <summary>Reads every record the store lists.</summary>
    /// <exception cref="InvalidDataException">A listed record file is missing or too large.</exception>
    public static J2meRecordStore Load(J2meRecordStoreInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var folder = info.Container == J2meStoreContainer.FreeJ2mePlus
            ? Path.GetDirectoryName(info.PrimaryPath)!
            : info.PrimaryPath;
        var stem = Path.GetFileNameWithoutExtension(info.PrimaryPath);
        var records = ImmutableDictionary.CreateBuilder<int, byte[]>();
        var total = 0L;
        foreach (var id in info.Ids)
        {
            var number = id.ToString(CultureInfo.InvariantCulture);
            var path = info.Container == J2meStoreContainer.FreeJ2mePlus
                ? HostPath.TryResolveExisting(folder, stem + "." + number)
                : HostPath.TryResolveExisting(folder, number) is { } bare && File.Exists(bare)
                    ? bare
                    : HostPath.TryResolveExisting(folder, number + NumberedRecordExtension);
            if (path is null || !File.Exists(path))
            {
                throw new InvalidDataException(
                    $"Store '{info.Name}' ({info.PrimaryPath}) lists record {number}, but its file is missing.");
            }

            var length = new FileInfo(path).Length;
            total += length;
            if (length > MaxRecordBytes || total > MaxStoreBytes)
            {
                throw new InvalidDataException(
                    $"Store '{info.Name}': record {number} ({length:N0} bytes) is larger than a MIDP record store holds.");
            }

            records.Add(id, File.ReadAllBytes(path));
        }

        return new J2meRecordStore(info, records.ToImmutable());
    }

    private static J2meRecordStoreInfo? TryReadFreeJ2meMetadata(string rmsPath)
    {
        var file = new FileInfo(rmsPath);
        if (!file.Exists || file.Length > MaxMetadataBytes)
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(rmsPath));
        }
        // Unparsable or unopenable: skipped, as the game skips a store that fails to open.
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("recordName", out var name) || name.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("ids", out var idList) || idList.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var ids = new SortedSet<int>();
            foreach (var id in idList.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var value) || value <= 0 ||
                    !ids.Add(value))
                {
                    return null;
                }
            }

            long? modified = root.TryGetProperty("lastModified", out var time) &&
                             time.ValueKind == JsonValueKind.Number && time.TryGetInt64(out var milliseconds)
                ? milliseconds
                : null;
            var owner = root.TryGetProperty("ownerName", out var midlet) && midlet.ValueKind == JsonValueKind.String
                ? midlet.GetString()
                : null;
            return new J2meRecordStoreInfo(name.GetString()!, modified, owner, J2meStoreContainer.FreeJ2mePlus,
                file.FullName, [.. ids]);
        }
    }

    private static bool TryParseNumberedName(string name, out int id)
    {
        var digits = name.EndsWith(NumberedRecordExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^NumberedRecordExtension.Length]
            : name;
        return TryParseId(digits, out id);
    }

    private static bool TryParseId(string digits, out int id)
    {
        id = 0;
        return digits.Length is > 0 and <= 9 && digits.All(char.IsAsciiDigit) && digits[0] != '0' &&
               int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }
}
