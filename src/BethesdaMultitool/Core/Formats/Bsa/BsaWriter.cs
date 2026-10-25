using System.Buffers;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Bsa;

/// <summary>
///     Writer for Bethesda BSA archive files (version 104, FO3/FNV).
///     Creates PC-compatible BSA archives with zlib compression support.
///     Hash algorithm and flag logic verified against BSArchPro (wbBSArchive.pas).
/// </summary>
public sealed class BsaWriter : IDisposable
{
    /// <summary>BSA header size (36 bytes).</summary>
    private const int HeaderSize = 36;

    /// <summary>Folder record size (16 bytes).</summary>
    private const int FolderRecordSize = 16;

    /// <summary>File record size (16 bytes).</summary>
    private const int FileRecordSize = 16;

    /// <summary>BSA magic bytes.</summary>
    private static readonly byte[] BsaMagic = "BSA\0"u8.ToArray();

    private readonly BsaArchiveFlags _archiveFlags;
    private readonly bool _compressFiles;
    private readonly CompressionLevel _compressionLevel;
    private readonly bool _embedFileNames;
    private readonly BsaFileFlags _fileFlags;

    private readonly Dictionary<string, List<PendingFile>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    /// <summary>
    ///     Creates a new BSA writer with explicit flags.
    /// </summary>
    /// <param name="compressFiles">Whether to compress file data with zlib.</param>
    /// <param name="fileFlags">Content type flags for the archive.</param>
    /// <param name="embedFileNames">Whether to embed filenames in file data blocks (FO3/FNV texture BSAs).</param>
    /// <param name="compressionLevel">Zlib compression level (default: Optimal for closest match with Bethesda tools).</param>
    public BsaWriter(bool compressFiles = true, BsaFileFlags fileFlags = BsaFileFlags.None,
        bool embedFileNames = false,
        CompressionLevel compressionLevel = CompressionLevel.Optimal,
        BsaArchiveFlags additionalArchiveFlags = BsaArchiveFlags.None)
    {
        _compressFiles = compressFiles;
        _fileFlags = fileFlags;
        _embedFileNames = embedFileNames;
        _compressionLevel = compressionLevel;

        _archiveFlags = BsaArchiveFlags.IncludeDirectoryNames
                        | BsaArchiveFlags.IncludeFileNames
                        | additionalArchiveFlags;
        if (compressFiles)
        {
            _archiveFlags |= BsaArchiveFlags.CompressedArchive;
        }

        if (embedFileNames)
        {
            _archiveFlags |= BsaArchiveFlags.EmbedFileNames;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _folders.Clear();
            _disposed = true;
        }
    }

