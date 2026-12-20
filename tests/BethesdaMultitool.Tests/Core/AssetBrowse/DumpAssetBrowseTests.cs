using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class DumpAssetBrowseTests
{
    [Fact]
    public async Task RecordPathUsesTheWinningDonorAndRequiresTheAuthoredDirectory()
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dump = Path.Combine(root.FullName, "capture.dmp");
            File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60]]);
            var plugins = new List<string>();
            foreach (var edition in new[] { "First", "Second" })
            {
                var data = root.CreateSubdirectory(edition).CreateSubdirectory("Data");
                var plugin = Path.Combine(data.FullName, "retail.esm");
                File.WriteAllBytes(plugin, []);
                plugins.Add(plugin);
                var textures = data.CreateSubdirectory("textures").CreateSubdirectory("clutter");
                File.WriteAllText(Path.Combine(textures.FullName, "sample.dds"), edition);
            }
            var analysis = new AnalysisResult { FilePath = dump, FileSize = new FileInfo(dump).Length };
            var plan = ExploreSourcePlanner.Create(dump);
            await using var browser = new Slfx77.Multitool.Core.Browsing.BrowserSession();
            var source = BethesdaBrowseSource.Open(plan, dumpLoadOrder: plugins, dumpAnalysis: analysis);
            await browser.ReplaceAsync(source, token);
            await source.Session.EnsureTreeAsync(token);
            var selection = new AssetTreeSelection(browser.Current!, deferPreparation: true);
            var node = selection.ResolveRecordAsset(browser.Current!, @"Data\TEXTURES\clutter\sample.dds");
            Assert.NotNull(node);
            Assert.Equal(@"Load Order\02 - Second\textures\clutter\sample.dds", node.VirtualPath);
            Assert.Null(selection.ResolveRecordAsset(browser.Current!, "sample.dds"));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task EmptyCaptureIgnoresAdjacentFilesAndPartialCapturePreservesItsBytes()
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var png = PngWriter.EncodeRgba([0, 255, 0, 255], 1, 1);
            var dump = Path.Combine(root.FullName, "capture.dmp");
            File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60], .. png]);
            File.WriteAllBytes(Path.Combine(root.FullName, "unrelated.png"), png);
            var plan = ExploreSourcePlanner.Create(dump);
            var analysis = new AnalysisResult { FilePath = dump, FileSize = new FileInfo(dump).Length };
            await using (var empty = BethesdaBrowseSource.Open(plan, dumpAnalysis: analysis))
            {
                var folder = Assert.Single((await empty.Session.EnsureTreeAsync(token)).Children);
                Assert.Same(folder, empty.Session.InitialGalleryFolder);
                Assert.Empty(folder.Children);
            }
            analysis.CarvedFiles.Add(new CarvedFileInfo { Offset = 64, SignatureId = "png", Length = png.Length, IsTruncated = true });
            await using var source = BethesdaBrowseSource.Open(plan, dumpAnalysis: analysis);
            var node = Assert.Single(Leaves(await source.Session.EnsureTreeAsync(token)));
            Assert.Equal(64L, ((DumpAssetFileSystem)source.Session.FileSystem).SourceOffset(node.VirtualPath));
            Assert.StartsWith(@"Recovered\Partial files\", node.VirtualPath);
            Assert.Equal(png, source.Session.FileSystem.TryReadAllBytes(node.VirtualPath));
            Assert.Null(source.Session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, png.Length - 1));
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedTextureResolvesFromLooseOrArchivedDonorAndClearsOnRemoval(bool archived)
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const string material = @"textures\clutter\sample.dds";
            var nif = AssetNifPreviewSourceTests.Triangle(bigEndian: true, material);
            var dump = Path.Combine(root.FullName, "capture.dmp");
            File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60], .. nif]);
            var analysis = new AnalysisResult { FilePath = dump, FileSize = new FileInfo(dump).Length };
            analysis.CarvedFiles.Add(new CarvedFileInfo { Offset = 64, Length = nif.Length, SignatureId = "nif" });
            var data = root.CreateSubdirectory("Data").FullName;
            var esm = Path.Combine(data, "FalloutNV.esm");
            File.WriteAllBytes(esm, []);
            var texture = Path.Combine(data, "textures", "clutter", "sample.dds");
            DdsExporter.Export(new ExtractedTexture { Width = 4, Height = 4, Format = NiTextureFormat.DXT1,
                Faces = 1, MipmapLevels = 1, PixelData = [0, 248, 0, 0, 0, 0, 0, 0] }, texture);
            if (archived)
            {
                using var bsa = new BsaWriter();
                bsa.AddFile(material, File.ReadAllBytes(texture));
                bsa.Write(Path.Combine(data, "Textures.bsa"));
                File.Delete(texture);
            }
            var plan = ExploreSourcePlanner.Create(dump);
            Assert.Equal(ExploreAssetSourceKind.MemoryDump, plan.AssetKind);
            foreach (var donors in new string[][] { [], [esm, esm], [] })
            {
                await using var source = BethesdaBrowseSource.Open(plan, dumpLoadOrder: donors, dumpAnalysis: analysis);
                var tree = await source.Session.EnsureTreeAsync(token);
                await using var browser = new Slfx77.Multitool.Core.Browsing.BrowserSession();
                await browser.ReplaceAsync(source, token);
                var snapshot = browser.Current!;
                var asset = new AssetTreeSelection(snapshot, deferPreparation: true).ResolveRecordAsset(snapshot, material);
                if (donors.Length == 0) Assert.Null(asset);
                else Assert.StartsWith(@"Load Order\", Assert.IsType<AssetNode>(asset).VirtualPath);
                var node = Assert.Single(Leaves(tree), n => n.Source == dump);
                var prepared = AssetNifPreviewSource.Load(source.Session, node, token);
                var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
                var diffuse = Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath;
                Assert.Equal(material, diffuse, ignoreCase: true);
                using var resolver = new NifTextureResolver(scene.TextureSourcePaths.ToArray());
                var pixels = resolver.GetTexture(diffuse!);
                if (donors.Length == 0)
                {
                    Assert.Null(pixels);
                    Assert.Single(tree.Children);
                }
                else
                {
                    Assert.NotNull(pixels);
                    Assert.Equal(4, pixels.Width);
                    var order = Assert.Single(tree.Children, n => n.Name == "Load Order");
                    Assert.Single(order.Children);
                    var supplied = Assert.Single(Leaves(order), n => n.VirtualPath.EndsWith(material, StringComparison.OrdinalIgnoreCase));
                    Assert.Equal(archived ? Path.Combine(data, "Textures.bsa") : data, supplied.Source);
                }
            }
        }
        finally { root.Delete(true); }
    }

    internal static IEnumerable<AssetNode> Leaves(AssetNode node) =>
        node.Kind == AssetNodeKind.Folder ? node.Children.SelectMany(Leaves) : [node];
}

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DumpAssetBrowseRetailTests(SampleFileFixture samples, ITestOutputHelper output)
{
    [Fact]
    public async Task CaptureAndRetailAssetsHaveSeparateProvenanceAndPreviewGeometry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.ReleaseDumpXex44 is null || samples.PcFinalEsm is null, "Requires xex44 and the PC retail build.");
        var token = TestContext.Current.CancellationToken;
        await using var browser = new Slfx77.Multitool.Core.Browsing.BrowserSession();
        var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(samples.ReleaseDumpXex44),
            dumpLoadOrder: [samples.PcFinalEsm]);
        await browser.ReplaceAsync(source, token);
        var tree = await source.Session.EnsureTreeAsync(token);
        var recovered = DumpAssetBrowseTests.Leaves(Assert.Single(tree.Children, n => n.Name == "Recovered")).ToArray();
        Assert.All(recovered, n => Assert.Equal(samples.ReleaseDumpXex44, n.Source));
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "", AssetKindFilter.All,
            recursive: true);
        Assert.True(gallery.TryShowFolder(source.Session.InitialGalleryFolder));
        var listedFiles = gallery.Items.Where(n => n.Kind != AssetNodeKind.Folder).ToArray();
        Assert.Equal(recovered.Length, listedFiles.Length);
        Assert.All(listedFiles, n => Assert.Equal(samples.ReleaseDumpXex44, n.Source));
        foreach (var group in recovered.GroupBy(n => Path.GetExtension(n.Name)))
            output.WriteLine($"{group.Key} {group.Count()}");
        var dumpFiles = (DumpAssetFileSystem)source.Session.FileSystem;
        var png = recovered.First(n => n.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        using var dumpStream = File.OpenRead(samples.ReleaseDumpXex44);
        dumpStream.Position = Assert.IsType<long>(dumpFiles.SourceOffset(png.VirtualPath));
        var signature = new byte[8];
        dumpStream.ReadExactly(signature);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, signature);
        // The independent xex44 XMA census confirms this stream decodes. A fully resident stream can contain bad packets.
        var clip = Assert.Single(recovered, n => n.Name.EndsWith(".xma", StringComparison.OrdinalIgnoreCase) &&
            dumpFiles.SourceOffset(n.VirtualPath) == 0x0271E4B0L);
        Assert.True(AssetAudioSource.CanPlay(clip));
        if (XmaWavConverter.IsAvailable)
        {
            var sound = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(source.Session, clip, token));
            Assert.Equal(44100, sound.SampleRate);
            Assert.Equal(1, sound.Channels);
            Assert.True(sound.FrameCount > 0);
            Assert.True(sound.Riff.AsSpan(36, 4).SequenceEqual("data"u8));
            Assert.Equal(sound.Riff.Length - PlayableAudio.WavHeaderBytes,
                System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(sound.Riff.AsSpan(40)));
            output.WriteLine($"{clip.Name} to PCM at {sound.SampleRate} Hz, {sound.Channels} channels");
        }
        else
        {
            var unavailable = await Assert.ThrowsAsync<InvalidDataException>(
                async () => await AssetAudioSource.LoadAsync(source.Session, clip, token));
            Assert.Contains("FFmpeg", unavailable.Message);
        }
        var mesh = recovered.First(n => DumpAssetFileSystem.IsRuntimeMesh(n.VirtualPath));
        Assert.True(dumpFiles.TryGetMesh(mesh.Name, out var runtimeMesh));
        Assert.Equal(runtimeMesh!.VertexDataFileOffset, dumpFiles.SourceOffset(mesh.VirtualPath));
        var scene = Assert.IsType<BethesdaViewerScene>(AssetNifPreviewSource.Load(source.Session, mesh, token).Scene);
        Assert.NotEmpty(scene.MeshParts);
        Assert.Null(scene.MeshParts[0].Submesh.DiffuseTexturePath);
        var donor = Assert.Single(tree.Children, n => n.Name == "Load Order");
        var files = DumpAssetBrowseTests.Leaves(donor).ToArray();
        output.WriteLine($"Load Order {files.Length} files");
        Assert.Null(dumpFiles.SourceOffset(files[0].VirtualPath));
        Assert.Contains(files, n => n.VirtualPath.EndsWith(@"\icon_map_city.dds", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(files, n => n.Kind == AssetNodeKind.Model);
        var cue = Assert.Single(recovered, n => n.Name.StartsWith("0277D024", StringComparison.Ordinal) &&
            Path.GetExtension(n.Name) == ".nif");
        var carved = Assert.IsType<BethesdaViewerScene>(AssetNifPreviewSource.Load(source.Session, cue, token).Scene);
        var material = Assert.Single(carved.MeshParts).Submesh.DiffuseTexturePath;
        Assert.Equal(@"textures\weapons\2handmelee\PoolCue.dds", material, ignoreCase: true);
        using var resident = new NifTextureResolver(carved.TextureSourcePaths[0]);
        using var withDonor = new NifTextureResolver(carved.TextureSourcePaths.ToArray());
        Assert.Null(resident.GetTexture(material!));
        Assert.Equal(256, withDonor.GetTexture(material!)?.Width);
    }
}
