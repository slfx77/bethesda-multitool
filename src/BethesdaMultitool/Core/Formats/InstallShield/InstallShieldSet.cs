using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Utils;
using Microsoft.Win32.SafeHandles;

namespace BethesdaMultitool.Core.Formats.InstallShield;

/// <summary>
///     An InstallShield 6 or 9 cabinet SET: a <c>data1.hdr</c> header plus <c>data1.cab</c> .. <c>dataN.cab</c>
///     volumes. The Morrowind, Tribunal and Bloodmoon CDs carry major 6; the Oblivion, Shivering Isles and Fallout 3
///     DVDs carry major 9. Both majors measured identical in every field read here.
///     <para>
///         Layout, measured on those discs: the 20-byte common header of <see cref="InstallShieldCabinet" /> opens
///         every file; only the header carries a cabinet descriptor (a volume's descriptor size is 0). The
///         descriptor's file table holds the directory-name offsets, then (at the descriptor's +0x2C) the 0x57-byte
///         file descriptors: u16 flags, u64 expanded size, u64 compressed size, u64 data offset within the starting
///         volume, the 16-byte MD5 of the expanded file, the name offset, the directory index, the link fields and
///         the u16 volume number. The fields are 64-bit for real: the Fallout 3 DVD's data2.cab is 5,631,728,176
///         bytes and stores files past 2^32.
///     </para>
///     <para>
///         Each volume carries a 64-byte header at 0x14: data start, first and last file index, then the offset,
///         expanded and compressed size of the first and last file's slice in that volume. A split file's stored
///         bytes are the "last" slice of a volume whose last file it is, else the "first" slice of a volume whose
///         first file it is, else (in its starting volume only) the descriptor's offset and size. "Last" is tried
///         first: Oblivion's data4.cab holds nothing but the middle of the textures BSA (first = last = 59, first
///         offset 0). The stored bytes are one chunk stream across the slices; a chunk can straddle a volume end.
///     </para>
///     <para>
///         A compressed file is chunks of a u16 length and one complete raw-deflate stream; every chunk but the last
///         inflates to exactly 32,768 bytes, so byte p of the file lies in chunk p / 32,768. Files list at their
///         INSTALL path: the file group's target (+0x3A of the group descriptor, read from the cabinets, not from
///         unshield) with <c>&lt;TARGETDIR&gt;</c> removed, then the cabinet directory and the name; files of a group
///         with any other target list under <see cref="SetupFolderName" />.
///     </para>
/// </summary>
internal sealed class InstallShieldSet : IDisposable
{
    /// <summary>Bytes in one file descriptor.</summary>
    public const int FileDescriptorSize = 0x57;

    /// <summary>Where a volume's 64-byte header starts: right after the common header.</summary>
    public const int VolumeHeaderPosition = InstallShieldCabinet.CommonHeaderSize;

    /// <summary>Bytes in a volume header.</summary>
    public const int VolumeHeaderSize = 64;

    /// <summary>Bytes every chunk but the last inflates to.</summary>
    public const int ChunkSize = 32 * 1024;

    /// <summary>Offset in the cabinet descriptor of the file descriptors' start within the file table.</summary>
    public const int FileTableOffset2Position = 0x2c;

    /// <summary>Offset of a file group's first file index within its descriptor.</summary>
    public const int FileGroupFirstFilePosition = 0x16;

    /// <summary>Offset of a file group's last file index within its descriptor.</summary>
    public const int FileGroupLastFilePosition = 0x1a;

    /// <summary>Offset of a file group's install-target string offset within its descriptor.</summary>
    public const int FileGroupTargetPosition = 0x3a;

    /// <summary>Bytes of a file group descriptor this reader needs.</summary>
    public const int FileGroupDescriptorSize = FileGroupTargetPosition + sizeof(uint);

    /// <summary>Link flag: the entry shares its predecessor's stored data.</summary>
    public const byte LinkPrevious = 1;

    /// <summary>The flag bits this reader knows: split, obfuscated, compressed, invalid.</summary>
    public const ushort KnownFlags = 0x000f;

    /// <summary>Largest header read whole; the largest measured is Morrowind's 639,666 bytes.</summary>
    public const int MaxHeaderBytes = 16 * 1024 * 1024;

    /// <summary>The target token of the files the installer writes into the install folder.</summary>
    public const string TargetDirectoryToken = "<TARGETDIR>";

    /// <summary>The folder that setup files (any other target) list under (owner decision OD2).</summary>
    public const string SetupFolderName = "_InstallShield";

    /// <summary>The folder under <see cref="SetupFolderName" /> for a live file that no group claims.</summary>
    public const string UngroupedFolderName = "Ungrouped";

    /// <summary>Upper bound on one offset-list walk, so a cyclic list cannot spin forever.</summary>
    private const int MaxListWalk = 4096;

    /// <summary>Bytes in one file-group list node: name offset, descriptor offset, next node offset.</summary>
    private const int ListNodeSize = 3 * sizeof(uint);

    /// <summary>Highest volume number probed beside the header (the descriptor's volume field is a u16).</summary>
    private const int MaxVolumeNumber = ushort.MaxValue + 1;

    /// <summary>Largest stored chunk: its length is a u16.</summary>
    private const int MaxStoredChunk = ushort.MaxValue;

    /// <summary>Block size of a stored (uncompressed) file's sequential copy.</summary>
    private const int CopyBlockSize = 1024 * 1024;

    private readonly SafeFileHandle?[] _handles;
    private readonly string _headerName;
    private readonly string _stem;

    private InstallShieldSet(
        string headerPath,
        long headerLength,
        uint version,
        int majorVersion,
        string stem,
        IReadOnlyList<string> directories,
        IReadOnlyList<InstallShieldSetGroup> groups,
        IReadOnlyList<InstallShieldSetFile> files,
        IReadOnlyList<InstallShieldSetVolume?> volumes,
        SafeFileHandle?[] handles)
    {
        HeaderPath = headerPath;
        HeaderLength = headerLength;
        Version = version;
        MajorVersion = majorVersion;
        Directories = directories;
        Groups = groups;
        Files = files;
        Volumes = volumes;
        _handles = handles;
        _headerName = Path.GetFileName(headerPath);
        _stem = stem;

        var size = headerLength;
        foreach (var volume in volumes)
        {
            size += volume?.Length ?? 0;
        }

        ContainerSizeBytes = size;
    }

