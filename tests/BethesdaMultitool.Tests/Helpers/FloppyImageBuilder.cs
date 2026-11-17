using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Writes a 1.44 MB FAT12 floppy image byte by byte, with the BIOS parameter block the eight retail Arena v1.04
///     images carry (DESIGN.md 2.3: 512 bytes per sector, 1 sector per cluster, 1 reserved sector, 2 FATs of 9
///     sectors, 224 root entries, 2,880 sectors, media 0xF0). Independent of any reader: the layout is the published
///     FAT one, written here with literal offsets, so a test's expected bytes are the payloads it placed.
///     <code>
///     0x0000  boot sector (BPB at 11, 55 AA at 510)
///     0x0200  FAT 1 (9 sectors)       0x1400  FAT 2 (the same bytes)
///     0x2600  root directory (224 x 32 bytes = 14 sectors)
///     0x4200  data: cluster n at 0x4200 + (n - 2) x 512
///     </code>
/// </summary>
internal sealed class FloppyImageBuilder
{
    /// <summary>The image length: 2,880 sectors of 512 bytes.</summary>
    internal const int ImageLength = 1_474_560;

    /// <summary>Bytes per sector and per cluster.</summary>
    internal const int ClusterBytes = 512;

    private const int FatOffset = 0x200;
    private const int FatBytes = 9 * 512;
    private const int RootOffset = 0x2600;
    private const int RootEntries = 224;
    private const int DataOffset = 0x4200;
    private const int EndOfChain = 0xFFF;

    private readonly Dictionary<int, int> _nextSlot = [];

    /// <summary>Writes the boot sector, the two reserved FAT entries and an empty root.</summary>
    internal FloppyImageBuilder()
    {
        Bytes = new byte[ImageLength];
        Bytes[0] = 0xEB;
        Bytes[1] = 0x3C;
        Bytes[2] = 0x90;
        Encoding.ASCII.GetBytes("MSDOS5.0").CopyTo(Bytes, 3);
        Write16(11, 512);
        Bytes[13] = 1;
        Write16(14, 1);
        Bytes[16] = 2;
        Write16(17, RootEntries);
        Write16(19, 2880);
        Bytes[21] = 0xF0;
        Write16(22, 9);
        Write16(24, 18);
        Write16(26, 2);
        Bytes[510] = 0x55;
        Bytes[511] = 0xAA;
        SetFat(0, 0xFF0);
        SetFat(1, 0xFFF);
    }

    /// <summary>The image bytes; a test may corrupt them before writing the file.</summary>
    internal byte[] Bytes { get; }

    /// <summary>Adds a file at the root whose payload fills <paramref name="clusters" /> in the order given.</summary>
    internal void RootFile(string name, byte[] payload, params int[] clusters)
    {
        AddFile(-1, name, payload, clusters);
    }

    /// <summary>Adds a file inside the directory that starts at <paramref name="directoryCluster" />.</summary>
    internal void FileIn(int directoryCluster, string name, byte[] payload, params int[] clusters)
    {
        AddFile(directoryCluster, name, payload, clusters);
    }

    /// <summary>Adds a one-cluster directory at the root, with its <c>.</c> and <c>..</c> records.</summary>
    internal void RootDirectory(string name, int cluster)
    {
        Record(-1, name, 0x10, cluster, 0);
        SetFat(cluster, EndOfChain);
        Record(cluster, ".", 0x10, cluster, 0);
        Record(cluster, "..", 0x10, 0, 0);
    }

    /// <summary>Adds a root record that lists no file: a volume label (0x08) or a long-name slot (0x0F).</summary>
    internal void RootNonFile(string name, byte attributes)
    {
        Record(-1, name, attributes, 0, 0);
    }

    /// <summary>Adds a deleted root record (first byte 0xE5) that still names a cluster and a length.</summary>
    internal void RootDeleted(string name, int cluster, int length)
    {
        var offset = Record(-1, name, 0x20, cluster, length);
        Bytes[offset] = 0xE5;
    }

    /// <summary>Writes the image to <paramref name="path" /> and returns the path.</summary>
    internal string WriteTo(string path)
    {
        File.WriteAllBytes(path, Bytes);
        return path;
    }

    /// <summary>
    ///     One 12-bit FAT entry in both copies: entry n occupies bytes n x 3 / 2 and the next; an even entry is the
    ///     low 12 bits of that little-endian pair, an odd entry the high 12.
    /// </summary>
    internal void SetFat(int cluster, int value)
    {
        for (var copy = 0; copy < 2; copy++)
        {
            var offset = FatOffset + copy * FatBytes + cluster * 3 / 2;
            if ((cluster & 1) == 0)
            {
                Bytes[offset] = (byte)(value & 0xFF);
                Bytes[offset + 1] = (byte)((Bytes[offset + 1] & 0xF0) | ((value >> 8) & 0x0F));
            }
            else
            {
                Bytes[offset] = (byte)((Bytes[offset] & 0x0F) | ((value & 0x0F) << 4));
                Bytes[offset + 1] = (byte)(value >> 4);
            }
        }
    }

    private void AddFile(int directoryCluster, string name, byte[] payload, int[] clusters)
    {
        Record(directoryCluster, name, 0x20, payload.Length == 0 ? 0 : clusters[0], payload.Length);
        for (var i = 0; i < clusters.Length; i++)
        {
            var start = i * ClusterBytes;
            var count = Math.Min(ClusterBytes, payload.Length - start);
            payload.AsSpan(start, count).CopyTo(Bytes.AsSpan(ClusterOffset(clusters[i])));
            SetFat(clusters[i], i + 1 < clusters.Length ? clusters[i + 1] : EndOfChain);
        }
    }

    /// <summary>Writes one 32-byte record in the root (-1) or a directory cluster; returns its offset.</summary>
    private int Record(int directoryCluster, string name, byte attributes, int cluster, int length)
    {
        var slot = _nextSlot.TryGetValue(directoryCluster, out var used) ? used : 0;
        _nextSlot[directoryCluster] = slot + 1;
        var offset = (directoryCluster < 0 ? RootOffset : ClusterOffset(directoryCluster)) + slot * 32;
        Bytes.AsSpan(offset, 11).Fill(0x20);
        var dot = name is "." or ".." ? -1 : name.IndexOf('.', StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(dot < 0 ? name : name[..dot]).CopyTo(Bytes, offset);
        if (dot >= 0)
        {
            Encoding.ASCII.GetBytes(name[(dot + 1)..]).CopyTo(Bytes, offset + 8);
        }

        Bytes[offset + 11] = attributes;
        Write16(offset + 26, cluster);
        BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan(offset + 28), checked((uint)length));
        return offset;
    }

    private static int ClusterOffset(int cluster)
    {
        return DataOffset + (cluster - 2) * ClusterBytes;
    }

    private void Write16(int offset, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Bytes.AsSpan(offset), checked((ushort)value));
    }
}