    /// <summary>
    ///     Creates a BSA writer with auto-detected flags based on file content.
    ///     Follows BSArchPro conventions for FO3/FNV archives:
    ///     - FileFlags auto-detected from folder paths and extensions
    ///     - Texture-only archives are compressed and use embedded filenames
    ///     - Mixed archives containing textures follow vanilla DLC Main BSAs:
    ///     uncompressed, no embedded filenames, RetainStringsDuringStartup
    ///     - Audio-only archives are uncompressed like vanilla Sound/Voices BSAs
    ///     - Fonts file flags stripped (Oblivion-only)
    /// </summary>
    /// <param name="files">List of relative file paths to be added.</param>
    /// <param name="compressFiles">Whether to compress file data with zlib.</param>
    /// <param name="compressionLevel">Zlib compression level.</param>
    public static BsaWriter CreateWithAutoFlags(IEnumerable<string> files, bool compressFiles = true,
        CompressionLevel compressionLevel = CompressionLevel.Optimal)
    {
        var fileFlags = BsaFileFlags.None;

        foreach (var file in files)
        {
            var normalized = file.Replace('/', '\\').TrimStart('\\');
            // BSA paths use backslashes on every host, including Linux.
            var separator = normalized.LastIndexOf('\\');
            var ext = Path.GetExtension(normalized[(separator + 1)..]).ToLowerInvariant();
            var dir = separator >= 0 ? normalized[..separator].ToLowerInvariant() : "";

            // Folder-based detection first (like BSArchPro)
            if (dir.StartsWith("meshes\\", StringComparison.Ordinal) || dir == "meshes")
            {
                fileFlags |= BsaFileFlags.Meshes;
            }
            else if (dir.StartsWith("textures\\", StringComparison.Ordinal) || dir == "textures")
            {
                fileFlags |= BsaFileFlags.Textures;
            }
            else if (dir.StartsWith("sound\\voice\\", StringComparison.Ordinal)
                     || dir == "sound\\voice")
            {
                fileFlags |= BsaFileFlags.Voices;
            }
            else if (dir.StartsWith("sound\\", StringComparison.Ordinal) || dir == "sound")
            {
                fileFlags |= BsaFileFlags.Sounds;
            }
            else if (IsMiscContentFolder(dir))
            {
                // facegen\, lodsettings\, lsdata\, menus\ content is Misc, matching retail
                // "Fallout - Misc.bsa" (fileFlags 0x0100). Without this, an archive of
                // .ctl/.dlodsettings/.dat/.xml files got fileFlags 0 and FNV skipped it
                // entirely ("MODELS: Unable to load CTL file").
                fileFlags |= BsaFileFlags.Misc;
            }
            else
            {
                // Extension-based fallback
                fileFlags |= ext switch
                {
                    ".nif" or ".kf" or ".kfm" or ".egm" or ".egt" or ".tri" or ".hkx" or ".lod" or ".bto"
                        or ".btr" => BsaFileFlags.Meshes,
                    ".dds" or ".tga" or ".bmp" or ".png" => BsaFileFlags.Textures,
                    ".wav" or ".fuz" => BsaFileFlags.Sounds,
                    ".lip" or ".mp3" or ".ogg" => BsaFileFlags.Voices,
                    ".xml" or ".swf" => BsaFileFlags.Menus | BsaFileFlags.Misc,
                    ".spt" => BsaFileFlags.Trees,
                    // .fnt and .tex are Oblivion-only flags, stripped for FO3/FNV (see below)
                    // Unknown extensions default to Misc (BSArchPro behavior) so no FNV
                    // archive can end up with fileFlags 0 — the engine ignores an archive
                    // whose content-type mask matches nothing.
                    _ => BsaFileFlags.Misc
                };
            }
        }

        // FO3/FNV: strip Oblivion-only flags (Fonts, Menus text, Misc XML)
        // Reference: BSArchPro line 1519-1521
        fileFlags &= ~BsaFileFlags.Fonts;

        var containsTextures = (fileFlags & BsaFileFlags.Textures) != 0;
        var containsNonTextures = (fileFlags & ~BsaFileFlags.Textures) != 0;
        var containsMeshesOrTrees = (fileFlags & (BsaFileFlags.Meshes | BsaFileFlags.Trees)) != 0;
        var containsAudio = (fileFlags & (BsaFileFlags.Sounds | BsaFileFlags.Voices)) != 0;

        var archiveCompressFiles = compressFiles;
        var embedNames = false;
        var additionalFlags = BsaArchiveFlags.None;

        if (containsTextures && containsNonTextures)
        {
            // Vanilla FNV DLC Main archives contain DDS + NIF + voice content and are
            // stored as 0x083: no zlib archive flag, no embedded file names, and the
            // startup-retain bit set. Using the texture-only 0x107 shape for a mixed
            // plugin BSA lets loose files work while BSA texture lookup fails in-game.
            archiveCompressFiles = false;
            additionalFlags |= BsaArchiveFlags.RetainStringsDuringStartup;
        }
        else if (containsTextures)
        {
            embedNames = archiveCompressFiles;
        }
        else if (containsMeshesOrTrees)
        {
            additionalFlags |= BsaArchiveFlags.RetainStringsDuringStartup;
        }
        else if (containsAudio)
        {
            archiveCompressFiles = false;
            if ((fileFlags & BsaFileFlags.Sounds) != 0)
            {
                additionalFlags |= BsaArchiveFlags.RetainFileNames;
            }
        }

        // Retail FNV audio convention: Sound.bsa AND Voices1-4.bsa all carry fileFlags
        // 0x18 (Sounds|Voices) — if either audio bit is set, set both. Applied AFTER the
        // archive-shape decisions above because those reflect the actual content mix
        // (retail Voices1.bsa is 0x03 — no RetainFileNames — while Sound.bsa is 0x13).
        if ((fileFlags & (BsaFileFlags.Sounds | BsaFileFlags.Voices)) != 0)
        {
            fileFlags |= BsaFileFlags.Sounds | BsaFileFlags.Voices;
        }

        return new BsaWriter(archiveCompressFiles, fileFlags, embedNames, compressionLevel, additionalFlags);
    }

