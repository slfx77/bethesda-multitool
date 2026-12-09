using System.Buffers.Binary;
using System.IO.Compression;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>Exercises real sprite export publication using disposable PNGs and ZIPs.</summary>
public sealed class SpriteRenderPreservationTests
{
    private static readonly byte[] Pixels = [31, 73, 149, 255];
    private static readonly byte[] OriginalPng = TruecolorPngEncoder.Encode(1, 1, Pixels, true);

    /// <summary>A loose PNG cannot be replaced by rendering it back into its own directory.</summary>
    /// <param name="dotSegment">Whether the output directory uses an equivalent dot-segment path.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SameInputPathIsRefusedWithoutChangingOriginal(bool dotSegment)
    {
        using var folder = new TemporaryFolder();
        var input = await WriteInputAsync(folder.Root);
        var output = dotSegment ? Path.Combine(folder.Root, ".") : folder.Root;

        await Assert.ThrowsAsync<IOException>(() => SpriteRenderPipeline.RenderAsync(input, null, output, null,
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(OriginalPng, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal([input], Directory.GetFiles(folder.Root));
    }

    /// <summary>Original raster names can coincide or resemble paths; ordinal PNG names preserve both images.</summary>
    [Fact]
    public async Task PspDictionaryUsesOrdinalsForDuplicateOrPathLikeNames()
    {
        using var folder = new TemporaryFolder();
        var input = Path.Combine(folder.Root, "world.txd");
        var output = Path.Combine(folder.Root, "pictures");
        var dictionary = OblivionPspFixtures.ClutDictionary(("../same", 0xC0306000U), ("../same", 0xF0403000U));
        await File.WriteAllBytesAsync(input, dictionary, TestContext.Current.CancellationToken);

        var result = await SpriteRenderPipeline.RenderAsync(input, null, output, null,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Collection(result.Frames,
            first => Assert.Equal(Path.Combine(output, "world_f00.png"), first.Path),
            second => Assert.Equal(Path.Combine(output, "world_f01.png"), second.Path));
        var firstPixels = PngImageDecoder.Decode(await File.ReadAllBytesAsync(result.Frames[0].Path,
            TestContext.Current.CancellationToken)).Pixels;
        var secondPixels = PngImageDecoder.Decode(await File.ReadAllBytesAsync(result.Frames[1].Path,
            TestContext.Current.CancellationToken)).Pixels;
        Assert.NotEqual(firstPixels, secondPixels);
        Assert.Equal(dictionary, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
    }

    /// <summary>A complete PNG replaces an explicitly distinct output while retaining the source bytes.</summary>
    [Fact]
    public async Task DistinctExistingOutputIsReplacedByCompletePng()
    {
        using var folder = new TemporaryFolder();
        var input = await WriteInputAsync(folder.Root);
        var output = Directory.CreateDirectory(Path.Combine(folder.Root, "output")).FullName;
        var destination = Path.Combine(output, "picture.png");
        await File.WriteAllTextAsync(destination, "old output", TestContext.Current.CancellationToken);

        var result = await SpriteRenderPipeline.RenderAsync(input, null, output, null,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(destination, Assert.Single(result.Frames).Path);
        Assert.Equal(Pixels, PngImageDecoder.Decode(await File.ReadAllBytesAsync(destination,
            TestContext.Current.CancellationToken)).Pixels);
        Assert.Equal(OriginalPng, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal([destination], Directory.GetFiles(output));
    }

    /// <summary>Relative output spelling survives publication without changing the process working directory.</summary>
    [Fact]
    public async Task RelativeOutputKeepsReportedPath()
    {
        using var folder = new TemporaryFolder(inCurrentDirectory: true);
        var input = await WriteInputAsync(folder.Root);
        var output = Path.Combine(".", Path.GetFileName(folder.Root), "output");

        var result = await SpriteRenderPipeline.RenderAsync(input, null, output, null,
            cancellationToken: TestContext.Current.CancellationToken);

        var reported = Assert.Single(result.Frames).Path;
        Assert.Equal(Path.Combine(output, "picture.png"), reported);
        Assert.False(Path.IsPathFullyQualified(reported));
        Assert.Equal(Pixels, PngImageDecoder.Decode(await File.ReadAllBytesAsync(reported,
            TestContext.Current.CancellationToken)).Pixels);
        Assert.Equal(OriginalPng, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal([Path.GetFullPath(reported)], Directory.GetFiles(Path.GetFullPath(output)));
    }

    /// <summary>A blocked destination leaves its contents and the source intact and removes staging output.</summary>
    [Fact]
    public async Task FailedPublicationPreservesDirectoryAndCleansTemporary()
    {
        using var folder = new TemporaryFolder();
        var input = await WriteInputAsync(folder.Root);
        var output = Path.Combine(folder.Root, "output");
        var blocked = Directory.CreateDirectory(Path.Combine(output, "picture.png")).FullName;
        var sentinel = Path.Combine(blocked, "keep.txt");
        await File.WriteAllTextAsync(sentinel, "keep", TestContext.Current.CancellationToken);

        var failure = await Record.ExceptionAsync(() => SpriteRenderPipeline.RenderAsync(input, null, output, null,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(failure is IOException or UnauthorizedAccessException,
            $"Expected a filesystem publication failure, got {failure?.GetType().FullName ?? "none"}.");

        Assert.Equal("keep", await File.ReadAllTextAsync(sentinel, TestContext.Current.CancellationToken));
        Assert.Equal(OriginalPng, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(output));
    }

    /// <summary>Cancellation before work creates no output directory and retains the source.</summary>
    [Fact]
    public async Task PreCanceledExportPublishesNothing()
    {
        using var folder = new TemporaryFolder();
        var input = await WriteInputAsync(folder.Root);
        var output = Path.Combine(folder.Root, "output");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpriteRenderPipeline.RenderAsync(
            input, null, output, null, cancellationToken: cancellation.Token));

        Assert.False(Directory.Exists(output));
        Assert.Equal(OriginalPng, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
    }

    /// <summary>Archive entry separators do not become part of an exported basename on either host platform.</summary>
    /// <param name="entryName">Forward-slash or backslash virtual path.</param>
    [Theory]
    [InlineData("images/picture.png")]
    [InlineData("images\\picture.png")]
    public async Task NestedArchiveEntryExportsOnlyItsBasename(string entryName)
    {
        using var folder = new TemporaryFolder();
        var input = Path.Combine(folder.Root, "art.zip");
        await using (var archive = await ZipFile.OpenAsync(input, ZipArchiveMode.Create,
            TestContext.Current.CancellationToken))
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
            await using var stream = await entry.OpenAsync(TestContext.Current.CancellationToken);
            await stream.WriteAsync(OriginalPng, TestContext.Current.CancellationToken);
        }
        var originalArchive = await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken);
        var output = Path.Combine(folder.Root, "output");

        var result = await SpriteRenderPipeline.RenderAsync(input, entryName, output, null,
            cancellationToken: TestContext.Current.CancellationToken);

        var destination = Path.Combine(output, "picture.png");
        Assert.Equal(destination, Assert.Single(result.Frames).Path);
        Assert.Equal(Pixels, PngImageDecoder.Decode(await File.ReadAllBytesAsync(destination,
            TestContext.Current.CancellationToken)).Pixels);
        Assert.Equal(originalArchive, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal([destination], Directory.GetFiles(output));
    }

    /// <summary>A decoded weapon record with no frame offsets still creates the requested output directory.</summary>
    [Fact]
    public async Task ZeroFrameWeaponExportCreatesEmptyOutputDirectory()
    {
        using var folder = new TemporaryFolder();
        var input = Path.Combine(folder.Root, "WEAPON09.CIF");
        var source = new byte[76];
        BinaryPrimitives.WriteUInt16LittleEndian(source, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(74), 76);
        await File.WriteAllBytesAsync(input, source, TestContext.Current.CancellationToken);
        var palettePath = Path.Combine(folder.Root, "test.pal");
        var palette = new byte[768];
        await File.WriteAllBytesAsync(palettePath, palette, TestContext.Current.CancellationToken);
        var output = Path.Combine(folder.Root, "output");
        Assert.False(Directory.Exists(output));
        Assert.Empty(SpriteRenderPipeline.Decode(input, null, palettePath, ClassicSpriteGame.Daggerfall).Frames);

        var result = await SpriteRenderPipeline.RenderAsync(input, null, output, palettePath,
            ClassicSpriteGame.Daggerfall, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(result.Frames);
        Assert.True(Directory.Exists(output));
        Assert.Empty(Directory.GetFileSystemEntries(output));
        Assert.Equal(source, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal(palette, await File.ReadAllBytesAsync(palettePath, TestContext.Current.CancellationToken));
    }

    /// <summary>The stream writer leaves borrowed storage usable and preserves the supplied RGBA pixel.</summary>
    [Fact]
    public void StreamWriterLeavesBorrowedStreamOpen()
    {
        using var stream = new MemoryStream();

        PngWriter.WriteRgba(Pixels, 1, 1, stream);

        Assert.True(stream.CanWrite);
        Assert.Equal(Pixels, PngImageDecoder.Decode(stream.ToArray()).Pixels);
        stream.WriteByte(0);
    }

    /// <summary>Creates one source PNG through an independent managed encoder.</summary>
    /// <param name="directory">Disposable directory receiving the fixture.</param>
    /// <returns>The exact source path.</returns>
    private static async Task<string> WriteInputAsync(string directory)
    {
        var path = Path.Combine(directory, "picture.png");
        await File.WriteAllBytesAsync(path, OriginalPng, TestContext.Current.CancellationToken);
        return path;
    }

    /// <summary>Owns only this test's newly created temporary directory.</summary>
    private sealed class TemporaryFolder : IDisposable
    {
        /// <summary>Creates a disposable fixture root, optionally on the working directory's volume.</summary>
        /// <param name="inCurrentDirectory">Places the root beneath the current directory for relative-path checks.</param>
        public TemporaryFolder(bool inCurrentDirectory = false)
        {
            if (!inCurrentDirectory)
            {
                Root = Directory.CreateTempSubdirectory("bmt-sprite-export-").FullName;
                return;
            }

            var path = Path.Combine(Environment.CurrentDirectory, $"bmt-sprite-export-{Guid.NewGuid():N}");
            Assert.False(Path.Exists(path));
            Root = Directory.CreateDirectory(path).FullName;
        }

        /// <summary>The test-owned root.</summary>
        public string Root { get; }

        /// <summary>Removes the test-owned fixture tree.</summary>
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
