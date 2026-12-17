// Structure and sector handling ported from NeversoftMultitool,
// src/NeversoftMultitool/Core/Formats/DiscImage/DiscImageArchive.cs at commit 314bc9e0
// (2026-08-14), reshaped onto this repository's IArchiveBackend seam.

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.DiscImage.Chd;

namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>
///     CD images behind the archive seam: plain <c>.iso</c> (ISO9660), <c>.cue</c> +
///     <c>.bin</c> (redump raw 2352-byte sectors, single- or multi-file; the Steam releases of Redguard and
///     Battlespire name the sheet <c>.ins</c>), and <c>.chd</c> (MAME's
///     compressed container, CD- or DVD-shaped, read natively by <see cref="ChdFile" /> — the
///     form every optical original in the corpus is stored in). Data files list under
///     their ISO9660 paths and extract through the filesystem; a file that turns out to hold
///     Mode2 Form2 sectors (XA audio/video streams) extracts as a 2336-byte-sector stream so its
///     subheaders survive; CD audio tracks list as <c>audio/trackNN.wav</c> and extract as 44.1 kHz
///     16-bit stereo WAV — which is how Redguard's and Battlespire's Redbook music reaches disk.
///     <para>
///         The classic-game CD media this serves: Redguard Disc 1 (the install tree, including
///         the 3dfx <c>fxart</c> the Steam build omits), Disc 2 (the Smacker movies plus six
///         audio tracks) and the Battlespire disc (seven audio tracks). Steam's Redguard holds Disc 2 again as
///         <c>REDGUARD.bin</c>, one file whose seven tracks its sheet <c>REDGUARD.ins</c> divides.
///     </para>
/// </summary>
internal sealed class DiscImageBackend : IArchiveBackend
{
    private const int SectorSize = 2048;
    private const int XaSectorSize = 2336;
    private const string AudioFolder = "audio";
    private const string SheetFormatName = "CD image (CUE/BIN)";

    /// <summary>
    ///     The longest file read as a cue sheet, 1 MiB: a real one is a few KB (one FILE, TRACK and INDEX block per
    ///     track, at most 99 tracks), so a longer ".cue" or ".ins" (InstallShield names its compiled scripts so) is no
    ///     sheet and is not read whole.
    /// </summary>
    private const long MaxCueSheetBytes = 1L << 20;

    private static readonly byte[] SyncPattern =
        [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];

    private readonly List<(int Number, DiscTrackRegion Region)> _audioTracks;
    private readonly List<DiscFileEntry> _files;
    private readonly Lock _readLock = new();

    private readonly IDiscSectorSource _source;

    private DiscImageBackend(
        IDiscSectorSource source, string formatName, string? volumeId,
        List<DiscFileEntry> files, List<(int Number, DiscTrackRegion Region)> audioTracks)
    {
        _source = source;
        FormatName = formatName;
        VolumeId = volumeId;
        _files = files;
        _audioTracks = audioTracks;
    }

    /// <summary>The ISO9660 volume identifier, when the descriptor carries one.</summary>
    public string? VolumeId { get; }

    public string FormatName { get; }

    public string PlatformLabel => "CD";

    public int TotalFiles => _files.Count + _audioTracks.Count;

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(TotalFiles);
        foreach (var file in _files)
        {
            var ext = Path.GetExtension(file.Name);
            list.Add(new ArchiveEntry(
                file.FullPath, file.Directory, file.Name,
                string.IsNullOrEmpty(ext) ? string.Empty : ext.ToLowerInvariant(),
                file.Size, file.ExtentLba * SectorSize, false, file));
        }

        foreach (var (number, region) in _audioTracks)
        {
            var name = $"track{number:D2}.wav";
            list.Add(new ArchiveEntry(
                $"{AudioFolder}/{name}", AudioFolder, name, ".wav",
                44 + region.SectorCountValue * region.PhysicalSectorSize,
                region.FileByteOffset, false, region));
        }