    /// <summary>
    ///     Folders whose content maps to <see cref="BsaFileFlags.Misc" /> for FO3/FNV, matching
    ///     retail "Fallout - Misc.bsa" (facegen CTLs, LOD settings, lsdata, menu XML).
    /// </summary>
    private static bool IsMiscContentFolder(string dir)
    {
        return dir is "facegen" or "lodsettings" or "lsdata" or "menus"
               || dir.StartsWith("facegen\\", StringComparison.Ordinal)
               || dir.StartsWith("lodsettings\\", StringComparison.Ordinal)
               || dir.StartsWith("lsdata\\", StringComparison.Ordinal)
               || dir.StartsWith("menus\\", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Adds a file to the archive.
    /// </summary>
    /// <param name="relativePath">Relative path within archive (e.g., "meshes\clutter\bucket.nif")</param>
    /// <param name="data">File data</param>
    public void AddFile(string relativePath, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        AddFileInput(relativePath, new PendingFile("", "", data, null, 0, data.LongLength));
    }

    /// <summary>Adds a bounded region of a file without retaining its payload in memory.</summary>
    public void AddFileFromDisk(string relativePath, string sourcePath, long offset = 0, long? length = null)
    {
        var sourceLength = new FileInfo(sourcePath).Length;
        var count = length ?? checked(sourceLength - offset);
        if (offset < 0 || count < 0 || offset > sourceLength || count > sourceLength - offset)
            throw new ArgumentOutOfRangeException(nameof(length), "Source region exceeds the file.");
        AddFileInput(relativePath, new PendingFile("", "", null, Path.GetFullPath(sourcePath), offset, count));
    }

    private void AddFileInput(string relativePath, PendingFile input)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // Normalize path separators
        relativePath = relativePath.Replace('/', '\\').TrimStart('\\');

        var lastSlash = relativePath.LastIndexOf('\\');
        string folderName;
        string fileName;

        if (lastSlash >= 0)
        {
            folderName = relativePath[..lastSlash].ToLowerInvariant();
            fileName = relativePath[(lastSlash + 1)..].ToLowerInvariant();
        }
        else
        {
            folderName = "";
            fileName = relativePath.ToLowerInvariant();
        }

        if (!_folders.TryGetValue(folderName, out var files))
        {
            files = [];
            _folders[folderName] = files;
        }

        // Dedup: BSA stores files by (folder hash, file hash) and two registrations with
        // the same lowercased filename would hash to the same slot, collide on the engine's
        // hash-based lookup, and lose one copy when extracted (overwriting on disk). First
        // registration wins — log the second as a warning so the caller can investigate
        // the source of the duplicate.
        if (files.Any(f => string.Equals(f.Name, fileName, StringComparison.Ordinal)))
        {
            Logger.Instance.Warn(
                $"BsaWriter: dropping duplicate registration for '{folderName}\\{fileName}' " +
                "(first-wins; second copy ignored to avoid hash collision)");
            return;
        }

        files.Add(input with { Name = fileName, FullPath = relativePath });
    }

    /// <summary>
    ///     Writes the complete archive beside the destination, then atomically replaces it.
    ///     Failure or cancellation before publication preserves any existing destination.
    /// </summary>
    public void Write(string outputPath) => Write(outputPath, CancellationToken.None);

    public void Write(string outputPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(outputPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (_folders.Values.SelectMany(files => files).Any(file => file.SourcePath is not null &&
                string.Equals(file.SourcePath, target, comparison)))
            throw new IOException("BSA output must differ from its registered source files.");
        AtomicFileWriter.WriteAsync(target, (temporaryPath, token) =>
        {
            using var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.SequentialScan);
            Write(stream, token);
            stream.Flush(true);
            return Task.CompletedTask;
        }, cancellationToken: cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Writes the BSA archive to a stream.
    /// </summary>
    public void Write(Stream stream) => Write(stream, CancellationToken.None);

    public void Write(Stream stream, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        // Prepared payloads also live on disk: compressed output can approach the input size.
        using var payloads = new FileStream(Path.Combine(Path.GetTempPath(), $"bmt-bsa-{Guid.NewGuid():N}.tmp"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 65536,
            FileOptions.DeleteOnClose | FileOptions.SequentialScan);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);

        // Sort folders and files by hash
        var sortedFolders = _folders
            .OrderBy(kvp => HashPath(kvp.Key, true))
            .Select(kvp => new
            {
                Name = kvp.Key,
                Hash = HashPath(kvp.Key, true),
                Files = kvp.Value.OrderBy(f => HashPath(f.Name, false)).ToList()
            })
            .ToList();

        var folderCount = (uint)sortedFolders.Count;
        var fileCount = (uint)sortedFolders.Sum(f => f.Files.Count);

        // Calculate total folder/file name lengths (including null terminators)
        // Note: TotalFolderNameLength does NOT include the length bytes, only name chars + null terminators
        var totalFolderNameLength = (uint)sortedFolders.Sum(f => f.Name.Length + 1); // +1 for null terminator only
        var totalFileNameLength =
            (uint)sortedFolders.Sum(f => f.Files.Sum(file => file.Name.Length + 1)); // +1 for null

        // Calculate offsets
        // File record blocks contain: 1 byte (name length) + name bytes + null + file records per folder
        // So total size = folderCount (length bytes) + totalFolderNameLength (name+null) + fileCount * FileRecordSize
        var folderRecordsOffset = (uint)HeaderSize;
        var fileRecordsOffset = folderRecordsOffset + folderCount * FolderRecordSize;
        var fileNamesOffset = fileRecordsOffset + folderCount + totalFolderNameLength + fileCount * FileRecordSize;
        var fileDataOffset = fileNamesOffset + totalFileNameLength;

        // Write header
        writer.Write(BsaMagic);
        writer.Write(104u); // Version
        writer.Write(folderRecordsOffset);
        writer.Write((uint)_archiveFlags);
        writer.Write(folderCount);
        writer.Write(fileCount);
        writer.Write(totalFolderNameLength);
        writer.Write(totalFileNameLength);
        writer.Write((ushort)_fileFlags);
        writer.Write((ushort)0); // Padding

        // Build file records with data offsets. Tracked as long: BSA file records store
        // offsets as u32, so an archive whose data crosses 4 GiB is unrepresentable — the
        // old uint accumulator silently wrapped and shipped a corrupt archive (July-proto
        // Sound.bsa, 4.43 GB with PCM songs). Overflow must be a hard error.
        var currentDataOffset = (long)fileDataOffset;
        var folderRecords = new List<FolderRecordData>();

        foreach (var folder in sortedFolders)
        {
            var fileRecords = new List<FileRecordData>();

            foreach (var file in folder.Files)
            {
                var compressed = ShouldCompressFile(file.FullPath);
                cancellationToken.ThrowIfCancellationRequested();
                var payloadStart = payloads.Position;
                PrepareFileData(file, compressed, payloads, cancellationToken);
                var payloadLength = payloads.Position - payloadStart;
                if (payloadLength >= 0x40000000L)
                    throw new InvalidOperationException($"BSA file payload exceeds the size field limit: '{file.FullPath}'.");
                var size = checked((uint)payloadLength);

                // BSA size field bit 30 (0x40000000) inverts the archive default compression
                // for this individual file. When the per-file choice disagrees with the
                // archive flag, set the bit so the engine reads this file with the opposite
                // compression policy. Voice files (.ogg/.wav/.lip/.mp3) in a compressed
                // archive use this path; without bit 30 the engine tries to zlib-decompress
                // an already-OGG-Vorbis stream and silently fails the lookup.
                if (compressed != _compressFiles)
                {
                    size |= 0x40000000u;
                }

                if (currentDataOffset > uint.MaxValue)
                {
                    throw new InvalidOperationException(
                        $"BSA data exceeds the 4 GiB u32 offset limit at '{file.FullPath}' — " +
                        "the archive must be split or its contents shrunk (e.g. compress audio).");
                }

                fileRecords.Add(new FileRecordData
                {
                    Hash = HashPath(file.Name, false),
                    Size = size,
                    Offset = (uint)currentDataOffset,
                    Name = file.Name
                });

                currentDataOffset += payloadLength;
                if (currentDataOffset > uint.MaxValue)
                    throw new InvalidOperationException("BSA data exceeds the 4 GiB u32 offset limit; split the archive.");
            }

            folderRecords.Add(new FolderRecordData
            {
                Hash = folder.Hash,
                FileCount = (uint)folder.Files.Count,
                Name = folder.Name,
                Files = fileRecords
            });
        }

        // Write folder records (first pass to set offsets).
        // Bethesda BSA v104 quirk: the per-folder file-record offset is stored with
        // totalFileNameLength ADDED to it. The runtime engine subtracts that back when
        // looking up files, so storing the raw offset (delta 0) leaves the engine reading
        // garbage memory in place of the file record block and silently failing every
        // file lookup (the engine then renders stale GPU memory for the missing textures).
        var currentFileRecordOffset = fileRecordsOffset + totalFileNameLength;
        foreach (var folder in folderRecords)
        {
            writer.Write(folder.Hash);
            writer.Write(folder.FileCount);
            writer.Write(currentFileRecordOffset);

            // Offset includes folder name length byte + null + name + file records
            currentFileRecordOffset += (uint)(1 + folder.Name.Length + 1 + folder.FileCount * FileRecordSize);
        }

        // Write file record blocks (folder name + file records)
        foreach (var folder in folderRecords)
        {
            // Write folder name (length-prefixed, null-terminated)
            var folderNameBytes = Encoding.ASCII.GetBytes(folder.Name + "\0");
            writer.Write((byte)folderNameBytes.Length);
            writer.Write(folderNameBytes);

            // Write file records
            foreach (var file in folder.Files)
            {
                writer.Write(file.Hash);
                writer.Write(file.Size);
                writer.Write(file.Offset);
            }
        }

        // Write file names block (null-terminated strings)
        foreach (var folder in folderRecords)
        {
            foreach (var file in folder.Files)
            {
                var nameBytes = Encoding.ASCII.GetBytes(file.Name + "\0");
                writer.Write(nameBytes);
            }
        }

        // Copy prepared payloads in the same hash order as the file records.
        writer.Flush();
        payloads.Position = 0;
        CopyExactly(payloads, stream, payloads.Length, cancellationToken);
    }

    private void PrepareFileData(PendingFile file, bool compressed, Stream output, CancellationToken token)
    {
        using var bw = new BinaryWriter(output, Encoding.ASCII, true);
        if (_embedFileNames)
        {
            var pathBytes = Encoding.ASCII.GetBytes(file.FullPath.ToLowerInvariant());
            if (pathBytes.Length > byte.MaxValue)
                throw new InvalidDataException("Embedded BSA filename exceeds 255 bytes.");
            bw.Write((byte)pathBytes.Length);
            bw.Write(pathBytes);
        }

        using var input = file.Data is not null
            ? (Stream)new MemoryStream(file.Data, writable: false)
            : new FileStream(file.SourcePath!, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
        input.Position = file.SourceOffset;
        if (file.Length > input.Length - input.Position)
            throw new EndOfStreamException($"BSA source changed: {file.SourcePath}");
        if (compressed)
        {
            bw.Write(checked((uint)file.Length));
            bw.Flush();
            using var zlib = new ZLibStream(output, _compressionLevel, leaveOpen: true);
            CopyExactly(input, zlib, file.Length, token);
        }
        else
        {
            bw.Flush();
            CopyExactly(input, output, file.Length, token);
        }
    }

    internal static void CopyExactly(Stream input, Stream output, long length, CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            while (length > 0)
            {
                token.ThrowIfCancellationRequested();
                var count = input.Read(buffer, 0, (int)Math.Min(length, 65536));
                if (count == 0) throw new EndOfStreamException("BSA source ended before its declared length.");
                output.Write(buffer, 0, count);
                length -= count;
            }
            token.ThrowIfCancellationRequested();
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    /// <summary>
    ///     Decide whether an individual file should be stored compressed. Voice files
    ///     (.ogg / .wav / .lip / .mp3 under <c>sound\voice\</c>) are stored uncompressed to
    ///     match vanilla FNV's Voices BSA: the FNV runtime reads voice OGG bytes directly
    ///     into the audio decoder, and a zlib wrapper hides the file from the audio path
    ///     (the engine silently skips playback). When the archive default disagrees with
    ///     this per-file choice, bit 30 (0x40000000) of the file's size field is set to
    ///     invert the archive default for that file.
    /// </summary>
    private bool ShouldCompressFile(string fullPath)
    {
        if (!_compressFiles)
        {
            return false;
        }

        var lower = fullPath.ToLowerInvariant();
        if (lower.StartsWith("sound\\voice\\", StringComparison.Ordinal)
            || lower.StartsWith("sound/voice/", StringComparison.Ordinal))
        {
            return false;
        }

        var ext = Path.GetExtension(lower);
        return ext switch
        {
            ".lip" or ".ogg" or ".mp3" or ".fuz" or ".wav" => false,
            _ => true
        };
    }

    /// <summary>
    ///     Computes BSA hash for a path or filename.
    ///     Algorithm verified against BSArchPro CreateHashTES4 (wbBSArchive.pas:733-776).
    /// </summary>
    private static ulong HashPath(string path, bool isFolder)
    {
        if (string.IsNullOrEmpty(path))
        {
            return 0;
        }

        path = path.ToLowerInvariant().Replace('/', '\\');

        if (isFolder)
        {
            // For folders, use the full path as name with empty extension
            return ComputeHash(path, "");
        }

        // For files, separate name and extension
        var lastDot = path.LastIndexOf('.');
        if (lastDot >= 0)
        {
            var name = path[..lastDot];
            var ext = path[lastDot..];
            return ComputeHash(name, ext);
        }

        return ComputeHash(path, "");
    }

    /// <summary>
    ///     Computes the BSA hash for a name+extension pair.
    ///     Reference: BSArchPro CreateHashTES4 (wbBSArchive.pas:733-776).
    ///     CRITICAL: Name-middle hash and extension hash are computed SEPARATELY then added.
    /// </summary>
    private static ulong ComputeHash(string name, string extension)
    {
        if (string.IsNullOrEmpty(name))
        {
            return 0;
        }

        var nameBytes = Encoding.ASCII.GetBytes(name);
        var extBytes = Encoding.ASCII.GetBytes(extension);

        // Hash1 - based on name endpoints, length, and extension type
        ulong hash1 = 0;
        if (nameBytes.Length > 0)
        {
            hash1 = (ulong)(nameBytes[^1] | // Last char
                            (nameBytes.Length > 2 ? nameBytes[^2] << 8 : 0) | // Second to last
                            (nameBytes.Length << 16) | // Length
                            (nameBytes[0] << 24)); // First char

            // Extension contribution to hash1 (specific well-known extensions)
            switch (extension.ToLowerInvariant())
            {
                case ".kf":
                    hash1 |= 0x80;
                    break;
                case ".nif":
                    hash1 |= 0x8000;
                    break;
                case ".dds":
                    hash1 |= 0x8080;
                    break;
                case ".wav":
                    hash1 |= 0x80000000;
                    break;
            }
        }

        // Hash2 - name middle chars (index 1 through length-3)
        // IMPORTANT: computed separately from extension hash, then added
        uint nameHash = 0;
        for (var i = 1; i < nameBytes.Length - 2; i++)
        {
            nameHash = nameBytes[i] + (nameHash << 6) + (nameHash << 16) - nameHash;
        }

        // Extension hash (starts fresh from 0, NOT continuing from nameHash)
        uint extHash = 0;
        foreach (var b in extBytes)
        {
            extHash = b + (extHash << 6) + (extHash << 16) - extHash;
        }

        // High 32 bits = nameHash + extHash (as separate additions to upper half)
        var hash2 = (ulong)(nameHash + extHash);
        return (hash2 << 32) | hash1;
    }

    private sealed record PendingFile(string Name, string FullPath, byte[]? Data,
        string? SourcePath, long SourceOffset, long Length);

    private sealed class FolderRecordData
    {
        public required ulong Hash { get; init; }
        public required uint FileCount { get; init; }
        public required string Name { get; init; }
        public required List<FileRecordData> Files { get; init; }
    }

    private sealed class FileRecordData
    {
        public required ulong Hash { get; init; }
        public required uint Size { get; set; }
        public required uint Offset { get; set; }
        public required string Name { get; init; }
    }
}
