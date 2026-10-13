using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Writes a minimal trimmed XDVDFS image (an original Xbox disc, "XISO") holding a file tree, so the scene command's
///     Xbox disc path can be exercised without the retail disc. The layout is the public one <c>XdvdfsVolume</c> reads and
///     <c>XdvdfsArchiveTests</c> builds: the descriptor sector at <c>0x10000</c> (sector 32) holding the magic
///     <c>MICROSOFT*XBOX*MEDIA</c>, the root table's sector and size, a FILETIME, and the magic again at <c>+0x7EC</c>;
///     one 2,048-byte table per directory, every byte <c>0xFF</c> but its entries (u16 left and right child offsets in
///     dwords, u32 start sector, u32 size, u8 attributes, u8 name length, the name, each entry 4-byte aligned), the
///     entries of a table chained through their right links; each file at its own sector.
/// </summary>
/// <remarks>
///     ⚠ Unlike the retail image this one carries NO stub ISO 9660 descriptor (sector 16 is zero), so only the XDVDFS
///     descriptor can make it a container: the S4 gate, which looked for <c>CD001</c> at <c>0x8001</c>, refuses it.
/// </remarks>
internal static class BosLevelSceneXboxDiscFixture
{
    private const int Sector = 2048;
    private const int DescriptorSector = 32;
    private const int EntryHeader = 14;
    private const byte DirectoryAttribute = 0x10;
    private const byte FileAttribute = 0x20;

    /// <summary>The descriptor magic, written twice.</summary>
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");

    /// <summary>Builds the image of <paramref name="files" /> (slash-separated paths, spelled as the Xbox disc spells them).</summary>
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

        // Tables from sector 33, depth first, then each file's sectors.
        var next = DescriptorSector + 1;
        AssignTables(root, ref next);
        var payloads = new List<(int Sector, byte[] Bytes)>();
        AssignFiles(root, ref next, payloads);
        var image = new byte[next * Sector];
        var descriptor = DescriptorSector * Sector;
        Magic.CopyTo(image, descriptor);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 20), (uint)root.Table);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 24), Sector);
        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(descriptor + 28), 0x01c38a2023da6e10);
        Magic.CopyTo(image, descriptor + 0x7EC);
        WriteTables(image, root);
        foreach (var (sector, bytes) in payloads)
        {
            bytes.CopyTo(image, sector * Sector);
        }

        return image;
    }

    private static void AssignTables(Folder folder, ref int next)
    {
        folder.Table = next++;
        foreach (var child in folder.Folders.Values)
        {
            AssignTables(child, ref next);
        }
    }

    private static void AssignFiles(Folder folder, ref int next, List<(int Sector, byte[] Bytes)> payloads)
    {
        foreach (var (name, bytes) in folder.Files)
        {
            folder.FileSectors[name] = next;
            payloads.Add((next, bytes));
            next += Math.Max(1, (bytes.Length + Sector - 1) / Sector);
        }

        foreach (var child in folder.Folders.Values)
        {
            AssignFiles(child, ref next, payloads);
        }
    }

    /// <summary>Writes each folder's table: its sub-folders then its files, chained through the right links.</summary>
    private static void WriteTables(byte[] image, Folder folder)
    {
        var table = image.AsSpan(folder.Table * Sector, Sector);
        table.Fill(0xFF);
        var entries = new List<(string Name, int Start, int Size, byte Attributes)>();
        entries.AddRange(folder.Folders.Select(static pair => (pair.Key, pair.Value.Table, Sector, DirectoryAttribute)));
        entries.AddRange(folder.Files.Select(pair =>
            (pair.Key, folder.FileSectors[pair.Key], pair.Value.Length, FileAttribute)));
        var at = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            var (name, start, size, attributes) = entries[i];
            var length = EntryHeader + name.Length;
            var following = (at + length + 3) / 4 * 4;
            BinaryPrimitives.WriteUInt16LittleEndian(table[at..], 0);
            BinaryPrimitives.WriteUInt16LittleEndian(table[(at + 2)..],
                (ushort)(i + 1 < entries.Count ? following / 4 : 0));
            BinaryPrimitives.WriteUInt32LittleEndian(table[(at + 4)..], (uint)start);
            BinaryPrimitives.WriteUInt32LittleEndian(table[(at + 8)..], (uint)size);
            table[at + 12] = attributes;
            table[at + 13] = (byte)name.Length;
            Encoding.ASCII.GetBytes(name).CopyTo(table[(at + EntryHeader)..]);
            at = following;
        }

        foreach (var child in folder.Folders.Values)
        {
            WriteTables(image, child);
        }
    }

    /// <summary>One directory of the tree being written.</summary>
    private sealed class Folder
    {
        public SortedDictionary<string, Folder> Folders { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, int> FileSectors { get; } = new(StringComparer.Ordinal);

        public int Table { get; set; }
    }
}
