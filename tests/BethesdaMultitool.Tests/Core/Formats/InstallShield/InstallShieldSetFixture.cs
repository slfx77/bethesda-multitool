using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.InstallShield;

namespace BethesdaMultitool.Tests.Core.Formats.InstallShield;

/// <summary>
///     Writes an InstallShield 6/9 set (<c>data1.hdr</c> and <c>data1.cab</c> ..) with exact, hand-laid bytes.
///     <para>
///         <c>data1.hdr</c>: the common header ("ISc(", <see cref="Version" />, 0, descriptor at 0x200, descriptor
///         size 0x600). The descriptor's +0x0C is 0x600 (the file table at 0x800), +0x14 and +0x18 the table size,
///         +0x1C the directory count, +0x28 the file count, +0x2C the directory count x 4, +0x3E the first group
///         node (0 when there is no group). The groups sit from descriptor + 0x280: per group a 12-byte node (name
///         offset, descriptor offset, next node), a 0x40-byte group descriptor (+0x00 name, +0x16 first, +0x1A last,
///         +0x3A target) and the two strings, every offset from the descriptor. The file table holds the directory
///         name offsets, the 0x57-byte file descriptors, then the strings, every offset from the table.
///     </para>
///     <para>
///         <c>dataN.cab</c>: the common header (version, 0, 0x200, descriptor size 0), the 64-byte volume header at
///         0x14 (data start 0x200, 0, first, last, then the six u64 slice fields), zeros to 0x200, the payload, and
///         zeros to at least 1,024 bytes so the InstallShield probe's 690-byte minimum admits a volume.
///     </para>
/// </summary>
internal sealed class InstallShieldSetFixture
{
    private const int DescriptorOffset = 0x200;
    private const int DescriptorSize = 0x600;
    private const int GroupArea = 0x280;
    private const int TableOffset = DescriptorSize;
    private const int VolumeDataStart = 0x200;
    private const int MinimumVolumeLength = 1024;

    /// <summary>The version dword of the header and every volume (Morrowind's by default: major 6).</summary>
    public uint Version { get; init; } = 0x0100600C;

    public List<string> Directories { get; } = [""];

    public List<(string Name, string Target, int First, int Last)> Groups { get; } = [];

    public List<FixtureFile> Files { get; } = [];

    /// <summary>Element 0 is <c>data1.cab</c>.</summary>
    public List<FixtureVolume> Volumes { get; } = [];

    /// <summary>Writes the set into <paramref name="directory" /> and returns the <c>data1.hdr</c> path.</summary>
    public string Write(string directory)
    {
        Directory.CreateDirectory(directory);
        var headerPath = Path.Combine(directory, "data1.hdr");
        File.WriteAllBytes(headerPath, BuildHeader());
        for (var i = 0; i < Volumes.Count; i++)
        {
            File.WriteAllBytes(Path.Combine(directory, $"data{i + 1}.cab"), BuildVolume(Volumes[i]));
        }

        return headerPath;
    }

