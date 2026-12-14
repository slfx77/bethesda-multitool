namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     A backend that reads an entry's first bytes where they are stored, without reading the rest of the entry: what
///     <c>ArchiveFileSystem.TryReadPrefix</c> serves the asset tree's content sniff from (<c>AssetTreeBuilder.HeadReader</c>).
///     The Van Buren <c>.grp</c> holds its whole file in memory and a Brotherhood of Steel clump reads its sections by
///     position, so for both a head costs only the bytes asked for. Measured 2026-12-14
///     (CLASSIC-AUDIO-PLAY tools/measure_vanburen_grp.py, measure_bos_clumps.py): four of Sounds.grp's 113 sounds are
///     larger than the 4 MiB the sniff reads whole, the largest 60,977,708 bytes, and the Xbox disc's 230 clumps hold
///     21,905 sections, each of which would otherwise be read whole to test 80 bytes.
/// </summary>
internal interface IPrefixArchiveBackend : IArchiveBackend
{
    /// <summary>Reads up to <paramref name="count" /> leading bytes of an entry. Thread-safe.</summary>
    /// <param name="entry">An entry produced by this backend's <see cref="IArchiveBackend.ListFiles" />.</param>
    /// <param name="count">The most bytes to read.</param>
    /// <returns>
    ///     The entry's first <c>min(count, size)</c> bytes: the bytes <see cref="IArchiveBackend.Extract" /> returns for
    ///     the entry begin with them.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> is negative.</exception>
    byte[] ReadPrefix(ArchiveEntry entry, int count);
}
