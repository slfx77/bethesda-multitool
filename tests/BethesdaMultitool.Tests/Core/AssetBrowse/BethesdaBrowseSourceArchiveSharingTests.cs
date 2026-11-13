using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Bsa;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Checks Explore BA2 reuse without changing raw reads, precedence, or BSA naming freshness.</summary>
public sealed class BethesdaBrowseSourceArchiveSharingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("browse-shared-archives-").FullName;

    /// <summary>Removes synthetic inputs after every source and registry lease has been released.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Explore joins the viewer's existing reader and returns unchanged detached bytes.</summary>
    [Fact]
    public async Task DataDirectory_JoinsExistingBa2ReaderAndReadsRawBytes()
    {
        byte[] expected = [1, 3, 5, 7];
        var archive = WriteBa2("main.ba2", ("meshes\\test.nif", expected));
        var registry = new ArchiveHandleRegistry();
        using var viewer = registry.Acquire(archive);
        await using var source = Open(registry);

        Assert.Same(viewer.Reader, ArchiveLayer(source, archive).Reader);
        Assert.Equal(1, registry.OpenHandleCount);
        await using var stream = await source.OpenReadAsync(new AssetReference(source.Id, "meshes\\test.nif"),
            TestContext.Current.CancellationToken);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, TestContext.Current.CancellationToken);
        Assert.Equal(expected, bytes.ToArray());
    }

    /// <summary>Either consumer may close first; the other remains readable until the final release.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DataDirectory_RetainsReaderUntilBothConsumersRelease(bool sourceClosesFirst)
    {
        byte[] expected = [2, 4, 6];
        var archive = WriteBa2("main.ba2", ("meshes\\test.nif", expected));
        var registry = new ArchiveHandleRegistry();
        await using var source = Open(registry);
        using var viewer = registry.Acquire(archive);
        var reader = ArchiveLayer(source, archive).Reader;
        Assert.Same(reader, viewer.Reader);

        if (sourceClosesFirst)
        {
            await source.DisposeAsync();
            Assert.Equal(expected, viewer.Reader.ReadFile("meshes\\test.nif"));
            Assert.Equal(1, registry.OpenHandleCount);
            viewer.Dispose();
        }
        else
        {
            viewer.Dispose();
            Assert.Equal(expected, source.Session.FileSystem.TryReadAllBytes("meshes\\test.nif"));
            Assert.Equal(1, registry.OpenHandleCount);
            await source.DisposeAsync();
        }

        Assert.Equal(0, registry.OpenHandleCount);
        using var reopened = registry.Acquire(archive);
        Assert.NotSame(reader, reopened.Reader);
        Assert.Equal(expected, reopened.Reader.ReadFile("meshes\\test.nif"));
    }

    /// <summary>Loose files, alphabetical BSAs, then alphabetical BA2s retain their existing winners.</summary>
    [Fact]
    public async Task DataDirectory_PreservesPrecedenceAndPrivateBsaReaders()
    {
        var firstBsa = WriteBsa("aaa.bsa", ("meshes\\bsa.nif", [11]), ("meshes\\loose.nif", [12]));
        WriteBsa("zzz.bsa", ("meshes\\bsa.nif", [21]));
        var firstBa2 = WriteBa2("aaa.ba2", ("meshes\\bsa.nif", [31]), ("meshes\\ba2.nif", [32]),
            ("meshes\\loose.nif", [33]));
        WriteBa2("zzz.ba2", ("meshes\\ba2.nif", [41]));
        Directory.CreateDirectory(Path.Combine(_root, "meshes"));
        File.WriteAllBytes(Path.Combine(_root, "meshes", "loose.nif"), [51]);
        var registry = new ArchiveHandleRegistry();
        using var otherBsaConsumer = registry.Acquire(firstBsa);
        using var otherBa2Consumer = registry.Acquire(firstBa2);
        await using var source = Open(registry);

        Assert.NotSame(otherBsaConsumer.Reader, ArchiveLayer(source, firstBsa).Reader);
        Assert.Same(otherBa2Consumer.Reader, ArchiveLayer(source, firstBa2).Reader);
        Assert.Equal(new byte[] { 11 }, source.Session.FileSystem.TryReadAllBytes("meshes\\bsa.nif"));
        Assert.Equal(new byte[] { 32 }, source.Session.FileSystem.TryReadAllBytes("meshes\\ba2.nif"));
        Assert.Equal(new byte[] { 51 }, source.Session.FileSystem.TryReadAllBytes("meshes\\loose.nif"));
    }

    /// <summary>Nameless BSA readers reopen privately even with BA2 spelling and a retained older shared reader.</summary>
    [Theory]
    [InlineData("names.bsa")]
    [InlineData("names.ba2")]
    public async Task DataDirectory_KeepsNamelessArchiveReadersPrivateOnReopen(string archiveName)
    {
        const string entryPath = "meshes\\test.nif";
        byte[] expected = [61, 62, 63];
        var hash = Tes3BsaHash.Compute(entryPath);
        var archive = Path.Combine(_root, archiveName);
        File.WriteAllBytes(archive, MorrowindBsaParserTests.Nameless(
            [((uint)expected.Length, 0u)], [((uint)(hash >> 32), (uint)hash)], expected));
        var registry = new ArchiveHandleRegistry();
        using var retained = registry.Acquire(archive);
        await using var original = Open(registry);
        var originalReader = ArchiveLayer(original, archive).Reader;
        Assert.True(originalReader.Bsa!.Header.IsNameless);
        Assert.NotSame(retained.Reader, originalReader);

        File.WriteAllText(Path.Combine(_root, "Morrowind.ini"), "[General]\nAlways Run=1\n");
        await using var replacement = Open(registry);
        var replacementReader = ArchiveLayer(replacement, archive).Reader;
        Assert.NotSame(retained.Reader, replacementReader);
        Assert.NotSame(originalReader, replacementReader);
        Assert.Equal(expected, replacementReader.ReadFile(entryPath));
        Assert.Equal(expected, originalReader.ReadFile(entryPath));
        Assert.Equal(1, registry.OpenHandleCount);
    }

    /// <summary>A caller's existing general registry still owns non-BA2 layers when a BA2 override is supplied.</summary>
    [Fact]
    public void OpenDataFolder_PreservesGeneralRegistryAlongsideBa2Override()
    {
        var bsa = WriteBsa("main.bsa", ("meshes\\bsa.nif", [71]));
        var ba2 = WriteBa2("main.ba2", ("meshes\\ba2.nif", [72]));
        var generalRegistry = new ArchiveHandleRegistry();
        var ba2Registry = new ArchiveHandleRegistry();
        using var generalLease = generalRegistry.Acquire(bsa);
        using var ba2Lease = ba2Registry.Acquire(ba2);
        using var filesystem = GameFileSystem.OpenDataFolder(_root, registry: generalRegistry, ba2Registry: ba2Registry);

        Assert.Same(generalLease.Reader, filesystem.Layers.OfType<ArchiveFileSystem>().Single(a => a.Label == bsa).Reader);
        Assert.Same(ba2Lease.Reader, filesystem.Layers.OfType<ArchiveFileSystem>().Single(a => a.Label == ba2).Reader);
        Assert.Equal(1, generalRegistry.OpenHandleCount);
        Assert.Equal(1, ba2Registry.OpenHandleCount);
    }

    /// <summary>Replacing a source rechecks BA2 identity while the previous opening's reader remains usable.</summary>
    [Fact]
    public async Task DataDirectory_RechecksArchiveIdentityOnSourceReplacement()
    {
        byte[] expected = [81, 82];
        var archive = WriteBa2("main.ba2", ("meshes\\test.nif", expected));
        var registry = new ArchiveHandleRegistry();
        await using var original = Open(registry);
        var originalReader = ArchiveLayer(original, archive).Reader;
        File.SetLastWriteTimeUtc(archive, File.GetLastWriteTimeUtc(archive).AddHours(1));
        await using var replacement = Open(registry);
        var replacementReader = ArchiveLayer(replacement, archive).Reader;

        Assert.NotEqual(original.Id, replacement.Id);
        Assert.NotSame(originalReader, replacementReader);
        Assert.Equal(expected, originalReader.ReadFile("meshes\\test.nif"));
        Assert.Equal(expected, replacementReader.ReadFile("meshes\\test.nif"));
        await original.DisposeAsync();
        Assert.Equal(expected, replacementReader.ReadFile("meshes\\test.nif"));
    }

    private BethesdaBrowseSource Open(ArchiveHandleRegistry registry) => BethesdaBrowseSource.Open(
        new ExploreSourcePlan(_root, _root, ExploreAssetSourceKind.DataDirectory, null, AnalysisFileType.Unknown, []),
        cancellationToken: TestContext.Current.CancellationToken, ba2Registry: registry);

    private static ArchiveFileSystem ArchiveLayer(BethesdaBrowseSource source, string archive) =>
        Assert.IsType<LayeredGameFileSystem>(source.Session.FileSystem).Layers.OfType<ArchiveFileSystem>()
            .Single(layer => layer.Label == archive);

    private string WriteBa2(string name, params (string Name, byte[] Data)[] entries)
    {
        var path = Path.Combine(_root, name);
        ObjectLodTestFixtures.WriteGeneralArchive(path, entries);
        return path;
    }

    private string WriteBsa(string name, params (string Path, byte[] Data)[] entries)
    {
        var path = Path.Combine(_root, name);
        using var writer = new BsaWriter(false, embedFileNames: false);
        foreach (var (entryPath, data) in entries)
        {
            writer.AddFile(entryPath, data);
        }
        writer.Write(path);
        return path;
    }
}
