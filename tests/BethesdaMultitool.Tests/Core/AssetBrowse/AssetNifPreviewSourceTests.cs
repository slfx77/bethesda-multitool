using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises the actual Assets NIF route with independent geometry and source-lifetime controls.</summary>
public sealed class AssetNifPreviewSourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-assets-nif-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LooseAndArchiveModelsProduceOwnedNativeGeometry(bool bigEndian, bool archived)
    {
        var dataRoot = Directory.CreateDirectory(Path.Combine(_root, "Data")).FullName;
        var bytes = Triangle(bigEndian);
        string source;
        if (archived)
        {
            source = Path.Combine(dataRoot, "Meshes.bsa");
            using var writer = new BsaWriter();
            writer.AddFile(@"meshes\triangle.nif", bytes);
            writer.Write(source);
        }
        else
        {
            source = Directory.CreateDirectory(Path.Combine(dataRoot, "meshes")).FullName;
            File.WriteAllBytes(Path.Combine(source, "triangle.nif"), bytes);
        }

        BethesdaViewerScene scene;
        using (var session = archived ? AssetBrowseSession.OpenArchive(source) : AssetBrowseSession.OpenFolder(source))
        {
            var node = archived ? Assert.Single(Assert.Single(session.Root.Children).Children)
                : Assert.Single(session.Root.Children);
            var prepared = AssetNifPreviewSource.Load(session, node, TestContext.Current.CancellationToken,
                out var primaryHash, out var selectedSource);
            scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
            Assert.NotNull(prepared.PreparationSha256);
            Assert.Equal(64, prepared.PreparationSha256.Length);
            Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), primaryHash);
            Assert.Equal(source, selectedSource);
            Assert.True(prepared.ExternalGeometry.IsComplete);
            Assert.True(AssetNifPreviewSource.IsCandidate(node));
        }
        // The service and browse filesystem have retired; no archive handle is needed for these arrays.
        Assert.Equal(BethesdaViewerScenePurpose.RawNif, scene.Purpose);
        var part = Assert.Single(scene.MeshParts);
        Assert.Equal([0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f], part.Submesh.Positions);
        Assert.Equal([0, 1, 2], part.Submesh.Triangles.Select(static index => (int)index));
    }

    [Fact]
    public void ReplacementBytesAreReadInsteadOfCatalogMetadata()
    {
        var path = Path.Combine(_root, "triangle.nif");
        File.WriteAllBytes(path, Triangle(false));
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = Assert.Single(session.Root.Children);
        File.WriteAllBytes(path, "not a NIF"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session, node,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ForeignOccurrenceCannotReadAnotherSource()
    {
        var path = Path.Combine(_root, "triangle.nif");
        File.WriteAllBytes(path, Triangle(false));
        using var first = AssetBrowseSession.OpenFolder(_root);
        using var second = AssetBrowseSession.OpenFolder(_root);
        Assert.Throws<ArgumentException>(() => AssetNifPreviewSource.Load(second, Assert.Single(first.Root.Children),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CancellationPrecedesAnySourceAccess()
    {
        File.WriteAllBytes(Path.Combine(_root, "triangle.nif"), Triangle(false));
        var session = AssetBrowseSession.OpenFolder(_root);
        var node = Assert.Single(session.Root.Children);
        session.Dispose();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => AssetNifPreviewSource.Load(session, node, cancellation.Token));
    }

    [Fact]
    public void OversizedInputIsRefusedBeforeAllocation()
    {
        using (var file = File.Create(Path.Combine(_root, "oversized.nif")))
            file.SetLength(AssetNifPreviewSource.MaximumSourceBytes + 1L);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var failure = Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session,
            Assert.Single(session.Root.Children), TestContext.Current.CancellationToken));
        Assert.Contains("64 MiB", failure.Message);
    }

    /// <summary>
    ///     Model details' load states, from the same read and build as Load, the model's header (blocks, sorted block
    ///     types, BS and user version, size), its form by the Format column's rule, and the texture sources its reader
    ///     used; Load keeps its scene, hash and winning layer. Near miss: details read without the texture sources, or a
    ///     big-endian model stated as the PC form.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LoadWithDetailsStatesTheHeaderAndTheTextureSources(bool bigEndian, bool archived)
    {
        var dataRoot = Directory.CreateDirectory(Path.Combine(_root, "Data")).FullName;
        var bytes = Triangle(bigEndian);
        var source = WriteModel(dataRoot, bytes, archived);
        var textures = WriteTextureArchive(dataRoot);
        var token = TestContext.Current.CancellationToken;
        using var session = Open(source, archived);
        var node = Model(session, archived);

        var preview = AssetNifPreviewSource.LoadWithDetails(session, node, token, out var hash, out var winning);
        var plain = AssetNifPreviewSource.Load(session, node, token, out var plainHash, out var plainWinning);

        Assert.Equal(plainHash, hash);
        Assert.Equal(plainWinning, winning);
        Assert.Equal(source, winning);
        Assert.Equal(plain.PreparationSha256, preview.Build.PreparationSha256);
        Assert.Equal(Assert.Single(Assert.IsType<BethesdaViewerScene>(plain.Scene).MeshParts).Submesh.Positions,
            Assert.Single(Assert.IsType<BethesdaViewerScene>(preview.Build.Scene).MeshParts).Submesh.Positions);
        var info = Assert.IsType<NifViewerInfo>(preview.Info);
        Assert.Equal(4, info.BlockCount);
        Assert.Equal(["NiNode", "NiTexturingProperty", "NiTriShape", "NiTriShapeData"], info.BlockTypeNames);
        Assert.Equal(34u, info.BsVersion);
        Assert.Equal(11u, info.UserVersion);
        Assert.Equal((long)bytes.Length, info.FileSize);
        Assert.Equal(bigEndian ? AssetConsoleFormat.ConsoleBigEndian : AssetConsoleFormat.PcForm, preview.HeaderFormat);
        Assert.Equal(textures, Assert.Single(preview.TextureSources));
        Assert.False(preview.TextureOverrideRefused);
    }

    /// <summary>
    ///     A mesh recovered from a memory dump is read as geometry with no NIF header and no reader: no header, no form
    ///     and no texture sources, and texture sources of the person's choosing change nothing. Near miss: the dump
    ///     route's GLB bytes handed to the NIF header parser.
    /// </summary>
    [Fact]
    public async Task ARecoveredRuntimeMeshHasNoHeaderAndNoTextureSources()
    {
        var token = TestContext.Current.CancellationToken;
        var dump = Path.Combine(_root, "capture.dmp");
        File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60]]);
        var captured = new ExtractedMesh
        {
            VertexCount = 3, Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0], TriangleIndices = [0, 1, 2]
        };
        var analysis = new AnalysisResult { FilePath = dump, FileSize = 64, RuntimeMeshes = [captured] };
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(dump), dumpAnalysis: analysis);
        var tree = await source.Session.EnsureTreeAsync(token);
        var node = Assert.Single(DumpAssetBrowseTests.Leaves(tree), static n => n.IsRecoveredRuntimeMesh);

        var preview = AssetNifPreviewSource.LoadWithDetails(source.Session, node, token, out _, out _, [_root]);

        Assert.IsType<BethesdaViewerScene>(preview.Build.Scene);
        Assert.Null(preview.Info);
        Assert.Empty(preview.TextureSources);
        Assert.Equal(AssetConsoleFormat.None, preview.HeaderFormat);
        Assert.False(preview.TextureOverrideRefused);
    }

    /// <summary>
    ///     A texture source of the person's choosing (a folder holding the model's one DDS) is looked in first: it heads
    ///     the stated list and the scene's own list, and the model's texture resolves from it; null or an empty list
    ///     keeps the automatic sources, and Load, the tiles' route, never takes it. Near miss: the chosen folder
    ///     replacing the automatic sources, or appended after them where the automatic texture would win.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChosenTextureSourcesAreReadFirstAndNullKeepsTheAutomaticOnes(bool archived)
    {
        const string material = @"textures\clutter\chosen.dds";
        var dataRoot = Directory.CreateDirectory(Path.Combine(_root, "Data")).FullName;
        var source = WriteModel(dataRoot, Triangle(false, material), archived);
        var automatic = WriteTextureArchive(dataRoot);
        var chosen = Directory.CreateDirectory(Path.Combine(_root, "Chosen")).FullName;
        DdsExporter.Export(new ExtractedTexture
        {
            Width = 4, Height = 4, Format = NiTextureFormat.DXT1, Faces = 1, MipmapLevels = 1,
            PixelData = [0, 248, 0, 0, 0, 0, 0, 0]
        }, Path.Combine(chosen, material));
        var token = TestContext.Current.CancellationToken;
        using var session = Open(source, archived);
        var node = Model(session, archived);

        foreach (var none in new IReadOnlyList<string>?[] { null, [] })
        {
            var automaticOnly = AssetNifPreviewSource.LoadWithDetails(session, node, token, out _, out _, none);
            Assert.Equal(automatic, Assert.Single(automaticOnly.TextureSources));
            Assert.False(automaticOnly.TextureOverrideRefused);
        }

        var preview = AssetNifPreviewSource.LoadWithDetails(session, node, token, out _, out _, [chosen]);
        Assert.Equal([chosen, automatic], preview.TextureSources);
        Assert.False(preview.TextureOverrideRefused);
        var scene = Assert.IsType<BethesdaViewerScene>(preview.Build.Scene);
        Assert.Equal(chosen, scene.TextureSourcePaths[0]);
        var diffuse = Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath;
        Assert.Equal(material, diffuse, ignoreCase: true);
        using (var resolver = new NifTextureResolver(scene.TextureSourcePaths.ToArray()))
            Assert.Equal(4, resolver.GetTexture(diffuse!)?.Width);

        var tile = Assert.IsType<BethesdaViewerScene>(AssetNifPreviewSource.Load(session, node, token).Scene);
        Assert.Equal(automatic, Assert.Single(tile.TextureSourcePaths));
    }

    /// <summary>
    ///     A model read in place inside a container (an installer set's Morrowind.bsa) takes its textures from that
    ///     container only: the preview refuses the chosen folder, says so, and lists the container, and the reader's
    ///     route refuses it outright; a folder or an archive file takes one. Near miss: the chosen folder silently
    ///     dropped, so the pane would claim a texture source the preview never read.
    /// </summary>
    [Fact]
    public void AModelInsideAContainerRefusesChosenTextureSources()
    {
        var token = TestContext.Current.CancellationToken;
        var chosen = Directory.CreateDirectory(Path.Combine(_root, "Chosen")).FullName;
        using var installer = new MorrowindInstallerFixture();
        var set = installer.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("meshes/r/triangle.nif", Triangle(false)))));
        using var session = AssetBrowseSession.OpenArchive(set);
        var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\r\triangle.nif", token);

        var preview = AssetNifPreviewSource.LoadWithDetails(session, node, token, out _, out var winning, [chosen]);

        Assert.Equal(AssetNifModelSourceKind.MountedContainer, AssetNifModelSource.Classify(winning, out _));
        Assert.False(AssetNifModelSource.TakesTextureOverride(winning));
        Assert.True(preview.TextureOverrideRefused);
        Assert.Equal(Path.GetFullPath(set), Assert.Single(preview.TextureSources));
        Assert.Empty(Assert.IsType<BethesdaViewerScene>(preview.Build.Scene).TextureSourcePaths);
        Assert.Throws<NotSupportedException>(() =>
        {
            using var browser = AssetNifModelSource.Open(winning, [chosen]);
        });
        Assert.True(AssetNifModelSource.TakesTextureOverride(chosen));
        Assert.True(AssetNifModelSource.TakesTextureOverride(WriteTextureArchive(_root)));
    }

    /// <summary>Writes the triangle as Data\meshes\triangle.nif or inside Data\Meshes.bsa; returns the source to open.</summary>
    private static string WriteModel(string dataRoot, byte[] bytes, bool archived)
    {
        if (archived)
        {
            var archive = Path.Combine(dataRoot, "Meshes.bsa");
            using var writer = new BsaWriter();
            writer.AddFile(@"meshes\triangle.nif", bytes);
            writer.Write(archive);
            return archive;
        }

        var folder = Directory.CreateDirectory(Path.Combine(dataRoot, "meshes")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "triangle.nif"), bytes);
        return folder;
    }

    /// <summary>A sibling texture archive the reader finds by itself (its content is never decoded here).</summary>
    private static string WriteTextureArchive(string folder)
    {
        var archive = Path.Combine(folder, "Textures.bsa");
        using var writer = new BsaWriter();
        writer.AddFile(@"textures\clutter\automatic.dds", "DDS "u8.ToArray());
        writer.Write(archive);
        return archive;
    }

    private static AssetBrowseSession Open(string source, bool archived) =>
        archived ? AssetBrowseSession.OpenArchive(source) : AssetBrowseSession.OpenFolder(source);

    private static AssetNode Model(AssetBrowseSession session, bool archived) =>
        archived ? Assert.Single(Assert.Single(session.Root.Children).Children) : Assert.Single(session.Root.Children);

    /// <summary>One independently laid-out FNV triangle; the test never round-trips an export as its oracle.</summary>
    internal static byte[] Triangle(bool bigEndian, string? texturePath = null)
    {
        var builder = new NifTestFileBuilder(bigEndian, 34);
        var rootName = builder.AddString("Root");
        var shapeName = builder.AddString("Triangle");
        var textureName = texturePath is null ? -1 : builder.AddString(texturePath);
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, rootName, [1]));
        builder.AddBlock("NiTriShape", writer =>
            NifTestBlockLayouts.GeometryShape(writer, 34, shapeName, 2, properties: [3]));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
            {
                Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1],
                Uvs = texturePath is null ? null : [0, 0, 1, 0, 0, 1]
            });
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("NiTexturingProperty", writer =>
            NifTestBlockLayouts.TexturingProperty(writer, applyMode: 2,
                baseMap: texturePath is null ? null : map => NifTestBlockLayouts.TexDesc(map, 4)));
        if (texturePath is not null)
            builder.AddBlock("NiSourceTexture", writer => NifTestBlockLayouts.SourceTexture(writer, textureName));
        return builder.Build();
    }
}
