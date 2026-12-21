using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Psp;

/// <summary>The Memory Stick save written by the 2006-11-21 Oblivion PSP prototype.</summary>
internal static class OblivionPspSaveFile
{
    private const int PayloadSize = 65536;
    private const int EntryHeaderSize = 44;
    private const string SaveName = "OB.SAV";
    private const string SfoName = "PARAM.SFO";

    private sealed record Metadata(string Directory, string Title, string Detail);
    private sealed record Source(string Path, bool Encrypted, Metadata? Metadata);
    private sealed record Entry(string Name, ushort Kind, byte[] Value, IReadOnlyList<Entry> Children);

    public static string? FindPayload(string path) => FindSource(path)?.Path;

    public static ClassicSaveDetails? TryRead(string path)
    {
        var source = FindSource(path);
        if (source is null) return null;

        var fields = new List<ClassicSaveField>
        {
            new("Save", "Format", "Oblivion PSP OB.SAV"),
            new("Save", "Stored bytes", (source.Encrypted ? PayloadSize + 16 : PayloadSize).ToString("N0", CultureInfo.InvariantCulture))
        };
        if (source.Metadata is { } metadata)
        {
            fields.Add(new("Save", "Title", metadata.Title));
            fields.Add(new("Save", "Description", metadata.Detail));
            fields.Add(new("Save", "Saved data directory", metadata.Directory));
        }

        if (source.Encrypted)
        {
            fields.Add(new("Save", "Reader", "PSP savedata metadata only. Encrypted OB.SAV profile payload is not decoded."));
            return new ClassicSaveDetails(BethesdaGame.OblivionPsp, source.Path, fields);
        }

        using var input = File.OpenRead(source.Path);
        if (input.Length != PayloadSize) throw new InvalidDataException("Unexpected Oblivion PSP save size.");
        var bytes = new byte[PayloadSize];
        input.ReadExactly(bytes);
        var position = 0;
        var root = ReadEntry(bytes, ref position, 0);
        if (root.Name != "SaveData" || root.Kind != 0 || root.Children.All(entry => entry.Name != "Unlockables") ||
            root.Children.Any(entry => entry.Kind != 0 || entry.Name is not ("Unlockables" or "Profile0" or "Profile1" or "Profile2")) ||
            root.Children.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count() != root.Children.Count)
            throw new InvalidDataException("Unexpected Oblivion PSP save root layout.");

        var profiles = root.Children.Count(entry => entry.Name.StartsWith("Profile", StringComparison.Ordinal));
        fields.Add(new("Save", "Profile count", profiles.ToString(CultureInfo.InvariantCulture)));
        fields.Add(new("Save", "Reader", "Profile fields and unlockables are shown as stored. Unresolved fields retain their raw bytes."));
        foreach (var entry in root.Children) Append(fields, entry, entry.Name);
        return new ClassicSaveDetails(BethesdaGame.OblivionPsp, source.Path, fields);
    }

