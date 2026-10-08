using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Daggerfall's MAPS.BSA seen as a container of DUNGEONS (cut-2 SCENE-3D plan, slice S3): one entry per dungeon record
///     of the 62 <c>MAPDITEM.nnn</c> region tables, at the virtual path <c>&lt;region name&gt;/&lt;dungeon name&gt;</c>
///     (for example <c>Daggerfall/Privateer's Hold</c>), whose bytes are exactly that record
///     (<see cref="DaggerfallDungeonRecord" />). The scene shell opens it for a MAPS.BSA input in place of the archive's
///     own entries, so <c>scene info MAPS.BSA -e "Daggerfall/Privateer's Hold"</c> and <c>scene convert MAPS.BSA --all</c>
///     address whole dungeons, which the archive's four entries per region cannot.
/// </summary>
/// <remarks>
///     <para>
///         Recognition is by the archive's own directory, not its file name: a name-record XnGine BSA of exactly the 248
///         entries <c>MAPNAMES</c>, <c>MAPTABLE</c>, <c>MAPPITEM</c> and <c>MAPDITEM</c> for regions 000 to 061 (retail
///         MAPS.BSA, measured). Anything else answers null and the shell keeps the plain archive source.
///     </para>
///     <para>
///         Each <c>MAPDITEM.nnn</c> entry (at most <see cref="MaximumIndexEntryBytes" />; the retail maximum is 204,735) is
///         a u32 dungeon count, eight bytes per dungeon (a u32 record offset from the end of the table, a u16, a u16
///         exterior location id), then the records. The two u16 fields are container data outside the record, so each
///         entry's provenance carries them (<c>table entry word 0x....</c>, undecoded, and <c>exterior location n</c>),
///         and the dungeon reader's record row keeps that provenance. Every record is cut to its exact length and parsed
///         (<see cref="DaggerfallDungeonRecord.TryParse" />); a record that does not parse, or a table that points outside
///         its entry, makes the open fail with <see cref="InvalidDataException" /> naming it, never a silent omission.
///         Region names are the game's list (<see cref="DaggerfallMapsFile.RegionNames" />); measured, the 4,232 retail
///         paths are unique without regard to case, and a later repeat would be listed as <c>name~k</c> (k from 1). A
///         path separator inside a name would be listed as <c>_</c> (no retail name has one).
///     </para>
///     <para>
///         The records (1.2 MB in all on retail) are copied at open and served from memory; references carry no
///         occurrence token, like <see cref="SceneArchiveSource" />, and a reference from another source is refused.
///     </para>
///     <para>
///         <see cref="FindEntry" /> (the Daggerfall world adapter, slice S6 of the one world viewer) finds the record a
///         location's dungeon is, by its region and exterior location id, the way <see cref="DaggerfallMapsFile" /> attaches
///         a dungeon to a location: the first record of the region's table whose entry names that id.
///     </para>
/// </remarks>
internal sealed class DaggerfallDungeonSource : IAssetSource
{
    /// <summary>The largest <c>MAPDITEM.nnn</c> entry the source reads (retail maximum 204,735 bytes).</summary>
    public const int MaximumIndexEntryBytes = 4 * 1024 * 1024;

    /// <summary>The dungeon table entry prefix inside MAPS.BSA.</summary>
    public const string DungeonTablePrefix = "MAPDITEM.";

    private static readonly string[] RegionTablePrefixes = ["MAPNAMES.", "MAPTABLE.", "MAPPITEM.", DungeonTablePrefix];

    private readonly Dictionary<(int Region, ushort Exterior), Dungeon> _byExterior = [];
    private readonly Dictionary<string, Dungeon> _byPath;
    private readonly IReadOnlyList<Dungeon> _order;
    private bool _disposed;

