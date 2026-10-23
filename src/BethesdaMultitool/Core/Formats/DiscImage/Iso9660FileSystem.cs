// Ported from NeversoftMultitool, src/NeversoftMultitool/Core/Formats/DiscImage/
// Iso9660FileSystem.cs at commit 314bc9e0 (2026-08-14).

using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>
///     ISO9660 reader. Prefers the Joliet supplementary descriptor when present (PC discs with
///     long names); otherwise uses the primary descriptor with <c>;1</c> version suffixes
///     stripped.
///     <para>
///         Every extent is checked against the image, the sector source's
///         <see cref="IDiscSectorSource.SectorCount" /> (a CD's tracks stacked from LBA 0): a directory whose
///         extent runs past it refuses the walk, and a file whose extent does is listed with
///         <see cref="DiscFileEntry.ExtentPastImage" /> set, which the backend refuses to read. An extent that ends
///         exactly on the last sector is inside: the six Oblivion PSP UMDs end their last file there. A directory is
///         read whole into one buffer, so it is also refused above <see cref="MaxDirectoryBytes" />: on a disc of
///         several GiB the image alone would let a malformed size become a buffer of up to 2 GiB. Both refusals come
///         before the buffer is allocated. A file's size is bounded by the image only, since one whose extent fits
///         cannot be told from a real file of that size (see <see cref="DiscFileEntry.ExtentPastImage" />).
///         Measured 2026-10-22 over the 41 ISO 9660 volumes of the corpus's CHD images (35,371 files): no file is
///         flagged and no directory runs past its image (TestOutput/bos-disc-extract-memory-20261022).
///     </para>
/// </summary>
internal static class Iso9660FileSystem
{
    private const int SectorSize = 2048;
    private const int MinimumDirectoryRecordSize = 34;
    private const int MaxDepth = 32;

    /// <summary>
    ///     The most bytes one directory is read into. ISO 9660 sets no limit below its 32-bit size field, so this is
    ///     this reader's bound, not a rule of the format; 16 MiB holds about 98,000 Joliet records of 64-character
    ///     names. Measured 2026-10-22 over 104 ISO 9660 volumes (the corpus's CHD images, the shared media's and the
    ///     DOSBox raw BINs), the largest directory is 329,728 bytes, the TES Construction Set discs'
    ///     <c>Data Files/Textures</c> (TestOutput/bos-disc-extract-memory-20261022).
    /// </summary>
    private const long MaxDirectoryBytes = 16L * 1024 * 1024;

