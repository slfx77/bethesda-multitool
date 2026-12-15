using BethesdaMultitool.Core.Formats.Esm.Models;
using Microsoft.Win32.SafeHandles;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Reads a loaded plugin's records again, so that their large payloads need not stay in memory.
///     <para>
///         Record collections outlive the load's own view of the file (the load-order and source-set views close it), so
///         this holds a handle of its own, which closes when the last record that reads through it is collected. The
///         handle lets other programs write, rename and delete the file: after a replacement it still reads the plugin
///         that was loaded, and a plugin changed in place is refused.
///     </para>
/// </summary>
internal sealed class PluginRecordSource
{
    private readonly SafeFileHandle _file;
    private readonly long _length;
    private readonly DateTime _written;
    private readonly string _path;

    private PluginRecordSource(string path, SafeFileHandle file, long length)
    {
        _path = path;
        _file = file;
        _length = length;
        _written = File.GetLastWriteTimeUtc(file);
    }

    /// <summary>Opens the plugin a scan of <paramref name="length" /> bytes was made from.</summary>
    /// <returns>Null when no such file is on disk: the caller then keeps the payloads it has.</returns>
    internal static PluginRecordSource? TryOpen(string path, long length)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            FileOptions.RandomAccess);
        if (RandomAccess.GetLength(file) == length)
        {
            return new PluginRecordSource(path, file, length);
        }

        file.Dispose();
        return null;
    }

    /// <summary>Lets go of the plugin after a load that handed out no records.</summary>
    internal void Close() => _file.Dispose();

    /// <summary>Reads one record's subrecords, inflated when the plugin stores them compressed.</summary>
    /// <exception cref="IOException">The plugin was changed in place since it was loaded.</exception>
    internal byte[] Read(DetectedMainRecord record)
    {
        if (RandomAccess.GetLength(_file) != _length || File.GetLastWriteTimeUtc(_file) != _written)
        {
            throw new IOException($"{Path.GetFileName(_path)} was changed since it was loaded. Open it again to read it.");
        }

        var stored = new byte[checked((int)record.DataSize)];
        var read = 0;
        while (read < stored.Length)
        {
            var count = RandomAccess.Read(_file, stored.AsSpan(read), record.Offset + record.HeaderSize + read);
            if (count == 0)
            {
                throw new EndOfStreamException(
                    $"{record.RecordType} 0x{record.FormId:X8} runs past the end of {Path.GetFileName(_path)}.");
            }

            read += count;
        }

        return !record.IsCompressed
            ? stored
            : EsmParser.DecompressRecordData(stored, record.IsBigEndian) ?? throw new InvalidDataException(
                $"{record.RecordType} 0x{record.FormId:X8} of {Path.GetFileName(_path)} does not inflate.");
    }
}
