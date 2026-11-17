using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A three-volume Arena Install Utility release, written either as three floppy images
///     (<see cref="FloppyImageBuilder" />) or as the same volumes loose, one folder per disk. The bytes are built here
///     from the published layout (ArenaInstallerArchive's remarks), independently of the reader:
///     <code>
///     ARENA.H1  the directory record ARENA, then BIG.DAT (10,000 bytes)       192 bytes
///     ARENA.H2  ONE.DAT (1 byte)                                               96 bytes
///     ARENA.H3  TWO.DAT (1 byte)                                               96 bytes
///     ARENA.1   BIG.DAT: one stored block (FF FF + 10,000 bytes), then the empty terminator a size that is a multiple
///               of 10,000 needs (04 00 00 00 00 00)                        10,008 bytes
///     ARENA.2   ONE.DAT: one LZHUF block, clen 4, ulen 1, body C6 00 (one 0x00 byte, the derivation of
///               ArenaInstallerArchiveTests)                                     6 bytes
///     ARENA.3   TWO.DAT: the same block                                         6 bytes
///     ARENA.TDS 10,002 (the sum of the three sizes)                             4 bytes
///     </code>
///     The images are named so that name order is the REVERSE of disk order (<see cref="Disk1" /> sorts last), and
///     Disk 2 carries a decoy ARENA.TDS of 9,999: a reader that took volumes or the total size in name order, rather
///     than by volume number and from the anchor first, reads a release that fails or lists the files without their
///     ARENA folder.
/// </summary>
internal static class ArenaFloppyFixture
{
    /// <summary>The image (or folder) names of disks 1 to 3; name order is disk order reversed.</summary>
    internal const string Disk1 = "c-disk1";

    internal const string Disk2 = "b-disk2";

    internal const string Disk3 = "a-disk3";

    /// <summary>The release's total installed size (ARENA.TDS).</summary>
    internal const int TotalSize = 10_002;

    /// <summary>The release's own bytes: 384 of directory, 10,020 of data stream and the 4 of ARENA.TDS.</summary>
    internal const long ContainerSize = 10_408;

    /// <summary>Disk 1's one file that is not a volume (listed when Disk 1 opens as a plain floppy).</summary>
    internal const string Disk1Readme = "README.TXT";

    private const int FullBlock = 10_000;

    private static readonly byte[] SingleZeroByteLzhuf = [0xC6, 0x00];

    /// <summary>The entries the release installs, in directory order.</summary>
    internal static readonly string[] InstalledPaths = ["ARENA/BIG.DAT", "ARENA/ONE.DAT", "ARENA/TWO.DAT"];

