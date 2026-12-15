using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Stfs;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>An Xbox 360 save package around an invented save: file table in block 0, then the save.</summary>
internal static class StfsTestPackage
{
    internal const int Block = 0x1000;
    internal const int FirstSaveOffset = 0xD000;
    private const int FirstTable = 0xA000;
    private const int TopTable = FirstTable + 172 * Block;

    internal static byte[] Build(byte[] save)
    {
        var blocks = (save.Length + Block - 1) / Block;
        var total = blocks + 2; // the file table, and the one block that saves leave over
        var data = new byte[StfsContainer.DataBlockToRawOffset(total - 1) + Block];
        "CON "u8.CopyTo(data);
        data[0x379] = 0x24;
        data[0x37C] = 1; // file table blocks
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(0x379 + 28), total);

        var entry = data.AsSpan(StfsContainer.DataBlockToRawOffset(0), 0x40);
        Encoding.ASCII.GetBytes("Savegame.dat").CopyTo(entry);
        entry[0x28] = 0x40 | 12; // stored in order, length of the name
        WriteInt24(entry[0x29..], blocks);
        WriteInt24(entry[0x2C..], blocks);
        entry[0x2F] = 1;
        BinaryPrimitives.WriteInt32BigEndian(entry[0x34..], save.Length);
        for (var block = 0; block < blocks; block++)
        {
            save.AsSpan(block * Block, Math.Min(Block, save.Length - block * Block))
                .CopyTo(data.AsSpan(StfsContainer.DataBlockToRawOffset(block + 1)));
        }

        var groups = (total + 169) / 170;
        for (var group = 0; group < groups; group++)
        {
            var table = TableOffset(group);
            for (var block = group * 170; block < Math.Min(total - 1, group * 170 + 170); block++)
            {
                var next = block == 0 || block == blocks ? 0xFFFFFF : block + 1;
                WriteEntry(data, table + block % 170 * 24, StfsContainer.DataBlockToRawOffset(block), next);
            }

            if (groups > 1)
            {
                WriteEntry(data, TopTable + group * 24, table, 0);
            }
        }

        Hash(data, groups > 1 ? TopTable : FirstTable).CopyTo(data, 0x381);
        return data;
    }

    internal static int TableOffset(int group)
    {
        return StfsContainer.DataBlockToRawOffset(group * 170) - 2 * Block;
    }

    internal static void EraseTopTable(byte[] package)
    {
        package.AsSpan(TopTable, 2 * Block).Clear();
    }

    /// <summary>Overwrites the package from a block of the save on, hash tables included.</summary>
    internal static void EraseFrom(byte[] package, int saveBlock)
    {
        package.AsSpan(StfsContainer.DataBlockToRawOffset(saveBlock + 1)).Fill(0xAA);
    }

    private static void WriteEntry(byte[] data, int entry, int hashed, int next)
    {
        Hash(data, hashed).CopyTo(data, entry);
        data[entry + 20] = 0x80;
        data[entry + 21] = (byte)(next >> 16);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(entry + 22), (ushort)next);
    }

    private static byte[] Hash(byte[] data, int block)
    {
#pragma warning disable CA5350 // the package format prescribes SHA-1
        return SHA1.HashData(data.AsSpan(block, Block));
#pragma warning restore CA5350
    }

    private static void WriteInt24(Span<byte> target, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(target, (ushort)value);
        target[2] = (byte)(value >> 16);
    }
}
