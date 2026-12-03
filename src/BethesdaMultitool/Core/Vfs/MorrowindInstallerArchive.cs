using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>A named PC TES3 or Oblivion BSA read in place from an installer, retaining metadata rather than its expanded bytes.</summary>
internal sealed class MorrowindInstallerArchive
{
    // Same expansion ceiling as the disk BSA reader, applied before allocating the nested entry.
    private const long MaxDecompressedFileSize = 256 * 1024 * 1024;

    private readonly Func<Stream> _openRead;
    private readonly Dictionary<string, BsaFileRecord> _files;
    private readonly string _label;
    private readonly bool _defaultCompressed;

    internal MorrowindInstallerArchive(Stream stream, Func<Stream> openRead, string label, bool tes3)
    {
        _label = label;
        _openRead = openRead;
        BsaArchive archive;
        if (tes3)
        {
            ValidateDirectory(stream);
            stream.Position = 0;
            using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            archive = MorrowindBsaParser.Parse(reader, label, typePayloads: false);
        }
        else
        {
            Span<byte> prefix = stackalloc byte[8];
            stream.ReadExactly(prefix);
            if (!prefix[..4].SequenceEqual("BSA\0"u8) || BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..]) != 103)
            {
                throw new InvalidDataException($"'{label}' is not an Oblivion v103 BSA.");
            }
            stream.Position = 0;
            archive = BsaParser.Parse(stream, label);
            const BsaArchiveFlags names = BsaArchiveFlags.IncludeDirectoryNames | BsaArchiveFlags.IncludeFileNames;
            // The PC DVD's named v103 mesh archive sets 0x787, including the later "Xbox360" bit.
            if ((archive.Header.ArchiveFlags & names) != names)
            {
                throw new InvalidDataException($"'{label}' does not contain a named PC BSA directory.");
            }
            _defaultCompressed = archive.Header.DefaultCompressed;
        }
        _files = new Dictionary<string, BsaFileRecord>(VfsPath.Comparer);
        foreach (var file in archive.AllFiles)
        {
            if (!tes3 && (file.Offset < stream.Position || file.Offset > stream.Length - file.Size))
            {
                throw new InvalidDataException($"'{label}!{file.FullPath}' lies outside its BSA payload region.");
            }
            _files[VfsPath.Normalize(file.FullPath)] = file;
        }
    }

    internal GameFileEntry? TryStat(string path) =>
        _files.TryGetValue(VfsPath.Normalize(path), out var file) ? Describe(file) : null;

    internal bool HasUnknownDecodedLength(GameFileEntry entry) =>
        string.Equals(entry.Source, _label, StringComparison.Ordinal) &&
        _files.TryGetValue(VfsPath.Normalize(entry.Path), out var file) && _defaultCompressed != file.CompressionToggle;

    internal IEnumerable<GameFileEntry> Enumerate(string? prefix)
    {
        var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
        foreach (var (path, file) in _files)
        {
            if (VfsPath.MatchesPrefix(path, normalized))
            {
                yield return Describe(file);
            }
        }
    }

    internal GameFileReadResult? Read(string path, long maximumBytes)
    {
        if (!_files.TryGetValue(VfsPath.Normalize(path), out var file) || file.Size > maximumBytes)
        {
            return null;
        }
        using var stream = _openRead();
        stream.Position = file.Offset;
        byte[] bytes;
        if (_defaultCompressed != file.CompressionToggle)
        {
            if (file.Size < 4)
            {
                throw new InvalidDataException($"'{_label}!{file.FullPath}' has no compressed-size prefix.");
            }
            Span<byte> prefix = stackalloc byte[4];
            stream.ReadExactly(prefix);
            var expanded = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
            if (expanded > MaxDecompressedFileSize)
            {
                throw new InvalidDataException($"'{_label}!{file.FullPath}' exceeds the BSA decompression limit.");
            }
            if (expanded > maximumBytes)
            {
                return null;
            }
            if (expanded != 0 && file.Size == 4)
            {
                throw new InvalidDataException($"'{_label}!{file.FullPath}' has an empty compressed payload.");
            }
            var compressed = new byte[checked((int)file.Size - 4)];
            stream.ReadExactly(compressed);
            bytes = DecodeDeflate(compressed, (int)expanded);
        }
        else
        {
            bytes = new byte[checked((int)file.Size)];
            stream.ReadExactly(bytes);
        }
        return new GameFileReadResult(Describe(file), bytes);
    }

    private static byte[] DecodeDeflate(byte[] compressed, int expandedLength)
    {
        var output = new byte[expandedLength];
        using var input = new MemoryStream(compressed, writable: false);
        try
        {
            using var zlib = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
            zlib.ReadExactly(output);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        {
            input.Position = 0;
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            deflate.ReadExactly(output);
        }

        return output;
    }

    private GameFileEntry Describe(BsaFileRecord file) => new(file.FullPath, file.Size, _label);

    /// <summary>Admits only named PC tables and bounded payload ranges before the existing parser allocates them.</summary>
    private static void ValidateDirectory(Stream stream)
    {
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        var version = BinaryPrimitives.ReadUInt32LittleEndian(header);
        var hashOffset = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        var dataStart = 12L + hashOffset + (8L * count);
        if (version != 0x100 || count > 1_000_000 || hashOffset < 12L * count ||
            hashOffset > 16 * 1024 * 1024 || dataStart > stream.Length)
        {
            throw new InvalidDataException("The installer does not hold a bounded named PC Morrowind BSA.");
        }
        Span<byte> record = stackalloc byte[8];
        for (var index = 0u; index < count; index++)
        {
            stream.ReadExactly(record);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(record);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(record[4..]);
            if (size > 0x3FFFFFFF || offset > stream.Length - dataStart - size)
            {
                throw new InvalidDataException("A nested Morrowind BSA payload lies outside its installer entry.");
            }
        }
    }
}