    private DaggerfallDungeonSource(string displayName, IReadOnlyList<Dungeon> order)
    {
        DisplayName = displayName;
        Id = "bmt-daggerfall-dungeons-" + Guid.NewGuid().ToString("N");
        _order = order;
        _byPath = new Dictionary<string, Dungeon>(PathComparer);
        foreach (var dungeon in order)
        {
            _byPath.Add(dungeon.Path, dungeon);
            _byExterior.TryAdd((dungeon.Region, dungeon.Exterior), dungeon);
        }
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>The number of dungeons listed.</summary>
    public int Count => _order.Count;

    /// <summary>
    ///     Opens a MAPS.BSA as a dungeon container when its directory is Daggerfall's world index (see the type remarks),
    ///     else answers null.
    /// </summary>
    /// <param name="archivePath">The archive on disk.</param>
    /// <returns>The source the caller owns and disposes, or null when the archive is not Daggerfall's MAPS.BSA.</returns>
    /// <exception cref="InvalidDataException">The archive is MAPS.BSA but a dungeon table or record is malformed.</exception>
    public static DaggerfallDungeonSource? TryOpen(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        XnGineBsaArchive archive;
        try
        {
            archive = XnGineBsaParser.Parse(archivePath);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (!IsWorldIndex(archive))
        {
            return null;
        }

        var tables = new byte[]?[DaggerfallMapsFile.RegionCount];
        using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        foreach (var entry in archive.Entries)
        {
            if (!TryRegion(entry.Name, DungeonTablePrefix, out var region))
            {
                continue;
            }

            if (entry.Compressed)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name} is stored compressed; the dungeon tables are read as stored and none is compressed."));
            }

            if (entry.Size > MaximumIndexEntryBytes)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name} holds {entry.Size} bytes, more than the {MaximumIndexEntryBytes}-byte dungeon table bound."));
            }