    public static bool HasVolumeDescriptor(IDiscSectorSource source, long sessionLba = 0)
    {
        try
        {
            Span<byte> sector = stackalloc byte[SectorSize];
            for (var lba = sessionLba + 16; lba < sessionLba + 32; lba++)
            {
                source.ReadSector(lba, sector);
                if (!sector.Slice(1, 5).SequenceEqual("CD001"u8))
                {
                    return false;
                }

                if (sector[0] == 1)
                {
                    return true;
                }

                if (sector[0] == 255)
                {
                    return false;
                }
            }

            return false;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The volume identifier of the primary descriptor, trimmed, or null.</summary>
    public static string? ReadVolumeId(IDiscSectorSource source)
    {
        Span<byte> sector = stackalloc byte[SectorSize];
        for (var lba = 16L; lba < 32; lba++)
        {
            source.ReadSector(lba, sector);
            if (!sector.Slice(1, 5).SequenceEqual("CD001"u8))
            {
                return null;
            }

            if (sector[0] == 1)
            {
                return Encoding.ASCII.GetString(sector.Slice(40, 32)).Trim();
            }

            if (sector[0] == 255)
            {
                return null;
            }
        }

        return null;
    }

    public static List<DiscFileEntry> ReadFileList(IDiscSectorSource source, long sessionLba = 0)
    {
        var sector = new byte[SectorSize];
        byte[]? primaryRoot = null;
        byte[]? jolietRoot = null;

        for (var lba = sessionLba + 16; lba < sessionLba + 32; lba++)
        {
            source.ReadSector(lba, sector);
            if (!sector.AsSpan(1, 5).SequenceEqual("CD001"u8))
            {
                break;
            }

            switch (sector[0])
            {
                case 1:
                    primaryRoot ??= sector.AsSpan(156, 34).ToArray();
                    break;

                case 2 when IsJoliet(sector):
                    jolietRoot ??= sector.AsSpan(156, 34).ToArray();
                    break;
            }

            if (sector[0] == 255)
            {
                break;
            }
        }

        var root = jolietRoot ?? primaryRoot ?? throw new InvalidDataException("No ISO9660 volume descriptor found.");
        var joliet = jolietRoot != null;

        var entries = new List<DiscFileEntry>();
        var rootLba = BinaryPrimitives.ReadUInt32LittleEndian(root.AsSpan(2));
        var rootSize = BinaryPrimitives.ReadUInt32LittleEndian(root.AsSpan(10));
        WalkDirectory(source, rootLba, rootSize, "", joliet, entries, 0);
        return entries;
    }

    private static bool IsJoliet(ReadOnlySpan<byte> descriptor)
    {
        // Escape sequences %/@ %/C %/E at offset 88 mark UCS-2 levels 1-3.
        var esc = descriptor.Slice(88, 3);
        return esc[0] == 0x25 && esc[1] == 0x2F && esc[2] is 0x40 or 0x43 or 0x45;
    }

    private static void WalkDirectory(
        IDiscSectorSource source, long extentLba, long extentSize, string directory, bool joliet,
        List<DiscFileEntry> entries, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        var sectors = (extentSize + SectorSize - 1) / SectorSize;

        // The directory is read whole into one buffer, so its extent and its size are checked before the buffer is
        // allocated: a malformed size (a 32-bit field) used to become the allocation and only then fail, on the first
        // sector past the image, or past Array.MaxLength at the array creation itself (an OutOfMemoryException, an
        // OverflowException past int.MaxValue). The image alone does not bound it: inside an image of several GiB a
        // size up to 2 GiB would still become the buffer.
        if (sectors > 0 && !ExtentFits(extentLba, sectors, source.SectorCount))
        {
            throw new InvalidDataException(
                $"ISO9660 directory '{Describe(directory)}' declares {extentSize} bytes from sector {extentLba}, " +
                $"past the image's {source.SectorCount} sectors.");
        }

        if (extentSize > MaxDirectoryBytes)
        {
            throw new InvalidDataException(
                $"ISO9660 directory '{Describe(directory)}' declares {extentSize} bytes, more than the " +
                $"{MaxDirectoryBytes}-byte bound on one directory.");
        }

        var data = new byte[sectors * SectorSize];
        for (long i = 0; i < sectors; i++)
        {
            source.ReadSector(extentLba + i, data.AsSpan((int)(i * SectorSize), SectorSize));
        }

        var offset = 0;
        while (offset < extentSize)
        {
            var recordLength = data[offset];
            if (recordLength == 0)
            {
                // Records never span sectors — skip to the next boundary.
                offset = (offset / SectorSize + 1) * SectorSize;
                continue;
            }

            if (recordLength < MinimumDirectoryRecordSize)
            {
                throw new InvalidDataException(
                    $"ISO9660 directory record at byte {offset} has length {recordLength}; expected at least {MinimumDirectoryRecordSize} bytes.");
            }

            var recordEnd = (long)offset + recordLength;
            if (recordEnd > extentSize || recordEnd > data.LongLength)
            {
                throw new InvalidDataException(
                    $"ISO9660 directory record at byte {offset} ends at {recordEnd}, past the declared directory extent size {extentSize}.");
            }

            var record = data.AsSpan(offset, recordLength);
            offset += recordLength;

            var nameLength = record[32];
            if (nameLength == 0 || 33 + nameLength > recordLength)
            {
                continue;
            }

            // "\0" = self, "\1" = parent.
            if (nameLength == 1 && record[33] <= 1)
            {
                continue;
            }

            var name = DecodeName(record.Slice(33, nameLength), joliet);
            if (name.Length == 0)
            {
                continue;
            }

            var childLba = BinaryPrimitives.ReadUInt32LittleEndian(record[2..]);
            var childSize = BinaryPrimitives.ReadUInt32LittleEndian(record[10..]);
            var isDirectory = (record[25] & 0x02) != 0;

            var entry = new DiscFileEntry(directory, name, childLba, childSize, isDirectory)
            {
                // Listed either way, so the census stays whole; the backend refuses to read a flagged file. The size
                // is widened before the rounding: in 32 bits, uint.MaxValue + 2,047 wraps to 2,046 and would fit.
                ExtentPastImage = !isDirectory && childSize > 0 &&
                                  !ExtentFits(childLba, ((long)childSize + SectorSize - 1) / SectorSize,
                                      source.SectorCount)
            };
            if (isDirectory)
            {
                WalkDirectory(source, childLba, childSize, entry.FullPath, joliet, entries, depth + 1);
            }
            else
            {
                entries.Add(entry);
            }
        }
    }

    /// <summary>
    ///     Whether <paramref name="sectors" /> sectors from <paramref name="lba" /> lie inside an image of
    ///     <paramref name="imageSectors" /> sectors. Both come from 32-bit fields, so neither is negative; the end is
    ///     compared without being summed.
    /// </summary>
    private static bool ExtentFits(long lba, long sectors, long imageSectors)
    {
        return lba <= imageSectors && sectors <= imageSectors - lba;
    }

    /// <summary>A directory's path as a refusal names it: the root has none, so it is <c>(root)</c>.</summary>
    private static string Describe(string directory)
    {
        return directory.Length == 0 ? "(root)" : directory;
    }

    private static string DecodeName(ReadOnlySpan<byte> raw, bool joliet)
    {
        var name = joliet ? Encoding.BigEndianUnicode.GetString(raw) : Encoding.ASCII.GetString(raw);

        // Strip the ISO version suffix (";1") and a trailing dot from extensionless primary
        // names ("README." -> "README").
        var semi = name.IndexOf(';');
        if (semi >= 0)
        {
            name = name[..semi];
        }

        return name.TrimEnd('.');
    }
}
