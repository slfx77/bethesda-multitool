using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.AssetBrowse;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Synthetic vectors for the <c>.CLP</c> archive backend (BoS level plan, slice S8): the probe chain claims a clump by
///     its magic and table CRC, entries are named by known asset name or <c>#XXXXXXXX</c> (a repeated tag taking
///     <c>~1</c>), extraction returns the section bytes, and the model workflow and the asset tree treat a <c>.clp</c> as
///     an archive. Clumps come from <see cref="BosClumpFixture" />, which computes the CRC independently of the reader.
/// </summary>
public sealed class BosClumpBackendTests : IDisposable
{
    private const uint UnknownTag = 0x2DB0C18B;
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-bos-clump-" + Guid.NewGuid().ToString("N"));

    public BosClumpBackendTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void Open_ListsKnownNamesTagNamesAndARepeatedTagAndExtractsEverySection()
    {
        var known = BosAssetHash.Compute("bar.tex");
        var sound = BosAssetHash.Compute("/final_assets/sound/fs_jump.vag");
        var path = Write("BAR.CLP", BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
        [
            new BosClumpFixture.Entry(known, Bytes(300, 1)),
            new BosClumpFixture.Entry(UnknownTag, Bytes(40, 2)),
            new BosClumpFixture.Entry(sound, Bytes(10, 3)),
            new BosClumpFixture.Entry(UnknownTag, Bytes(40, 4))
        ]));

        Assert.True(BosClumpBackend.TryProbe(path));
        using var reader = ArchiveReader.Open(path);
        Assert.Equal("CLP (Brotherhood of Steel clump)", reader.FormatName);
        Assert.Equal(4, reader.TotalFiles);

        var entries = reader.ListFiles();
        Assert.Equal(["bar.tex", "#2DB0C18B", "final_assets/sound/fs_jump.vag", "#2DB0C18B~1"],
            entries.Select(static entry => entry.FullPath));
        Assert.Equal(("final_assets/sound", "fs_jump.vag", ".vag"), (entries[2].FolderPath, entries[2].Name,
            entries[2].Extension));
        Assert.Equal(string.Empty, entries[1].Extension);
        Assert.All(entries, static entry => Assert.False(entry.Compressed));

        // Extraction returns exactly the section's bytes, the second of a repeated tag included.
        Assert.Equal(Bytes(300, 1), reader.Extract(entries[0]));
        Assert.Equal(Bytes(40, 4), reader.Extract(entries[3]));
        Assert.Equal(Bytes(10, 3), reader.ReadFile("final_assets/sound/fs_jump.vag"));
        Assert.Equal(Bytes(40, 2), reader.ReadFile("#2DB0C18B"));
    }

    [Fact]
    public void TryProbe_RefusesATableWhoseCrcIsNotTheHeaders()
    {
        // ⛔ The rival reading of +12, the hash of the clump's own path: the magic and the layout are intact, the CRC is
        // not, and the backend does not claim the file.
        var path = Write("BAD.CLP", BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
            [new BosClumpFixture.Entry(UnknownTag, Bytes(64, 5))], crcOfPathInstead: true));
        Assert.False(BosClumpBackend.TryProbe(path));
        Assert.False(BethesdaModelWorkflow.IsArchive(path));

        var good = Write("GOOD.CLP", BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
            [new BosClumpFixture.Entry(UnknownTag, Bytes(64, 5))]));
        Assert.True(BosClumpBackend.TryProbe(good));
        Assert.True(BethesdaModelWorkflow.IsArchive(good));
    }

    [Fact]
    public void IsArchive_TakesAClpByContentAndTheArchiveKindsNameIt()
    {
        var empty = Write("movies.clp", []);
        Assert.False(BethesdaModelWorkflow.IsArchive(empty));
        Assert.False(BethesdaModelWorkflow.IsArchive(Path.Combine(_directory, "missing.clp")));
        Assert.Contains(".clp", BethesdaModelWorkflow.ArchiveKinds, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BAR.CLP", AssetNodeKind.Archive)]
    [InlineData("global.clp", AssetNodeKind.Archive)]
    [InlineData("BAR.CLX", AssetNodeKind.Raw)]
    public void AssetTree_ClassifiesAClpAsAnArchive(string fileName, AssetNodeKind expected)
    {
        using var fs = new FakeGameFileSystem((fileName, 1));

        var leaf = Assert.Single(AssetTreeBuilder.Build(fs, "root").Children);

        Assert.Equal(expected, leaf.Kind);
    }

    [Fact]
    public void EntryName_DropsTheLeadingSlashOfAKnownPathAndFallsBackToTheTag()
    {
        Assert.Equal("final_assets/armor/nadiateslaarmorhelmet.vif",
            BosClumpBackend.EntryName(BosAssetHash.Compute("/final_assets/armor/nadiateslaarmorhelmet.vif")));
        Assert.Equal("#00000001", BosClumpBackend.EntryName(1));
        Assert.Equal("#2DB0C18B", BosClumpBackend.TagName(UnknownTag));
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Bytes(int length, byte seed)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(seed * 31 + i);
        }

        return bytes;
    }
}
