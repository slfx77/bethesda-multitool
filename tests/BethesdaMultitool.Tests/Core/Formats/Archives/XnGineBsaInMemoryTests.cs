using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     An XnGine BSA held in memory (the Daggerfall 1.0 CD's ARCH3D.BSA and DAGGER.SND, decoded out of PACKED.DAT)
///     parses and reads exactly as the same bytes on disk: <see cref="XnGineBsaParser.TryParse" /> applies the path
///     probe's exact-tiling gate, and <see cref="ArchiveReader.TryOpenInMemory" /> lists (repeated ids under their D6
///     names) and extracts what <see cref="ArchiveReader.Open" /> does. The control that the Arena family is not
///     shadowed is <see cref="ArenaBsaInMemoryTests" />, unchanged.
/// </summary>
public sealed class XnGineBsaInMemoryTests : IDisposable
{
    private static readonly string[] ListedNames = ["451", "5090", "5090~1"];

    private static readonly byte[] SecondRecordOf5090 = [5, 6];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-xngine-bsa-memory-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     The directory parsed from memory is the one parsed from the file: ids, offsets, sizes and flags; the name is
    ///     what the caller gave. 4 header bytes + 6 payload bytes + 3 x 8 directory bytes = 34 bytes.
    /// </summary>
    [Fact]
    public void TryParse_ReadsTheDirectoryParseReadsFromAFile()
    {
        var bytes = Archive();
        Assert.Equal(34, bytes.Length);
        var path = Write("ARCH3D.BSA", bytes);

        var fromFile = XnGineBsaParser.Parse(path);
        var fromMemory = XnGineBsaParser.TryParse(bytes, "ARCH3D.BSA");

        Assert.NotNull(fromMemory);
        Assert.Equal(fromFile.Entries, fromMemory.Entries);
        Assert.Equal("ARCH3D.BSA", fromMemory.FilePath);
        Assert.True(fromMemory.IsNumbered);
    }

    /// <summary>
    ///     The in-memory reader lists and extracts what the reader over the file does, entry for entry, the later
    ///     record of the repeated id 5090 under its D6 name. Near miss: an in-memory backend that ignored the D6 names,
    ///     or that read from offset 0 instead of the record's own offset (5090~1 would then read the header's bytes).
    /// </summary>
    [Fact]
    public void TryOpenInMemory_ListsAndExtractsAsTheFileReaderDoes()
    {
        var bytes = Archive();
        var path = Write("ARCH3D.BSA", bytes);

        using var fromFile = ArchiveReader.Open(path);
        using var fromMemory = ArchiveReader.TryOpenInMemory(bytes, "ARCH3D.BSA");

        Assert.NotNull(fromMemory);
        Assert.Equal("BSA (XnGine, numbered)", fromMemory.FormatName);
        Assert.Equal(fromFile.FormatName, fromMemory.FormatName);
        Assert.Equal(ListedNames, fromMemory.ListFiles().Select(static entry => entry.FullPath));
        foreach (var entry in fromMemory.ListFiles())
        {
            Assert.Equal(fromFile.ReadFile(entry.FullPath), fromMemory.Extract(entry));
        }

        Assert.Equal(SecondRecordOf5090, fromMemory.ReadFile("5090~1"));
    }

    /// <summary>
    ///     What the path probe refuses, memory refuses: one byte more, or one byte less, than the directory tiles.
    /// </summary>
    [Fact]
    public void TryParse_RefusesWhatTheProbeRefuses()
    {
        var good = Archive();

        Assert.Null(XnGineBsaParser.TryParse([.. good, 0], "padded"));
        Assert.Null(XnGineBsaParser.TryParse(good[..^1], "truncated"));
        Assert.Null(ArchiveReader.TryOpenInMemory(good[..^1], "truncated"));
    }

    private static byte[] Archive()
    {
        return DaggerfallSoundFileTests.Archive((451, [1, 2, 3]), (5090, [4]), (5090, [5, 6]));
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
