using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Bsa.Parsing;

/// <summary>
///     Parser for the legacy Morrowind BSA format, which predates the "BSA\0"-magic archives
///     (Oblivion v103 .. Skyrim SE v105). A Morrowind archive has no magic string: the first four
///     bytes are the version number <c>0x00000100</c>. Layout (all little-endian):
///     <code>
///     uint32 version    = 0x100
///     uint32 hashOffset                 ; bytes from byte 12 to the hash table
///     uint32 fileCount
///     { uint32 size, uint32 offset } x fileCount   ; offset is relative to the data section
///     uint32 nameOffset x fileCount                ; offset into the names block
///     byte[] names                                 ; concatenated NUL-terminated full paths
///     { uint64 } x fileCount                        ; hash table (read for the nameless variant only)
///     byte[] data                                   ; file data, UNCOMPRESSED
///     </code>
///     Files are uncompressed and names are full backslash paths (e.g. <c>meshes\x\foo.nif</c>).
///     This parser populates the same <see cref="BsaArchive" /> model the rest of the stack consumes:
///     paths are split on the last '\' into synthetic folders, and <see cref="BsaFileRecord.Offset" />
///     is stored ABSOLUTE so <see cref="BsaExtractor" />'s uncompressed read path works unchanged
///     (the header carries no Compressed/EmbedFileNames flags).
///     <para>
///         ⚑ The original Xbox ships a NAMELESS variant (both Morrowind Xbox discs, 2002 and Game of the Year):
///         <c>hashOffset</c> is exactly <c>8 x fileCount</c> (87,632 for 10,954 files; 108,424 for 13,553), so
///         there is no name-offset table and no name block, the hash table follows the records at
///         <c>12 + 8n</c>, and the data starts at <c>12 + hashOffset + 8n = 12 + 16n</c>, the PC formula. An
///         entry is then known only by its 64-bit path hash, stored as two dwords (first dword high), and lists
///         as <c>unknown_{hash:X16}</c> plus the extension its payload implies (<see cref="BsaFileRecord.FullPath" />,
///         below). Measured 2026-10-14: the sorted
///         data ranges start at 0, leave no gap or overlap and end exactly at EOF on both archives, while data
///         read from <c>12 + hashOffset</c> (the near miss) misses EOF by 87,632 and 108,424 bytes; the hash
///         table is strictly ascending; and record i owns hash i, because the 10,925 (2002) and 10,937 (Game of the
///         Year) hashes the PC Morrowind.bsa also stores name a <c>.nif</c>/<c>.kf</c> there exactly where the Xbox
///         payload opens <c>NetImmerse</c> and a texture where it opens <c>DDS</c>, every one of them. A PC archive
///         stores <c>12n</c> plus its names, never <c>8n</c>, so the two cannot be confused.
///     </para>
///     <para>
///         Nothing here names a nameless entry. Each one's listing name gets the extension its payload's magic implies
///         (<see cref="BsaFileRecord.PayloadExtension" />): <c>.dds</c> for <c>DDS </c>; for a NetImmerse file
///         <c>.kf</c> when its first block is a <c>NiSequenceStreamHelper</c>, else <c>.nif</c>. Measured 2026-10-22:
///         every payload is one of the three (2002: 5,696 .nif, 97 .kf, 5,161 .dds; Game of the Year: 7,158, 162,
///         6,233), and on every hash the PC Morrowind, Tribunal and Bloodmoon archives also store, the PC name's
///         extension agrees (10,925 of 10,925; 13,519 of 13,519); the near miss, every NetImmerse payload a .nif,
///         mislabels the 97 and 161 shared .kf files. A path resolves by its hash (<see cref="Tes3BsaHash" />, as
///         the game's lookup does, in <see cref="Index.ArchiveHandle" />), and the listing names come from the build
///         around the archive (<see cref="Naming.Tes3ArchiveNamer" />).
///     </para>
///     <para>
///         Typing costs one seek and one read of at most 96 bytes per entry, in data order (10,954 and 13,553 on the
///         retail archives, about 1.0 and 1.3 MB read; timed in the package receipt). A reader that wants only the
///         header passes <c>typePayloads: false</c> (<see cref="BsaParser.TryReadHeader" /> does), and its nameless
///         entries then carry no <see cref="BsaFileRecord.PayloadExtension" /> and list as <c>unknown_{hash:X16}</c>.
///     </para>
/// </summary>
public static class MorrowindBsaParser
{
    /// <summary>The version dword that stands in for a magic string in Morrowind archives.</summary>
    public const uint MorrowindVersion = 0x00000100;

    /// <summary>
    ///     How much of a nameless entry's payload is read to type it: the 40-byte NetImmerse header line, the version
    ///     and block-count dwords and a first block type of up to 44 characters.
    /// </summary>
    private const int PayloadHeadLength = 96;

    /// <summary>Parse a Morrowind BSA from a file path.</summary>
    public static BsaArchive Parse(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        using var reader = new BinaryReader(stream, Encoding.ASCII, true);
        return Parse(reader, filePath);
    }

