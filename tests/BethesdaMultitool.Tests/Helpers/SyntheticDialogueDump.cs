using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Minidump;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Synthetic Xbox 360 memory dump pieces for the dialogue recovery and provenance tests: one memory region that
///     maps <see cref="HeapBaseVa" /> onward to file offset 0, the runtime INFO and DIAL structs, and big-endian record
///     headers and INFO records as a dump holds them (moved from DialogueTesFileRecoveryTests).
/// </summary>
internal static class SyntheticDialogueDump
{
    /// <summary>The virtual address of file offset 0: a file offset f is at virtual address HeapBaseVa + f.</summary>
    internal const uint HeapBaseVa = 0x40000000;

    /// <summary>
    ///     A valid Xbox 360 dump of one region: <paramref name="fileSize" /> bytes at <see cref="HeapBaseVa" />.
    /// </summary>
    internal static MinidumpInfo CreateMinidumpInfo(long fileSize)
    {
        return new MinidumpInfo
        {
            IsValid = true,
            ProcessorArchitecture = 0x03,
            NumberOfStreams = 1,
            MemoryRegions =
            [
                new MinidumpMemoryRegion
                {
                    VirtualAddress = HeapBaseVa,
                    Size = fileSize,
                    FileOffset = 0
                }
            ]
        };
    }

    /// <summary>
    ///     A runtime INFO struct (TESTopicInfo): form type 0x45, its FormID, its TES-file offset and, when not 0, its
    ///     TESConversationData pointer.
    /// </summary>
    internal static byte[] BuildRuntimeInfoStruct(uint formId, uint tesFileOffset, uint conversationDataPointer = 0)
    {
        var buffer = new byte[RuntimeDialogueLayouts.InfoLayout.StructSize];
        buffer[4] = 0x45;
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(12), formId);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(RuntimeDialogueLayouts.InfoFileOffsetOffset),
            tesFileOffset);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(RuntimeDialogueLayouts.InfoConversationDataPtrOffset),
            conversationDataPointer);
        return buffer;
    }

    /// <summary>A runtime DIAL struct (TESTopic): its FormID and its full name's BSStringT (pointer, length).</summary>
    internal static byte[] BuildRuntimeDialStruct(uint formId, uint namePointer, ushort nameLength)
    {
        var buffer = new byte[RuntimeDialogueLayouts.DialStructSize];
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(12), formId);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(RuntimeDialogueLayouts.DialFullNameOffset), namePointer);
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(RuntimeDialogueLayouts.DialFullNameOffset + 4),
            nameLength);
        return buffer;
    }

    /// <summary>A big-endian 24-byte record header.</summary>
    internal static byte[] BuildHeader(string signature, uint formId, uint flags = 0, uint dataSize = 0)
    {
        var buffer = new byte[24];
        Encoding.ASCII.GetBytes(signature, buffer.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(4), dataSize);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(12), formId);
        return buffer;
    }

    /// <summary>A big-endian INFO record, its header and subrecords, as mapped plugin file bytes.</summary>
    internal static byte[] BuildMappedInfoRecordBytes(uint formId, params (string sig, byte[] data)[] subrecords)
    {
        var dataSize = subrecords.Sum(subrecord => 6 + subrecord.data.Length);
        var buffer = new byte[24 + dataSize];
        Encoding.ASCII.GetBytes("INFO", buffer.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(4), (uint)dataSize);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(12), formId);

        var offset = 24;
        foreach (var (sig, data) in subrecords)
        {
            var sigBytes = Encoding.ASCII.GetBytes(sig);
            buffer[offset] = sigBytes[3];
            buffer[offset + 1] = sigBytes[2];
            buffer[offset + 2] = sigBytes[1];
            buffer[offset + 3] = sigBytes[0];
            BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(offset + 4), (ushort)data.Length);
            Array.Copy(data, 0, buffer, offset + 6, data.Length);
            offset += 6 + data.Length;
        }

        return buffer;
    }
}
