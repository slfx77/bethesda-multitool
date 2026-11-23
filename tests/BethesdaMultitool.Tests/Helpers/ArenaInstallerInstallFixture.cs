using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>Packs a small synthetic installed tree into the original Arena installer framing and one FAT12 image.</summary>
internal sealed class ArenaInstallerInstallFixture : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-arena-installer-install-").FullName;

    internal ArenaInstallerInstallFixture(string installedDirectory)
    {
        using var headers = new MemoryStream();
        using var data = new MemoryStream();
        headers.Write(Record(8, "ARENA", "", 0));
        var total = 0;
        foreach (var path in Directory.EnumerateFiles(installedDirectory).Order(StringComparer.Ordinal))
        {
            var bytes = File.ReadAllBytes(path);
            headers.Write(Record(2, Path.GetFileName(path), "ARENA", bytes.Length));
            total = checked(total + bytes.Length);
            for (var offset = 0; offset < bytes.Length; offset += 10_000)
            {
                var length = Math.Min(10_000, bytes.Length - offset);
                var compressed = LzhufTestEncoder.Compress(bytes.AsSpan(offset, length));
                var block = new byte[4];
                BinaryPrimitives.WriteUInt16LittleEndian(block, checked((ushort)(compressed.Length + 2)));
                BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(2), (ushort)length);
                data.Write(block);
                data.Write(compressed);
            }

            if (bytes.Length % 10_000 == 0)
            {
                data.Write([4, 0, 0, 0, 0, 0]);
            }
        }

        var totalBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(totalBytes, (uint)total);
        var volumes = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ARENA.H1"] = headers.ToArray(), ["ARENA.1"] = data.ToArray(), ["ARENA.TDS"] = totalBytes
        };
        var floppy = new FloppyImageBuilder();
        var next = 2;
        foreach (var (name, bytes) in volumes)
        {
            File.WriteAllBytes(Path.Combine(_directory, name), bytes);
            var count = (bytes.Length + 511) / 512;
            floppy.RootFile(name, bytes, Enumerable.Range(next, count).ToArray());
            next += count;
        }

        Anchor = Path.Combine(_directory, "ARENA.H1");
        Image = Path.Combine(_directory, "Disk1.ima");
        floppy.WriteTo(Image);
    }

    internal string Anchor { get; }
    internal string Image { get; }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static byte[] Record(byte type, string name, string parent, int size)
    {
        var record = new byte[96];
        record[0] = type;
        Encoding.Latin1.GetBytes(name).CopyTo(record, 1);
        Encoding.Latin1.GetBytes(parent).CopyTo(record, 14);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(92), (uint)size);
        return record;
    }
}
