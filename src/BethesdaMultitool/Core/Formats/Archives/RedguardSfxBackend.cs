using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     Redguard's effect bank <c>sound\MAIN.SFX</c> behind the backend seam, so Explore &gt; Assets opens it and plays
///     each effect. The bank stores no names: its 118 sounds are listed by their position, under the names
///     <c>audio decode</c> writes (<c>sfx_000.wav</c> to <c>sfx_117.wav</c>), and each is handed over as a WAV of its
///     samples as stored, at its own rate (11,025 or 22,050 Hz) and depth (8 or 16 bits), without the 27-byte record
///     header no player reads. The bank is small (4.5 MB) and kept in memory.
/// </summary>
internal sealed class RedguardSfxBackend : IArchiveBackend
{
    private readonly RedguardSfxFile _bank;
    private readonly long _length;

    private RedguardSfxBackend(RedguardSfxFile bank, long length)
    {
        _bank = bank;
        _length = length;
    }

    public string FormatName => "SFX (Redguard)";

    public string PlatformLabel => "DOS";

    public int TotalFiles => _bank.Sounds.Count;

    public long? ContainerSizeBytes => _length;

    /// <summary>The name a sound is listed and written under.</summary>
    /// <param name="index">Its position in the bank.</param>
    /// <returns>The name, such as <c>sfx_017.wav</c>.</returns>
    internal static string NameOf(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"sfx_{index:D3}.wav");
    }

    /// <summary>Whether the file opens with the bank's <c>FXHD</c> chunk.</summary>
    /// <param name="path">A file.</param>
    /// <returns>True for a bank; a damaged one is claimed too, and <see cref="Open" /> says what is wrong.</returns>
    public static bool TryProbe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> head = stackalloc byte[RedguardSfxFile.ChunkHeaderLength];
        return stream.ReadAtLeast(head, head.Length, false) == head.Length && RedguardSfxFile.IsSfxFile(head);
    }

    /// <summary>Opens a bank.</summary>
    /// <param name="path">The bank.</param>
    /// <returns>The backend.</returns>
    /// <exception cref="InvalidDataException">The sounds do not fill the bank's data exactly.</exception>
    public static RedguardSfxBackend Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var bytes = File.ReadAllBytes(path);
        return new RedguardSfxBackend(RedguardSfxFile.Parse(bytes, Path.GetFileName(path)), bytes.Length);
    }

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(_bank.Sounds.Count);
        foreach (var sound in _bank.Sounds)
        {
            var name = NameOf(sound.Index);
            list.Add(new ArchiveEntry(name, string.Empty, name, ".wav", WavWriter.HeaderLength + sound.Samples.Length,
                0, false, sound));
        }

        return list;
    }

    public byte[] Extract(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Record is not RedguardSfxSound sound)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        return WavWriter.BuildPcm(sound.Samples.Span, sound.SampleRate, sound.BitsPerSample, 1);
    }

    public void Dispose()
    {
        // The bank is in memory: there is no handle to close.
    }
}
