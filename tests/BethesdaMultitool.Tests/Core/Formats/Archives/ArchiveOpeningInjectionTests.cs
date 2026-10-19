using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>Exercises supplied archive capabilities and ownership without a production archive dispatcher.</summary>
public sealed class ArchiveOpeningInjectionTests
{
    [Fact]
    public void PapyrusUsesInjectedOpenerAndLeavesScriptPayloadLazy()
    {
        var script = "script-payload"u8.ToArray();
        var backend = new RecordingBackend("archive", [], script,
            Entry("scripts/Zeta.pex", script.Length), Entry("meshes/Ignore.nif", 0),
            Entry("scripts/Alpha.PEX", script.Length));
        var opener = new RecordingOpener(backend);

        using (var archive = PexArchiveReader.Open(opener, "injected-only.bsa"))
        {
            Assert.Equal("injected-only.bsa", Assert.Single(opener.Paths));
            Assert.Equal(0, backend.ExtractCalls);
            Assert.Collection(archive.Entries,
                entry => Assert.Equal("scripts/Alpha.PEX", entry.VirtualPath),
                entry => Assert.Equal("scripts/Zeta.pex", entry.VirtualPath));
            var entry = archive.Find("SCRIPTS/ALPHA.PEX");
            Assert.NotNull(entry);
            Assert.Equal(script, archive.Extract(entry));
            Assert.Equal(1, backend.ExtractCalls);
            Assert.Equal(0, backend.DisposeCalls);
        }

        Assert.Equal(1, backend.DisposeCalls);
        Assert.Equal(0, opener.MemoryCalls);
    }

    [Fact]
    public void PapyrusOversizeMetadataIsRefusedBeforeExtraction()
    {
        var backend = new RecordingBackend("archive", [], [],
            Entry("scripts/Large.pex", (long)PexParser.MaximumFileSize + 1));
        var opener = new RecordingOpener(backend);
        using var archive = PexArchiveReader.Open(opener, "injected-only.bsa");

        Assert.Throws<PexParseException>(() => archive.Extract(Assert.Single(archive.Entries)));
        Assert.Equal(0, backend.ExtractCalls);
    }

    [Fact]
    public void DaggerfallMissingRequiredEntryClosesInjectedArchive()
    {
        var backend = new RecordingBackend("archive", [], []);
        var opener = new RecordingOpener(backend);

        var exception = Assert.Throws<InvalidDataException>(() =>
            DaggerfallMapsFile.Open(opener, "injected-maps.bsa"));

        Assert.Contains("MAPNAMES.000", exception.Message, StringComparison.Ordinal);
        Assert.Equal("injected-maps.bsa", Assert.Single(opener.Paths));
        Assert.Equal(0, backend.ExtractCalls);
        Assert.Equal(1, backend.DisposeCalls);
    }

    [Fact]
    public void PspReadsWindowWithoutExtractionAndClosesItBeforeImage()
    {
        var events = new List<string>();
        var bytes = "window-payload"u8.ToArray();
        var pack = OblivionPspFixtures.Pack(("ENTRY", bytes));
        var backend = new RecordingBackend("image", events, pack,
            Entry(OblivionPspPackSource.InstallPath, pack.Length));
        var opener = new RecordingOpener(backend);
        var source = OblivionPspPackSource.TryOpenInImage(opener, "injected-only.iso");
        Assert.NotNull(source);

        using (source)
        {
            Assert.Equal(Path.GetFullPath("injected-only.iso"), Assert.Single(opener.Paths));
            Assert.Equal("ENTRY", Assert.Single(source.Archive.Entries).Name);
            var actual = new byte[bytes.Length];
            source.ReadAt(source.Archive.DataStart, actual);
            Assert.Equal(bytes, actual);
            Assert.Equal(1, backend.OpenReadCalls);
            Assert.Equal(0, backend.ExtractCalls);
            Assert.Empty(events);
        }

        source.Dispose();
        Assert.Collection(events,
            value => Assert.Equal("window", value),
            value => Assert.Equal("image", value));
        Assert.Equal(1, backend.DisposeCalls);
        Assert.Throws<ObjectDisposedException>(() => source.ReadAt(0, new byte[1]));
    }

    [Fact]
    public void PspMissingPackClosesImageWithoutOpeningStream()
    {
        var backend = new RecordingBackend("image", [], []);
        var opener = new RecordingOpener(backend);

        Assert.Null(OblivionPspPackSource.TryOpenInImage(opener, "injected-only.iso"));
        Assert.Equal(1, backend.DisposeCalls);
        Assert.Equal(0, backend.OpenReadCalls);
        Assert.Equal(0, backend.ExtractCalls);
    }

    [Fact]
    public void PspMalformedPackClosesStreamBeforeImage()
    {
        var events = new List<string>();
        var invalid = new byte[20];
        var backend = new RecordingBackend("image", events, invalid,
            Entry(OblivionPspPackSource.InstallPath, invalid.Length));
        var opener = new RecordingOpener(backend);

        Assert.Throws<InvalidDataException>(() =>
            OblivionPspPackSource.TryOpenInImage(opener, "injected-only.iso"));

        Assert.Equal(1, backend.OpenReadCalls);
        Assert.Equal(0, backend.ExtractCalls);
        Assert.Collection(events,
            value => Assert.Equal("window", value),
            value => Assert.Equal("image", value));
    }