    private static Source? FindSource(string path)
    {
        try
        {
            if (Directory.Exists(path)) path = Path.Combine(path, SaveName);
            if (!File.Exists(path)) return null;
            if (Path.GetFileName(path).Equals(SfoName, StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, SaveName);
            if (!File.Exists(path)) return null;

            path = Path.GetFullPath(path);
            using var input = File.OpenRead(path);
            if (input.Length is not (PayloadSize or PayloadSize + 16)) return null;

            var metadata = ReadMetadata(Path.Combine(Path.GetDirectoryName(path)!, SfoName));
            if (input.Length == PayloadSize + 16)
            {
                // A length alone is never an identifying signature for an encrypted file.
                return metadata is not null && Path.GetFileName(path).Equals(SaveName, StringComparison.OrdinalIgnoreCase)
                    ? new Source(path, true, metadata) : null;
            }

            Span<byte> header = stackalloc byte[EntryHeaderSize];
            input.ReadExactly(header);
            return BinaryPrimitives.ReadUInt16LittleEndian(header) == 36 &&
                   BinaryPrimitives.ReadUInt16LittleEndian(header[2..]) == 0 &&
                   BinaryPrimitives.ReadUInt16LittleEndian(header[4..]) == 0 &&
                   BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) == 0x5eb464e9 &&
                   header[12..21].SequenceEqual("SaveData\0"u8)
                ? new Source(path, false, metadata) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Metadata? ReadMetadata(string path)
    {
        if (!File.Exists(path)) return null;
        using var input = File.OpenRead(path);
        if (input.Length is < 20 or > 65536) return null;
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        var data = bytes.AsSpan();
        if (!data[..4].SequenceEqual("\0PSF"u8) || UInt32(data[4..]) != 0x101) return null;
        var keys = UInt32(data[8..]);
        var values = UInt32(data[12..]);
        var count = UInt32(data[16..]);
        if (count > 128 || keys < 20 + count * 16 || keys > values || values > data.Length) return null;

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        var hasSave = false;
        for (var index = 0; index < count; index++)
        {
            var record = data.Slice(20 + index * 16, 16);
            var nameStart = keys + BinaryPrimitives.ReadUInt16LittleEndian(record);
            var format = BinaryPrimitives.ReadUInt16LittleEndian(record[2..]);
            var length = UInt32(record[4..]);
            var capacity = UInt32(record[8..]);
            var valueStart = (long)values + UInt32(record[12..]);
            if (nameStart >= values || length > capacity || valueStart + capacity > data.Length) return null;
            var nameBytes = data.Slice((int)nameStart, (int)(values - nameStart));
            var nameEnd = nameBytes.IndexOf((byte)0);
            if (nameEnd <= 0) return null;
            var name = Encoding.ASCII.GetString(nameBytes[..nameEnd]);
            var value = data.Slice((int)valueStart, (int)length);
            if (name == "SAVEDATA_FILE_LIST" && format == 4)
                hasSave = value.StartsWith("OB.SAV\0"u8);
            if (format != 0x204) continue;
            var end = value.IndexOf((byte)0);
            if (end < 0 || !strings.TryAdd(name, Encoding.UTF8.GetString(value[..end]))) return null;
        }

        return hasSave && strings.GetValueOrDefault("CATEGORY") == "MS" &&
               strings.GetValueOrDefault("SAVEDATA_DIRECTORY") == "ULUS10210Oblivion" &&
               strings.GetValueOrDefault("TITLE") == "Oblivion" &&
               strings.TryGetValue("SAVEDATA_DETAIL", out var detail)
            ? new Metadata("ULUS10210Oblivion", "Oblivion", detail) : null;
    }

    private static uint UInt32(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);

    private static Entry ReadEntry(byte[] data, ref int position, int depth)
    {
        if (depth > 16 || position > data.Length - EntryHeaderSize)
            throw new InvalidDataException("Oblivion PSP save entry exceeds the supported tree bounds.");
        var header = data.AsSpan(position, EntryHeaderSize);
        var marker = BinaryPrimitives.ReadUInt16LittleEndian(header);
        var kind = BinaryPrimitives.ReadUInt16LittleEndian(header[2..]);
        var length = BinaryPrimitives.ReadUInt16LittleEndian(header[4..]);
        var childCount = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        var name = header[12..];
        var nameEnd = name.IndexOf((byte)0);
        if (marker != 36 || nameEnd <= 0 || length > data.Length - position - EntryHeaderSize ||
            (kind == 0 && length != 0) || (kind != 0 && childCount != 0) ||
            (kind is 1 or 6 or 8 && length != 4) || (kind == 10 && length == 0) ||
            kind is not (0 or 1 or 6 or 8 or 10))
            throw new InvalidDataException("Unsupported or truncated Oblivion PSP save entry.");
        foreach (var character in name[..nameEnd])
            if (character is < 32 or > 126)
                throw new InvalidDataException("Invalid Oblivion PSP save entry name.");
        var text = Encoding.ASCII.GetString(name[..nameEnd]);

        position += EntryHeaderSize;
        var value = data.AsSpan(position, length).ToArray();
        position += length;
        if (kind == 1 && (value[0] > 1 || !value.AsSpan(1).SequenceEqual(new byte[] { 0xbe, 0xad, 0xde })))
            throw new InvalidDataException("Unsupported Oblivion PSP boolean encoding.");
        if (childCount > (data.Length - position) / EntryHeaderSize)
            throw new InvalidDataException("Oblivion PSP child count exceeds the remaining data.");

        var children = new List<Entry>(childCount);
        for (var index = 0; index < childCount; index++) children.Add(ReadEntry(data, ref position, depth + 1));
        return new Entry(text, kind, value, children);
    }

    private static void Append(List<ClassicSaveField> fields, Entry entry, string section)
    {
        foreach (var child in entry.Children)
        {
            if (child.Kind == 0)
                Append(fields, child, section + " / " + child.Name);
            else
                fields.Add(new ClassicSaveField(section, child.Name, DisplayValue(child), true));
        }
    }

    private static string DisplayValue(Entry entry)
    {
        if (entry.Name is "ZoneName" or "ZoneFilter" or "MagicEssence" or "Penance" or "MaxPenance")
            return "0x" + Convert.ToHexString(entry.Value) + " (unresolved bytes)";
        if (entry.Kind == 10)
        {
            var end = entry.Value.AsSpan().IndexOf((byte)0);
            if (end >= 0 && entry.Value.Take(end).All(value => value is >= 32 and <= 126))
                return Encoding.ASCII.GetString(entry.Value, 0, end);
            return "0x" + Convert.ToHexString(entry.Value) + " (unresolved bytes)";
        }

        return entry.Kind switch
        {
            1 => entry.Value[0] == 0 ? "False" : "True",
            6 => BinaryPrimitives.ReadInt32LittleEndian(entry.Value).ToString(CultureInfo.InvariantCulture),
            8 => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(entry.Value))
                .ToString("R", CultureInfo.InvariantCulture),
            _ => Convert.ToHexString(entry.Value)
        };
    }
}