    /// <summary>
    ///     Parse a Morrowind BSA from a reader positioned at the start of the archive. With
    ///     <paramref name="typePayloads" /> false a nameless archive's payloads are not read, so its entries carry no
    ///     <see cref="BsaFileRecord.PayloadExtension" /> (for a caller that wants only the header).
    /// </summary>
    public static BsaArchive Parse(BinaryReader reader, string filePath = "", bool typePayloads = true)
    {
        var version = reader.ReadUInt32();
        if (version != MorrowindVersion)
        {
            throw new InvalidDataException(
                $"Invalid Morrowind BSA version: 0x{version:X8} (expected 0x{MorrowindVersion:X8})");
        }

        var hashOffset = reader.ReadUInt32();
        var fileCount = reader.ReadUInt32();
        if (fileCount > 1_000_000)
        {
            throw new InvalidDataException($"Implausible Morrowind BSA file count: {fileCount}");
        }

        var sizes = new uint[fileCount];
        var offsets = new uint[fileCount];
        for (var i = 0; i < fileCount; i++)
        {
            sizes[i] = reader.ReadUInt32();
            offsets[i] = reader.ReadUInt32();
        }

        if (fileCount > 0 && hashOffset == 8L * fileCount)
        {
            return ParseNameless(reader, filePath, hashOffset, sizes, offsets, typePayloads);
        }

        var nameOffsets = new uint[fileCount];
        for (var i = 0; i < fileCount; i++)
        {
            nameOffsets[i] = reader.ReadUInt32();
        }

        // The names block fills the remainder of the pre-hash region: hashOffset spans the file
        // records (8 bytes each) + name offsets (4 bytes each) + the names block.
        var nameBlockLength = (int)hashOffset - (int)(12 * fileCount);
        if (nameBlockLength < 0)
        {
            throw new InvalidDataException("Corrupt Morrowind BSA: negative name block length.");
        }

        var nameBlock = reader.ReadBytes(nameBlockLength);

        // Data section follows the hash table (8 bytes per file) which sits at byte 12 + hashOffset.
        var dataStart = 12L + hashOffset + 8L * fileCount;

        var folderMap = new Dictionary<string, BsaFolderRecord>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<BsaFolderRecord>();
        long totalFolderNameLength = 0;

        for (var i = 0; i < fileCount; i++)
        {
            var fullPath = ReadCString(nameBlock, (int)nameOffsets[i]).Replace('/', '\\');
            var sep = fullPath.LastIndexOf('\\');
            var folderName = sep >= 0 ? fullPath[..sep] : string.Empty;
            var fileName = sep >= 0 ? fullPath[(sep + 1)..] : fullPath;

            if (!folderMap.TryGetValue(folderName, out var folder))
            {
                folder = new BsaFolderRecord { NameHash = 0, FileCount = 0, Offset = 0, Name = folderName };
                folderMap[folderName] = folder;
                folders.Add(folder);
                totalFolderNameLength += folderName.Length + 1;
            }

            folder.Files.Add(new BsaFileRecord
            {
                NameHash = 0,
                RawSize = sizes[i],
                Offset = (uint)(dataStart + offsets[i]),
                Name = fileName,
                Folder = folder
            });
        }

        // FileCount is init-only; recreate folder records now that per-folder counts are known.
        var finalFolders = new List<BsaFolderRecord>(folders.Count);
        foreach (var folder in folders)
        {
            var rebuilt = new BsaFolderRecord
            {
                NameHash = 0,
                FileCount = (uint)folder.Files.Count,
                Offset = 0,
                Name = folder.Name
            };
            foreach (var file in folder.Files)
            {
                rebuilt.Files.Add(file with { Folder = rebuilt });
            }

            finalFolders.Add(rebuilt);
        }

        var header = new BsaHeader
        {
            FileId = "Morrowind",
            Version = MorrowindVersion,
            FolderRecordOffset = 12,
            // Names are available; NOT compressed and NOT embedded (so BsaExtractor reads raw bytes).
            ArchiveFlags = BsaArchiveFlags.IncludeDirectoryNames | BsaArchiveFlags.IncludeFileNames,
            FolderCount = (uint)finalFolders.Count,
            FileCount = fileCount,
            TotalFolderNameLength = (uint)totalFolderNameLength,
            TotalFileNameLength = (uint)nameBlockLength,
            FileFlags = BsaFileFlags.None,
            IsMorrowind = true
        };

        return new BsaArchive
        {
            Header = header,
            Folders = finalFolders,
            FilePath = filePath
        };
    }

