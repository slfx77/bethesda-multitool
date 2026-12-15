using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Naming;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     Classic BSA (Morrowind v0x100 and Oblivion..SkyrimSE v103-105) behind the backend seam — a
///     thin adapter over <see cref="BsaExtractor" />, which keeps the memory-mapped extraction,
///     folder tree, and the Xbox-360 conversion toggles that <see cref="MarkShared" /> locks out.
///     <para>
///         A nameless Morrowind Xbox archive (<see cref="BsaHeader.IsNameless" />) lists its entries under the names
///         <see cref="Tes3ArchiveNamer" /> derives from the build around it, once per archive on the first listing; an
///         entry no name reaches keeps its stored identity, <c>unknown_</c>, hash and payload extension. The parsed
///         records are left as stored (no name, the hash), and extraction to disk still writes that stored identity.
///     </para>
/// </summary>
internal sealed class BsaBackend : IArchiveBackend, IBsaExtractorSource
{
    private readonly Lazy<Tes3ArchiveNames?> _namelessNames;

    public BsaBackend(BsaExtractor extractor)
    {
        Extractor = extractor;
        _namelessNames = new Lazy<Tes3ArchiveNames?>(() => extractor.Archive.Header.IsNameless
            ? Tes3ArchiveNamer.NameFromInstall(extractor)
            : null);
    }

    /// <summary>
    ///     The backing extractor — the hook for the inherently BSA/Xbox-360 conversion path
    ///     (DDX→DDS, XMA→WAV, NIF endian swap), which has no analogue in any other family.
    /// </summary>
    public BsaExtractor Extractor { get; }

    /// <summary>
    ///     The listing names of a nameless Morrowind Xbox archive, with each one's provenance and the hashes two
    ///     candidates reached (derived on first use, then cached per archive by <see cref="Tes3ArchiveNamer" />); null
    ///     for every other archive. The first use pays the naming under the lazy value's lock, so a second listing of
    ///     the same backend waits for it (the package receipt measures the work: a read of the master, the archive's
    ///     NIF and KF payloads and the executables), and nothing can cancel it (the namer takes no token). A failure
    ///     the namer catches (any but running out of memory; a cancellation cannot occur), a transient one included,
    ///     is logged and caches the hash listing for this backend's life: the archive lists by hash until it is
    ///     reopened. An <see cref="OutOfMemoryException" /> propagates, and the lazy value (ExecutionAndPublication)
    ///     caches it: every later listing of this backend rethrows it.
    /// </summary>
    internal Tes3ArchiveNames? NamelessNames => _namelessNames.Value;

    public string FormatName => "BSA";

    public string PlatformLabel => Extractor.Archive.Platform;

    public int TotalFiles => Extractor.Archive.TotalFiles;

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var defaultCompressed = Extractor.Archive.Header.DefaultCompressed;
        if (NamelessNames is { } names)
        {
            return Extractor.Archive.AllFiles
                .Select((f, index) => ToEntry(f, names.PathOf(index, f), defaultCompressed))
                .ToList();
        }

        return Extractor.Archive.Folders
            .SelectMany(static folder => folder.Files)
            .Select(f => ToEntry(f, defaultCompressed))
            .ToList();
    }

    public IEnumerable<string> EnumerateFilePaths()
    {
        var names = NamelessNames;
        var index = 0;
        foreach (var folder in Extractor.Archive.Folders)
        {
            foreach (var file in folder.Files)
            {
                yield return names is null ? file.FullPath : names.PathOf(index, file);
                index++;
            }
        }
    }

    public byte[] Extract(ArchiveEntry entry)
    {
        return entry.Record is BsaFileRecord record
            ? Extractor.ExtractFile(record)
            : throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
    }

    public async Task<bool> ExtractToDiskAsync(ArchiveEntry entry, string outputDir, bool overwrite)
    {
        if (entry.Record is not BsaFileRecord record)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        var result = await Extractor.ExtractFileToDiskAsync(record, outputDir, overwrite).ConfigureAwait(false);
        return result.Success;
    }

    public void MarkShared()
    {
        Extractor.MarkShared();
    }

    public Dictionary<string, int> GetExtensionStats()
    {
        return Extractor.GetExtensionStats();
    }

    public Dictionary<string, int> GetFolderStats()
    {
        return Extractor.GetFolderStats();
    }

    public void Dispose()
    {
        Extractor.Dispose();
    }

    /// <summary>
    ///     The entry for <paramref name="record" /> listed under <paramref name="fullPath" />, its folder and name
    ///     split at the last backslash: a nameless archive's derived name, or the request that found the entry by hash.
    /// </summary>
    internal static ArchiveEntry ToEntry(BsaFileRecord record, string fullPath, bool defaultCompressed)
    {
        var separator = fullPath.LastIndexOf('\\');
        return new ArchiveEntry(
            fullPath,
            separator >= 0 ? fullPath[..separator] : string.Empty,
            fullPath[(separator + 1)..],
            ExtensionOf(fullPath),
            record.Size,
            record.Offset,
            defaultCompressed != record.CompressionToggle,
            record);
    }

    internal static ArchiveEntry ToEntry(BsaFileRecord f, bool defaultCompressed)
    {
        return new ArchiveEntry(
            f.FullPath,
            f.Folder?.Name ?? string.Empty,
            f.Name ?? f.FullPath,
            ExtensionOf(f.FullPath),
            f.Size,
            f.Offset,
            defaultCompressed != f.CompressionToggle,
            f);
    }

    private static string ExtensionOf(string fullPath)
    {
        var ext = Path.GetExtension(fullPath);
        return string.IsNullOrEmpty(ext) ? string.Empty : ext.ToLowerInvariant();
    }
}