    /// <summary>BIG.DAT's 10,000 bytes: byte i is (i x 7 + 3) mod 256.</summary>
    internal static byte[] BigPayload()
    {
        var bytes = new byte[FullBlock];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 7 + 3) & 0xFF);
        }

        return bytes;
    }

    /// <summary>Writes the disks' images into <paramref name="directory" />, leaving out the disks named.</summary>
    /// <returns>Disk 1's image path (written unless left out).</returns>
    internal static string WriteImages(string directory, params int[] leaveOut)
    {
        return Write(directory, true, leaveOut);
    }

    /// <summary>Writes all three images with no ARENA.TDS on any of them (not even Disk 2's decoy).</summary>
    /// <returns>Disk 1's image path.</returns>
    internal static string WriteImagesWithoutTotalSize(string directory)
    {
        return Write(directory, false, []);
    }

    /// <summary>
    ///     Damages the data volume of disk <paramref name="disk" /> (2 or 3) in its written image: the first block's
    ///     compressed-length word (at cluster 3, byte 0x4400 of the image) becomes 0x40, a block longer than the
    ///     volume, so the block walk fails while the directory still sums to ARENA.TDS.
    /// </summary>
    internal static void DamageDataVolume(string directory, int disk)
    {
        var path = ImagePath(directory, disk);
        var bytes = File.ReadAllBytes(path);
        bytes[0x4400] = 0x40;
        bytes[0x4401] = 0x00;
        File.WriteAllBytes(path, bytes);
    }

    private static string Write(string directory, bool totalSize, int[] leaveOut)
    {
        var volumes = Volumes();
        for (var disk = 1; disk <= 3; disk++)
        {
            if (leaveOut.Contains(disk))
            {
                continue;
            }

            var image = new FloppyImageBuilder();
            var header = volumes[$"ARENA.H{disk}"];
            var data = volumes[$"ARENA.{disk}"];
            image.RootFile($"ARENA.H{disk}", header, 2);
            image.RootFile($"ARENA.{disk}", data, Clusters(3, data.Length));
            var next = 3 + Clusters(3, data.Length).Length;
            if (disk == 1)
            {
                if (totalSize)
                {
                    image.RootFile("ARENA.TDS", volumes["ARENA.TDS"], next);
                }

                image.RootFile(Disk1Readme, "Run INSTALL."u8.ToArray(), next + 1);
            }
            else if (disk == 2 && totalSize)
            {
                image.RootFile("ARENA.TDS", Dword(9_999), next);
            }

            image.WriteTo(ImagePath(directory, disk));
        }

        return ImagePath(directory, 1);
    }

    /// <summary>The path of disk <paramref name="disk" />'s image in <paramref name="directory" />.</summary>
    internal static string ImagePath(string directory, int disk)
    {
        return Path.Combine(directory, DiskName(disk) + ".ima");
    }

    /// <summary>
    ///     Writes the same volumes loose, one folder per disk under <paramref name="root" /> (the path route's layout),
    ///     with the decoy ARENA.TDS beside ARENA.H2.
    /// </summary>
    /// <returns>Disk 1's ARENA.H1.</returns>
    internal static string WriteLooseFiles(string root)
    {
        var volumes = Volumes();
        for (var disk = 1; disk <= 3; disk++)
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, DiskName(disk))).FullName;
            File.WriteAllBytes(Path.Combine(folder, $"ARENA.H{disk}"), volumes[$"ARENA.H{disk}"]);
            File.WriteAllBytes(Path.Combine(folder, $"ARENA.{disk}"), volumes[$"ARENA.{disk}"]);
            if (disk == 1)
            {
                File.WriteAllBytes(Path.Combine(folder, "ARENA.TDS"), volumes["ARENA.TDS"]);
            }
            else if (disk == 2)
            {
                File.WriteAllBytes(Path.Combine(folder, "ARENA.TDS"), Dword(9_999));
            }
        }

        return Path.Combine(root, Disk1, "ARENA.H1");
    }

    private static string DiskName(int disk)
    {
        return disk switch
        {
            1 => Disk1,
            2 => Disk2,
            _ => Disk3
        };
    }

    private static Dictionary<string, byte[]> Volumes()
    {
        var lzhufBlock = new byte[4 + SingleZeroByteLzhuf.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(lzhufBlock, (ushort)(SingleZeroByteLzhuf.Length + 2));
        BinaryPrimitives.WriteUInt16LittleEndian(lzhufBlock.AsSpan(2), 1);
        SingleZeroByteLzhuf.CopyTo(lzhufBlock, 4);

        var stored = new List<byte> { 0xFF, 0xFF };
        stored.AddRange(BigPayload());
        stored.AddRange([0x04, 0x00, 0x00, 0x00, 0x00, 0x00]);
        var firstData = stored.ToArray();

        var firstHeader = new List<byte>();
        firstHeader.AddRange(Record(0x08, "ARENA", string.Empty, 0));
        firstHeader.AddRange(Record(0x02, "BIG.DAT", "ARENA", FullBlock));
        var firstHeaderBytes = firstHeader.ToArray();

        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ARENA.H1"] = firstHeaderBytes,
            ["ARENA.H2"] = Record(0x02, "ONE.DAT", "ARENA", 1),
            ["ARENA.H3"] = Record(0x02, "TWO.DAT", "ARENA", 1),
            ["ARENA.1"] = firstData,
            ["ARENA.2"] = lzhufBlock,
            ["ARENA.3"] = lzhufBlock,
            ["ARENA.TDS"] = Dword(TotalSize)
        };
    }

    /// <summary>One 96-byte directory record: type, 13-byte name, 13-byte parent, zeros, u32 size at 92.</summary>
    private static byte[] Record(byte type, string name, string parent, int size)
    {
        var record = new byte[96];
        record[0] = type;
        Encoding.Latin1.GetBytes(name).CopyTo(record, 1);
        Encoding.Latin1.GetBytes(parent).CopyTo(record, 14);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(92), (uint)size);
        return record;
    }

    private static byte[] Dword(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)value);
        return bytes;
    }

    /// <summary>
    ///     The consecutive clusters from <paramref name="first" /> that a payload of <paramref name="length" /> fills.
    /// </summary>
    private static int[] Clusters(int first, int length)
    {
        var count = (length + FloppyImageBuilder.ClusterBytes - 1) / FloppyImageBuilder.ClusterBytes;
        return Enumerable.Range(first, count).ToArray();
    }
}
