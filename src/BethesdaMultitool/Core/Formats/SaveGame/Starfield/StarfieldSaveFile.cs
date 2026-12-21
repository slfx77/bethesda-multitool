using System.Buffers.Binary;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Starfield;

/// <summary>BCPS-wrapped Starfield saves (header version 27, form version 104).</summary>
internal static class StarfieldSaveFile
{
    private const int BlockSize = 256 * 1024;
    private const int MaximumSize = 1024 * 1024 * 1024;

    private sealed record Wrapper(int ExpandedSize, int[] Lengths);

    public static bool Probe(string path)
    {
        if (!File.Exists(path)) return false;
        using var input = File.OpenRead(path);
        return Probe(input);
    }

    public static bool Probe(Stream input)
    {
        try
        {
            var wrapper = ReadWrapper(input);
            if (wrapper is null) return false;
            var block = new byte[Math.Min(BlockSize, wrapper.ExpandedSize)];
            ReadBlock(input, wrapper.Lengths[0], block);
            return block.AsSpan().StartsWith("SFS_SAVEGAME"u8);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return false;
        }
    }

    public static ClassicSaveDetails? TryRead(string path)
    {
        if (!File.Exists(path)) return null;
        using var input = File.OpenRead(path);
        var wrapper = ReadWrapper(input);
        if (wrapper is null) return null;

        var block = new byte[Math.Min(BlockSize, wrapper.ExpandedSize)];
        ReadBlock(input, wrapper.Lengths[0], block);
        if (!block.AsSpan().StartsWith("SFS_SAVEGAME"u8)) return null;

        var (fields, formIdStart, formIdEnd) = ReadHeader(block, wrapper);
        Span<byte> countBytes = stackalloc byte[4];
        for (var index = 0; index < wrapper.Lengths.Length; index++)
        {
            var start = index * BlockSize;
            var length = Math.Min(BlockSize, wrapper.ExpandedSize - start);
            if (index > 0) ReadBlock(input, wrapper.Lengths[index], block.AsSpan(0, length));

            // The count can straddle a block boundary. Only this one value is needed from the body.
            var overlapStart = Math.Max(start, formIdStart);
            var overlapEnd = Math.Min(start + length, formIdStart + sizeof(uint));
            if (overlapEnd > overlapStart)
                block.AsSpan(overlapStart - start, overlapEnd - overlapStart)
                    .CopyTo(countBytes[(overlapStart - formIdStart)..]);
        }

        var formIdCount = BinaryPrimitives.ReadUInt32LittleEndian(countBytes);
        if (formIdStart + 4L + formIdCount * 4L != formIdEnd)
            throw new InvalidDataException("The Starfield form ID table does not match its declared extent.");
        fields.Add(new("Records", "Form ID count", Number(formIdCount)));
        fields.Add(new("Save", "Reader", "Header, plugin lists and Form ID table verified. Changed-record payloads are not decoded."));
        return new ClassicSaveDetails(BethesdaGame.Starfield, Path.GetFullPath(path), fields);
    }

    private static Wrapper? ReadWrapper(Stream input)
    {
        input.Position = 0;
        using var reader = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("BCPS"u8)) return null;
        var version = reader.ReadUInt32();
        var headerSize = reader.ReadUInt64();
        var reserved = reader.ReadUInt64();
        var payloadOffset = reader.ReadUInt64();
        var expanded = reader.ReadUInt64();
        var maximum = reader.ReadUInt64();
        var blockSize = reader.ReadUInt64();
        var alignment = reader.ReadUInt64();
        var flags = reader.ReadUInt32();
        if (version != 1 || headerSize != 72 || reserved != 0 || maximum != MaximumSize ||
            expanded == 0 || expanded > maximum || blockSize != BlockSize || alignment != 16 || flags != 0x103 ||
            !reader.ReadBytes(4).AsSpan().SequenceEqual("ZIP "u8))
            throw new InvalidDataException("Unsupported BCPS compression header.");

        var count = (int)((expanded + BlockSize - 1) / BlockSize);
        if (payloadOffset < headerSize + (ulong)count * 4 || payloadOffset % 16 != 0 ||
            payloadOffset > (ulong)input.Length)
            throw new InvalidDataException("Invalid BCPS payload offset.");

        var lengths = new int[count];
        var storedSize = (long)payloadOffset;
        for (var index = 0; index < count; index++)
        {
            var length = reader.ReadUInt32();
            if (length == 0 || length > BlockSize + 65536)
                throw new InvalidDataException("Invalid BCPS compressed block length.");
            lengths[index] = (int)length;
            storedSize += Align(lengths[index]);
        }

