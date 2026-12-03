namespace BethesdaMultitool.Core.Formats.InstallShield;

/// <summary>
/// One immutable compressed-chunk index shared by independent readers of a nested archive.
/// Indexing reads only length words; each reader owns its position and one decoded chunk.
/// The containing set must outlive this object and all streams it opens.
/// </summary>
internal sealed class InstallShieldRandomAccessFile
{
    private readonly InstallShieldSet.StoredReader _stored;
    private readonly Lazy<long[]>? _starts;

    internal InstallShieldRandomAccessFile(InstallShieldSet.StoredReader stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        _stored = stored;
        // Named TES3 and v103 BSAs use 32-bit member offsets.
        if (stored.File.ExpandedSize > uint.MaxValue)
        {
            throw new InvalidDataException("A nested installer archive exceeds its 32-bit offset domain.");
        }
        if (stored.File.IsCompressed)
        {
            _starts = new Lazy<long[]>(() => IndexChunks(stored));
        }
    }

    internal static long[] IndexChunks(InstallShieldSet.StoredReader stored)
    {
        var count = checked((int)((stored.File.ExpandedSize + InstallShieldSet.ChunkSize - 1) /
                                  InstallShieldSet.ChunkSize));
        var starts = new long[count + 1];
        for (var index = 0; index < count; index++)
        {
            starts[index + 1] = starts[index] + sizeof(ushort) +
                               InstallShieldSet.ReadChunkLength(stored, starts[index], index);
        }
        if (starts[^1] != stored.Length)
        {
            throw new InvalidDataException("A nested archive's compressed chunks do not cover its stored entry.");
        }
        return starts;
    }

    // A v103 directory is sequential. Browsing a textures BSA reads only its first few chunks,
    // leaving the full immutable random-access index for a subsequent payload read.
    internal Stream OpenDirectoryRead() => new InstallShieldSetStream(_stored);

    internal Stream OpenRead() => new InstallShieldSetStream(_stored, _starts?.Value);
}