    [Fact]
    public void ArenaImageAndEmbeddedArchiveUseSameInjectedOpener()
    {
        using var file = new ImageAnchor();
        var events = new List<string>();
        var embeddedBytes = "embedded-archive"u8.ToArray();
        var image = new RecordingBackend("image", events, embeddedBytes,
            Entry(ArenaLevelLibrary.GlobalArchiveName, embeddedBytes.Length));
        var embedded = new RecordingBackend("archive", events, []);
        var opener = new RecordingOpener(image, embedded);

        using (var library = ArenaLevelLibrary.Open(opener, file.Path))
        {
            Assert.True(library.IsImage);
            Assert.True(library.HasArchive);
            Assert.Equal(file.Path, Assert.Single(opener.Paths));
            Assert.Equal(1, opener.MemoryCalls);
            Assert.Equal(ArenaLevelLibrary.GlobalArchiveName, opener.MemoryName);
            Assert.Same(embeddedBytes, opener.MemoryBytes);
            Assert.Equal(1, image.ExtractCalls);
            Assert.Empty(events);
        }

        Assert.Collection(events,
            value => Assert.Equal("archive", value),
            value => Assert.Equal("image", value));
    }

    [Fact]
    public void ArenaOversizeEmbeddedArchiveIsRefusedBeforeReadOrMemoryOpen()
    {
        using var file = new ImageAnchor();
        var image = new RecordingBackend("image", [], [],
            Entry(ArenaLevelLibrary.GlobalArchiveName, ImageDataRoot.ArchiveAllowanceBytes + 1));
        var opener = new RecordingOpener(image);

        Assert.Throws<InvalidDataException>(() => ArenaLevelLibrary.Open(opener, file.Path));

        Assert.Equal(0, image.ExtractCalls);
        Assert.Equal(0, opener.MemoryCalls);
        Assert.Equal(1, image.DisposeCalls);
    }

    [Fact]
    public void ArenaUnclaimedEmbeddedArchiveClosesImage()
    {
        using var file = new ImageAnchor();
        var bytes = "unclaimed"u8.ToArray();
        var image = new RecordingBackend("image", [], bytes,
            Entry(ArenaLevelLibrary.GlobalArchiveName, bytes.Length));
        var opener = new RecordingOpener(image);

        Assert.Throws<InvalidDataException>(() => ArenaLevelLibrary.Open(opener, file.Path));

        Assert.Equal(1, opener.MemoryCalls);
        Assert.Same(bytes, opener.MemoryBytes);
        Assert.Equal(1, image.DisposeCalls);
    }

    private static ArchiveEntry Entry(string path, long size)
    {
        var separator = path.LastIndexOf('/');
        var name = path[(separator + 1)..];
        return new ArchiveEntry(path, separator < 0 ? string.Empty : path[..separator],
            name, Path.GetExtension(name), size, 0, false, new object());
    }

    private sealed class RecordingOpener(RecordingBackend physical, RecordingBackend? embedded = null)
        : IArchiveOpener
    {
        public List<string> Paths { get; } = [];
        public int MemoryCalls { get; private set; }
        public byte[]? MemoryBytes { get; private set; }
        public string? MemoryName { get; private set; }

        public ArchiveHandle Open(string path)
        {
            Paths.Add(path);
            return new ArchiveHandle(physical);
        }

        public ArchiveHandle? TryOpenInMemory(byte[] bytes, string name)
        {
            MemoryCalls++;
            MemoryBytes = bytes;
            MemoryName = name;
            return embedded is null ? null : new ArchiveHandle(embedded);
        }
    }

    private sealed class RecordingBackend(string label, List<string> events, byte[] payload,
        params ArchiveEntry[] entries) : IArchiveBackend
    {
        public string FormatName => "Injected";
        public string PlatformLabel => "Synthetic";
        public int TotalFiles => entries.Length;
        public int ExtractCalls { get; private set; }
        public int OpenReadCalls { get; private set; }
        public int DisposeCalls { get; private set; }

        public IReadOnlyList<ArchiveEntry> ListFiles() => entries;

        public byte[] Extract(ArchiveEntry entry)
        {
            Assert.Contains(entry, entries);
            ExtractCalls++;
            return payload;
        }

        public Stream OpenRead(ArchiveEntry entry)
        {
            Assert.Contains(entry, entries);
            OpenReadCalls++;
            return new RecordingStream(payload, events);
        }

        public void Dispose()
        {
            DisposeCalls++;
            events.Add(label);
        }
    }

    private sealed class RecordingStream(byte[] bytes, List<string> events) : MemoryStream(bytes, false)
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                events.Add("window");
            }

            base.Dispose(disposing);
        }
    }

    private sealed class ImageAnchor : IDisposable
    {
        public ImageAnchor()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"bmt-injected-image-{Guid.NewGuid():N}.iso");
            using var file = new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
