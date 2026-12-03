using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The talkers' voices (BS-DIALOGUE-SPRITE): WAVES.BSA, which GAME.EXE opens at startup as
///     <c>sprintf("%sBATSPIRE\waves.bsa", pathcd)</c> (0xD51DB, 0x1F25D..0x1F29E) and in which it finds a step's
///     <c>&lt;code&gt;.WAV</c>, ignoring case (sub_7816c at 0x2DD4D): 775 RIFF PCM entries, 11,025 Hz 8-bit mono, the
///     same 103,935,786 bytes on the 1997 CD and in the Steam image (read 3.1, verify 43 and S5). Looked for, in this
///     order, in the install (the GAMEDATA folder's parent): a loose <c>WAVES.BSA</c>, as the CD's <c>batspire</c>
///     holds it, read where it lies; else <c>BATSPIRE\WAVES.BSA</c> inside <c>Battlespire.bin</c>, the image the Steam
///     build's DOSBox mounts as D: (SPIRE.CFG <c>pathcd D:\</c>). That image's sectors are raw, so the archive is
///     extracted from it whole, within <see cref="ImageArchiveAllowanceBytes" />, and held in memory (about 104 MB)
///     while the voices are open.
/// </summary>
internal sealed class BattlespireVoiceArchive : IDisposable
{
    /// <summary>The archive's name.</summary>
    public const string ArchiveName = "WAVES.BSA";

    /// <summary>The Steam build's disc image, beside GAME.EXE.</summary>
    public const string ImageName = "Battlespire.bin";

    /// <summary>The archive's path inside the image.</summary>
    public const string ImageEntry = @"BATSPIRE\WAVES.BSA";

    /// <summary>The most an archive extracted from the image may hold: 128 MiB (retail: 103,935,786 bytes).</summary>
    public const long ImageArchiveAllowanceBytes = 128L * 1024 * 1024;

    private readonly ArchiveHandle? _archive;

    private BattlespireVoiceArchive(ArchiveHandle? archive, string? source)
    {
        _archive = archive;
        Source = archive is null ? null : source;
    }

    /// <summary>Whether an archive was found.</summary>
    public bool HasArchive => _archive is not null;

    /// <summary>Where the archive was read: its path, or the image's path and the entry; null for none.</summary>
    public string? Source { get; }

    /// <summary>The archive's entries; 0 for none.</summary>
    public int Count => _archive?.TotalFiles ?? 0;

    /// <summary>Opens an install's voices; an install with neither source gives voices that hold nothing.</summary>
    /// <param name="installRoot">The folder holding GAME.EXE and GAMEDATA.</param>
    /// <returns>The voices.</returns>
    public static BattlespireVoiceArchive Open(string installRoot)
    {
        ArgumentNullException.ThrowIfNull(installRoot);
        if (HostPath.TryResolveExisting(installRoot, ArchiveName) is { } loose && File.Exists(loose))
        {
            return new BattlespireVoiceArchive(ArchiveReader.Open(loose), loose);
        }

        if (HostPath.TryResolveExisting(installRoot, ImageName) is { } image && File.Exists(image))
        {
            return new BattlespireVoiceArchive(OpenFromImage(image), image + "|" + ImageEntry);
        }

        return Missing();
    }

    /// <summary>Voices that hold nothing: an install whose archive is absent or cannot be opened.</summary>
    /// <returns>The voices.</returns>
    public static BattlespireVoiceArchive Missing()
    {
        return new BattlespireVoiceArchive(null, null);
    }

    /// <summary>The archive's bytes as the image holds them, or null when the image holds no such file.</summary>
    /// <param name="imagePath">The disc image.</param>
    /// <returns>The bytes, or null.</returns>
    public static byte[]? ExtractFromImage(string imagePath)
    {
        ArgumentNullException.ThrowIfNull(imagePath);
        using var image = ArchiveReader.Open(imagePath);
        return image.FindEntry(ImageEntry) is { } entry
            ? image.ExtractBounded(entry, ImageArchiveAllowanceBytes)
            : null;
    }

    /// <summary>A voice file's bytes, found ignoring case, or null when the archive holds none.</summary>
    /// <param name="voice">The file name ("SK1A11.WAV").</param>
    /// <returns>The RIFF bytes, or null.</returns>
    public byte[]? Read(string voice)
    {
        ArgumentNullException.ThrowIfNull(voice);
        return _archive?.ReadFile(voice);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _archive?.Dispose();
    }

    private static ArchiveHandle? OpenFromImage(string imagePath)
    {
        return ExtractFromImage(imagePath) is { } bytes ? ArchiveReader.TryOpenInMemory(bytes, ArchiveName) : null;
    }
}