    /// <summary>The major versions this reader takes; every other one stays with the InstallShield 5 reader.</summary>
    public static IReadOnlyList<int> SupportedMajorVersions { get; } = [6, 9];

    /// <summary>The full path of the set's header file.</summary>
    public string HeaderPath { get; }

    /// <summary>The header file's length in bytes.</summary>
    public long HeaderLength { get; }

    // A source plan reopens the selected set on every read. Bind it to this exact descriptor table.
    internal string HeaderDigest { get; private init; } = string.Empty;
    private bool ReportVolumeErrors { get; init; }

    /// <summary>The raw version dword (Morrowind: <c>0x0100600C</c>; Oblivion: <c>0x01009500</c>).</summary>
    public uint Version { get; }

    /// <summary>6 or 9, by <see cref="InstallShieldCabinet.DecodeMajorVersion" />.</summary>
    public int MajorVersion { get; }

    /// <summary>Directory names in table order, backslash-separated as InstallShield wrote them.</summary>
    public IReadOnlyList<string> Directories { get; }

    /// <summary>The file groups, in offset-list order.</summary>
    public IReadOnlyList<InstallShieldSetGroup> Groups { get; }

    /// <summary>Every file descriptor in table order, placeholders and loose setup files included.</summary>
    public IReadOnlyList<InstallShieldSetFile> Files { get; }

    /// <summary>The volumes beside the header: element n - 1 is <c>dataN.cab</c>, null when it is absent.</summary>
    public IReadOnlyList<InstallShieldSetVolume?> Volumes { get; }

    /// <summary>Bytes the set occupies: the header plus every present volume.</summary>
    public long ContainerSizeBytes { get; }

    /// <summary>
    ///     The header of the InstallShield 6 or 9 set <paramref name="path" /> belongs to: the path itself for a
    ///     header, the <c>&lt;stem&gt;1.hdr</c> beside it for a volume, null for any other file (another version, no
    ///     signature, unreadable). A major 6 or 9 volume without its header, or one not named
    ///     <c>&lt;stem&gt;&lt;n&gt;.cab</c>, is a stated decline (<see cref="InvalidDataException" />).
    /// </summary>
    public static string? FindHeader(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Span<byte> head = stackalloc byte[InstallShieldCabinet.CommonHeaderSize];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < head.Length)
            {
                return null;
            }

