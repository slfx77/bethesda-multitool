using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.DiscImage;

/// <summary>
///     The archive seam's ranged read (<c>IArchiveBackend.OpenRead</c>) and the disc image's window over one file
///     (<see cref="DiscImageFileStream" />): over an ISO 9660 image (written by <see cref="BosLevelSceneDiscFixture" />) the
///     window returns exactly the bytes the extraction writes, wherever a read starts or ends inside a sector, and stops at
///     the file's size; a raw-sector image and any other backend hand the entry over whole, the same bytes.
/// </summary>
/// <remarks>
///     <c>DATA/BIG.BIN</c> is 5,000 bytes over three sectors, each byte a function of its file offset AND of its sector
///     (<see cref="Pattern" />), so a window that ignored the offset inside a sector, or read the wrong sector, returns
///     other bytes; <c>NEXT.BIN</c> follows it in the next sector, so a read past the file's end would return either the
///     zeros that pad BIG's last sector or NEXT's bytes.
/// </remarks>
public sealed class DiscImageFileStreamTests : IDisposable
{
    private const int Sector = 2048;
    private const int BigLength = 5000;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"disc-window-{Guid.NewGuid():N}");

    public DiscImageFileStreamTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     ⚑ The window reads what the extraction writes: reads that start at 0, 1, the last byte of a sector, the first of
    ///     the next, and the file's last byte, reads that straddle one and two sector boundaries, and the whole file, each
    ///     against the slice of <c>Extract</c>'s bytes (themselves checked against the written pattern first, so the oracle
    ///     is the file, not the code under test).
    /// </summary>
    /// <param name="offset">Where the read starts.</param>
    /// <param name="count">How many bytes it reads.</param>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 10)]
    [InlineData(2047, 1)]
    [InlineData(2047, 2)]
    [InlineData(2048, 2048)]
    [InlineData(2040, 20)]
    [InlineData(100, 4096)]
    [InlineData(4999, 1)]
    [InlineData(0, BigLength)]
    public void TheWindowReadsTheBytesTheExtractionWrites(int offset, int count)
    {
        using var reader = ArchiveReader.Open(WriteIso());
        var entry = reader.FindEntry("DATA/BIG.BIN");
        Assert.NotNull(entry);
        var extracted = reader.Extract(entry);
        Assert.Equal(Pattern(BigLength), extracted);

        using var stream = reader.Backend.OpenRead(entry);

        Assert.IsType<DiscImageFileStream>(stream);
        Assert.Equal(BigLength, stream.Length);
        Assert.True(stream.CanRead && stream.CanSeek);
        Assert.False(stream.CanWrite);
        stream.Position = offset;
        var read = new byte[count];
        stream.ReadExactly(read);
        Assert.Equal(extracted.AsSpan(offset, count).ToArray(), read);
        Assert.Equal(offset + count, stream.Position);
    }

    /// <summary>
    ///     A read stops at the file's size, never returning the zeros that pad its last sector or the next file's bytes; a
    ///     seek past the end reads nothing; a seek before the start and a negative position are refused.
    /// </summary>
    [Fact]
    public void AReadStopsAtTheFilesEnd()
    {
        using var reader = ArchiveReader.Open(WriteIso());
        var entry = reader.FindEntry("DATA/BIG.BIN");
        Assert.NotNull(entry);
        using var stream = reader.Backend.OpenRead(entry);
        var buffer = new byte[64];

        stream.Position = BigLength - 10;
        Assert.Equal(10, stream.Read(buffer, 0, buffer.Length));
        Assert.Equal(Pattern(BigLength).AsSpan(BigLength - 10).ToArray(), buffer.AsSpan(0, 10).ToArray());
        Assert.Equal(0, stream.Read(buffer, 0, buffer.Length));

        Assert.Equal(BigLength - 1, stream.Seek(-1, SeekOrigin.End));
        Assert.Equal(1, stream.Read(buffer));
        Assert.Equal(BigLength + 100, stream.Seek(100, SeekOrigin.End));
        Assert.Equal(0, stream.Read(buffer));
        Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
        Assert.Throws<ArgumentOutOfRangeException>(() => { stream.Position = -1; });
        Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
    }

    /// <summary>
    ///     A copy through the window (many reads, each of the copy's own buffer size) is the extraction; an empty file is
    ///     an empty window.
    /// </summary>
    [Fact]
    public void ACopyThroughTheWindowIsTheExtraction()
    {
        using var reader = ArchiveReader.Open(WriteIso());
        var big = reader.FindEntry("DATA/BIG.BIN");
        var next = reader.FindEntry("NEXT.BIN");
        var empty = reader.FindEntry("EMPTY.BIN");
        Assert.NotNull(big);
        Assert.NotNull(next);
        Assert.NotNull(empty);

        Assert.Equal(reader.Extract(big), CopyOf(reader, big));
        Assert.Equal(Enumerable.Repeat((byte)0xEE, 100).ToArray(), CopyOf(reader, next));
        using var nothing = reader.Backend.OpenRead(empty);
        Assert.Equal(0, nothing.Length);
        Assert.Equal(0, nothing.Read(new byte[16]));
    }

    /// <summary>
    ///     Windows over one image are independent and do not own it: a disposed window refuses to read while a second
    ///     window over the same file still reads, until the reader (which closes the image) is disposed.
    /// </summary>
    [Fact]
    public void AWindowDoesNotOwnTheImage()
    {
        Stream survivor;
        using (var reader = ArchiveReader.Open(WriteIso()))
        {
            var entry = reader.FindEntry("DATA/BIG.BIN");
            Assert.NotNull(entry);
            var closed = reader.Backend.OpenRead(entry);
            using (closed)
            {
                Assert.True(closed.CanRead);
            }

            Assert.Throws<ObjectDisposedException>(() => closed.ReadByte());
            Assert.False(closed.CanRead);
            survivor = reader.Backend.OpenRead(entry);
            survivor.Position = Sector;
            Assert.Equal((int)Pattern(BigLength)[Sector], survivor.ReadByte());
        }

        using (survivor)
        {
            Assert.ThrowsAny<ObjectDisposedException>(() => survivor.ReadByte());
        }
    }

    /// <summary>
    ///     A raw-sector image (the same volume as 2,352-byte Mode 1 sectors in a <c>.bin</c>) has no window: its file is
    ///     handed over whole, because the extraction rereads a file as 2,336-byte sectors when any of its sectors is Form2.
    ///     The bytes are still the extraction's.
    /// </summary>
    [Fact]
    public void ARawSectorImageHandsTheFileOverWhole()
    {
        var bin = Path.Combine(_dir, "disc.bin");
        File.WriteAllBytes(bin, ToRawMode1(BosLevelSceneDiscFixture.Build(Files())));
        using var reader = ArchiveReader.Open(bin);
        Assert.Equal("CD image (raw BIN)", reader.FormatName);
        var entry = reader.FindEntry("DATA/BIG.BIN");
        Assert.NotNull(entry);

        using var stream = reader.Backend.OpenRead(entry);

        Assert.IsNotType<DiscImageFileStream>(stream);
        Assert.Equal(Pattern(BigLength), CopyOf(reader, entry));
    }

    /// <summary>
    ///     The seam's default, for a backend with no window (a zip): the entry extracted whole, the same bytes, positioned
    ///     at its start and seekable.
    /// </summary>
    [Fact]
    public void ABackendWithoutAWindowHandsTheEntryOverWhole()
    {
        var zip = Path.Combine(_dir, "pack.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            var created = archive.CreateEntry("DATA/BIG.BIN", CompressionLevel.Optimal);
            using var content = created.Open();
            content.Write(Pattern(BigLength));
        }

        using var reader = ArchiveReader.Open(zip);
        var entry = reader.FindEntry("DATA/BIG.BIN");
        Assert.NotNull(entry);

        using var stream = reader.Backend.OpenRead(entry);

        Assert.IsType<MemoryStream>(stream);
        Assert.Equal(0, stream.Position);
        Assert.True(stream.CanSeek);
        Assert.Equal(Pattern(BigLength), CopyOf(reader, entry));
    }

    /// <summary>A byte of a file: a function of its offset and of its sector, so a wrong sector or offset shows.</summary>
    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 31) ^ (i / Sector * 0x55) ^ 0x5A);
        }

        return bytes;
    }

    private static Dictionary<string, byte[]> Files()
    {
        return new Dictionary<string, byte[]>
        {
            ["DATA/BIG.BIN"] = Pattern(BigLength),
            ["NEXT.BIN"] = Enumerable.Repeat((byte)0xEE, 100).ToArray(),
            ["EMPTY.BIN"] = []
        };
    }

    private static byte[] CopyOf(ArchiveHandle reader, ArchiveEntry entry)
    {
        using var stream = reader.Backend.OpenRead(entry);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The logical image as raw 2,352-byte Mode 1 sectors: sync, the mode byte at +15, the data at +16.</summary>
    private static byte[] ToRawMode1(byte[] logical)
    {
        var sectors = logical.Length / Sector;
        var raw = new byte[sectors * 2352];
        byte[] sync = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];
        for (var i = 0; i < sectors; i++)
        {
            var at = i * 2352;
            sync.CopyTo(raw, at);
            raw[at + 15] = 1;
            logical.AsSpan(i * Sector, Sector).CopyTo(raw.AsSpan(at + 16));
        }

        return raw;
    }

    private string WriteIso()
    {
        var path = Path.Combine(_dir, $"disc-{Guid.NewGuid():N}.iso");
        File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(Files()));
        return path;
    }
}