    /// <summary>
    ///     The nameless Xbox archive (see the type remarks): the hash table follows the records, then the data. The reader
    ///     stands just after the records. Refuses a hash table that is not strictly ascending or a record whose data
    ///     leaves the file, since nothing else in the format can check the layout.
    /// </summary>
    private static BsaArchive ParseNameless(
        BinaryReader reader, string filePath, uint hashOffset, uint[] sizes, uint[] offsets, bool typePayloads)
    {
        var fileCount = (uint)sizes.Length;
        var hashes = new ulong[fileCount];
        for (var i = 0; i < hashes.Length; i++)
        {
            ulong high = reader.ReadUInt32();
            ulong low = reader.ReadUInt32();
            hashes[i] = (high << 32) | low;
            if (i > 0 && hashes[i] <= hashes[i - 1])
            {
                throw new InvalidDataException(
                    $"Corrupt nameless Morrowind BSA: hash {i} (0x{hashes[i]:X16}) does not follow 0x{hashes[i - 1]:X16}.");
            }
        }

        var dataStart = 12L + hashOffset + 8L * fileCount;
        var length = reader.BaseStream.Length;
        for (var i = 0; i < hashes.Length; i++)
        {
            var end = dataStart + offsets[i] + sizes[i];
            if (end > length)
            {
                throw new InvalidDataException(
                    $"Corrupt nameless Morrowind BSA: record {i} ends at {end}, past the {length}-byte file.");
            }
        }

        var extensions = typePayloads ? ReadPayloadExtensions(reader.BaseStream, dataStart, sizes, offsets) : null;
        var folder = new BsaFolderRecord { NameHash = 0, FileCount = fileCount, Offset = 0, Name = string.Empty };
        for (var i = 0; i < hashes.Length; i++)
        {
            folder.Files.Add(new BsaFileRecord
            {
                NameHash = hashes[i],
                RawSize = sizes[i],
                Offset = (uint)(dataStart + offsets[i]),
                Name = null,
                Folder = folder,
                PayloadExtension = extensions?[i]
            });
        }

        var header = new BsaHeader
        {
            FileId = "Morrowind",
            Version = MorrowindVersion,
            FolderRecordOffset = 12,
            // No names at all, NOT compressed and NOT embedded (so BsaExtractor reads raw bytes).
            ArchiveFlags = BsaArchiveFlags.None,
            FolderCount = 1,
            FileCount = fileCount,
            TotalFolderNameLength = 0,
            TotalFileNameLength = 0,
            FileFlags = BsaFileFlags.None,
            IsMorrowind = true,
            IsNameless = true
        };

        return new BsaArchive
        {
            Header = header,
            Folders = [folder],
            FilePath = filePath
        };
    }

    /// <summary>
    ///     The extension each nameless entry's payload implies (<see cref="PayloadExtensionOf" />), read from the first
    ///     <see cref="PayloadHeadLength" /> bytes of every payload in data order, so the reads run forward.
    /// </summary>
    private static string[] ReadPayloadExtensions(Stream stream, long dataStart, uint[] sizes, uint[] offsets)
    {
        var extensions = new string[sizes.Length];
        var head = new byte[PayloadHeadLength];
        foreach (var i in Enumerable.Range(0, sizes.Length).OrderBy(index => offsets[index]))
        {
            var length = (int)Math.Min(sizes[i], PayloadHeadLength);
            stream.Position = dataStart + offsets[i];
            stream.ReadExactly(head, 0, length);
            extensions[i] = PayloadExtensionOf(head.AsSpan(0, length));
        }

        return extensions;
    }

    /// <summary>
    ///     <c>.dds</c> for a payload opening <c>DDS </c>; for a NetImmerse file (<c>NetImmerse File Format</c>, the
    ///     header line, the u32 version and the u32 block count, then the first block's type as a u32 length and its
    ///     characters) <c>.kf</c> when that type is <c>NiSequenceStreamHelper</c>, the root of every TES3 .kf, else
    ///     <c>.nif</c>; empty for anything else.
    /// </summary>
    private static string PayloadExtensionOf(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("DDS "u8))
        {
            return ".dds";
        }

        if (!head.StartsWith("NetImmerse File Format"u8))
        {
            return string.Empty;
        }

        var lineEnd = head.IndexOf((byte)'\n');
        var typeStart = lineEnd + 1 + 8 + 4;
        if (lineEnd < 0 || typeStart > head.Length)
        {
            return ".nif";
        }

        var typeLength = BinaryPrimitives.ReadUInt32LittleEndian(head[(lineEnd + 9)..]);
        var keyframeRoot = "NiSequenceStreamHelper"u8;
        return typeLength == keyframeRoot.Length && typeStart + keyframeRoot.Length <= head.Length &&
               head.Slice(typeStart, keyframeRoot.Length).SequenceEqual(keyframeRoot)
            ? ".kf"
            : ".nif";
    }

    /// <summary>
    ///     An entry name up to its NUL, decoded as Windows-1252 as the TES3 cursor decodes a plugin's strings
    ///     (EsmStringUtils.DecodeGameText), so a model or icon path read from a record names its entry by the same
    ///     characters (no name of the Steam Morrowind, Tribunal or Bloodmoon archive holds a byte above 0x7F).
    /// </summary>
    private static string ReadCString(byte[] buffer, int offset)
    {
        if (offset < 0 || offset >= buffer.Length)
        {
            return string.Empty;
        }

        var end = offset;
        while (end < buffer.Length && buffer[end] != 0)
        {
            end++;
        }

        return EsmStringUtils.DecodeGameText(buffer.AsSpan(offset, end - offset));
    }
}
