using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     An Arena BSA held in memory (the GLOBAL.BSA at the root of the Arena CD's image, read out of it) parses and reads
///     exactly as the same bytes on disk: <see cref="ArenaBsaParser.TryParse" /> applies the path probe's exact-tiling gate,
///     and <see cref="ArchiveReader.TryOpenInMemory" /> lists and extracts what <see cref="ArchiveReader.Open" /> does.
/// </summary>
public sealed class ArenaBsaInMemoryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-arena-bsa-memory-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The directory parsed from memory is the one parsed from the file: names, offsets, sizes and flags.</summary>
    [Fact]
    public void TryParse_ReadsTheDirectoryParseReadsFromAFile()
    {
        var bytes = Archive();
        var path = Write("GLOBAL.BSA", bytes);

        var fromFile = ArenaBsaParser.Parse(path);
        var fromMemory = ArenaBsaParser.TryParse(bytes, "GLOBAL.BSA");

        Assert.NotNull(fromMemory);
        Assert.Equal(fromFile.Entries, fromMemory.Entries);
        Assert.Same(bytes, fromMemory.Data);
        Assert.Null(fromFile.Data);
        Assert.Equal("GLOBAL.BSA", fromMemory.FilePath);
    }

    /// <summary>The in-memory reader lists and extracts what the reader over the file does, entry for entry.</summary>
    [Fact]
    public void TryOpenInMemory_ListsAndExtractsAsTheFileReaderDoes()
    {
        var bytes = Archive();
        var path = Write("GLOBAL.BSA", bytes);

        using var fromFile = ArchiveReader.Open(path);
        using var fromMemory = ArchiveReader.TryOpenInMemory(bytes, "GLOBAL.BSA");

        Assert.NotNull(fromMemory);
        Assert.Equal(fromFile.FormatName, fromMemory.FormatName);
        Assert.Equal(fromFile.ListFiles().Select(static entry => (entry.FullPath, entry.Offset, entry.Size)),
            fromMemory.ListFiles().Select(static entry => (entry.FullPath, entry.Offset, entry.Size)));
        foreach (var entry in fromMemory.ListFiles())
        {
            Assert.Equal(fromFile.ReadFile(entry.FullPath), fromMemory.Extract(entry));
        }

        Assert.Equal("second payload"u8.ToArray(), fromMemory.ReadFile("B.IMG"));
    }

    /// <summary>
    ///     What the path probe refuses, memory refuses: one byte more or less than the directory tiles, and no entries.
    ///     An entry whose size field exceeds what an entry can hold tiles nothing, from memory or from a file (the probe
    ///     returns false instead of overflowing), and no other family claims bytes in memory.
    /// </summary>
    [Fact]
    public void TryParse_RefusesWhatTheProbeRefuses()
    {
        var good = Archive();
        var oversized = new byte[2 + 18];
        BinaryPrimitives.WriteUInt16LittleEndian(oversized, 1);
        Encoding.ASCII.GetBytes("HUGE.IMG").CopyTo(oversized, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(oversized.AsSpan(2 + 14), 0x8000_0000);

        Assert.Null(ArenaBsaParser.TryParse([.. good, 0], "padded"));
        Assert.Null(ArenaBsaParser.TryParse(good[..^1], "truncated"));
        Assert.Null(ArenaBsaParser.TryParse(new byte[2 + 18], "empty"));
        Assert.Null(ArenaBsaParser.TryParse(oversized, "oversized"));
        Assert.False(ArenaBsaParser.TryProbe(Write("OVERSIZED.BSA", oversized)));
        Assert.Null(ArchiveReader.TryOpenInMemory("BSA\0 not an Arena archive at all"u8.ToArray(), "gamebryo"));
    }

    private static byte[] Archive()
    {
        return ArenaSceneTestData.GlobalBsa(("A.INF", "first"u8.ToArray()), ("B.IMG", "second payload"u8.ToArray()),
            ("C.SET", [7, 8, 9]));
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