            stream.ReadExactly(head);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(head) != InstallShieldCabinet.Signature)
        {
            return null;
        }

        var major = InstallShieldCabinet.DecodeMajorVersion(BinaryPrimitives.ReadUInt32LittleEndian(head[4..]));
        if (!SupportedMajorVersions.Contains(major))
        {
            return null;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(head[16..]) != 0)
        {
            return path;
        }

        var name = Path.GetFileName(path);
        if (!TrySplitVolumeName(name, out var stem, out var number))
        {
            throw new InvalidDataException($"'{name}' carries no cabinet descriptor and is not named <stem><n>.cab.");
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;
        var header = HostPath.TryResolveExisting(directory, stem + "1.hdr");
        if (header is null || !File.Exists(header))
        {
            throw new InvalidDataException(
                $"'{name}' is volume {number} of an InstallShield {major} set, but its header '{stem}1.hdr' is " +
                "not beside it.");
        }

        return header;
    }

    /// <summary>
    ///     Opens the set whose header is <paramref name="headerPath" />: parses the header whole (at most
    ///     <see cref="MaxHeaderBytes" />), finds the volumes beside it and opens a shared read handle on each.
    ///     Every structural failure is an <see cref="InvalidDataException" /> naming its value. An absent volume is
    ///     not a failure: the files it would serve still list, and reading one is a stated decline.
    /// </summary>
    public static InstallShieldSet Open(string headerPath, bool reportVolumeErrors = false) =>
        ReadDirectory(headerPath, reportVolumeErrors).OpenVolumes(reportVolumeErrors);

    /// <summary>Reads the install paths from the header without consulting neighboring cabinets.</summary>
    internal static HeaderDirectory ReadDirectory(string headerPath, bool reportHeaderErrors = false)
    {
        ArgumentNullException.ThrowIfNull(headerPath);
        var fullPath = Path.GetFullPath(headerPath);
        var fileName = Path.GetFileName(fullPath);
        byte[] header;
        try
        {
            header = ReadHeader(fullPath, fileName);
        }
        catch (Exception exception) when (reportHeaderErrors && exception is IOException or UnauthorizedAccessException)
        {
            throw InstallerVolumeException.OpenFailure(fullPath, 0, exception);
        }

        // 2. The common header.
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != InstallShieldCabinet.Signature)
        {
            throw Invalid(fileName, "it does not open with the \"ISc(\" signature");
        }

        var version = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        var major = InstallShieldCabinet.DecodeMajorVersion(version);
        if (!SupportedMajorVersions.Contains(major))
        {
            throw Invalid(fileName, $"version 0x{version:X8} decodes to InstallShield {major}, not 6 or 9");
        }

        var descriptorOffset = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
        var descriptorSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16));
        if (descriptorSize == 0)
        {
            throw Invalid(fileName, "it carries no cabinet descriptor (it is a volume, not the header)");
        }

        if ((long)descriptorOffset + InstallShieldCabinet.CabDescriptorFixedSize > header.Length)
        {
            throw Invalid(fileName,
                $"its cabinet descriptor at 0x{descriptorOffset:X} lies outside the {header.Length}-byte header");
        }

        // 3. The cabinet descriptor and the file table's extent.
        var descriptor = header.AsSpan((int)descriptorOffset, InstallShieldCabinet.CabDescriptorFixedSize);
        var tableOffset = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[0x0c..]);
        var tableSize = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[0x14..]);
        var directoryCount = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[0x1c..]);
        var fileCount = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[0x28..]);
        var descriptorsOffset = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[FileTableOffset2Position..]);

        var tableBase = (long)descriptorOffset + tableOffset;
        var tableEnd = tableBase + tableSize;
        if (tableEnd > header.Length)
        {
            throw Invalid(fileName,
                $"its file table ends at 0x{tableEnd:X} but the header is 0x{header.Length:X} bytes");
        }

        if ((long)directoryCount * sizeof(uint) > tableSize)
        {
            throw Invalid(fileName,
                $"its file table declares {directoryCount} directories but is only {tableSize} bytes");
        }

        if (descriptorsOffset + (long)fileCount * FileDescriptorSize > tableSize)
        {
            throw Invalid(fileName,
                $"its {fileCount} file descriptors at table offset 0x{descriptorsOffset:X} overrun the " +
                $"{tableSize}-byte file table");
        }

        // 4. Directories.
        var directories = new string[directoryCount];
        for (var i = 0; i < directories.Length; i++)
        {
            var nameOffset =
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan((int)tableBase + (i * sizeof(uint))));
            directories[i] = ReadString(header, tableBase + nameOffset, fileName);
        }

        // 5. File groups, and 6. which group owns each file.
        var groups = ReadGroups(header, descriptorOffset, (int)fileCount, fileName);
        var owners = new int[fileCount];
        Array.Fill(owners, -1);
        for (var g = 0; g < groups.Count; g++)
        {
            for (var i = groups[g].FirstFile; i <= groups[g].LastFile; i++)
            {
                if (owners[i] >= 0)
                {
                    throw Invalid(fileName, $"file {i} is in groups '{groups[owners[i]].Name}' and '{groups[g].Name}'");
                }

                owners[i] = g;
            }
        }

        // 7. File descriptors.
        var files = new InstallShieldSetFile[fileCount];
        for (var i = 0; i < files.Length; i++)
        {
            var at = (int)(tableBase + descriptorsOffset + ((long)i * FileDescriptorSize));
            var file = ReadFileDescriptor(header, at, tableBase, i, directories.Length, fileName);
            if (file.IsValid)
            {
                var target = owners[i] >= 0 ? groups[owners[i]].Target : null;
                file = file with { InstallPath = InstallPathOf(target, directories[file.DirectoryIndex], file.Name) };
            }

            files[i] = file;
        }

        return new HeaderDirectory(fullPath, header, version, major, directories, groups, files);
    }

    internal sealed class HeaderDirectory(string path, byte[] header, uint version, int major,
        string[] directories, List<InstallShieldSetGroup> groups, InstallShieldSetFile[] files)
    {
        internal IReadOnlyList<InstallShieldSetFile> Files { get; } = files;

        internal InstallShieldSet OpenVolumes(bool reportVolumeErrors)
        {
            var fileName = Path.GetFileName(path);
            var stem = HeaderStem(fileName);
            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            var handles = new List<SafeFileHandle?>();
            try
            {
                var volumes = InstallShieldSet.OpenVolumes(directory, stem, version, fileName, handles, reportVolumeErrors);
                CheckStaticBounds(Files, volumes, fileName, reportVolumeErrors);
                return new InstallShieldSet(path, header.Length, version, major, stem, directories, groups, Files,
                    volumes, [.. handles])
                {
                    ReportVolumeErrors = reportVolumeErrors,
                    HeaderDigest = reportVolumeErrors ? Convert.ToHexStringLower(SHA256.HashData(header)) : string.Empty
                };
            }
            catch
            {
                foreach (var handle in handles)
                {
                    handle?.Dispose();
                }

                throw;
            }
        }
    }

    /// <summary>
    ///     The install path of a file: for a <c>&lt;TARGETDIR&gt;</c> target its remainder, for any other
    ///     <c>&lt;TOKEN&gt;rest</c> target <c>_InstallShield\TOKEN\rest</c>, for no group
    ///     <c>_InstallShield\Ungrouped</c>; then the cabinet directory and the name. Empty parts are dropped and the
    ///     parts are joined with <c>\</c>.
    /// </summary>
    internal static string InstallPathOf(string? groupTarget, string directory, string name)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(name);
        var parts = new List<string>(5);
        if (groupTarget is null)
        {
            parts.Add(SetupFolderName);
            parts.Add(UngroupedFolderName);
        }
        else if (groupTarget.StartsWith(TargetDirectoryToken, StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(groupTarget[TargetDirectoryToken.Length..].Trim('\\'));
        }
        else
        {
            var close = groupTarget.IndexOf('>', StringComparison.Ordinal);
            if (groupTarget.Length == 0 || groupTarget[0] != '<' || close < 0)
            {
                throw new ArgumentException($"'{groupTarget}' names no <TOKEN>.", nameof(groupTarget));
            }

            parts.Add(SetupFolderName);
            parts.Add(groupTarget[1..close]);
            parts.Add(groupTarget[(close + 1)..].Trim('\\'));
        }

        parts.Add(directory.Trim('\\'));
        parts.Add(name);
        return string.Join('\\', parts.Where(static part => part.Length > 0));
    }

    /// <summary>
    ///     Throws the stated decline or corruption that reading <paramref name="file" /> would meet before any byte
    ///     is read (the flags, the link, the slice plan across the volumes). Returns when the file can be read.
    /// </summary>
    public void EnsureReadable(InstallShieldSetFile file)
    {
        _ = PlanSlices(file);
    }

    /// <summary>
    ///     The whole expanded file in one array, checked against its MD5. Refuses before any read when the expanded
    ///     or stored size exceeds <paramref name="maximumBytes" />.
    /// </summary>
    public byte[] Extract(InstallShieldSetFile file, int maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        if (file.ExpandedSize > maximumBytes)
        {
            throw new InvalidDataException(
                $"InstallShield entry '{file.InstallPath}' is {file.ExpandedSize} bytes, exceeding the " +
                $"{maximumBytes}-byte limit.");
        }

        if (file.StoredSize > maximumBytes)
        {
            throw new InvalidDataException(
                $"InstallShield entry '{file.InstallPath}' stores {file.StoredSize} bytes, exceeding the " +
                $"{maximumBytes}-byte limit.");
        }

        var output = new byte[file.ExpandedSize];
        using var stream = new MemoryStream(output, true);
        CopyTo(file, stream);
        return output;
    }

    /// <summary>
    ///     Decodes <paramref name="file" /> into <paramref name="destination" /> chunk by chunk with bounded memory
    ///     (one 65,535-byte stored buffer and one 32,768-byte output buffer), checking every chunk's size, the
    ///     expanded size and the descriptor's MD5. Nothing is written before the slice plan is accepted.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351",
        Justification = "The descriptor stores an MD5 of the expanded file; it is compared for integrity, never " +
                        "for security.")]
    public void CopyTo(InstallShieldSetFile file, Stream destination)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(destination);
        var stored = OpenStored(file);
        using var md5 = MD5.Create();
        long produced = 0;

        if (!file.IsCompressed)
        {
            var block = new byte[(int)Math.Clamp(stored.Length, 1, CopyBlockSize)];
            for (long position = 0; position < stored.Length; position += block.Length)
            {
                var count = (int)Math.Min(block.Length, stored.Length - position);
                stored.Read(position, block.AsSpan(0, count));
                destination.Write(block, 0, count);
                md5.TransformBlock(block, 0, count, null, 0);
                produced += count;
                if (count < block.Length)
                {
                    break;
                }
            }
        }
        else
        {
            var storedChunk = new byte[MaxStoredChunk];
            var chunk = new byte[ChunkSize];
            long position = 0;
            for (var index = 0; position < stored.Length; index++)
            {
                var length = ReadChunkLength(stored, position, index);
                stored.Read(position + sizeof(ushort), storedChunk.AsSpan(0, length));
                var count = InflateChunk(storedChunk, length, chunk, stored, index);
                destination.Write(chunk, 0, count);
                md5.TransformBlock(chunk, 0, count, null, 0);
                produced += count;
                position += sizeof(ushort) + length;
            }
        }

        if (produced != file.ExpandedSize)
        {
            throw Corrupt(file, $"it expanded to {produced} bytes, not the declared {file.ExpandedSize}");
        }

        md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var actual = Convert.ToHexStringLower(md5.Hash!);
        if (!string.Equals(actual, file.Md5, StringComparison.Ordinal))
        {
            throw Corrupt(file, $"its MD5 is {actual}, not the descriptor's {file.Md5}");
        }
    }

    /// <summary>
    ///     A read-only, seekable stream over the expanded file that inflates only the chunk a read needs (see
    ///     <see cref="InstallShieldSetStream" />). The MD5 cannot be checked under random access; each chunk's size is.
    /// </summary>
    public Stream OpenRead(InstallShieldSetFile file)
    {
        return new InstallShieldSetStream(OpenStored(file));
    }

    /// <summary>The stored bytes of <paramref name="file" /> as one positioned reader over its volume slices.</summary>
    internal StoredReader OpenStored(InstallShieldSetFile file)
    {
        return new StoredReader(this, file, PlanSlices(file));
    }

    /// <summary>
    ///     Reads the u16 length of chunk <paramref name="chunkIndex" /> at stored position
    ///     <paramref name="position" />, refusing a length word cut by the end of the data, a zero length and a
    ///     length that overruns what is left. The one place the chunk-walk rule lives (the sequential copy and the
    ///     stream both call it).
    /// </summary>
    internal static int ReadChunkLength(IInstallShieldEntryReader stored, long position, int chunkIndex)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var left = stored.Length - position;
        if (left < sizeof(ushort))
        {
            throw stored.Corrupt("a chunk length straddles the end of the compressed data");
        }

        Span<byte> word = stackalloc byte[sizeof(ushort)];
        stored.Read(position, word);
        int length = BinaryPrimitives.ReadUInt16LittleEndian(word);
        if (length == 0)
        {
            throw stored.Corrupt($"chunk {chunkIndex} declares a length of zero");
        }

        left -= sizeof(ushort);
        if (length > left)
        {
            throw stored.Corrupt(
                $"chunk {chunkIndex} of {length} bytes overruns the {left} compressed bytes left");
        }

        return length;
    }

    /// <summary>
    ///     Inflates chunk <paramref name="chunkIndex" /> (one complete raw-deflate stream, the first
    ///     <paramref name="storedLength" /> bytes of <paramref name="stored" />) into <paramref name="destination" />
    ///     and returns the count. It must equal the reader's chunk size, or the remaining expanded bytes for the final chunk.
    /// </summary>
    internal static int InflateChunk(
        byte[] stored, int storedLength, Span<byte> destination, IInstallShieldEntryReader entry, int chunkIndex)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(entry);
        var chunkSize = entry.ChunkSize;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, chunkSize);
        var expected = (int)Math.Clamp(entry.ExpandedSize - ((long)chunkIndex * chunkSize), 0, chunkSize);
        var target = destination[..chunkSize];

        var count = 0;
        bool more;
        try
        {
            using var source = new MemoryStream(stored, 0, storedLength, false);
            using var inflater = new DeflateStream(source, CompressionMode.Decompress);
            while (count < target.Length)
            {
                var read = inflater.Read(target[count..]);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            more = count == target.Length && inflater.ReadByte() >= 0;
        }
        catch (InvalidDataException e)
        {
            throw entry.Corrupt($"chunk {chunkIndex} is malformed ({e.Message})");
        }

        if (more)
        {
            throw entry.Corrupt($"chunk {chunkIndex} expands past {chunkSize.ToString("N0", CultureInfo.InvariantCulture)} bytes");
        }

        if (count != expected)
        {
            throw entry.Corrupt($"chunk {chunkIndex} expanded to {count} bytes, not {expected}");
        }

        return count;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var handle in _handles)
        {
            handle?.Dispose();
        }
    }

    /// <summary>
    ///     The declines first, then the slice plan (design 3.5): the stored bytes of a split file continue volume by
    ///     volume, each volume giving its "last" slice when it names the file as its last with a non-zero offset,
    ///     else its "first" slice likewise, else (in the starting volume only) the descriptor's offset and size.
    /// </summary>
    private List<Slice> PlanSlices(InstallShieldSetFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!file.IsValid)
        {
            throw Declined(file, "it is an invalid placeholder with no data");
        }

        var unknown = file.Flags & ~KnownFlags;
        if (unknown != 0)
        {
            throw Declined(file, $"it carries flag bits 0x{unknown:X4} this reader does not know");
        }

        if (file.IsObfuscated)
        {
            throw Declined(file,
                $"it is obfuscated (flags 0x{file.Flags:X4}); no InstallShield 6 or 9 cabinet in the corpus " +
                "carries one, so the rule is not confirmed for this layout");
        }

        if (file.IsSplit && !file.IsCompressed)
        {
            throw Declined(file,
                $"it is split across volumes but stored (flags 0x{file.Flags:X4}); no corpus set has one, and the " +
                "volume headers do not size its slices");
        }

        if ((file.LinkFlags & LinkPrevious) != 0 && !SharesStoredData(file))
        {
            throw Declined(file, $"it links to entry {file.LinkPrevious}, whose stored data differs");
        }

        var slices = new List<Slice>();
        var remaining = file.StoredSize;
        var number = file.Volume;
        var start = 0L;
        while (remaining > 0)
        {
            if (VolumeAt(number) is not { } volume)
            {
                var name = VolumeName(_stem, number);
                var path = Path.Combine(Path.GetDirectoryName(HeaderPath)!, name);
                throw VolumeFailure(ReportVolumeErrors, path, number, InstallerVolumeFailure.Missing,
                    Declined(file, $"it continues in volume {number} ('{name}'), which is not beside '{_headerName}'"));
            }

            long offset;
            long length;
            if (volume.LastFileIndex == file.Index && volume.LastFileOffset != 0)
            {
                offset = volume.LastFileOffset;
                length = file.IsCompressed ? volume.LastFileCompressedSize : volume.LastFileExpandedSize;
            }
            else if (volume.FirstFileIndex == file.Index && volume.FirstFileOffset != 0)
            {
                offset = volume.FirstFileOffset;
                length = file.IsCompressed ? volume.FirstFileCompressedSize : volume.FirstFileExpandedSize;
            }
            else if (slices.Count == 0)
            {
                offset = file.DataOffset;
                length = remaining;
            }
            else
            {
                throw Corrupt(file, $"volume {number} does not continue it");
            }

            if (slices.Count == 0 && offset != file.DataOffset)
            {
                throw Corrupt(file,
                    $"its first slice starts at 0x{offset:X} in volume {number}, not at the descriptor's " +
                    $"0x{file.DataOffset:X}");
            }

            if (length <= 0 || length > remaining)
            {
                throw Corrupt(file, $"volume {number} gives it a slice of {length} bytes with {remaining} left");
            }

            if (offset < 0 || offset > volume.Length - length)
            {
                throw VolumeFailure(ReportVolumeErrors, volume.Path, number, InstallerVolumeFailure.Truncated,
                    Corrupt(file, $"its slice of {length} bytes at 0x{offset:X} runs past the end of " +
                    $"'{Path.GetFileName(volume.Path)}'"));
            }

            slices.Add(new Slice(number, offset, start, length));
            start += length;
            remaining -= length;
            number++;
        }

        if (!file.IsSplit && slices.Count > 1)
        {
            throw Corrupt(file, $"it is not marked split but spans {slices.Count} volumes");
        }

        return slices;
    }

    private bool SharesStoredData(InstallShieldSetFile file)
    {
        if (file.LinkPrevious < 0 || file.LinkPrevious >= Files.Count)
        {
            return false;
        }

        var previous = Files[file.LinkPrevious];
        return previous.Volume == file.Volume &&
               previous.DataOffset == file.DataOffset &&
               previous.CompressedSize == file.CompressedSize &&
               previous.ExpandedSize == file.ExpandedSize &&
               string.Equals(previous.Md5, file.Md5, StringComparison.Ordinal);
    }

    private InstallShieldSetVolume? VolumeAt(int number)
    {
        return number >= 1 && number <= Volumes.Count ? Volumes[number - 1] : null;
    }

    /// <summary>Fills <paramref name="destination" /> from volume <paramref name="number" /> at its offset.</summary>
    private void ReadVolumeBytes(int number, long offset, Span<byte> destination, InstallShieldSetFile file)
    {
        var handle = _handles[number - 1] ??
                     throw Corrupt(file, $"volume {number} is not open");
        var filled = 0;
        while (filled < destination.Length)
        {
            var read = RandomAccess.Read(handle, destination[filled..], offset + filled);
            if (read <= 0)
            {
                var path = Volumes[number - 1]!.Path;
                throw VolumeFailure(ReportVolumeErrors, path, number, InstallerVolumeFailure.Truncated,
                    Corrupt(file, $"'{Path.GetFileName(path)}' ended at 0x{offset + filled:X}"));
            }

            filled += read;
        }
    }

    private static byte[] ReadHeader(string fullPath, string fileName)
    {
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxHeaderBytes)
        {
            throw Invalid(fileName, $"it is {stream.Length} bytes, more than the {MaxHeaderBytes}-byte header bound");
        }

        if (stream.Length < InstallShieldCabinet.CommonHeaderSize)
        {
            throw Invalid(fileName, $"it is {stream.Length} bytes, shorter than the common header");
        }

        var header = new byte[stream.Length];
        stream.ReadExactly(header);
        return header;
    }

    private static List<InstallShieldSetGroup> ReadGroups(byte[] header, long descriptorOffset, int fileCount,
        string fileName)
    {
        var groups = new List<InstallShieldSetGroup>();
        for (var slot = 0; slot < InstallShieldCabinet.OffsetSlotCount; slot++)
        {
            var next = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(
                (int)descriptorOffset + InstallShieldCabinet.FileGroupOffsetsPosition + (slot * sizeof(uint))));
            var walked = 0;
            while (next != 0)
            {
                if (++walked > MaxListWalk)
                {
                    throw Invalid(fileName, $"the file group list in slot {slot} does not terminate");
                }

                var node = Window(header, descriptorOffset + next, ListNodeSize, "a file group list node", fileName);
                var groupOffset = BinaryPrimitives.ReadUInt32LittleEndian(node[4..]);
                next = BinaryPrimitives.ReadUInt32LittleEndian(node[8..]);

                var raw = Window(header, descriptorOffset + groupOffset, FileGroupDescriptorSize,
                    "a file group descriptor", fileName);
                var name = ReadString(header, descriptorOffset + BinaryPrimitives.ReadUInt32LittleEndian(raw),
                    fileName);
                var first = BinaryPrimitives.ReadUInt32LittleEndian(raw[FileGroupFirstFilePosition..]);
                var last = BinaryPrimitives.ReadUInt32LittleEndian(raw[FileGroupLastFilePosition..]);
                var target = ReadString(header,
                    descriptorOffset + BinaryPrimitives.ReadUInt32LittleEndian(raw[FileGroupTargetPosition..]),
                    fileName);

                if (first > last)
                {
                    throw Invalid(fileName, $"file group '{name}' runs from file {first} to file {last}");
                }

                if (last >= fileCount)
                {
                    throw Invalid(fileName, $"file group '{name}' ends at file {last} of {fileCount}");
                }

                if (target.Length == 0 || target[0] != '<' || !target.Contains('>', StringComparison.Ordinal))
                {
                    throw Invalid(fileName, $"file group '{name}' targets '{target}', which names no <TOKEN>");
                }

                groups.Add(new InstallShieldSetGroup(name, (int)first, (int)last, target));
            }
        }

        return groups;
    }

    private static InstallShieldSetFile ReadFileDescriptor(byte[] header, int at, long tableBase, int index,
        int directoryCount, string fileName)
    {
        var raw = header.AsSpan(at, FileDescriptorSize);
        var what = $"file {index}";
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(raw);
        var expandedSize = ReadInt64(raw, 0x02, what + "'s expanded size", fileName);
        var compressedSize = ReadInt64(raw, 0x0a, what + "'s compressed size", fileName);
        var dataOffset = ReadInt64(raw, 0x12, what + "'s data offset", fileName);
        var md5 = Convert.ToHexStringLower(raw.Slice(0x1a, 16));
        var nameOffset = BinaryPrimitives.ReadUInt32LittleEndian(raw[0x3a..]);
        int directoryIndex = BinaryPrimitives.ReadUInt16LittleEndian(raw[0x3e..]);
        var linkPrevious = BinaryPrimitives.ReadUInt32LittleEndian(raw[0x4c..]);
        var linkFlags = raw[0x54];
        int volume = BinaryPrimitives.ReadUInt16LittleEndian(raw[0x55..]);

        // A placeholder's name is never read, as the InstallShield 5 reader skips it: only a live entry (not
        // flagged invalid, a name offset present) has its name and directory checked.
        var live = (flags & InstallShieldCabinet.FlagInvalid) == 0 && nameOffset != 0;
        var name = live ? ReadString(header, tableBase + nameOffset, fileName) : string.Empty;
        if (live && directoryIndex >= directoryCount)
        {
            throw Invalid(fileName, $"file {index} ('{name}') names directory {directoryIndex} of {directoryCount}");
        }

        return new InstallShieldSetFile(
            index,
            name,
            directoryIndex,
            flags,
            expandedSize,
            compressedSize,
            dataOffset,
            volume,
            md5,
            (int)Math.Min(linkPrevious, int.MaxValue),
            linkFlags,
            string.Empty);
    }

    /// <summary>
    ///     The volumes beside the header (design D4): every <c>&lt;stem&gt;&lt;n&gt;.cab</c> the header's folder holds
    ///     (stem and extension compared ignoring case), found by ONE listing of the folder, so a corrupt descriptor
    ///     volume number (a u16, up to 65,535) costs no probe at all. Element n - 1 is volume n, null when absent,
    ///     up to the highest present volume; a descriptor naming a volume past it is a read decline naming that
    ///     volume, as for any absent one.
    /// </summary>
    private static List<InstallShieldSetVolume?> OpenVolumes(string directory, string stem, uint version,
        string fileName, List<SafeFileHandle?> handles, bool reportVolumeErrors)
    {
        var present = VolumePathsIn(directory, stem);
        var highest = present.Count == 0 ? 0 : present.Keys.Max();
        var volumes = new List<InstallShieldSetVolume?>(highest);
        for (var number = 1; number <= highest; number++)
        {
            if (!present.TryGetValue(number, out var path))
            {
                volumes.Add(null);
                handles.Add(null);
                continue;
            }

            try
            {
                var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                handles.Add(handle);
                volumes.Add(ReadVolume(handle, number, path, version, fileName, reportVolumeErrors));
            }
            catch (Exception exception) when (reportVolumeErrors && exception is not InstallerVolumeException
                && exception is IOException or UnauthorizedAccessException)
            {
                throw InstallerVolumeException.OpenFailure(path, number, exception);
            }
        }

        return volumes;
    }

    /// <summary>
    ///     The volume files of one folder listing: number to path for every file named <c>&lt;stem&gt;&lt;n&gt;.cab</c>
    ///     with 1 &lt;= n &lt;= 65,536, n written without a leading zero (<c>data01.cab</c> is not volume 1, as the
    ///     probe by name never took it). Where two names give one number (a case-sensitive host), the ordinally first
    ///     path is taken, so the choice does not depend on the listing order.
    /// </summary>
    internal static SortedDictionary<int, string> VolumePathsIn(string directory, string stem)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(stem);
        var present = new SortedDictionary<int, string>();
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            var name = Path.GetFileName(path);
            if (!IsNumberedVolume(name, out var volumeStem, out var number) ||
                !string.Equals(volumeStem, stem, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!present.TryGetValue(number, out var other) || string.CompareOrdinal(path, other) < 0)
            {
                present[number] = path;
            }
        }

        return present;
    }

    internal static string? FindAdjacentHeader(string volumePath)
    {
        var name = Path.GetFileName(volumePath);
        return IsNumberedVolume(name, out var stem, out _)
            ? HostPath.TryResolveExisting(Path.GetDirectoryName(Path.GetFullPath(volumePath))!, stem + "1.hdr")
            : null;
    }

    private static bool IsNumberedVolume(string name, out string stem, out int number) =>
        TrySplitVolumeName(name, out stem, out number) && number is >= 1 and <= MaxVolumeNumber &&
        string.Equals(name, VolumeName(stem, number), StringComparison.OrdinalIgnoreCase);

    private static InstallShieldSetVolume ReadVolume(SafeFileHandle handle, int number, string path, uint version,
        string fileName, bool reportVolumeErrors)
    {
        var volumeName = Path.GetFileName(path);
        var length = RandomAccess.GetLength(handle);
        Span<byte> prefix = stackalloc byte[VolumeHeaderPosition + VolumeHeaderSize];
        var filled = 0;
        while (filled < prefix.Length && length >= prefix.Length)
        {
            var read = RandomAccess.Read(handle, prefix[filled..], filled);
            if (read <= 0)
            {
                break;
            }

            filled += read;
        }

        if (filled < prefix.Length)
        {
            throw VolumeFailure(reportVolumeErrors, path, number, InstallerVolumeFailure.Truncated, Invalid(fileName,
                $"volume '{volumeName}' is {length} bytes, shorter than its 0x{prefix.Length:X}-byte headers"));
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(prefix) != InstallShieldCabinet.Signature)
        {
            throw VolumeFailure(reportVolumeErrors, path, number, InstallerVolumeFailure.Replaced,
                Invalid(fileName, $"volume '{volumeName}' does not open with the \"ISc(\" signature"));
        }

        var volumeVersion = BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..]);
        if (volumeVersion != version)
        {
            throw VolumeFailure(reportVolumeErrors, path, number, InstallerVolumeFailure.Replaced, Invalid(fileName,
                $"volume '{volumeName}' carries version 0x{volumeVersion:X8}, not the header's 0x{version:X8}"));
        }

        var raw = prefix[VolumeHeaderPosition..];
        var what = $"volume '{volumeName}'";
        var first = BinaryPrimitives.ReadUInt32LittleEndian(raw[8..]);
        var last = BinaryPrimitives.ReadUInt32LittleEndian(raw[12..]);
        if (first > int.MaxValue || last > int.MaxValue)
        {
            throw Invalid(fileName, $"{what} names files {first} to {last}");
        }

        return new InstallShieldSetVolume(
            number,
            path,
            length,
            BinaryPrimitives.ReadUInt32LittleEndian(raw),
            (int)first,
            (int)last,
            ReadInt64(raw, 16, what + "'s first-file offset", fileName),
            ReadInt64(raw, 24, what + "'s first-file expanded size", fileName),
            ReadInt64(raw, 32, what + "'s first-file compressed size", fileName),
            ReadInt64(raw, 40, what + "'s last-file offset", fileName),
            ReadInt64(raw, 48, what + "'s last-file expanded size", fileName),
            ReadInt64(raw, 56, what + "'s last-file compressed size", fileName));
    }

    /// <summary>
    ///     The InstallShield 5 reader's rule (its file descriptor check): a valid file that is not split must end
    ///     inside its volume, when that volume is present. The offset is printed whole, past 32 bits too.
    /// </summary>
    private static void CheckStaticBounds(IReadOnlyList<InstallShieldSetFile> files,
        List<InstallShieldSetVolume?> volumes, string fileName, bool reportVolumeErrors)
    {
        foreach (var file in files)
        {
            if (!file.IsValid || file.IsSplit || file.Volume < 1 || file.Volume > volumes.Count)
            {
                continue;
            }

            var volume = volumes[file.Volume - 1];
            if (volume is not null && file.DataOffset > volume.Length - file.StoredSize)
            {
                throw VolumeFailure(reportVolumeErrors, volume.Path, volume.Number, InstallerVolumeFailure.Truncated,
                    Invalid(fileName, $"file {file.Index} ('{file.Name}') stores {file.StoredSize} bytes at " +
                    $"0x{file.DataOffset:X}, past the end of '{Path.GetFileName(volume.Path)}'"));
            }
        }
    }

    /// <summary>
    ///     Splits a volume name into its stem and number: <c>data2.cab</c> is (<c>data</c>, 2). The name must end
    ///     with <c>.cab</c> (any case) after a non-empty run of ASCII digits.
    /// </summary>
    private static bool TrySplitVolumeName(string name, out string stem, out int number)
    {
        stem = string.Empty;
        number = 0;
        const string extension = ".cab";
        if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var body = name[..^extension.Length];
        var digits = body.Length;
        while (digits > 0 && char.IsAsciiDigit(body[digits - 1]))
        {
            digits--;
        }

        if (digits == body.Length ||
            !int.TryParse(body.AsSpan(digits), NumberStyles.None, CultureInfo.InvariantCulture, out number))
        {
            return false;
        }

        stem = body[..digits];
        return true;
    }

    /// <summary>The header's name less its extension and trailing digits: <c>data1.hdr</c> is <c>data</c>.</summary>
    private static string HeaderStem(string headerName)
    {
        var body = Path.GetFileNameWithoutExtension(headerName);
        var end = body.Length;
        while (end > 0 && char.IsAsciiDigit(body[end - 1]))
        {
            end--;
        }

        return body[..end];
    }

    private static string VolumeName(string stem, int number)
    {
        return stem + number.ToString(CultureInfo.InvariantCulture) + ".cab";
    }

    private static long ReadInt64(ReadOnlySpan<byte> raw, int position, string what, string fileName)
    {
        var value = BinaryPrimitives.ReadUInt64LittleEndian(raw[position..]);
        if (value > long.MaxValue)
        {
            throw Invalid(fileName, $"{what} is 0x{value:X}, past the largest value this reader takes");
        }

        return (long)value;
    }

    private static ReadOnlySpan<byte> Window(byte[] header, long position, int length, string what, string fileName)
    {
        if (position < 0 || position > header.Length - length)
        {
            throw Invalid(fileName, $"{what} at 0x{position:X} lies outside the header");
        }

        return header.AsSpan((int)position, length);
    }

    /// <summary>NUL-terminated single-byte string, read as Latin-1 (every measured string is ASCII).</summary>
    private static string ReadString(byte[] header, long position, string fileName)
    {
        if (position < 0 || position >= header.Length)
        {
            throw Invalid(fileName, $"a string at 0x{position:X} lies outside the header");
        }

        var span = header.AsSpan((int)position);
        var terminator = span.IndexOf((byte)0);
        if (terminator < 0)
        {
            throw Invalid(fileName, $"the string at 0x{position:X} is not terminated inside the header");
        }

        return Encoding.Latin1.GetString(span[..terminator]);
    }

    private static Exception VolumeFailure(bool report, string path, int number, InstallerVolumeFailure failure,
        InvalidDataException reason) => report ? new InstallerVolumeException(path, number, failure, reason) : reason;

    private static InvalidDataException Invalid(string fileName, string reason)
    {
        return new InvalidDataException($"'{fileName}' is not a readable InstallShield 6 or 9 set: {reason}.");
    }

    private static InvalidDataException Corrupt(InstallShieldSetFile file, string reason)
    {
        return new InvalidDataException($"InstallShield entry '{file.InstallPath}' is corrupt: {reason}.");
    }

    private static InvalidDataException Declined(InstallShieldSetFile file, string reason)
    {
        return new InvalidDataException($"InstallShield entry '{file.InstallPath}' is not read: {reason}.");
    }

    /// <summary>One volume's part of a file's stored bytes: where it sits and where it starts in them.</summary>
    internal readonly record struct Slice(int Volume, long Offset, long Start, long Length);

    /// <summary>
    ///     The stored bytes of one file, as one stream over its volume slices. Positioned reads only and no state
    ///     beyond the plan, so concurrent callers share the set's handles.
    /// </summary>
    internal sealed class StoredReader : IInstallShieldEntryReader
    {
        private readonly InstallShieldSet _set;
        private readonly IReadOnlyList<Slice> _slices;

        internal StoredReader(InstallShieldSet set, InstallShieldSetFile file, IReadOnlyList<Slice> slices)
        {
            _set = set;
            _slices = slices;
            File = file;
            Length = file.StoredSize;
        }

        /// <summary>The stored size of <see cref="File" />.</summary>
        public long Length { get; }

        public long ExpandedSize => File.ExpandedSize;

        public bool IsCompressed => File.IsCompressed;

        public int ChunkSize => InstallShieldSet.ChunkSize;

        public InvalidDataException Corrupt(string reason) => InstallShieldSet.Corrupt(File, reason);

        internal IEnumerable<int> VolumeNumbers => _slices.Select(slice => slice.Volume);

        /// <summary>The file these bytes belong to.</summary>
        public InstallShieldSetFile File { get; }

        /// <summary>Fills <paramref name="destination" /> from stored position <paramref name="position" />.</summary>
        public void Read(long position, Span<byte> destination)
        {
            if (position < 0 || position > Length - destination.Length)
            {
                throw Corrupt(
                    $"a read of {destination.Length} bytes at {position} runs past its {Length} stored bytes");
            }

            var filled = 0;
            foreach (var slice in _slices)
            {
                if (filled == destination.Length)
                {
                    break;
                }

                var at = position + filled;
                if (at >= slice.Start + slice.Length)
                {
                    continue;
                }

                var within = at - slice.Start;
                var count = (int)Math.Min(destination.Length - filled, slice.Length - within);
                _set.ReadVolumeBytes(slice.Volume, slice.Offset + within, destination.Slice(filled, count), File);
                filled += count;
            }

            if (filled != destination.Length)
            {
                throw Corrupt($"its slices end {destination.Length - filled} bytes before a read does");
            }
        }
    }
}