        return list;
    }

    /// <summary>
    ///     Extracts an entry into one array. The stream starts at the entry's size (<see cref="ExtractCapacity" />),
    ///     so an extraction that fills it exactly hands that buffer back with no second copy; only one that outgrows
    ///     it (a raw-sector file reread as 2,336-byte sectors) is copied out as before. Through the unsized stream
    ///     this replaces, the PS2 Brotherhood of Steel disc's MOVIES.CLP (1,101,510,656 bytes) peaked near 3.0 GiB
    ///     (a 2 GiB buffer doubled from 1 GiB, then the copy) and SFX.CLP (682,031,104) near 1.6 GiB; each is now
    ///     one array of its size. A file whose extent runs past the image is refused before anything is allocated.
    /// </summary>
    public byte[] Extract(ArchiveEntry entry)
    {
        using var output = new MemoryStream(ExtractCapacity(entry));
        ExtractTo(entry, output);
        return output.Length == output.Capacity ? output.GetBuffer() : output.ToArray();
    }

    /// <summary>
    ///     Opens a read-only, seekable stream over an entry: exactly the bytes <see cref="Extract" />
    ///     returns for it. A file of an image whose sectors carry no subheaders (a plain <c>.iso</c>,
    ///     a DVD-shaped <c>.chd</c>) is read where it lies, through a window over its sectors
    ///     (<see cref="DiscImageFileStream" />), so a caller that needs a few bytes of a large file
    ///     decodes only the sectors holding them. Anything else is extracted whole into memory: a
    ///     CD audio track (a WAV built on the fly), and a file of a raw-sector image, because
    ///     <see cref="Extract" /> rereads such a file as 2,336-byte sectors when it finds a Form2
    ///     sector anywhere in it, which only a whole read can know. A file whose extent runs past
    ///     the image (<see cref="DiscFileEntry.ExtentPastImage" />) is refused here too, rather than
    ///     windowed up to the first sector that is not there.
    /// </summary>
    public Stream OpenRead(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return TryOpenFileWindow(entry) ?? new MemoryStream(Extract(entry), false);
    }

    /// <summary>Opens only entries backed directly by sectors, so a header probe cannot extract the whole entry.</summary>
    internal Stream? TryOpenFileWindow(ArchiveEntry entry)
    {
        if (entry.Record is DiscFileEntry file && !_source.HasRawSectors)
        {
            RefuseIfPastImage(file);
            return new DiscImageFileStream(this, file);
        }

        return null;
    }

    /// <summary>
    ///     Copies a file's bytes from <paramref name="position" /> into <paramref name="destination" />:
    ///     byte <c>p</c> of the file is byte <c>p mod 2,048</c> of sector <c>ExtentLba + p / 2,048</c>,
    ///     the sectors <see cref="Extract" /> copies out. Reads are serialised under the lock the
    ///     extractions take (the sector sources share one read buffer); a whole sector is read
    ///     straight into <paramref name="destination" />, a part of one through a scratch sector.
    ///     Only for an image without raw sectors (see <see cref="OpenRead" />).
    /// </summary>
    /// <param name="file">A file of this image's filesystem.</param>
    /// <param name="position">The file offset of the first byte to read.</param>
    /// <param name="destination">Where the bytes go; the range must lie inside the file.</param>
    internal void ReadFileAt(DiscFileEntry file, long position, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        if (position + destination.Length > file.Size)
        {
            throw new ArgumentOutOfRangeException(nameof(destination), "The range must lie inside the file.");
        }
        if (_source.HasRawSectors)
        {
            throw new InvalidOperationException(
                "A raw-sector image's file is read whole: one Form2 sector changes every byte of its extraction.");
        }

        Span<byte> scratch = stackalloc byte[SectorSize];
        lock (_readLock)
        {
            while (destination.Length > 0)
            {
                var lba = file.ExtentLba + position / SectorSize;
                var within = (int)(position % SectorSize);
                var take = Math.Min(SectorSize - within, destination.Length);
                if (take == SectorSize)
                {
                    _source.ReadSector(lba, destination);
                }
                else
                {
                    _source.ReadSector(lba, scratch);
                    scratch.Slice(within, take).CopyTo(destination);
                }

                destination = destination[take..];
                position += take;
            }
        }
    }

    public async Task<bool> ExtractToDiskAsync(ArchiveEntry entry, string outputDir, bool overwrite)
    {
        var relative = entry.FullPath.Replace('/', '\\').TrimStart('\\');
        if (relative.Length == 0 || Path.IsPathRooted(relative) ||
            relative.Split('\\').Any(static part => part == ".."))
        {
            throw new InvalidOperationException($"Archive entry path is not extractable: '{entry.FullPath}'.");
        }

        var target = Path.Combine(outputDir, relative);
        if (!overwrite && File.Exists(target))
        {
            return false;
        }

        if (entry.Record is DiscFileEntry file)
        {
            // Refused before the target is created, so no empty or partial file is left behind.
            RefuseIfPastImage(file);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using var output =
            new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
        await Task.Run(() => ExtractTo(entry, output)).ConfigureAwait(false);
        return true;
    }

    public void Dispose()
    {
        _source.Dispose();
    }

    /// <summary>
    ///     Extension + content gate. <c>.bin</c> needs a raw-sector sync pattern (most .bin files
    ///     are no disc image), <c>.cue</c> and <c>.ins</c> must parse as a sheet with a data track and every file of
    ///     sectors present, <c>.iso</c> must carry a volume descriptor, <c>.chd</c> must be a v5 container that is
    ///     CD-shaped or carries a volume descriptor in its 2048-byte units.
    /// </summary>
    public static bool TryProbe(string path)
    {
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".iso" => SniffIso(path),
                ".cue" or ".ins" => TryReadSheet(path) != null,
                ".bin" => HasSyncPattern(path),
                ".chd" => SniffChd(path),
                _ => false
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Opens an image, throwing <see cref="InvalidDataException" /> when no ISO9660 volume is found.</summary>
    public static DiscImageBackend Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = Path.GetFileName(path);
        IDiscSectorSource? source = null;
        var audioTracks = new List<(int Number, DiscTrackRegion Region)>();
        string formatName;
        try
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".cue":
                case ".ins":
                {
                    var tracks = TryReadSheet(path) ?? throw new InvalidDataException(
                        $"'{name}' is not a usable cue sheet (a data track and every referenced file are required).");
                    source = OpenSheet(tracks, audioTracks);
                    formatName = SheetFormatName;
                    break;
                }

                case ".chd":
                {
                    var chd = ChdFile.Open(path);
                    if (chd.IsCdShaped)
                    {
                        var chdSource = new ChdSectorSource(chd);
                        source = chdSource;
                        formatName = "CD image (CHD)";
                        var number = 0;
                        foreach (var region in chdSource.Tracks)
                        {
                            number++;
                            if (region.IsAudio)
                            {
                                audioTracks.Add((number, region));
                            }
                        }
                    }
                    else
                    {
                        source = new IsoSectorSource(new ChdStream(chd, ownsFile: true));
                        formatName = "DVD image (CHD)";
                    }

                    break;
                }

                case ".bin":
                {
                    if (!HasSyncPattern(path))
                    {
                        throw new InvalidDataException($"'{name}' has no raw CD sector sync pattern.");
                    }

                    if (SheetBeside(path) is { } tracks)
                    {
                        source = OpenSheet(tracks, audioTracks);
                        formatName = SheetFormatName;
                        break;
                    }

                    var length = new FileInfo(path).Length;
                    var region = new DiscTrackRegion(0, length / RawSectorSource.RawSectorSize, path, 0,
                        RawSectorSource.RawSectorSize, false);
                    source = new RawSectorSource([region]);
                    formatName = "CD image (raw BIN)";
                    break;
                }

                default:
                    source = new IsoSectorSource(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
                    formatName = "CD image (ISO)";
                    break;
            }

            if (!Iso9660FileSystem.HasVolumeDescriptor(source))
            {
                throw new InvalidDataException($"'{name}' carries no ISO9660 volume descriptor.");
            }

            var files = Iso9660FileSystem.ReadFileList(source);
            return new DiscImageBackend(source, formatName, Iso9660FileSystem.ReadVolumeId(source), files, audioTracks);
        }
        catch
        {
            source?.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     The bytes <see cref="Extract" /> starts its stream with: a file's size, which the filesystem checked against
    ///     the image (a file whose extent runs past it is refused here, before anything is allocated) and which is
    ///     bounded again by the bytes the image holds from the file's first sector on; an audio track's WAV length,
    ///     header included, which its track region bounds. A size that no array can hold is refused rather than grown
    ///     toward <see cref="Array.MaxLength" /> and failed at the end.
    /// </summary>
    private int ExtractCapacity(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        long bytes;
        switch (entry.Record)
        {
            case DiscFileEntry file:
                RefuseIfPastImage(file);
                bytes = Math.Min(file.Size, Math.Max(0, _source.SectorCount - file.ExtentLba) * SectorSize);
                break;
            case DiscTrackRegion:
                bytes = entry.Size;
                break;
            default:
                // ExtractTo names the unrecognized record.
                return 0;
        }

        if (bytes > Array.MaxLength)
        {
            throw new IOException(
                $"'{entry.FullPath}' is {bytes} bytes, more than one array holds; extract it to disk.");
        }

        return (int)bytes;
    }

    /// <summary>
    ///     Refuses a file whose extent runs past the image (<see cref="DiscFileEntry.ExtentPastImage" />): the bytes
    ///     past the image's last sector do not exist, so none of the file is read and nothing is allocated for it.
    /// </summary>
    private void RefuseIfPastImage(DiscFileEntry file)
    {
        if (file.ExtentPastImage)
        {
            throw new InvalidDataException(
                $"'{file.FullPath}' declares {file.Size} bytes from sector {file.ExtentLba}, past the image's " +
                $"{_source.SectorCount} sectors; it is not read.");
        }
    }

    private void ExtractTo(ArchiveEntry entry, Stream output)
    {
        // The sector sources share one read buffer, so reads are serialised; the VFS contract
        // wants concurrent Extract calls to be safe, not fast.
        lock (_readLock)
        {
            switch (entry.Record)
            {
                case DiscFileEntry file:
                    ExtractFile(file, output);
                    break;
                case DiscTrackRegion region:
                    ExtractAudioTrack(region, output);
                    break;
                default:
                    throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
            }
        }
    }

    private void ExtractFile(DiscFileEntry file, Stream output)
    {
        var sectors = (file.Size + SectorSize - 1) / SectorSize;
        var buffer = new byte[SectorSize];
        long written = 0;
        for (long i = 0; i < sectors; i++)
        {
            var submode = _source.ReadSector(file.ExtentLba + i, buffer);
            if ((submode & 0x20) != 0 && _source.HasRawSectors)
            {
                // Form2 sector (XA audio / STR stream) — restart the file as a 2336-byte-sector
                // stream to preserve subheaders and Form2 payloads.
                output.SetLength(0);
                output.Position = 0;
                var tail = new byte[XaSectorSize];
                for (long k = 0; k < sectors; k++)
                {
                    _source.ReadSectorTail(file.ExtentLba + k, tail);
                    output.Write(tail, 0, XaSectorSize);
                }

                return;
            }

            var chunk = (int)Math.Min(SectorSize, file.Size - written);
            output.Write(buffer, 0, chunk);
            written += chunk;
        }
    }

    /// <summary>
    ///     CD-DA: raw 2352-byte sectors are 44.1 kHz 16-bit LE stereo PCM. Read through the
    ///     sector source, so a track inside a CHD and a track in a <c>.bin</c> take the same path.
    /// </summary>
    private void ExtractAudioTrack(DiscTrackRegion region, Stream output)
    {
        if (_source is not IRawTrackSource raw)
        {
            throw new InvalidOperationException("This image's sector source cannot hand back raw sectors.");
        }

        var dataBytes = region.SectorCountValue * region.PhysicalSectorSize;
        Span<byte> header = stackalloc byte[44];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)(36 + dataBytes));
        "WAVE"u8.CopyTo(header[8..]);
        "fmt "u8.CopyTo(header[12..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], 1); // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], 2); // stereo
        BinaryPrimitives.WriteUInt32LittleEndian(header[24..], 44100);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], 44100 * 4);
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 4);
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], (uint)dataBytes);
        output.Write(header);

        var sector = new byte[RawSectorSource.RawSectorSize];
        for (var lba = region.StartLba; lba < region.EndLba; lba++)
        {
            var size = raw.ReadRawSector(lba, sector);
            output.Write(sector, 0, size);
        }
    }

    /// <summary>A v5 CHD that is CD-shaped, or DVD-shaped with an ISO9660 descriptor in its units.</summary>
    private static bool SniffChd(string path)
    {
        if (!ChdFile.IsChd(path))
        {
            return false;
        }

        using var chd = ChdFile.Open(path);
        if (chd.IsCdShaped)
        {
            return true;
        }

        if (chd.UnitBytes != SectorSize)
        {
            return false;
        }

        using var source = new IsoSectorSource(new ChdStream(chd, ownsFile: false));
        return Iso9660FileSystem.HasVolumeDescriptor(source);
    }

    private static bool SniffIso(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < 17 * SectorSize)
        {
            return false;
        }

        using var source = new IsoSectorSource(stream);
        return Iso9660FileSystem.HasVolumeDescriptor(source);
    }

    /// <summary>
    ///     The numbered tracks a cue sheet places on the disc, or null when the file is no usable sheet: longer than
    ///     one (<see cref="MaxCueSheetBytes" />), without a data track, with a file of sectors missing, or with track
    ///     times its file cannot hold. A track kept as a sound file of its own need not be there.
    /// </summary>
    private static List<(int Number, DiscTrackRegion Region)>? TryReadSheet(string path)
    {
        try
        {
            if (new FileInfo(path).Length > MaxCueSheetBytes)
            {
                return null;
            }

            var sheet = CueSheet.Parse(path);
            var sectors = sheet.Tracks.Where(static track => track.IsSectorData).ToList();
            return sectors.Exists(static track => !track.IsAudio) &&
                   sectors.TrueForAll(static track => File.Exists(track.FilePath))
                ? sheet.BuildRegions()
                : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The tracks of the sheet beside a <c>.bin</c> opened by itself: the <c>.cue</c> or <c>.ins</c> of the same
    ///     name whose first track lies in that file, else null. Without it the music after the data track of a
    ///     one-file image (Steam's <c>REDGUARD.bin</c>) could not be told from data.
    /// </summary>
    private static List<(int Number, DiscTrackRegion Region)>? SheetBeside(string path)
    {
        foreach (var extension in (string[])[".cue", ".ins"])
        {
            var sheet = Path.ChangeExtension(path, extension);
            if (File.Exists(sheet) && TryReadSheet(sheet) is [var first, ..] tracks &&
                string.Equals(Path.GetFullPath(first.Region.FilePath), Path.GetFullPath(path),
                    StringComparison.OrdinalIgnoreCase))
            {
                return tracks;
            }
        }

        return null;
    }

    /// <summary>Opens a sheet's sectors and lists its audio tracks under their own numbers.</summary>
    private static RawSectorSource OpenSheet(List<(int Number, DiscTrackRegion Region)> tracks,
        List<(int Number, DiscTrackRegion Region)> audioTracks)
    {
        audioTracks.AddRange(tracks.Where(static track => track.Region.IsAudio));
        return new RawSectorSource([.. tracks.Select(static track => track.Region)]);
    }

    /// <summary>
    ///     For the archive probe's last word (a <c>.cue</c> or <c>.ins</c> that <see cref="TryProbe" /> refused): the
    ///     first file of sectors the sheet names, in its order, that does not exist, as the sheet names it (the name
    ///     after the sheet's folder, which is where <see cref="CueSheet" /> looks for it); null when the path is
    ///     neither, the sheet cannot be read or parsed, or every such file exists (a sheet with no data track, say).
    ///     The sheet is read again
    ///     as text here, only on that failing path: a sheet the chain opens is parsed by <see cref="TryProbe" /> and
    ///     <see cref="Open" /> as before. Also null, so the chain says its general sentence, for a file longer than
    ///     <see cref="MaxCueSheetBytes" /> (not read a second time) and for a missing name holding U+FFFD: the sheet
    ///     is decoded as UTF-8, so a Windows-1252 name with an accent reads with a replacement character, and the
    ///     file it means may well be beside the sheet.
    /// </summary>
    /// <param name="path">The file the probe chain was given.</param>
    /// <returns>The missing file's name as the sheet gives it, or null.</returns>
    internal static string? MissingCueFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Path.GetExtension(path).ToLowerInvariant() is not (".cue" or ".ins"))
        {
            return null;
        }

        try
        {
            if (new FileInfo(path).Length > MaxCueSheetBytes)
            {
                return null;
            }

            var missing = CueSheet.Parse(path).Tracks
                .FirstOrDefault(static track => track.IsSectorData && !File.Exists(track.FilePath));
            if (missing is null || missing.FilePath.Contains('\uFFFD', StringComparison.Ordinal))
            {
                return null;
            }

            // CueSheet.Parse joins the sheet's folder and the name with Path.Combine; take that folder off again.
            var folder = Path.GetDirectoryName(path) ?? "";
            var prefix = folder.Length == 0 ? "" : Path.Combine(folder, "x")[..^1];
            return prefix.Length > 0 && missing.FilePath.StartsWith(prefix, StringComparison.Ordinal)
                ? missing.FilePath[prefix.Length..]
                : missing.FilePath;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private static bool HasSyncPattern(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < RawSectorSource.RawSectorSize)
        {
            return false;
        }

        Span<byte> head = stackalloc byte[12];
        stream.ReadExactly(head);
        return head.SequenceEqual(SyncPattern);
    }
}