        if (storedSize != input.Length)
            throw new InvalidDataException("The BCPS block table does not span the file.");
        input.Position = (long)payloadOffset;
        return new Wrapper((int)expanded, lengths);
    }

    private static int Align(int length) => (length + 15) & ~15;

    private static void ReadBlock(Stream input, int length, Span<byte> output)
    {
        var compressed = new byte[length];
        input.ReadExactly(compressed);
        using var data = new MemoryStream(compressed, writable: false);
        using var decoder = new ZLibStream(data, CompressionMode.Decompress);
        decoder.ReadExactly(output);
        if (decoder.ReadByte() != -1)
            throw new InvalidDataException("BCPS block expands beyond its declared size.");
        input.Position += Align(length) - length;
    }

    private static (List<ClassicSaveField> Fields, int FormIdStart, int FormIdEnd) ReadHeader(byte[] block, Wrapper wrapper)
    {
        var prefix = new PluginSaveReader(block, 12);
        var headerLength = prefix.UInt32();
        if (headerLength > prefix.Left)
            throw new InvalidDataException("Starfield save header exceeds the first block.");
        var headerEnd = prefix.Position + (int)headerLength;
        var header = new PluginSaveReader(block, prefix.Position, headerEnd);
        var version = header.UInt32();
        if (version != 27) throw new InvalidDataException($"Unsupported Starfield save version {version}.");
        var number = header.UInt32();
        header.Byte();
        var player = header.Text();
        var level = header.UInt32();
        var location = header.Text();
        var played = header.Text();
        var race = header.Text();
        var sex = header.UInt16();
        var experience = header.Single();
        var nextExperience = header.Single();
        var saved = header.Int64();
        var width = header.UInt32();
        var height = header.UInt32();
        header.UInt32();
        if (width != 0 || height != 0 || header.Left != 0)
            throw new InvalidDataException("Unsupported Starfield save screenshot or header layout.");

        var reader = new PluginSaveReader(block, headerEnd);
        var formVersion = reader.Byte();
        if (formVersion != 104) throw new InvalidDataException($"Unsupported Starfield form version {formVersion}.");
        var gameVersion = reader.Text();
        var secondaryVersion = reader.Text();
        var pluginLength = reader.UInt32();
        if (pluginLength > reader.Left) throw new InvalidDataException("Starfield plugin lists exceed the first block.");
        var pluginEnd = reader.Position + (int)pluginLength;
        var plugins = new PluginSaveReader(block, reader.Position, pluginEnd);
        var primary = plugins.List(plugins.Byte(), item => item.Text());
        var secondary = plugins.List(plugins.UInt16(), item => item.Text());
        var trailer = plugins.UInt16();
        if (plugins.Left != 0) throw new InvalidDataException("Unsupported Starfield plugin table layout.");

        var table = new PluginSaveReader(block, pluginEnd);
        var offsets = table.List(6, item => item.UInt32());
        var counts = table.List(4, item => item.UInt32());
        var additional = table.List(15, item => item.UInt32());
        if (offsets[2] != table.Position || offsets[2] > offsets[3] || offsets[3] > offsets[4] ||
            offsets[4] > offsets[5] || offsets[5] > offsets[0] || offsets[0] + 4L > offsets[1] ||
            offsets[1] + 8L > wrapper.ExpandedSize || additional[1] != offsets[1] + 8L ||
            additional.Where((_, index) => index != 1).Any(value => value != 0))
            throw new InvalidDataException("Invalid Starfield save data offsets.");

        var fields = new List<ClassicSaveField>
        {
            new("Save", "Format", $"SFS_SAVEGAME version {version}"),
            new("Save", "Number", Number(number)),
            new("Save", "Saved", SavedTime(saved)),
            new("Save", "Played time", played),
            new("Save", "Compression", "BCPS / zlib"),
            new("Save", "Form version", Number(formVersion)),
            new("Save", "Game version", gameVersion),
            new("Save", "Secondary version", secondaryVersion),
            new("Character", "Name", player),
            new("Character", "Level", Number(level)),
            new("Character", "Race", race),
            new("Character", "Sex", sex switch { 0 => "Male", 1 => "Female", _ => Number(sex) }),
            new("Character", "Experience", FormattableString.Invariant($"{experience:0.##} / {nextExperience:0.##}")),
            new("Location", "Location", location),
            new("Records", "Declared changed records", Number(counts[3])),
            new("Records", "Declared global data group 1", Number(counts[0])),
            new("Records", "Declared global data group 2", Number(counts[1])),
            new("Records", "Declared global data group 3", Number(counts[2])),
            new("Save", "Plugin table trailer", Number(trailer))
        };
        fields.AddRange(primary.Select((name, index) => new ClassicSaveField("Plugins", $"{index:X2}", name, true)));
        fields.AddRange(secondary.Select((name, index) => new ClassicSaveField("Secondary plugins", $"{index:X4}", name, true)));
        return (fields, (int)offsets[0], (int)offsets[1]);
    }

    private static string Number(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static string SavedTime(long fileTime) => fileTime > 0 && fileTime <= DateTime.MaxValue.Ticks - new DateTime(1601, 1, 1).Ticks
        ? DateTime.FromFileTimeUtc(fileTime).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " UTC"
        : Number(fileTime);
}
