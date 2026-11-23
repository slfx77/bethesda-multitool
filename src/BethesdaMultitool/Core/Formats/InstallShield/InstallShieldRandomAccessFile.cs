namespace BethesdaMultitool.Core.Formats.InstallShield;

/// <summary>
/// One immutable compressed-chunk index shared by independent readers of a nested archive.
/// Indexing reads only length words; each reader owns its position and one decoded chunk.
/// The containing set must outlive this object and all streams it opens.
/// </summary>
internal sealed class InstallShieldRandomAccessFile
{
    private readonly InstallShieldSet.StoredReader _stored;
    private readonly long[]? _starts;

    internal InstallShieldRandomAccessFile(InstallShieldSet.StoredReader stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        _stored = stored;
        // This entry point is for bounded TES3 BSAs, not arbitrary giant installer payloads.
        if (stored.File.ExpandedSize > uint.MaxValue)
        {
            throw new InvalidDataException("A nested Morrowind archive exceeds its 32-bit offset domain.");
        }
        if (!stored.File.IsCompressed)
        {
            return;
        }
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
        _starts = starts;
    }

    internal Stream OpenRead() => new InstallShieldSetStream(_stored, _starts);
}
