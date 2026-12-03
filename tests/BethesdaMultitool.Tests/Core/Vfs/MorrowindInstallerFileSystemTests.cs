using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

public sealed class MorrowindInstallerFileSystemTests
{
    private static readonly byte[] LooseTexture = [9, 8];

    [Fact]
    public async Task OrdinaryBrowseReadsNestedMeshAndTextureWithoutChangingRawArchivePaths()
    {
        using var fixture = new MorrowindInstallerFixture();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(
                ("meshes/actor.nif", [1, 2, 3]), ("textures/actor.dds", [4, 5]))),
            ("setup.dll", [8]));
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path));
        var entries = new List<AssetEntry>();
        await foreach (var entry in source.EnumerateAsync(cancellationToken: TestContext.Current.CancellationToken))
        {
            entries.Add(entry);
        }
        Assert.Contains(entries, entry => entry.Reference.Path == "meshes/actor.nif");
        Assert.DoesNotContain(entries, entry => entry.Reference.Path.Contains("setup", StringComparison.Ordinal));
        using var stream = await source.OpenReadAsync(new AssetReference(source.Id, "TEXTURES/actor.dds"),
            TestContext.Current.CancellationToken);
        var bytes = new byte[2];
        stream.ReadExactly(bytes);
        Assert.Equal(new byte[] { 4, 5 }, bytes);
        using var raw = ArchiveReader.Open(path);
        Assert.NotNull(raw.FindEntry("Data Files/Morrowind.bsa"));
        Assert.NotNull(raw.FindEntry("setup.dll"));
        Assert.Null(raw.FindEntry("meshes/actor.nif"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LooseFilesAndAlphabeticalArchivesKeepOrdinaryPrecedenceAndProvenance(bool selectedPlugin)
    {
        using var fixture = new MorrowindInstallerFixture();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Tribunal.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [3]), ("textures/b.dds", [4]))),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [1]), ("textures/b.dds", [2]))),
            ("Data Files/Textures/A.dds", LooseTexture));
        using var raw = ArchiveReader.Open(path);
        var descriptor = Assert.IsType<InstallShieldSetFile>(raw.FindEntry("Data Files/Textures/A.dds")!.Record);
        Assert.True(descriptor.StoredSize > LooseTexture.Length);
        using var files = selectedPlugin
            ? Assert.Single(InstallerPluginSource.Discover(path)).OpenAssets()
            : GameFileSystem.OpenArchive(path);
        Assert.Null(files.TryReadAllBytesBounded("textures/a.dds", LooseTexture.Length - 1));
        Assert.Null(files.TryReadAllBytesBounded("textures/a.dds", LooseTexture.Length));
        Assert.Null(files.TryReadAllBytesBounded("textures/a.dds", descriptor.StoredSize - 1));
        var loose = Assert.IsType<GameFileReadResult>(
            files.TryReadAllBytesBounded("textures/a.dds", descriptor.StoredSize));
        Assert.Equal(LooseTexture, loose.Data);
        Assert.Equal(path, loose.Entry.Source);
        Assert.Equal(@"Textures\A.dds", loose.Entry.Path);
        Assert.Equal(loose.Entry, files.TryStat("TEXTURES/a.dds"));
        Assert.Contains(loose.Entry, files.EnumerateFiles("textures/"));
        var read = Assert.IsType<GameFileReadResult>(files.TryReadAllBytesBounded("textures/b.dds", 1));
        Assert.Equal(new byte[] { 2 }, read.Data);
        Assert.EndsWith("!Data Files/Morrowind.bsa", read.Entry.Source, StringComparison.Ordinal);
        Assert.Equal(2, files.EnumerateFiles("textures/").Count());
        Assert.True(files.EnumerateFilesBounded("textures/", 1).IsTruncated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompleteOrNonTes3InstallerKeepsItsRawView(bool invalidMaster)
    {
        using var fixture = new MorrowindInstallerFixture();
        var entries = new List<(string, byte[])> { ("Data Files/Morrowind.esm", invalidMaster ? "TES4"u8.ToArray() : "TES3"u8.ToArray()) };
        if (invalidMaster) { entries.Add(("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive())); }
        using var files = GameFileSystem.OpenArchive(fixture.Write(entries.ToArray()));
        Assert.IsType<ArchiveFileSystem>(files);
        Assert.True(files.Exists("Data Files/Morrowind.esm"));
    }

    [Fact]
    public void UnreadableMasterStillAllowsBrowsingOtherCabinetEntries()
    {
        using var fixture = new MorrowindInstallerFixture();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive()), ("setup.dll", [8]));
        using (var volume = File.OpenWrite(Path.ChangeExtension(path, ".cab")))
        {
            volume.Position = 0x200; // First compressed chunk's length in this cabinet fixture.
            volume.Write([0, 0]);
        }
        using var files = GameFileSystem.OpenArchive(path);
        Assert.IsType<ArchiveFileSystem>(files);
        Assert.Equal(new byte[] { 8 }, files.TryReadAllBytes("setup.dll"));
    }

    [Fact]
    public void MalformedNestedPayloadIsRefusedAndLaterArchiveCanSupplyItsOwnCopy()
    {
        using var fixture = new MorrowindInstallerFixture();
        var broken = MorrowindInstallerFixture.Archive(("textures/a.dds", new byte[] { 1 }));
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(16), uint.MaxValue);
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", broken),
            ("Data Files/Tribunal.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [2]))));
        using var files = GameFileSystem.OpenArchive(path);
        var read = Assert.IsType<GameFileReadResult>(files.TryReadAllBytesBounded("textures/a.dds", 1));
        Assert.Equal(new byte[] { 2 }, read.Data);
        Assert.EndsWith("!Data Files/Tribunal.bsa", read.Entry.Source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IndependentChunkReadersPreserveCrossChunkBytesAndBudget()
    {
        using var fixture = new MorrowindInstallerFixture();
        var expected = Enumerable.Range(0, 100_000).Select(value => (byte)(value % 251)).ToArray();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("meshes/large.nif", expected))));
        using var files = GameFileSystem.OpenArchive(path);
        Assert.Null(files.TryReadAllBytesBounded("meshes/large.nif", expected.Length - 1));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            Assert.Equal(expected, files.TryReadAllBytes("meshes/large.nif")), TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void DisposingOneViewDoesNotRetireAnotherViewsSharedCabinet()
    {
        using var fixture = new MorrowindInstallerFixture();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [1, 2]))));
        var registry = new ArchiveHandleRegistry();
        using var first = GameFileSystem.OpenArchive(path, registry);
        using var second = GameFileSystem.OpenArchive(path, registry);
        Assert.Equal(new byte[] { 1, 2 }, first.TryReadAllBytes("textures/a.dds"));
        first.Dispose();
        Assert.Equal(new byte[] { 1, 2 }, second.TryReadAllBytes("textures/a.dds"));
    }

    [Fact]
    public void RetirementClosesLazyAdmissionAndReleasesTheOriginalVolume()
    {
        using var fixture = new MorrowindInstallerFixture();
        var path = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/a.dds", [1]))));
        using var files = GameFileSystem.OpenArchive(path);
        files.Dispose();
        Assert.Throws<ObjectDisposedException>(() => files.TryReadAllBytes("textures/a.dds"));
        Assert.Throws<ObjectDisposedException>(() => files.EnumerateFiles().ToList());
        using var exclusive = File.Open(Path.ChangeExtension(path, ".cab"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.Length > 0);
    }
}