    /// <summary>A final stored deflate block: <c>[0x01][LEN][NLEN][data]</c>, data at most 65,530 bytes.</summary>
    public static byte[] StoredDeflateChunk(ReadOnlySpan<byte> data)
    {
        if (data.Length > 65_530)
        {
            throw new ArgumentOutOfRangeException(nameof(data), "A stored chunk holds at most 65,530 bytes.");
        }

        var chunk = new byte[5 + data.Length];
        chunk[0] = 0x01;
        BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(1), (ushort)data.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(3), (ushort)(~data.Length & 0xffff));
        data.CopyTo(chunk.AsSpan(5));
        return chunk;
    }

    /// <summary>One raw-deflate stream of <paramref name="data" /> (optimal compression).</summary>
    public static byte[] CompressedChunk(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Each chunk preceded by its u16 length, concatenated: the stored form of a compressed file.</summary>
    public static byte[] Chunked(params byte[][] chunks)
    {
        using var output = new MemoryStream();
        Span<byte> word = stackalloc byte[sizeof(ushort)];
        foreach (var chunk in chunks)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(word, checked((ushort)chunk.Length));
            output.Write(word);
            output.Write(chunk);
        }

        return output.ToArray();
    }

    /// <summary>The MD5 the descriptors store, computed independently of the reader.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351",
        Justification = "Builds and compares the MD5 an InstallShield descriptor stores; no security decision.")]
    public static byte[] Md5Of(ReadOnlySpan<byte> data)
    {
        return MD5.HashData(data);
    }

    private byte[] BuildHeader()
    {
        // File table: directory name offsets, the descriptors, then the strings.
        var descriptorsStart = Directories.Count * sizeof(uint);
        var stringsStart = descriptorsStart + (Files.Count * InstallShieldSet.FileDescriptorSize);
        using var strings = new MemoryStream();

        int AddString(string text)
        {
            var offset = stringsStart + (int)strings.Length;
            strings.Write(Encoding.Latin1.GetBytes(text));
            strings.WriteByte(0);
            return offset;
        }

        var directoryOffsets = Directories.Select(AddString).ToList();
        var nameOffsets = Files.Select(file => file.Name.Length == 0 ? 0 : AddString(file.Name)).ToList();
        var tableSize = stringsStart + (int)strings.Length;
        const int table = DescriptorOffset + TableOffset;
        var header = new byte[table + tableSize];

        BinaryPrimitives.WriteUInt32LittleEndian(header, InstallShieldCabinet.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), Version);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), DescriptorOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), DescriptorSize);

        var descriptor = header.AsSpan(DescriptorOffset, DescriptorSize);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x0c..], TableOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x14..], (uint)tableSize);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x18..], (uint)tableSize);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x1c..], (uint)Directories.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x28..], (uint)Files.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x2c..], (uint)descriptorsStart);
        WriteGroups(descriptor);

        var tableBytes = header.AsSpan(table);
        for (var i = 0; i < directoryOffsets.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tableBytes[(i * sizeof(uint))..], (uint)directoryOffsets[i]);
        }

        for (var i = 0; i < Files.Count; i++)
        {
            var file = Files[i];
            var raw = tableBytes.Slice(descriptorsStart + (i * InstallShieldSet.FileDescriptorSize),
                InstallShieldSet.FileDescriptorSize);
            BinaryPrimitives.WriteUInt16LittleEndian(raw, file.Flags);
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x02..], (ulong)file.Expanded);
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x0a..], (ulong)file.Compressed);
            BinaryPrimitives.WriteUInt64LittleEndian(raw[0x12..], (ulong)file.Offset);
            file.Md5.CopyTo(raw[0x1a..]);
            BinaryPrimitives.WriteUInt32LittleEndian(raw[0x3a..], (uint)nameOffsets[i]);
            BinaryPrimitives.WriteUInt16LittleEndian(raw[0x3e..], (ushort)file.Directory);
            BinaryPrimitives.WriteUInt32LittleEndian(raw[0x4c..], (uint)file.LinkPrevious);
            raw[0x54] = file.LinkFlags;
            BinaryPrimitives.WriteUInt16LittleEndian(raw[0x55..], (ushort)file.Volume);
        }

        strings.ToArray().CopyTo(tableBytes[stringsStart..]);
        return header;
    }

    private void WriteGroups(Span<byte> descriptor)
    {
        if (Groups.Count == 0)
        {
            return;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[0x3e..], GroupArea);
        var position = GroupArea;
        for (var g = 0; g < Groups.Count; g++)
        {
            var (name, target, first, last) = Groups[g];
            var nameBytes = Encoding.Latin1.GetBytes(name);
            var targetBytes = Encoding.Latin1.GetBytes(target);
            var groupDescriptor = position + 12;
            var nameOffset = groupDescriptor + 0x40;
            var targetOffset = nameOffset + nameBytes.Length + 1;
            var end = targetOffset + targetBytes.Length + 1;
            if (end > DescriptorSize)
            {
                throw new InvalidOperationException("The fixture's groups do not fit the descriptor's group area.");
            }

            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[position..], (uint)nameOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[(position + 4)..], (uint)groupDescriptor);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[(position + 8)..],
                g + 1 < Groups.Count ? (uint)end : 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[groupDescriptor..], (uint)nameOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[(groupDescriptor + 0x16)..], (uint)first);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[(groupDescriptor + 0x1a)..], (uint)last);
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[(groupDescriptor + 0x3a)..], (uint)targetOffset);
            nameBytes.CopyTo(descriptor[nameOffset..]);
            targetBytes.CopyTo(descriptor[targetOffset..]);
            position = end;
        }
    }

    private byte[] BuildVolume(FixtureVolume volume)
    {
        var bytes = new byte[Math.Max(VolumeDataStart + volume.Payload.Length, MinimumVolumeLength)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, InstallShieldCabinet.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), Version);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), VolumeDataStart);

        var header = bytes.AsSpan(InstallShieldSet.VolumeHeaderPosition, InstallShieldSet.VolumeHeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header, VolumeDataStart);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], (uint)volume.FirstIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], (uint)volume.LastIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(header[16..], (ulong)volume.FirstOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header[24..], (ulong)volume.FirstExpanded);
        BinaryPrimitives.WriteUInt64LittleEndian(header[32..], (ulong)volume.FirstCompressed);
        BinaryPrimitives.WriteUInt64LittleEndian(header[40..], (ulong)volume.LastOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header[48..], (ulong)volume.LastExpanded);
        BinaryPrimitives.WriteUInt64LittleEndian(header[56..], (ulong)volume.LastCompressed);

        volume.Payload.CopyTo(bytes, VolumeDataStart);
        return bytes;
    }
}

/// <summary>One file descriptor of a fixture set; <see cref="Md5" /> is the 16 stored bytes.</summary>
internal sealed record FixtureFile(
    string Name,
    int Directory,
    ushort Flags,
    long Expanded,
    long Compressed,
    long Offset,
    int Volume,
    byte[] Md5,
    int LinkPrevious = 0,
    byte LinkFlags = 0);

/// <summary>One fixture volume: its payload (written at 0x200) and its volume header's fields.</summary>
internal sealed record FixtureVolume(
    byte[] Payload,
    int FirstIndex,
    int LastIndex,
    long FirstOffset,
    long FirstExpanded,
    long FirstCompressed,
    long LastOffset,
    long LastExpanded,
    long LastCompressed);
