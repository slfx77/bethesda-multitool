using System.IO.Compression;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class AssetRecursiveExtractionTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-archives-");
    private string Input => _root.CreateSubdirectory("in").FullName;
    private string Output => Path.Combine(_root.FullName, "out");
    private static readonly AssetExtractionOptions Original = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    public void Dispose() => _root.Delete(true);

    [Fact]
    public async Task RecursionOffCopiesContainerAndRecursionOnConvertsMembersThroughTheirFullPaths()
    {
        var inner = Path.Combine(_root.FullName, "inner.bsa");
        using var image = new MemoryStream();
        PngWriter.WriteRgba([7, 27, 77, 213], 1, 1, image);
        using (var bsa = new BsaWriter())
        {
            bsa.AddFile(@"ui\map.png", image.ToArray());
            bsa.Write(inner);
        }
        var outer = Zip(("assets/inner.bsa", File.ReadAllBytes(inner)), ("root.txt", "hello"u8.ToArray()));
        File.WriteAllBytes(Path.Combine(Input, "Outer.zip"), outer);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var archive = Assert.Single(session.Root.Children);
        Assert.Equal(AssetNodeKind.Archive, archive.Kind);
        var original = await Extract(session, archive, Original, Path.Combine(_root.FullName, "original"));
        Assert.Equal(outer, File.ReadAllBytes(Assert.Single(original).OutputPath!));

        var converted = await Extract(session, archive, Original with { RecursiveArchives = true, Bitmap = "dds" }, Output);
        Assert.All(converted, row => Assert.True(row.Success, row.Error));
        Assert.Equal(2, converted.Count);
        var texture = Assert.Single(converted, row => row.VirtualPath == "Outer.zip/assets/inner.bsa/ui/map.png");
        Assert.Equal(new byte[] { 7, 27, 77, 213 }, DdsTextureDecoder.Decode(File.ReadAllBytes(texture.OutputPath!))!.Pixels);
        Assert.Equal(Path.Combine(Output, "Outer.zip", "assets", "inner.bsa", "ui", "map.dds"), texture.OutputPath);
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Output, "Outer.zip", "root.txt")));
    }

    [Fact]
    public async Task RecursiveSpritesUseTheNearestPaletteWithoutExportingOutsideFiles()
    {
        var image = ArenaPaletteFixture.Image();
        var inner = Zip(("sprite.img", image));
        var enclosing = Zip(("inner.zip", inner), ("PAL.COL", ArenaPaletteFixture.Col(0, 255)));
        File.WriteAllBytes(Path.Combine(Input, "enclosing.zip"), enclosing);
        File.WriteAllBytes(Path.Combine(Input, "loose.zip"), inner);
        File.WriteAllBytes(Path.Combine(Input, "PAL.COL"), ArenaPaletteFixture.Col(0, 0, 255));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var options = Original with { RecursiveArchives = true, Bitmap = "png" };
        var archive = session.Root.Children.Single(node => node.Name == "enclosing.zip");
        var nested = await Extract(session, archive, options, Output);
        var nestedImage = Assert.Single(nested, row => row.VirtualPath.EndsWith("sprite.img", StringComparison.Ordinal));
        Assert.True(nestedImage.Success, nestedImage.Error);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, PngImageDecoder.Decode(File.ReadAllBytes(nestedImage.OutputPath!)).Pixels[4..8]);
        archive = session.Root.Children.Single(node => node.Name == "loose.zip");
        var fromInstall = Assert.Single(await Extract(session, archive, options, Output));
        Assert.True(fromInstall.Success, fromInstall.Error);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, PngImageDecoder.Decode(File.ReadAllBytes(fromInstall.OutputPath!)).Pixels[4..8]);
        Assert.False(File.Exists(Path.Combine(Output, "loose.zip", "PAL.COL")));
    }

    [Fact]
    public async Task InvalidNestedImageCannotReadTheSameNamedLooseFile()
    {
        using var image = new MemoryStream();
        PngWriter.WriteRgba([19, 87, 43, 255], 1, 1, image);
        File.WriteAllBytes(Path.Combine(Input, "sprite.png"), image.ToArray());
        File.WriteAllBytes(Path.Combine(Input, "bad.zip"), Zip(("sprite.png", [1, 2, 3])));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var archive = session.Root.Children.Single(node => node.Name == "bad.zip");
        var rows = await Extract(session, archive, Original with { RecursiveArchives = true, Bitmap = "dds" }, Output);
        var row = Assert.Single(rows);
        Assert.False(row.Success);
        Assert.False(File.Exists(Path.Combine(Output, "bad.zip", "sprite.dds")));
    }

    [Fact]
    public async Task UnsafePathsAndDuplicateNamesAreReportedWithoutHidingIndependentMembers()
    {
        var bytes = Zip(("../escape.txt", [1]), ("/absolute.txt", [5]), ("A.TXT", [2]), ("a.txt", [3]), ("safe.txt", [4]));
        File.WriteAllBytes(Path.Combine(Input, "outer.zip"), bytes);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var rows = await Extract(session, Assert.Single(session.Root.Children), Original with { RecursiveArchives = true }, Output);
        Assert.Equal(3, rows.Count(r => !r.Success));
        Assert.Equal(new byte[] { 4 }, File.ReadAllBytes(Assert.Single(rows, r => r.Success).OutputPath!));
        Assert.False(File.Exists(Path.Combine(Output, "escape.txt")));
        Assert.False(File.Exists(Path.Combine(Output, "outer.zip", "a.txt")));
    }

    [Fact]
    public async Task CanceledRecursionKeepsAlreadyPublishedMembersAndCanRetry()
    {
        var bytes = Zip(("a.bin", [11]), ("b.bin", [22]));
        File.WriteAllBytes(Path.Combine(Input, "outer.zip"), bytes);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var archive = Assert.Single(session.Root.Children);
        var options = Original with { RecursiveArchives = true };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rows = new Results { AfterResult = () => stop.Cancel() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AssetSelectionExtraction.RunAsync(session, [archive],
            options, Output, true, rows, _ => { }, stop.Token));
        Assert.True(Assert.Single(rows).Success);
        Assert.Single(Directory.GetFiles(Output, "*", SearchOption.AllDirectories));
        var retried = await Extract(session, archive, options, Output);
        Assert.Equal(2, retried.Count);
        Assert.All(retried, result => Assert.True(result.Success, result.Error));
    }

    [Fact]
    public async Task DeeplyNestedContainersReportThePathAtTheExpansionLimit()
    {
        var bytes = Zip(("leaf.txt", [1]));
        for (var i = 0; i < 17; i++) bytes = Zip(($"level{i}.zip", bytes));
        File.WriteAllBytes(Path.Combine(Input, "outer.zip"), bytes);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var rows = await Extract(session, Assert.Single(session.Root.Children), Original with { RecursiveArchives = true }, Output);
        var result = Assert.Single(rows);
        Assert.False(result.Success);
        Assert.Contains("nesting", result.Error);
        Assert.StartsWith("outer.zip/level16.zip/", result.VirtualPath);
        Assert.False(Directory.Exists(Output));
    }

    /// <summary>
    ///     Put every file in the destination folder itself: a recursive archive's members land in the root, with no
    ///     folder named after the archive or its stored folders. Near miss: the members under "outer.zip".
    /// </summary>
    [Fact]
    public async Task OneFolderPutsTheMembersInTheRoot()
    {
        File.WriteAllBytes(Path.Combine(Input, "outer.zip"), Zip(("assets/deep/a.txt", [1]), ("b.txt", [2])));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var rows = await Extract(session, Assert.Single(session.Root.Children),
            Original with { RecursiveArchives = true, OneFolder = true }, Output);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.True(row.Success, row.Error));
        Assert.Contains(rows, row => row.VirtualPath == "outer.zip/assets/deep/a.txt");
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(Output, "a.txt")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(Path.Combine(Output, "b.txt")));
        Assert.Empty(Directory.GetDirectories(Output));
    }

    private static async Task<Results> Extract(AssetBrowseSession session, AssetNode node, AssetExtractionOptions options, string output)
    {
        var rows = new Results();
        await AssetSelectionExtraction.RunAsync(session, [node], options, output, true, rows,
            _ => { }, TestContext.Current.CancellationToken);
        return rows;
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public Action? AfterResult { get; init; }
        public void Report(AssetExportResult item) { Add(item); AfterResult?.Invoke(); }
    }

    private static byte[] Zip(params (string Name, byte[] Payload)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, bytes) in entries)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(bytes);
            }
        return stream.ToArray();
    }
}
