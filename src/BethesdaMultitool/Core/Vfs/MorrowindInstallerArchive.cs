using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.InstallShield;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>A named TES3 BSA read in place from an installer, retaining metadata rather than its expanded bytes.</summary>
internal sealed class MorrowindInstallerArchive
{
    private readonly InstallShieldRandomAccessFile _source;
    private readonly Dictionary<string, BsaFileRecord> _files;
    private readonly string _label;

    internal MorrowindInstallerArchive(InstallShieldSetBackend installer, ArchiveEntry entry, string label)
    {
        _label = label;
        _source = installer.OpenRandomAccessFile(entry);
        using var stream = _source.OpenRead();
        ValidateDirectory(stream);
        stream.Position = 0;
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var archive = MorrowindBsaParser.Parse(reader, label, typePayloads: false);
        _files = new Dictionary<string, BsaFileRecord>(VfsPath.Comparer);
        foreach (var file in archive.AllFiles)
        {
            _files[VfsPath.Normalize(file.FullPath)] = file;
        }
    }

    internal GameFileEntry? TryStat(string path) =>
        _files.TryGetValue(VfsPath.Normalize(path), out var file) ? Describe(file) : null;

    internal IEnumerable<GameFileEntry> Enumerate(string? prefix)
    {
        var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
        foreach (var file in _files.Values)
        {
            if (VfsPath.MatchesPrefix(file.FullPath, normalized))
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
        using var stream = _source.OpenRead();
        stream.Position = file.Offset;
        var bytes = new byte[checked((int)file.Size)];
        stream.ReadExactly(bytes);
        return new GameFileReadResult(Describe(file), bytes);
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
