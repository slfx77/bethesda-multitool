// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     NESTED-ARCHIVE-PREVIEW (look 111, build 69): a NIF the Assets tree lists from a BSA read in place inside a
///     Morrowind installer set prepares through the route its preview, its gallery tile and <c>render model</c> share,
///     and the textures its scene asks for are read through the container's own mount. Synthetic sets only
///     (<see cref="MorrowindInstallerFixture" />); every texture is an independently laid-out one-texel DDS.
/// </summary>
public sealed class NestedArchivePreviewTests : IDisposable
{
    private static readonly byte[] BasePixel = [10, 20, 30, 255];
    private static readonly byte[] ExpansionPixel = [200, 100, 50, 255];
    private static readonly byte[] OwnPixel = [7, 77, 177, 255];
    private static readonly byte[] OneByte = [1];
    private static readonly int[] RootChildren = [1];
    private static readonly int[] ShapeProperties = [3];
    private static readonly ushort[] TriangleIndices = [0, 1, 2];
    private readonly MorrowindInstallerFixture _fixture = new();
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-nested-preview-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>
    ///     The model reads, its winning layer is the nested Morrowind.bsa, its scene names no texture path and carries
    ///     a plan of one mounted container, and a Morrowind-spelled request (<c>.tga</c>) reaches the nested
    ///     <c>.dds</c> through that plan, with a receipt that names the nested layer and the container's stat. Near
    ///     miss: the descriptor the route used before (the winning label opened as an archive file) reads nothing, so
    ///     the preview failed with "Could not find file" and would draw every installer model untextured.
    /// </summary>
    [Fact]
    public void NestedModelPreparesWithAPlanThatReadsItsTexturesThroughTheContainer()
    {
        var model = Triangle();
        var path = _fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(
                ("meshes/r/triangle.nif", model), ("textures/tx_a.dds", RgbaDds(BasePixel)))));

        BethesdaViewerScene scene;
        string source;
        using (var session = AssetBrowseSession.OpenArchive(path))
        {
            var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\r\triangle.nif", Token);
            var prepared = AssetNifPreviewSource.Load(session, node, Token, out var primaryHash, out source);
            scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(model)), primaryHash);
            Assert.NotNull(prepared.PreparationSha256);
            Assert.True(prepared.ExternalGeometry.IsComplete);
        }

        // The session has retired: the plan is a descriptor, and every reader below reopens the container itself.
        Assert.EndsWith("!Data Files/Morrowind.bsa", source.Replace('\\', '/'), StringComparison.Ordinal);
        Assert.Equal(AssetNifModelSourceKind.MountedContainer, AssetNifModelSource.Classify(source, out var container));
        Assert.Equal(Path.GetFullPath(path), container);
        Assert.Single(scene.MeshParts);
        Assert.Empty(scene.TextureSourcePaths);
        var plan = Assert.IsType<AssetSourcePlan>(scene.TexturePlan);
        var mount = Assert.Single(plan.Mounts);
        Assert.Equal(AssetMountKind.MountedContainer, mount.Kind);
        Assert.Equal(Path.GetFullPath(path), mount.Path);
        Assert.Equal(new FileInfo(path).Length, mount.SourceLength);

        using (var gpu = new NifGpuTextureResolver(plan))
        {
            var payload = gpu.GetTexture(@"textures\tx_a.tga");
            Assert.NotNull(payload);
            Assert.Equal(BasePixel, Assert.Single(payload.MipLevels).Bytes.ToArray());
            Assert.True(gpu.HasCompleteReadReceipts);
            var receipt = Assert.IsType<AssetSelectionReceipt>(gpu.AssetSelection!.LastReceipt(@"textures\tx_a.dds"));
            Assert.Equal(AssetSelectionStatus.Selected, receipt.Status);
            Assert.Equal(source, receipt.Selected!.SourcePath);
            Assert.Equal(new FileInfo(path).Length, receipt.Selected.SourceLength);
        }

        using var before = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([source]));
        Assert.Null(before.GetTexture(@"textures\tx_a.tga"));
    }

    /// <summary>
    ///     An expansion set's model in Tribunal.bsa reads a texture only Morrowind.bsa holds (67 distinct names of
    ///     Tribunal's models on both Tribunal CDs, NOTES), its own archive's texture, and, for a name both archives
    ///     hold, the copy the installer's own read serves: the plan's texel is compared with the bytes that read
    ///     returns, not with a constant. The installer's order today (archives by file name, Morrowind.bsa first, owner
    ///     call 7.3) is asserted only as the precondition that makes the near miss discriminate: a plan of the model's
    ///     own archive first, which is what the archive route builds (the selected archive, then siblings found beside
    ///     it on disk, where none can be found), would serve Tribunal's copy.
    /// </summary>
    [Fact]
    public void ExpansionModelReadsTexturesAcrossTheSetsArchivesInTheMountsOrder()
    {
        var path = _fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(
                ("textures/shared.dds", RgbaDds(BasePixel)), ("textures/base_only.dds", RgbaDds(BasePixel)))),
            ("Data Files/Tribunal.bsa", MorrowindInstallerFixture.Archive(
                ("meshes/r/goblin.nif", Triangle()), ("textures/shared.dds", RgbaDds(ExpansionPixel)),
                ("textures/own.dds", RgbaDds(OwnPixel)))));

        BethesdaViewerScene scene;
        string source;
        GameFileReadResult installerShared;
        using (var session = AssetBrowseSession.OpenArchive(path))
        {
            var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\r\goblin.nif", Token);
            scene = Assert.IsType<BethesdaViewerScene>(AssetNifPreviewSource.Load(session, node, Token, out _,
                out source).Scene);
            installerShared = Assert.IsType<GameFileReadResult>(
                session.FileSystem.TryReadAllBytesBounded("textures/shared.dds", 1024));
        }

        Assert.EndsWith("!Data Files/Tribunal.bsa", source.Replace('\\', '/'), StringComparison.Ordinal);
        // Precondition, not the rule under test: the installer serves Morrowind.bsa's copy, so the near miss (the
        // model's own archive first) would read a different texel.
        Assert.EndsWith("!Data Files/Morrowind.bsa", installerShared.Entry.Source.Replace('\\', '/'),
            StringComparison.Ordinal);
        using var gpu = new NifGpuTextureResolver(scene.TexturePlan!);
        Assert.Equal(BasePixel, OnlyMip(gpu, @"textures\base_only.dds"));
        Assert.Equal(OwnPixel, OnlyMip(gpu, @"textures\own.dds"));
        var installerTexel = installerShared.Data.AsSpan(128, 4).ToArray(); // RgbaDds: the texel follows the header
        Assert.Equal(installerTexel, OnlyMip(gpu, @"textures\shared.dds"));
        Assert.Equal(installerShared.Entry.Source,
            gpu.AssetSelection!.LastReceipt(@"textures\shared.dds")!.Selected!.SourcePath);
        Assert.Equal(source, gpu.AssetSelection.LastReceipt(@"textures\own.dds")!.Selected!.SourcePath);
    }

    /// <summary>
    ///     The plan's stat is the container's: a read after the container's write time moves is unavailable, never a
    ///     stale success, and its earlier receipt is no longer current; a plan made afresh reads again. Near miss: a
    ///     mounted layer that skipped the stat would still answer Selected from the mount it opened first.
    /// </summary>
    [Fact]
    public void MountedContainerPlanFailsClosedWhenTheContainerChanges()
    {
        var path = _fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/tx_a.dds", RgbaDds(BasePixel)))));
        using (var session = new AssetSelectionSession(AssetSourcePlan.ForMountedContainer(path)))
        {
            var first = session.Read(@"textures\tx_a.dds", cancellationToken: Token);
            Assert.Equal(AssetSelectionStatus.Selected, first.Receipt.Status);
            Assert.Equal(RgbaDds(BasePixel), first.Value);
            Assert.True(session.IsCurrent(first.Receipt));

            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddDays(-3));
            Assert.False(session.IsCurrent(first.Receipt));
            var after = session.Read(@"textures\tx_a.dds", cancellationToken: Token);
            Assert.Equal(AssetSelectionStatus.Unavailable, after.Receipt.Status);
            Assert.Null(after.Value);
        }

        using var fresh = new AssetSelectionSession(AssetSourcePlan.ForMountedContainer(path));
        Assert.Equal(AssetSelectionStatus.Selected,
            fresh.Read(@"textures\tx_a.dds", cancellationToken: Token).Receipt.Status);
        Assert.Equal(AssetSelectionStatus.Missing,
            fresh.Read(@"textures\absent.dds", cancellationToken: Token).Receipt.Status);
    }

    /// <summary>
    ///     The tile identity of a scene that names no texture path writes its plan's mounts, so the same model read
    ///     from two containers keys apart even under one source label; a scene that names texture paths keeps its old
    ///     bytes whatever plan it carries. Near misses: leaving the plan out keys the two containers alike, and writing
    ///     it for every scene would make every stored model tile miss once.
    /// </summary>
    [Fact]
    public void TileIdentityNamesTheMountedPlanOnlyWhereNoTexturePathIsNamed()
    {
        var first = Directory.CreateDirectory(Path.Combine(_root, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(_root, "second")).FullName;
        var firstContainer = Path.Combine(first, "data1.hdr");
        var secondContainer = Path.Combine(second, "data1.hdr");
        File.WriteAllBytes(firstContainer, OneByte);
        File.WriteAllBytes(secondContainer, OneByte);
        const string label = @"C:\set\data1.hdr!Data Files\Morrowind.bsa";

        var fromFirst = Identity(Prepared([], AssetSourcePlan.ForMountedContainer(firstContainer)), label);
        var fromSecond = Identity(Prepared([], AssetSourcePlan.ForMountedContainer(secondContainer)), label);
        Assert.False(fromFirst.SequenceEqual(fromSecond));
        Assert.False(fromFirst.SequenceEqual(Identity(Prepared([], null), label)));

        string[] paths = [first, second];
        var withPlan = Identity(Prepared(paths, AssetSourcePlan.ForMountedContainer(firstContainer)), label);
        Assert.Equal(Identity(Prepared(paths, null), label), withPlan);
    }

    /// <summary>
    ///     A nested label is cut at the container FILE: a folder of the path may hold a <c>!</c> of its own, a vanished
    ///     container or a directory prefix is no container, and a separator with no member names none. The installer's
    ///     own label for its nested BSA parses back to the set it was read from. Near miss: cutting at the first
    ///     <c>!</c> would name the folder <c>a</c> as the container.
    /// </summary>
    [Fact]
    public void NestedLabelsSplitAtTheContainerFile()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "a!b")).FullName;
        var container = Path.Combine(folder, "data1.hdr");
        File.WriteAllBytes(container, OneByte);
        Directory.CreateDirectory(Path.Combine(_root, "a"));

        var label = NestedArchiveLabel.Format(container, @"Data Files\Morrowind.bsa");
        Assert.True(NestedArchiveLabel.TryGetContainer(label, out var found));
        Assert.Equal(container, found);
        Assert.False(NestedArchiveLabel.TryGetContainer(Path.Combine(_root, "gone.hdr") + "!member.bsa", out _));
        Assert.False(NestedArchiveLabel.TryGetContainer(Path.Combine(_root, "a") + "!member.bsa", out _));
        Assert.False(NestedArchiveLabel.TryGetContainer(container + "!", out _));
        Assert.False(NestedArchiveLabel.TryGetContainer(container, out _));

        Assert.Equal(AssetNifModelSourceKind.LooseRoot, AssetNifModelSource.Classify(folder, out _));
        Assert.Equal(AssetNifModelSourceKind.Archive, AssetNifModelSource.Classify(container, out _));
        Assert.Equal(AssetNifModelSourceKind.MountedContainer,
            AssetNifModelSource.Classify(container + "!Data Files/Morrowind.bsa", out var mounted));
        Assert.Equal(container, mounted);
        Assert.Equal(AssetNifModelSourceKind.Unavailable, AssetNifModelSource.Classify(@"relative\data1.hdr!x", out _));
        Assert.Throws<InvalidDataException>(() =>
        {
            using var browser = AssetNifModelSource.Open(Path.Combine(_root, "gone.hdr") + "!x.bsa");
        });

        var set = _fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("textures/tx_a.dds", RgbaDds(BasePixel)))));
        using var files = GameFileSystem.OpenArchive(Path.GetFullPath(set));
        Assert.True(NestedArchiveLabel.TryGetContainer(files.TryStat("textures/tx_a.dds")!.Source, out var parsed));
        Assert.Equal(Path.GetFullPath(set), parsed);
    }

    /// <summary>
    ///     The tile producer (App code, which the test project does not compile) keeps a plan the preparation carries
    ///     and makes one from the texture paths only when there is none. Near miss: the unconditional assignment it
    ///     had would replace an installer model's plan with an empty one, so the tile would draw untextured and, every
    ///     lookup then a clean miss, store that tile.
    /// </summary>
    [Fact]
    public void TileProducerKeepsThePreparedPlan()
    {
        var producer = SourceContract.ReadAppSource("AssetModelThumbnailProducer.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(producer,
            "scene.TexturePlan ??= AssetSourcePlan.FromPaths(scene.TextureSourcePaths);"));
        SourceContract.AssertOrder(producer, "AssetNifPreviewSource.Load(",
            "scene.TexturePlan ??= AssetSourcePlan.FromPaths(scene.TextureSourcePaths);", "TryLoadAny(");
    }

    private static byte[] OnlyMip(NifGpuTextureResolver gpu, string path)
    {
        var payload = gpu.GetTexture(path);
        Assert.NotNull(payload);
        return Assert.Single(payload.MipLevels).Bytes.ToArray();
    }

    private static byte[] Identity(NifBrowserViewerSceneBuildResult prepared, string source) =>
        AssetModelThumbnailPersistence.Identity(prepared, source, @"meshes\r\triangle.nif",
            Convert.ToHexStringLower(SHA256.HashData("model"u8)), 1, 1,
            new Guid("6d0c1a52-7c55-4d55-9d5c-5d0c8d2a51f3"))!;

    private static NifBrowserViewerSceneBuildResult Prepared(string[] texturePaths, AssetSourcePlan? plan)
    {
        var scene = new BethesdaViewerScene("triangle.nif", BethesdaViewerScenePurpose.RawNif,
            textureSourcePaths: texturePaths)
        { TexturePlan = plan };
        return new NifBrowserViewerSceneBuildResult(scene, new([], []))
        { PreparationSha256 = Convert.ToHexStringLower(SHA256.HashData("preparation"u8)) };
    }

    /// <summary>One independently laid-out FNV-stream triangle, as AssetNifPreviewSourceTests prepares it.</summary>
    private static byte[] Triangle()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var rootName = builder.AddString("Root");
        var shapeName = builder.AddString("Triangle");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, rootName, RootChildren));
        builder.AddBlock("NiTriShape", writer =>
            NifTestBlockLayouts.GeometryShape(writer, 34, shapeName, 2, properties: ShapeProperties));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
            {
                Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1]
            });
            NifTestBlockLayouts.TriShapeDataTail(writer, TriangleIndices);
        });
        builder.AddBlock("NiTexturingProperty", writer =>
            NifTestBlockLayouts.TexturingProperty(writer, applyMode: 2, baseMap: null));
        return builder.Build();
    }

    /// <summary>One RGBA8 texel with explicit byte-order masks (the layout AssetSelectionTests writes).</summary>
    private static byte[] RgbaDds(byte[] pixel)
    {
        var bytes = new byte[132];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); Word(8, 0x100F); Word(12, 1); Word(16, 1); Word(20, 4); Word(28, 1);
        Word(76, 32); Word(80, 0x41); Word(88, 32);
        Word(92, 0x000000FF); Word(96, 0x0000FF00); Word(100, 0x00FF0000); Word(104, 0xFF000000);
        Word(108, 0x1000);
        pixel.CopyTo(bytes, 128);
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
