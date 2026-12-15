using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     The Van Buren prototype's <c>.grp</c> behind the backend seam, so the whole <c>archive</c>
///     group works on one. Immutable after open; the file is read once into memory because the
///     largest archive in the build is 232 MB and its entries are read in bulk rather than sampled.
///     <para>
///         ⚠ Entries carry NO names in the container, only an offset and a size. Beside the build's
///         <c>resource.rht</c> each is listed by its authored file name (<c>CR_Ant.skl</c>,
///         <see cref="VanBurenResourceNames" />); elsewhere by a synthetic one (<c>NNNNN.&lt;TAG&gt;</c>, from the
///         payload's own leading tag), stable because entry ORDER is stable.
///     </para>
///     <para>
///         A head is copied out of the held bytes alone (<see cref="ReadPrefix" />), so the asset tree's content sniff
///         reads 80 bytes of a sound however large it is.
///     </para>
/// </summary>
internal sealed class VanBurenGrpBackend : IPrefixArchiveBackend
{
    private readonly VanBurenGrpArchive _archive;
    private readonly byte[] _bytes;

    public VanBurenGrpBackend(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _archive = VanBurenGrpArchive.Open(path, out _bytes);
    }

    public string FormatName => "GRP (Van Buren)";

    public string PlatformLabel => "PC";

    public int TotalFiles => _archive.Entries.Count;

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(_archive.Entries.Count);
        foreach (var entry in _archive.Entries)
        {
            list.Add(new ArchiveEntry(
                entry.Name,
                string.Empty,
                entry.Name,
                Path.GetExtension(entry.Name).ToLowerInvariant(),
                entry.Size,
                entry.Offset,
                false,
                entry));
        }

        return list;
    }

    public byte[] Extract(ArchiveEntry entry)
    {
        return VanBurenGrpArchive.Read(_bytes, RecordOf(entry));
    }

    /// <inheritdoc />
    public byte[] ReadPrefix(ArchiveEntry entry, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var record = RecordOf(entry);

        // The parser's tiling gate put every member inside the bytes, so its offset fits an int.
        return _bytes.AsSpan(checked((int)record.Offset), Math.Min(count, record.Size)).ToArray();
    }

    private static VanBurenGrpEntry RecordOf(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Record is not VanBurenGrpEntry record)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        return record;
    }

    public void Dispose()
    {
        // Nothing to release: the archive is a byte array, held for the lifetime of the backend.
    }
}
