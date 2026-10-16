using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Real preview entry point: one selected decode, source metadata, bounded discovery and cancellation.</summary>
public sealed class ArenaPalettePreviewTests : IDisposable
{
    private static readonly string[] ExpectedPaletteChoices = ["PAL.COL", "HIGHROCK.IMG", "LOGBOOK.IMG"];
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-preview-palette-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);
    private void Write(string name, byte[] data) => File.WriteAllBytes(Path.Combine(_root, name), data);
    private AssetBrowseSession Open() => AssetBrowseSession.OpenFolder(_root);
    private static AssetNode Node(AssetBrowseSession session) =>
        Assert.Single(session.Root.Children, node => node.Name == "STAFDUNG.CIF");

    private void CreateFiles()
    {
        Write("STAFDUNG.CIF", ArenaPaletteFixture.Cif(8));
        Write("PAL.COL", ArenaPaletteFixture.Col(255));
        Write("HIGHROCK.IMG", ArenaPaletteFixture.Image(blue6: 63, embedded: true));
        Write("LOGBOOK.IMG", ArenaPaletteFixture.Image(green6: 63, embedded: true));
    }

    [Fact]
    public void SelectedPreview_ChangesAllFramesAndReportsActualSources_WithoutChangingAutomatic()
    {
        CreateFiles();
        using var session = Open();
        var node = Node(session);
        var automatic = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
        var selected = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken, "LOGBOOK.IMG");
        Assert.NotNull(automatic);
        Assert.NotNull(selected);
        Assert.Equal(ExpectedPaletteChoices, selected.PaletteChoices);
        Assert.Equal(8, selected.Frames.Count);
        Assert.Equal("HIGHROCK.IMG", automatic.PaletteSources![0]);
        Assert.Equal("PAL.COL", automatic.PaletteSources[1]);
        Assert.All(selected.PaletteSources!, source => Assert.Equal("LOGBOOK.IMG", source));
        Assert.All(selected.Frames, frame => Assert.Equal(new byte[] { 0, 255, 0, 255 }, frame.Rgba.AsSpan(4, 4).ToArray()));
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, automatic.Frames[0].Rgba.AsSpan(4, 4).ToArray());
        var gallery = AssetImageDecoding.TryDecodeFrames(session, node);
        Assert.NotNull(gallery);
        Assert.Equal(automatic.Frames[0].Rgba, gallery[0].Rgba);
    }

    [Fact]
    public void OptionalOversizedPalette_IsNotOffered_AndExplicitChoiceFails()
    {
        CreateFiles();
        // Valid header/palette followed by oversized trailing bytes: without pre-read admission
        // the palette would be accepted. No large allocation is needed to discriminate the cap.
        var oversized = new byte[AssetImageDecoding.MaximumArenaPaletteSourceBytes + 1];
        ArenaPaletteFixture.Image(green6: 63, embedded: true).CopyTo(oversized, 0);
        Write("LOGBOOK.IMG", oversized);
        using var session = Open();
        var node = Node(session);
        var automatic = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
        Assert.NotNull(automatic);
        Assert.DoesNotContain("LOGBOOK.IMG", automatic.PaletteChoices!);
        Assert.Throws<FileNotFoundException>(() => AssetImagePreviewSource.TryLoad(session, node,
            TestContext.Current.CancellationToken, "LOGBOOK.IMG"));
    }

    [Fact]
    public void MissingExplicitPalette_IsAnErrorInsteadOfASilentDefault()
    {
        CreateFiles();
        using var session = Open();
        Assert.Throws<FileNotFoundException>(() => AssetImagePreviewSource.TryLoad(session, Node(session),
            TestContext.Current.CancellationToken, "MENU.IMG"));
    }

    [Fact]
    public void CancellationDuringPaletteDiscovery_PropagatesInsteadOfPublishingAResult()
    {
        CreateFiles();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var fileSystem = new CancelingFileSystem(new LooseFileSystem(_root), cancellation);
        using var session = new AssetBrowseSession(fileSystem, "fixture", _root, AssetTreeBuilder.Build(fileSystem, "fixture"));
        Assert.Throws<OperationCanceledException>(() => AssetImagePreviewSource.TryLoad(session, Node(session), cancellation.Token));
        Assert.True(fileSystem.PaletteReadWasBounded);
    }

    private sealed class CancelingFileSystem(IGameFileSystem inner, CancellationTokenSource cancellation) : IGameFileSystem
    {
        public bool PaletteReadWasBounded { get; private set; }
        public string Label => inner.Label;
        public bool Exists(string path) => inner.Exists(path);
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            var value = inner.TryReadAllBytesBounded(path, maximumBytes);
            if (path.Equals("LOGBOOK.IMG", StringComparison.OrdinalIgnoreCase))
            {
                PaletteReadWasBounded = maximumBytes == AssetImageDecoding.MaximumArenaPaletteSourceBytes;
                cancellation.Cancel();
            }

            return value;
        }
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) => inner.EnumerateFilesBounded(prefix, maximumEntries);
        public void Dispose() => inner.Dispose();
    }
}