/// <summary>
///     One InstallShield 6/9 file descriptor. <see cref="DataOffset" /> is within the starting
///     <see cref="Volume" />; <see cref="Md5" /> is the stored MD5 of the expanded file as 32 lowercase hex
///     characters; <see cref="InstallPath" /> is backslash-separated, and empty for a file that is not valid.
/// </summary>
internal sealed record InstallShieldSetFile(
    int Index,
    string Name,
    int DirectoryIndex,
    ushort Flags,
    long ExpandedSize,
    long CompressedSize,
    long DataOffset,
    int Volume,
    string Md5,
    int LinkPrevious,
    byte LinkFlags,
    string InstallPath)
{
    public bool IsSplit => (Flags & InstallShieldCabinet.FlagSplit) != 0;

    public bool IsObfuscated => (Flags & InstallShieldCabinet.FlagObfuscated) != 0;

    public bool IsCompressed => (Flags & InstallShieldCabinet.FlagCompressed) != 0;

    /// <summary>unshield's validity rule: not flagged invalid, and both a name and data in the cabinet.</summary>
    public bool IsValid => (Flags & InstallShieldCabinet.FlagInvalid) == 0 && Name.Length > 0 && DataOffset != 0;

    /// <summary>Bytes the file occupies in the volumes: the compressed size, or the expanded one when stored.</summary>
    public long StoredSize => IsCompressed ? CompressedSize : ExpandedSize;
}

/// <summary>A file group: a named, contiguous run of file indices (inclusive) and its install target.</summary>
internal sealed record InstallShieldSetGroup(string Name, int FirstFile, int LastFile, string Target);

/// <summary>One <c>dataN.cab</c> volume and its 64-byte header (first- and last-file slices).</summary>
internal sealed record InstallShieldSetVolume(
    int Number,
    string Path,
    long Length,
    uint DataStart,
    int FirstFileIndex,
    int LastFileIndex,
    long FirstFileOffset,
    long FirstFileExpandedSize,
    long FirstFileCompressedSize,
    long LastFileOffset,
    long LastFileExpandedSize,
    long LastFileCompressedSize);
