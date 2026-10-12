using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Writes a minimal ISO 9660 image (the public layout the synthetic disc of <c>DiscImageBackendTests</c> uses: system
///     area, the primary volume descriptor at sector 16 with the root directory record at +156, the terminator at sector
///     17, then directory and file extents) holding a file tree, so the scene command's disc-image path can be exercised
///     without the retail disc. Directories nest to any depth; file names carry the <c>;1</c> version suffix.
/// </summary>
internal static class BosLevelSceneDiscFixture
{
    private const int Sector = 2048;

    /// <summary>Builds the image of <paramref name="files" /> (slash-separated paths, upper case like the PS2 disc).</summary>
    /// <param name="files">Path to bytes.</param>
    /// <returns>The image bytes.</returns>
    public static byte[] Build(IReadOnlyDictionary<string, byte[]> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var root = new Folder();
        foreach (var (path, bytes) in files)
        {
            var parts = path.Split('/');
            var folder = root;
            foreach (var part in parts[..^1])
            {
                if (!folder.Folders.TryGetValue(part, out var child))
                {
                    child = new Folder();
                    folder.Folders[part] = child;
                }

                folder = child;
            }

            folder.Files[parts[^1]] = bytes;
        }

        // Extents: every directory one sector (from 18, depth first), then each file's sectors.
        var next = 18;
        Assign(root, ref next);
        var fileExtents = new List<(int Sector, byte[] Bytes)>();
        AssignFiles(root, ref next, fileExtents);
        var image = new byte[next * Sector];
        var pvd = image.AsSpan(16 * Sector, Sector);
        pvd[0] = 1;
        "CD001"u8.CopyTo(pvd[1..]);
        pvd[6] = 1;
        Encoding.ASCII.GetBytes("FALLOUTBOS".PadRight(32)).CopyTo(pvd[40..]);
        Record("\0", root.Extent, Sector, true).CopyTo(pvd[156..]);
        var terminator = image.AsSpan(17 * Sector, Sector);
        terminator[0] = 255;
        "CD001"u8.CopyTo(terminator[1..]);
        WriteDirectories(image, root, root.Extent);
        foreach (var (sector, bytes) in fileExtents)
        {
            bytes.CopyTo(image, sector * Sector);
        }

        return image;
    }

    private static void Assign(Folder folder, ref int next)
    {
        folder.Extent = next++;
        foreach (var child in folder.Folders.Values)
        {
            Assign(child, ref next);
        }
    }

    private static void AssignFiles(Folder folder, ref int next, List<(int Sector, byte[] Bytes)> extents)
    {
        foreach (var (name, bytes) in folder.Files)
        {
            folder.FileSectors[name] = next;
            extents.Add((next, bytes));
            next += Math.Max(1, (bytes.Length + Sector - 1) / Sector);
        }

        foreach (var child in folder.Folders.Values)
        {
            AssignFiles(child, ref next, extents);
        }
    }

    private static void WriteDirectories(byte[] image, Folder folder, int parent)
    {
        var records = new List<byte>();
        records.AddRange(Record("\0", folder.Extent, Sector, true));
        records.AddRange(Record(string.Empty, parent, Sector, true));
        foreach (var (name, child) in folder.Folders)
        {
            records.AddRange(Record(name, child.Extent, Sector, true));
        }

        foreach (var (name, bytes) in folder.Files)
        {
            records.AddRange(Record(name + ";1", folder.FileSectors[name], bytes.Length, false));
        }

        records.ToArray().CopyTo(image, folder.Extent * Sector);
        foreach (var child in folder.Folders.Values)
        {
            WriteDirectories(image, child, folder.Extent);
        }
    }

    /// <summary>A directory record: length, extent (both-endian), size (both-endian), flags, name.</summary>
    private static byte[] Record(string name, int extent, int size, bool directory)
    {
        var nameBytes = Encoding.ASCII.GetBytes(name);
        var length = 33 + nameBytes.Length;
        if (length % 2 == 1)
        {
            length++;
        }

        var record = new byte[length];
        record[0] = (byte)length;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(2), (uint)extent);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(6), (uint)extent);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(10), (uint)size);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(14), (uint)size);
        record[25] = (byte)(directory ? 0x02 : 0x00);
        record[32] = (byte)nameBytes.Length;
        nameBytes.CopyTo(record, 33);
        return record;
    }

    /// <summary>One directory of the tree.</summary>
    private sealed class Folder
    {
        public Dictionary<string, Folder> Folders { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, int> FileSectors { get; } = new(StringComparer.Ordinal);

        public int Extent { get; set; }
    }
}
