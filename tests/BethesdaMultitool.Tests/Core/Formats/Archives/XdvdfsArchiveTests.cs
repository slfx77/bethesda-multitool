using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Synthetic vectors for <see cref="XdvdfsVolume" /> and <see cref="XdvdfsBackend" />, shaped
///     after the Fallout: Brotherhood of Steel Xbox disc surveyed 2026-09-08 (491 files, 67
///     directories, a 404-byte root table at sector 264).
///     <para>
///         The probe leans on a magic that appears TWICE in the descriptor sector and on a walk
///         that must consume every directory table exactly, so the rejection cases carry as much
///         weight as the accept ones: an entry the binary tree never links to is left sitting in
///         what should be filler, and that is what the tiling gate catches.
///     </para>
/// </summary>
public sealed class XdvdfsArchiveTests : IDisposable
{
    private const int SectorSize = 2048;
    private const int DescriptorSector = 32;
    private const int RootSector = 33;
    private const int ResxSector = 34;
    private const int C1Sector = 35;
    private const int BarSector = 36;
    private const int XbeSector = 37;
    private const int AllDdfSector = 38;
    private const int BarDdfSector = 39;
    private const int TotalSectors = 40;

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");

    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (var path in _tempFiles)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string WriteTemp(byte[] bytes, string extension = ".iso")
    {
        var path = Path.Combine(Path.GetTempPath(), $"xdvdfs-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, bytes);
        _tempFiles.Add(path);
        return path;
    }

    /// <summary>
    ///     A three-file, four-directory-table image mirroring the retail tree's shape:
    ///     <c>default.xbe</c> beside <c>resx</c>, and <c>resx/c1/BAR/BAR.ddf</c> three levels down.
    ///     Every table is a whole 2,048-byte sector of <c>0xFF</c> filler with its entries written
    ///     over the front, which is how the real tables are laid out.
    /// </summary>
    private static byte[] BuildImage()
    {
        var image = new byte[TotalSectors * SectorSize];

        // Descriptor: magic, root sector, root size, FILETIME, then the magic again at +0x7EC.
        var descriptor = DescriptorSector * SectorSize;
        Magic.CopyTo(image, descriptor);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 20), RootSector);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 24), SectorSize);
        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(descriptor + 28), 0x01c38a2023da6e10);
        Magic.CopyTo(image, descriptor + 0x7EC);

        // Root: "resx" (a directory) with "default.xbe" as its right subtree.
        FillTable(image, RootSector);
        WriteEntry(image, RootSector, 0, 0, 20 / 4, ResxSector, SectorSize, 0x10, "resx");
        WriteEntry(image, RootSector, 20, 0, 0, XbeSector, 100, 0x20, "default.xbe");

        // resx: "all.ddf" with "c1" as its right subtree.
        FillTable(image, ResxSector);
        WriteEntry(image, ResxSector, 0, 0, 24 / 4, AllDdfSector, 50, 0x20, "all.ddf");
        WriteEntry(image, ResxSector, 24, 0, 0, C1Sector, SectorSize, 0x10, "c1");

        FillTable(image, C1Sector);
        WriteEntry(image, C1Sector, 0, 0, 0, BarSector, SectorSize, 0x10, "BAR");

        FillTable(image, BarSector);
        WriteEntry(image, BarSector, 0, 0, 0, BarDdfSector, 30, 0x20, "BAR.ddf");

        FillPayload(image, XbeSector, 100, 0xA1);
        FillPayload(image, AllDdfSector, 50, 0xB2);
        FillPayload(image, BarDdfSector, 30, 0xC3);
        return image;
    }

    private static void FillTable(byte[] image, int sector)
    {
        image.AsSpan(sector * SectorSize, SectorSize).Fill(0xFF);
    }

    private static void FillPayload(byte[] image, int sector, int size, byte seed)
    {
        for (var i = 0; i < size; i++)
        {
            image[sector * SectorSize + i] = (byte)(seed + i);
        }
    }

    private static void WriteEntry(
        byte[] image, int sector, int offset, int left, int right, uint startSector, uint size,
        byte attributes, string name)
    {
        var at = sector * SectorSize + offset;
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(at), (ushort)left);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(at + 2), (ushort)right);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(at + 4), startSector);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(at + 8), size);
        image[at + 12] = attributes;
        image[at + 13] = (byte)name.Length;
        Encoding.ASCII.GetBytes(name).CopyTo(image, at + 14);
    }

    /// <summary>
    ///     <paramref name="image" /> as the first hunks of an uncompressed, DVD-shaped CHD v5 of
    ///     <paramref name="logicalBytes" /> bytes: 64 KiB hunks of 2,048-byte units and no metadata, the map at 124
    ///     holding one big-endian hunk number per hunk, the image's own hunks stored after the map, and every later
    ///     entry 0, the sparse sentinel that reads as zeros.
    /// </summary>
    private static byte[] ToSparseChd(byte[] image, long logicalBytes)
    {
        const int hunk = 64 * 1024;
        var hunks = (int)((logicalBytes + hunk - 1) / hunk);
        var stored = (image.Length + hunk - 1) / hunk;
        var first = (124 + 4 * hunks + hunk - 1) / hunk;
        var file = new byte[(first + stored) * hunk];
        "MComprHD"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), 124);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), 5);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(32), (ulong)logicalBytes);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(40), 124);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(56), hunk);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(60), SectorSize);
        for (var i = 0; i < stored; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(124 + 4 * i), (uint)(first + i));
            image.AsSpan(i * hunk, Math.Min(hunk, image.Length - i * hunk)).CopyTo(file.AsSpan((first + i) * hunk));
        }

        return file;
    }

    [Fact]
    public void TheProbeChainMountsAnXdvdfsImageAndFlattensItsNestedDirectories()
    {
        var path = WriteTemp(BuildImage());
        Assert.True(XdvdfsBackend.TryProbe(path));

        using var reader = ArchiveReader.Open(path);

        // ArchiveProbe must reach the XDVDFS step, not the ISO9660 one behind it.
        Assert.Equal("XDVDFS (Xbox disc)", reader.FormatName);
        Assert.Equal(3, reader.TotalFiles);
        Assert.Equal(
            new[] { "default.xbe", "resx/all.ddf", "resx/c1/BAR/BAR.ddf" },
            reader.ListFiles().Select(e => e.FullPath).OrderBy(p => p, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void AnEntryExtractsTheBytesAtItsSectorExtent()
    {
        var path = WriteTemp(BuildImage());
        using var reader = ArchiveReader.Open(path);

        var entry = reader.ListFiles().Single(e => e.FullPath == "resx/c1/BAR/BAR.ddf");
        Assert.Equal(30L, entry.Size);
        Assert.Equal((long)BarDdfSector * SectorSize, entry.Offset);

        var payload = reader.Extract(entry);
        Assert.Equal(30, payload.Length);
        Assert.Equal((byte)0xC3, payload[0]);
        Assert.Equal((byte)(0xC3 + 29), payload[29]);
    }

    [Fact]
    public void TheDirectoryTablesAreAccountedForByteForByte()
    {
        var path = WriteTemp(BuildImage());
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var volume = XdvdfsVolume.Read(stream);

        // Four tables of one sector each; the entries are 14 bytes plus their names, so the
        // accounting is fixed by the fixture and not by the reader:
        //   resx 18, default.xbe 25, all.ddf 21, c1 16, BAR 17, BAR.ddf 21 = 118.
        Assert.Equal(4, volume.DirectoryCount);
        Assert.Equal(4L * SectorSize, volume.DirectoryTableBytes);
        Assert.Equal(118L, volume.DirectoryEntryBytes);
        Assert.Equal(4L * SectorSize - 118, volume.DirectoryFillerBytes);
        Assert.Equal(0L, volume.PartitionOffset);

        // Table depth counts the ROOT table as 0, so this fixture's root → resx → c1 → BAR is 3.
        // Fixed by the fixture: the chain is four tables long by construction. The convention is
        // pinned here because the retail pins (3 on the BOS disc, 4 on the X360 dump) mean nothing
        // without it — an off-by-one in the convention was how "3 on either disc" got published.
        Assert.Equal(3, volume.MaxTableDepth);

        // The FILETIME the fixture carries is the retail disc's own, copied byte for byte.
        Assert.Equal(
            "2003-10-04 02:35:14",
            volume.CreatedUtc!.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void AnEntryTheTreeNeverLinksToBreaksTheTilingGate()
    {
        var image = BuildImage();

        // A perfectly well-formed entry, written into the root table's filler but linked from
        // nothing. Nothing about the entry itself is wrong — only that the walk cannot reach it,
        // which is exactly the failure a "walk the tree and stop" reader would not notice.
        WriteEntry(image, RootSector, 64, 0, 0, AllDdfSector, 50, 0x20, "orphan.dat");

        var path = WriteTemp(image);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(stream));
        Assert.Contains("does not consume the table exactly", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚠ The filler gate demands <c>0xFF</c> and nothing else. It used to allow up to three ZERO
    ///     bytes as a supposed 4-byte alignment pad — an allowance that was assumed rather than
    ///     measured, and that the measurement refutes: over both retail XDVDFS images the gap-byte
    ///     histogram is <c>{0xFF: 204,056}</c> with not one zero, inter-entry pads included. This
    ///     plants a single zero in the two-byte pad between the root's entries, which the old rule
    ///     accepted and the tightened one rejects.
    /// </summary>
    [Fact]
    public void AZeroByteInAnAlignmentPadIsNotAcceptedAsFiller()
    {
        var image = BuildImage();

        // "resx" occupies bytes 0..17 of the root table and the next entry starts at 20, so bytes
        // 18 and 19 are the pad. On the real discs both are 0xFF.
        image[RootSector * SectorSize + 18] = 0;

        var path = WriteTemp(image);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(stream));
        Assert.Contains("does not consume the table exactly", error.Message, StringComparison.Ordinal);
        Assert.Contains("first is 0x00", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Two directories whose entries name the same table sector. Nothing about either entry is
    ///     malformed and the walk could happily read the table once and move on — which is exactly
    ///     the silent under-report the reader must not produce, since the second directory's files
    ///     would simply be absent from an otherwise self-consistent census.
    /// </summary>
    [Fact]
    public void TwoDirectoriesSharingOneTableAreRefusedRatherThanCountedOnce()
    {
        var image = BuildImage();

        // Give the root a third child, "copy", pointing at resx's own table.
        WriteEntry(image, RootSector, 0, 0, 20 / 4, ResxSector, SectorSize, 0x10, "resx");
        WriteEntry(image, RootSector, 20, 0, 48 / 4, XbeSector, 100, 0x20, "default.xbe");
        WriteEntry(image, RootSector, 48, 0, 0, ResxSector, SectorSize, 0x10, "copy");

        var path = WriteTemp(image);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(stream));
        Assert.Contains("shares table sector", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A chain 33 directories deep, one past the reader's bound. The old code stopped enqueueing
    ///     at the bound with no error and no counter, so the deepest files just vanished; now the
    ///     volume is refused. (Retail bottoms out at <c>MaxTableDepth</c> 3 on the Brotherhood of
    ///     Steel disc and 4 on the Fallout: New Vegas X360 dump — both pinned in
    ///     <c>XdvdfsRetailTests</c> — so nothing real is anywhere near this. ⛔ An earlier version
    ///     of this comment said 3 for both, which was false.)
    /// </summary>
    [Fact]
    public void ATreeNestedPastTheDepthBoundIsRefusedRatherThanTruncated()
    {
        const int chain = 33;
        var image = new byte[(DescriptorSector + 2 + chain + 1) * SectorSize];
        var descriptor = DescriptorSector * SectorSize;
        Magic.CopyTo(image, descriptor);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 20), RootSector);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(descriptor + 24), 32);
        Magic.CopyTo(image, descriptor + 0x7EC);

        // root -> d0 -> d1 -> … -> d32, each table a 32-byte window holding one entry.
        for (var level = 0; level <= chain; level++)
        {
            var sector = RootSector + level;
            FillTable(image, sector);
            WriteEntry(image, sector, 0, 0, 0, (uint)(sector + 1), 32, 0x10, $"d{level}");
        }

        FillTable(image, RootSector + chain + 1);

        var path = WriteTemp(image);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(stream));
        Assert.Contains("nests deeper than the 32-level bound", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The folder census lists every directory the walk found, not only the ones that hold a
    ///     file. <c>resx/c1</c> here holds nothing but the <c>BAR</c> directory, and the interface
    ///     default — which derives folders from file paths — would drop it. On the retail discs that
    ///     default loses five directories each.
    /// </summary>
    [Fact]
    public void TheFolderCensusKeepsDirectoriesThatHoldNoFile()
    {
        var path = WriteTemp(BuildImage());
        using var backend = XdvdfsBackend.Open(path);
        var folders = backend.GetFolderStats();

        Assert.Equal(
            new[] { "(root)", "resx", "resx/c1", "resx/c1/BAR" },
            folders.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal(1, folders["(root)"]);
        Assert.Equal(1, folders["resx"]);
        Assert.Equal(0, folders["resx/c1"]);
        Assert.Equal(1, folders["resx/c1/BAR"]);
    }

    [Fact]
    public void ADescriptorMissingItsTrailingMagicIsNotClaimed()
    {
        var image = BuildImage();
        image[DescriptorSector * SectorSize + 0x7EC] = 0;

        var path = WriteTemp(image);
        Assert.False(XdvdfsBackend.TryProbe(path));
    }

    [Fact]
    public void ARootExtentPastTheEndOfTheImageIsNotClaimed()
    {
        var image = BuildImage();
        BinaryPrimitives.WriteUInt32LittleEndian(
            image.AsSpan(DescriptorSector * SectorSize + 20), TotalSectors + 8);

        var path = WriteTemp(image);
        Assert.False(XdvdfsBackend.TryProbe(path));
    }

    /// <summary>
    ///     A FILE whose extent runs past the image refuses the volume: <see cref="XdvdfsVolume.Read" /> checks every
    ///     entry's extent against the image as it walks, so <c>XdvdfsBackend.Extract</c>, which allocates an entry's
    ///     size, only ever sees extents inside the image. Pinned on 2026-10-22 beside the ISO 9660 extent check
    ///     (<c>DiscImageExtentTests</c>); the guard predates it, so this passes on the code it was written against and
    ///     fails only if the guard goes.
    /// </summary>
    [Fact]
    public void AFileExtentPastTheEndOfTheImageRefusesTheVolume()
    {
        var image = BuildImage();

        // BAR.ddf is 30 bytes in the image's last sector; declare uint.MaxValue bytes instead, the 4 GiB a
        // malformed size field reaches. The entry keeps its name and place, so the table still tiles.
        WriteEntry(image, BarSector, 0, 0, 0, BarDdfSector, uint.MaxValue, 0x20, "BAR.ddf");

        var path = WriteTemp(image);
        Assert.True(XdvdfsBackend.TryProbe(path));
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(stream));
        Assert.Contains("'resx/c1/BAR/BAR.ddf'", error.Message, StringComparison.Ordinal);
        Assert.Contains("outside the", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An entry inside the image whose size no array holds is refused with <see cref="IOException" /> before the
    ///     array is created, as the ISO 9660 extraction refuses one: the size field is 32 bits and an XGD image holds
    ///     several GiB, so <see cref="XdvdfsVolume.Read" />'s extent check admits it. The image is an uncompressed,
    ///     DVD-shaped CHD whose map leaves every hunk past the volume sparse (a 0 entry reads as zeros), so a logical
    ///     image just over 2 GiB fits in a 320 KiB file, and BAR.ddf declares 2 GiB from its sector. Until 2026-10-22
    ///     <c>Extract</c> failed creating the array, as an OverflowException (2 GiB is past int.MaxValue). No corpus
    ///     entry comes close: the largest XDVDFS file of the corpus is 1,695,098,713 bytes (the Fallout 3 Xbox 360
    ///     disc's MenuVoices BSA).
    /// </summary>
    [Fact]
    public void AnEntryNoArrayHoldsIsRefusedBeforeTheArrayIsCreated()
    {
        const uint size = 0x8000_0000;
        var image = BuildImage();
        WriteEntry(image, BarSector, 0, 0, 0, BarDdfSector, size, 0x20, "BAR.ddf");
        var path = WriteTemp(ToSparseChd(image, BarDdfSector * SectorSize + size), ".chd");

        using var reader = ArchiveReader.Open(path);
        Assert.Equal("XDVDFS (Xbox disc)", reader.FormatName);
        var entry = reader.FindEntry("resx/c1/BAR/BAR.ddf");
        Assert.NotNull(entry);
        Assert.Equal(size, entry.Size);

        var error = Assert.Throws<IOException>(() => reader.Extract(entry));
        Assert.Contains("'resx/c1/BAR/BAR.ddf'", error.Message, StringComparison.Ordinal);
        Assert.Contains("extract it to disk", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APlainIso9660ImageIsLeftToTheDiscImageBackend()
    {
        // Sector 16 is a type-1 CD001 descriptor and there is no Xbox magic anywhere: the XDVDFS
        // probe must decline so the ISO9660 backend behind it in the chain still gets the file.
        var image = new byte[TotalSectors * SectorSize];
        image[16 * SectorSize + 0] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(image, 16 * SectorSize + 1);

        var path = WriteTemp(image);
        Assert.False(XdvdfsBackend.TryProbe(path));
    }

    [Fact]
    public void TheProbeIsGatedOnTheDiscImageExtensions()
    {
        // Same bytes, a non-image extension: the probe declines rather than paying for a seek on
        // every file the chain is handed. (.xiso is accepted alongside .iso.)
        var image = BuildImage();
        Assert.False(XdvdfsBackend.TryProbe(WriteTemp(image, ".bin")));
        Assert.True(XdvdfsBackend.TryProbe(WriteTemp(image, ".xiso")));
    }

    /// <summary>
    ///     The XGD3 redump base, through the whole probe chain. The Skyrim Xbox 360 disc carries its
    ///     descriptor at <c>0x02080000 + 0x10000</c> (measured 2026-10-14; root sector 918,736), a base
    ///     the reader did not probe, so the disc fell through to its ISO9660 descriptor and listed one
    ///     README.TXT. The literal is the measured base, not the reader's constant, so the test cannot
    ///     agree with a wrong constant. The image is 34 MB of zeros before the tree.
    /// </summary>
    [Fact]
    public void TheTreeAtTheXgd3RedumpBaseMountsThroughTheProbeChain()
    {
        const long xgd3Base = 0x02080000;
        var path = Path.Combine(Path.GetTempPath(), $"xdvdfs-{Guid.NewGuid():N}.iso");
        _tempFiles.Add(path);
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            file.Position = xgd3Base;
            file.Write(BuildImage());
        }

        Assert.True(XdvdfsBackend.TryProbe(path));
        using var reader = ArchiveReader.Open(path);

        Assert.Equal("XDVDFS (Xbox disc, partition at 0x2080000)", reader.FormatName);
        Assert.Equal(3, reader.TotalFiles);
        var entry = reader.ListFiles().Single(e => e.FullPath == "resx/c1/BAR/BAR.ddf");
        Assert.Equal(xgd3Base + (long)BarDdfSector * SectorSize, entry.Offset);

        var payload = reader.Extract(entry);
        Assert.Equal(30, payload.Length);
        Assert.Equal((byte)0xC3, payload[0]);
    }

    /// <summary>
    ///     The volume a stream presents at the XGD3 base: the same tree and the same table accounting
    ///     as the trimmed image, every extent offset by the base.
    /// </summary>
    [Fact]
    public void AnXgd3VolumeReadsTheSameTreeOffsetByItsBase()
    {
        const long xgd3Base = 0x02080000;
        using var stream = new PartitionedImageStream(xgd3Base, BuildImage());
        var volume = XdvdfsVolume.Read(stream);

        Assert.Equal(xgd3Base, volume.PartitionOffset);
        Assert.Equal((uint)RootSector, volume.RootSector);
        Assert.Equal(4, volume.DirectoryCount);
        Assert.Equal(118L, volume.DirectoryEntryBytes);
        var xbe = volume.Files.Single(f => f.FullPath == "default.xbe");
        Assert.Equal(xgd3Base + (long)XbeSector * SectorSize, volume.OffsetOf(xbe));
    }

    /// <summary>
    ///     Adding a base must not move a disc that another base already serves. The XGD3 base is probed
    ///     before XGD1, so this places the tree at the XGD1 base (the Morrowind Xbox discs' 0x18300000):
    ///     the 34 MB XGD3 candidate reads zeros there and the volume still mounts at XGD1.
    /// </summary>
    [Fact]
    public void TheSameTreeAtTheXgd1BaseStillMountsAtXgd1()
    {
        const long xgd1Base = 0x18300000;
        using var stream = new PartitionedImageStream(xgd1Base, BuildImage());

        Assert.Equal(xgd1Base, XdvdfsVolume.Read(stream).PartitionOffset);
    }

    /// <summary>
    ///     The near misses. The base is a fixed list, not a scan, so the tree 64 KB below the XGD3 base
    ///     is found at no base at all; and at the XGD3 base itself the leading copy of the magic alone
    ///     does not claim the image without the trailing one.
    /// </summary>
    [Fact]
    public void ATreeOffTheXgd3BaseOrMissingItsTrailingMagicIsNotFound()
    {
        using (var below = new PartitionedImageStream(0x02070000, BuildImage()))
        {
            var error = Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(below));
            Assert.Contains("XGD3", error.Message, StringComparison.Ordinal);
        }

        var image = BuildImage();
        image[DescriptorSector * SectorSize + 0x7EC] = 0;
        using var oneCopy = new PartitionedImageStream(0x02080000, image);
        Assert.Throws<InvalidDataException>(() => XdvdfsVolume.Read(oneCopy));
    }

    /// <summary>
    ///     A read-only disc image of <c>partitionOffset</c> zero bytes followed by <c>image</c>, without
    ///     allocating the zeros: a redump base sits 34 MB (XGD3) to 405 MB (XGD1) into the file.
    /// </summary>
    private sealed class PartitionedImageStream(long partitionOffset, byte[] image) : Stream
    {

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => partitionOffset + image.Length;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - Position));
            for (var i = 0; i < count; i++)
            {
                var at = Position + i - partitionOffset;
                buffer[i] = at < 0 ? (byte)0 : image[at];
            }

            Position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                _ => Length + offset
            };
            return Position;
        }

        public override void Flush()
        {
            // Read-only: nothing is ever buffered for writing.
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}