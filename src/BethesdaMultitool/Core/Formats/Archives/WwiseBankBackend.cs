using BethesdaMultitool.Core.Formats.Audio.Wwise;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     A Wwise sound bank (<c>.bnk</c>, <see cref="WwiseBank" />) behind the backend seam, so Explore &gt; Assets opens
///     it and plays what it embeds. Each medium is listed under the name Wwise gives a loose one,
///     <c>&lt;id&gt;.wem</c>, and handed over as stored: a Wwise sound plays as a loose <c>.wem</c> does, and plugin
///     data (no RIFF file) does not play. A bank that embeds nothing lists nothing. Starfield's largest bank is 44 MB;
///     the bank is kept in memory.
/// </summary>
internal sealed class WwiseBankBackend : IArchiveBackend
{
    private readonly WwiseBank _bank;
    private readonly long _length;

    private WwiseBankBackend(WwiseBank bank, long length)
    {
        _bank = bank;
        _length = length;
    }

    public string FormatName => "BNK (Wwise sound bank)";

    public string PlatformLabel => "PC";

    public int TotalFiles => _bank.Media.Count;

    public long? ContainerSizeBytes => _length;

    /// <summary>Whether the file opens with a bank's <c>BKHD</c> chunk.</summary>
    /// <param name="path">A file.</param>
    /// <returns>True for a bank; a damaged one is claimed too, and <see cref="Open" /> says what is wrong.</returns>
    public static bool TryProbe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> head = stackalloc byte[WwiseBank.ChunkHeaderLength];
        return stream.ReadAtLeast(head, head.Length, false) == head.Length && WwiseBank.IsBank(head);
    }

    /// <summary>Opens a bank.</summary>
    /// <param name="path">The bank.</param>
    /// <returns>The backend.</returns>
    /// <exception cref="InvalidDataException">The chunks do not fill the file, or a medium lies outside.</exception>
    public static WwiseBankBackend Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var bytes = File.ReadAllBytes(path);
        return new WwiseBankBackend(WwiseBank.Parse(bytes, Path.GetFileName(path)), bytes.Length);
    }

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(_bank.Media.Count);
        foreach (var medium in _bank.Media)
        {
            var name = medium.FileName;
            list.Add(new ArchiveEntry(name, string.Empty, name, ".wem", medium.Bytes.Length, medium.FileOffset, false,
                medium));
        }

        return list;
    }

    public byte[] Extract(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Record is not WwiseBankMedium medium)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        return medium.Bytes.ToArray();
    }

    public void Dispose()
    {
        // The bank is in memory: there is no handle to close.
    }
}
