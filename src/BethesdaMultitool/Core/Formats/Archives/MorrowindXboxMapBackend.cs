using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>Exposes the original Xbox map pictures as independently browsable and extractable images.</summary>
internal sealed class MorrowindXboxMapBackend : IArchiveBackend
{
    internal const int MaximumSourceBytes = 256 * 1024 * 1024;
    private const int TgaHeaderSize = 18;

    private readonly IReadOnlyList<ArchiveEntry> _pictures;

    internal MorrowindXboxMapBackend(MorrowindXboxMapFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var world = map.World;
        var pictures = new List<ArchiveEntry>
        {
            Picture(string.Empty, "World map", world.Side, world.DecodeRgba)
        };

        var interiorOrdinal = 0;
        foreach (var cell in map.Cells)
        {
            var cellName = BinaryUtils.SanitizeFilename(cell.Name).Trim().TrimEnd('.');
            if (!cell.IsInterior)
            {
                var grid = string.Create(CultureInfo.InvariantCulture, $"{cell.First}, {cell.Second}");
                var label = cellName.Length == 0 ? grid : $"{cellName} ({grid})";
                pictures.Add(Picture("Contents\\Exteriors", label, MorrowindXboxMapFile.TileSide,
                    cell.Tiles[0].DecodeRgba));
                continue;
            }

            interiorOrdinal++;
            var interior = cellName.Length == 0 ? "Interior" : cellName;
            var folder = string.Create(CultureInfo.InvariantCulture, $"Contents\\Interiors\\{interior} ({interiorOrdinal})");
            for (var index = 0; index < cell.Tiles.Count; index++)
            {
                var label = string.Create(CultureInfo.InvariantCulture, $"Tile {index + 1}");
                pictures.Add(Picture(folder, label, MorrowindXboxMapFile.TileSide, cell.Tiles[index].DecodeRgba));
            }
        }

        _pictures = pictures.AsReadOnly();
    }

    public string FormatName => "Morrowind Xbox map";

    public string PlatformLabel => "Xbox";

    public int TotalFiles => _pictures.Count;

    internal static bool IsMapName(string name) => name.Equals("Morrowind.esm.map", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads just the two identifying record tags before admitting the file to the container reader.</summary>
    internal static bool TryProbe(string path)
    {
        if (!IsMapName(Path.GetFileName(path))) return false;
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[16];
        if (stream.Length < header.Length || stream.Length > MaximumSourceBytes ||
            stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length ||
            !header[..4].SequenceEqual("TES3"u8)) return false;

        var next = header.Length + (long)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (next > stream.Length - 4) return false;
        stream.Position = next;
        var tag = header[..4];
        return stream.ReadAtLeast(tag, tag.Length, throwOnEndOfStream: false) == tag.Length &&
               (tag.SequenceEqual("CMAP"u8) || tag.SequenceEqual("XMAP"u8));
    }

    internal static MorrowindXboxMapBackend Open(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaximumSourceBytes)
            throw new InvalidDataException("The Morrowind Xbox map exceeds the source size limit.");

        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return new MorrowindXboxMapBackend(MorrowindXboxMapFile.Parse(bytes, path));
    }

    public IReadOnlyList<ArchiveEntry> ListFiles() => _pictures;

    public byte[] Extract(ArchiveEntry entry)
    {
        if (entry.Record is not MapPicture picture)
            throw new InvalidOperationException("The entry does not carry a Morrowind Xbox map picture.");

        var rgba = picture.ReadPixels();
        var result = new byte[TgaHeaderSize + rgba.Length];
        result[2] = 2; // Uncompressed true color.
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(12), (ushort)picture.Side);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(14), (ushort)picture.Side);
        result[16] = 32;
        result[17] = 0x28; // Top-left origin, eight alpha bits.
        for (int source = 0, target = TgaHeaderSize; source < rgba.Length; source += 4, target += 4)
        {
            result[target] = rgba[source + 2];
            result[target + 1] = rgba[source + 1];
            result[target + 2] = rgba[source];
            result[target + 3] = rgba[source + 3];
        }
        return result;
    }

    public void Dispose()
    {
        // The parsed map holds the source bytes. Individual pictures are decoded only when read.
    }

    private static ArchiveEntry Picture(string folder, string label, int side, Func<byte[]> readPixels)
    {
        var name = label + ".tga";
        var path = folder.Length == 0 ? name : folder + "\\" + name;
        return new ArchiveEntry(path, folder, name, ".tga", TgaHeaderSize + 4L * side * side, 0, false,
            new MapPicture(side, readPixels));
    }

    private sealed record MapPicture(int Side, Func<byte[]> ReadPixels);
}