            var bytes = new byte[entry.Size];
            stream.Position = entry.Offset;
            stream.ReadExactly(bytes);
            tables[region] = bytes;
        }

        return Create(Path.GetFileName(archivePath) + " (dungeons)", tables);
    }

    /// <summary>Builds the source from the 62 regions' <c>MAPDITEM</c> bytes (null or empty for a region with none).</summary>
    /// <param name="displayName">The source's display name.</param>
    /// <param name="tables">Per region index, its dungeon table bytes.</param>
    /// <returns>The source.</returns>
    /// <exception cref="InvalidDataException">A table or record is malformed (see the type remarks).</exception>
    public static DaggerfallDungeonSource Create(string displayName, IReadOnlyList<byte[]?> tables)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.Count > DaggerfallMapsFile.RegionCount)
        {
            throw new ArgumentException("MAPS.BSA has 62 regions.", nameof(tables));
        }

        var culture = CultureInfo.InvariantCulture;
        var order = new List<Dungeon>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var region = 0; region < tables.Count; region++)
        {
            var table = tables[region];
            if (table is null || table.Length == 0)
            {
                continue;
            }

            var entry = DungeonTablePrefix + region.ToString("D3", culture);
            if (table.Length < 4)
            {
                throw new InvalidDataException(string.Create(culture, $"{entry} is {table.Length} bytes; a count needs 4."));
            }

            var count = BinaryPrimitives.ReadUInt32LittleEndian(table);
            var tableEnd = 4 + 8L * count;
            if (tableEnd > table.Length)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{entry} declares {count} dungeons; its offset table needs {tableEnd} of its {table.Length} bytes."));
            }

            for (var ordinal = 0; ordinal < count; ordinal++)
            {
                var start = tableEnd + BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4 + 8 * ordinal));
                if (start + 4 > table.Length)
                {
                    throw new InvalidDataException(string.Create(culture,
                        $"{entry} dungeon {ordinal} starts at {start}, past the {table.Length}-byte entry."));
                }

                var length = DaggerfallDungeonRecord.LengthFor(BinaryPrimitives.ReadUInt32LittleEndian(
                    table.AsSpan((int)start)));
                if (start + length > table.Length)
                {
                    throw new InvalidDataException(string.Create(culture,
                        $"{entry} dungeon {ordinal} needs {length} bytes at {start}, past the {table.Length}-byte entry."));
                }

                var bytes = table.AsSpan((int)start, (int)length).ToArray();
                if (!DaggerfallDungeonRecord.TryParse(bytes, out var record, out var reason))
                {
                    throw new InvalidDataException(string.Create(culture, $"{entry} dungeon {ordinal}: {reason}."));
                }

                var name = DaggerfallMapsFile.RegionNames[region] + "/" +
                           record.Name.Replace('/', '_').Replace('\\', '_');
                var repeat = seen.GetValueOrDefault(name);
                seen[name] = repeat + 1;
                var path = repeat == 0 ? name : string.Create(culture, $"{name}~{repeat}");
                var word = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(4 + 8 * ordinal + 4));
                var exterior = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(4 + 8 * ordinal + 6));
                order.Add(new Dungeon(path, bytes, string.Create(culture,
                    $"{displayName}|{entry}|dungeon {ordinal} at {start}+{length}" +
                    $"|table entry word 0x{word:X4}, exterior location {exterior}"), region, exterior));
            }
        }

        return new DaggerfallDungeonSource(displayName, order.AsReadOnly());
    }

    /// <summary>
    ///     The entry of the dungeon a region's MAPDITEM table keys by an exterior location id: the first such record in table
    ///     order, the one <see cref="DaggerfallMapsFile" /> attaches to the location whose exterior header carries that id
    ///     (it keeps the first of a repeated id), as <see cref="EnumerateAsync" /> lists it.
    /// </summary>
    /// <param name="region">The region index, 0 to 61.</param>
    /// <param name="exteriorLocationId">The exterior location id (the location header's u16 at +33).</param>
    /// <returns>The entry, or null when the region's table keys no record by that id.</returns>
    internal AssetEntry? FindEntry(int region, ushort exteriorLocationId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _byExterior.TryGetValue((region, exteriorLocationId), out var dungeon)
            ? new AssetEntry(new AssetReference(Id, dungeon.Path), dungeon.Bytes.Length, Provenance: dungeon.Provenance)
            : null;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        foreach (var dungeon in _order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (normalized is null || AssetPath.IsWithin(dungeon.Path, normalized, PathComparer))
            {
                yield return new AssetEntry(new AssetReference(Id, dungeon.Path), dungeon.Bytes.Length,
                    Provenance: dungeon.Provenance);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference belongs to another source or carries an occurrence token.</exception>
    /// <exception cref="FileNotFoundException">The path names no dungeon.</exception>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not null)
        {
            throw new ArgumentException("The reference was not issued by this dungeon source.", nameof(reference));
        }

        if (!_byPath.TryGetValue(reference.Path, out var dungeon))
        {
            throw new FileNotFoundException("The path names no dungeon of this MAPS.BSA.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(dungeon.Bytes, writable: false));
    }

    /// <summary>Forgets the records; later calls are refused.</summary>
    public ValueTask DisposeAsync()
    {
        _disposed = true;
        return ValueTask.CompletedTask;
    }

    /// <summary>Whether a directory is Daggerfall's world index: the 248 region tables and nothing else.</summary>
    /// <param name="archive">The parsed XnGine BSA.</param>
    /// <returns>True for MAPS.BSA.</returns>
    internal static bool IsWorldIndex(XnGineBsaArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        if (archive.IsNumbered || archive.Entries.Count != RegionTablePrefixes.Length * DaggerfallMapsFile.RegionCount)
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            if (!RegionTablePrefixes.Any(prefix => TryRegion(entry.Name, prefix, out _)) || !names.Add(entry.Name))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a name is a region table <paramref name="prefix" /> + three digits below 62, and which region.</summary>
    private static bool TryRegion(string name, string prefix, out int region)
    {
        region = -1;
        if (name.Length != prefix.Length + 3 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
            value >= DaggerfallMapsFile.RegionCount)
        {
            return false;
        }

        region = value;
        return true;
    }

    /// <summary>One listed dungeon.</summary>
    /// <param name="Path">Its virtual path.</param>
    /// <param name="Bytes">Its record bytes.</param>
    /// <param name="Provenance">Where in MAPS.BSA the record lies.</param>
    /// <param name="Region">Its region index.</param>
    /// <param name="Exterior">The exterior location id its table entry names.</param>
    private sealed record Dungeon(string Path, byte[] Bytes, string Provenance, int Region, ushort Exterior);
}
