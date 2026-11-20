using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     Every place BMT takes a texture's bytes (PS3-3PZO verify/VERIFY.md, C7) turns a New Vegas PlayStation 3
///     container into its PC DDS before any decoder, converter, exporter, thumbnail or cache key sees it: the CPU
///     texture loader (and through it the archive, BA2, directory and marker-icon sources, the actor and CPU renderer's
///     resolver, the world map's landscape palette), the GPU resolver's raw route, the Assets tile and preview, the
///     persistent tile's identity, the model reader that model export writes from, the DDX converter (the convert-ddx
///     command, the converter tab, the Assets export, the repacker and the BSA extractor's converter), the archive
///     batch that <c>archive extract --convert</c> runs, and the converter tab's column classifier. A file that is not
///     a container takes its old route in every test's control. Containers are built from small DDS files
///     (<see cref="SyntheticPs3Texture" />).
/// </summary>
public sealed class Ps3TexturePathTests
{
    /// <summary>A fully qualified source root on either operating system, as the persistent key requires.</summary>
    private static string FixtureRoot => OperatingSystem.IsWindows() ? @"C:\fixture" : "/fixture";

    /// <summary>
    ///     The CPU loader decodes a container to the pixels of its DDS. Near miss: the DDS decoder alone on the
    ///     container's bytes, the route every PS3 texture took until now, decodes nothing.
    /// </summary>
    [Fact]
    public void CpuLoader_DecodesTheContainersDds()
    {
        var (dds, container) = Chalk();

        var decoded = NifTextureLoader.DecodeTextureData(container);

        Assert.Null(DdsTextureDecoder.Decode(container));
        Assert.NotNull(decoded);
        Assert.Equal(DdsTextureDecoder.Decode(dds)?.Pixels, decoded.Pixels);
        Assert.Equal(4, decoded.MipCount);
    }

    /// <summary>
    ///     The one check hands back the rebuilt DDS; a refused container keeps its own bytes (the same array), and a
    ///     DDS passes through untouched.
    /// </summary>
    [Fact]
    public void ConvertDdxIfNeeded_RebuildsOrKeepsTheBytes()
    {
        var (dds, container) = Chalk();
        var refused = container[..^1];

        Assert.Equal(dds, NifTextureLoader.ConvertDdxIfNeeded(container));
        Assert.Same(refused, NifTextureLoader.ConvertDdxIfNeeded(refused));
        Assert.Same(dds, NifTextureLoader.ConvertDdxIfNeeded(dds));
    }

    /// <summary>
    ///     What this pins: no companion is loaded for a rebuilt PS3 normal map (the pair is reported single-source) and
    ///     the normal map is its rebuilt DDS, which the GPU resolver's raw route parses as a block-compressed payload.
    ///     It holds with or without NifTextureLoader's explicit PS3 check in ConvertDdxNormalPairIfNeeded: a rebuild
    ///     is never BC5, because the reader refuses every format but DXT1, DXT3, DXT5 and RGB, so the Xbox 360 fold
    ///     (BC5 only) could not fire; the reader's format refusal is what guarantees it. Near miss: the GPU parser on
    ///     the container's bytes.
    /// </summary>
    [Fact]
    public void NormalPairAndGpuRoute_TakeTheRebuiltDdsAlone()
    {
        var payload = SyntheticPs3Texture.Stamped(SyntheticPs3Texture.BlockChainBytes(64, 64, 7, 16), 11);
        var normal = SyntheticPs3Texture.FourCc("DXT5", 64, 64, 7, payload);
        var container = SyntheticPs3Texture.Container(normal, SyntheticPs3Texture.BlockLevelBytes(64, 64, 16), true);
        var companionLoads = 0;
        var observations = new List<string>();

        var result = NifTextureLoader.ConvertDdxNormalPairIfNeeded(container, @"textures\t\wall_n.ddx", _ =>
        {
            companionLoads++;
            return container;
        }, observations.Add);
        var gpu = DdsGpuTexturePayloadParser.Parse(result);

        Assert.Equal(normal, result);
        Assert.Equal(0, companionLoads);
        Assert.Equal("single-source", Assert.Single(observations));
        Assert.NotNull(gpu);
        Assert.Equal((64, 64), (gpu.Width, gpu.Height));
        Assert.True(gpu.IsCompressed);
        Assert.Null(DdsGpuTexturePayloadParser.Parse(container));
    }

    /// <summary>
    ///     The resolver the actor and CPU renderers use finds a container under the <c>.dds</c> name a model asks for
    ///     (its <c>.ddx</c> fallback) in a loose folder and decodes it to its DDS's pixels.
    /// </summary>
    [Fact]
    public void Resolver_FindsTheDdxSpellingAndDecodesIt()
    {
        var root = Directory.CreateTempSubdirectory("bmt-ps3-resolver-").FullName;
        try
        {
            var (dds, container) = Chalk();
            Directory.CreateDirectory(Path.Combine(root, "textures", "clutter"));
            File.WriteAllBytes(Path.Combine(root, "textures", "clutter", "chalk.ddx"), container);
            using var source = new NifTextureDirectorySource(root);
            using var resolver = new NifTextureResolver([source]);

            var texture = resolver.GetTexture(@"textures\clutter\chalk.dds");

            Assert.NotNull(texture);
            Assert.Equal(DdsTextureDecoder.Decode(dds)?.Pixels, texture.Pixels);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    ///     The Assets tile and preview decode: exact (no label, no gate) for a container, a stated refusal for a
    ///     refused one, a stated "does not decode here" for a rebuilt DDS the decoder refuses (an edge over 4096). The
    ///     container is a texture container of this decode and not an Xbox 360 DDX.
    /// </summary>
    [Fact]
    public void AssetDecode_IsExactOrStatesWhy()
    {
        var (dds, container) = Chalk();
        var refused = container[..^1];
        var wide = SyntheticPs3Texture.Container(SyntheticPs3Texture.FourCc("DXT1", 8192, 4, 0, new byte[16384]));
        Assert.False(Ps3TextureContainer.TryRebuild(refused, out _, out var reason));

        var decode = AssetTextureDecoding.Decode(container, TestContext.Current.CancellationToken);
        var refusal = AssetTextureDecoding.Decode(refused, TestContext.Current.CancellationToken);
        var undecoded = AssetTextureDecoding.Decode(wide, TestContext.Current.CancellationToken);

        Assert.True(AssetTextureDecoding.IsTextureContainer(container));
        Assert.True(AssetTextureDecoding.IsPs3Container(container));
        Assert.False(AssetTextureDecoding.IsDdx(container));
        Assert.NotNull(decode.Texture);
        Assert.Equal(DdsTextureDecoder.Decode(dds)?.Pixels, decode.Texture.Pixels);
        Assert.Null(decode.ApproximationReason);
        Assert.Null(decode.Diagnostic);
        Assert.Null(decode.Gate);
        Assert.False(decode.Declined);
        Assert.Null(refusal.Texture);
        Assert.NotNull(refusal.Diagnostic);
        Assert.Equal(AssetTextureDecoding.Ps3RefusedKey + "|" + reason,
            refusal.Diagnostic.Resolve(new KeyEchoCatalog()));
        Assert.Null(undecoded.Texture);
        Assert.NotNull(undecoded.Diagnostic);
        Assert.Equal(AssetTextureDecoding.Ps3UndecodedKey, undecoded.Diagnostic.Resolve(new KeyEchoCatalog()));
    }

    /// <summary>
    ///     The persistent tile of a container is drawn, described from the big-endian header, stored under
    ///     <see cref="DdsThumbnailProducer.Ps3Recipe" /> and served from it on the next render. Near miss: the plain
    ///     DDS recipe every 3PZO tile was keyed under before (nothing is found there).
    /// </summary>
    [Fact]
    public void Tile_IsStoredUnderItsOwnRecipe()
    {
        using var fixture = new TileFixture();
        fixture.Write("chalk.ddx", Chalk().Container);
        using var session = fixture.Open();
        var node = Assert.Single(session.Root.Children, child => child.Name == "chalk.ddx");
        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, int.MaxValue);
        Assert.NotNull(read);

        var first = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);
        var second = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);
        var storage = fixture.CacheOwner().TryOpen(TestContext.Current.CancellationToken);
        var ps3Key = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Ps3Recipe, session.SourcePath,
            node.VirtualPath, read, 8, 1);
        var ddsKey = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, session.SourcePath,
            node.VirtualPath, read, 8, 1);

        Assert.NotNull(first.Thumbnail);
        Assert.False(first.CacheHit);
        Assert.Equal(AssetImageInfo.Single(8, 8), first.ImageInfo);
        Assert.True(second.CacheHit);
        Assert.NotNull(storage);
        Assert.NotNull(ps3Key);
        Assert.NotNull(ddsKey);
        Assert.NotNull(storage.TryRead(ps3Key, TestContext.Current.CancellationToken));
        Assert.Null(storage.TryRead(ddsKey, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A refused container's tile states the reason, keeps its size from the header, and stores nothing.
    /// </summary>
    [Fact]
    public void RefusedTile_StatesWhyAndIsNeverStored()
    {
        using var fixture = new TileFixture();
        fixture.Write("chalk.ddx", Chalk().Container[..^1]);
        using var session = fixture.Open();
        var node = Assert.Single(session.Root.Children, child => child.Name == "chalk.ddx");

        var tile = fixture.Producer().Render(session, node, 8, 1, TestContext.Current.CancellationToken);

        Assert.Null(tile.Thumbnail);
        Assert.False(tile.Declined);
        Assert.Equal(AssetImageInfo.Single(8, 8), tile.ImageInfo);
        Assert.NotNull(tile.Diagnostic);
        Assert.StartsWith(AssetTextureDecoding.Ps3RefusedKey + "|", tile.Diagnostic.Resolve(new KeyEchoCatalog()),
            StringComparison.Ordinal);
        Assert.Empty(fixture.StoredTiles());
    }

    /// <summary>
    ///     The PS3 recipe extends the plain one with the rebuild rule's version, and gives the same bytes another key
    ///     than the DDS and DDX recipes, which stay as they were.
    /// </summary>
    [Fact]
    public void Ps3Recipe_NamesTheRebuildRule()
    {
        var read = new GameFileReadResult(
            new GameFileEntry(@"textures\a.ddx", 4, Path.Combine(FixtureRoot, "textures.bsa")), [1, 2, 3, 4]);

        var ps3 = Key(DdsThumbnailProducer.Ps3Recipe, read);
        var dds = Key(DdsThumbnailProducer.Recipe, read);
        var ddx = Key(DdsThumbnailProducer.DdxRecipe, read);

        Assert.StartsWith(DdsThumbnailProducer.Recipe + ";", DdsThumbnailProducer.Ps3Recipe, StringComparison.Ordinal);
        Assert.Contains(Ps3TextureContainer.RebuildVersion, DdsThumbnailProducer.Ps3Recipe, StringComparison.Ordinal);
        Assert.NotEqual(dds, ps3);
        Assert.NotEqual(ddx, ps3);
    }

    /// <summary>
    ///     The model reader keeps the rebuilt DDS as the image (container <c>dds</c>), so model export writes the PC
    ///     file, with no DDX diagnostic. Control: a refused container is kept as its original bytes (container
    ///     <c>3pzo</c>) with the PS3 diagnostic.
    /// </summary>
    [Fact]
    public void ModelReader_KeepsTheRebuiltDds()
    {
        var (dds, container) = Chalk();

        var read = NifModelTextureSourceTests.ReadTextures(NifModelTextureSourceTests.PerPixel(0, @"textures\t\a.dds"),
            (@"textures\t\a.ddx", container)).Document;
        var nif = NifModelTextureSourceTests.PerPixel(0, @"textures\t\a.dds");
        var refused = NifModelTextureSourceTests.ReadTextures(nif, (@"textures\t\a.ddx", container[..^1])).Document;

        var source = Assert.Single(read.Images).Source;
        Assert.NotNull(source);
        Assert.Equal("dds", source.Container);
        Assert.NotNull(source.Original);
        Assert.Equal(dds, source.Original.CopyContent());
        Assert.DoesNotContain(read.Diagnostics, d => d.Code == NifModelTextureSource.DdxHeaderDiagnostic);
        Assert.DoesNotContain(read.Diagnostics, d => d.Code == NifModelTextureSource.Ps3TextureDiagnostic);
        var kept = Assert.Single(refused.Images).Source;
        Assert.NotNull(kept);
        Assert.Equal("3pzo", kept.Container);
        Assert.NotNull(kept.Original);
        Assert.Equal(container[..^1], kept.Original.CopyContent());
        Assert.Contains(refused.Diagnostics, d => d.Code == NifModelTextureSource.Ps3TextureDiagnostic);
    }

    /// <summary>
    ///     A PS3 normal map read by the model reader with SF1 Specular set takes no Xbox 360 <c>_s</c> companion image,
    ///     though one resolves beside it: one image, the normal as its rebuilt DDS. Control: the same fixture of Xbox
    ///     360 DDX files gives the normal and its companion
    ///     (NifModelTextureSourceTests.XboxSpecularCompanion_IsItsOwnImage).
    /// </summary>
    [Fact]
    public void ModelReader_AddsNoXboxSpecularCompanion()
    {
        var (normalDds, normal) = Chalk(seed: 12);
        var (_, specular) = Chalk(seed: 13);

        var document = NifModelTextureSourceTests.ReadTextures(
            NifModelTextureSourceTests.PerPixel(1, "", @"textures\t\wall_n.dds"),
            (@"textures\t\wall_n.ddx", normal), (@"textures\t\wall_s.ddx", specular)).Document;

        var image = Assert.Single(document.Images);
        Assert.NotNull(image.Source);
        Assert.Equal("dds", image.Source.Container);
        Assert.NotEqual(SceneImageOrigin.PlatformCompanion, image.Source.Origin);
        Assert.Equal(normalDds, image.Source.Original?.CopyContent());
    }

    /// <summary>
    ///     The converter tab's column says <c>3PZO</c> for a container; the Xbox 360 spellings and the refusals are
    ///     unchanged.
    /// </summary>
    [Fact]
    public void HeaderFormat_NamesTheContainer()
    {
        Assert.Equal(DdxHeaderFormat.Pzo, DdxHeaderFormat.Describe("3PZO"u8));
        Assert.Equal("3PZO", DdxHeaderFormat.Pzo);
        Assert.Equal(DdxHeaderFormat.Xdo, DdxHeaderFormat.Describe("3XDO"u8));
        Assert.Equal(DdxHeaderFormat.Xdr, DdxHeaderFormat.Describe("3XDR"u8));
        Assert.Equal(DdxHeaderFormat.Invalid, DdxHeaderFormat.Describe("3PZ"u8));
        Assert.Equal(DdxHeaderFormat.Invalid, DdxHeaderFormat.Describe("DDS "u8));
    }

    /// <summary>
    ///     The converter's in-memory route (the Assets export, the repacker, the prototype asset packer, and the BSA
    ///     extractor's converter through <see cref="DdxFormat" />) returns the DDS; a refused container fails with the
    ///     refusal in its notes, never an exception.
    /// </summary>
    [Fact]
    public async Task ConverterInMemory_ReturnsTheDds()
    {
        var (dds, container) = Chalk();
        var format = new DdxFormat();
        Assert.True(format.Initialize());

        var converted = await new DdxConverter().ConvertFromMemoryWithResultAsync(container);
        var refused = await new DdxConverter().ConvertFromMemoryWithResultAsync(container[..^1]);
        var extractor = await format.ConvertAsync(container);

        Assert.True(converted.Success);
        Assert.Equal(dds, converted.OutputData);
        Assert.False(refused.Success);
        Assert.Contains("3PZO", refused.Notes, StringComparison.Ordinal);
        Assert.True(extractor.Success);
        Assert.Equal(dds, extractor.OutputData);
    }

    /// <summary>
    ///     The convert-ddx command's single file and the converter tab's selected files write the DDS; a refused
    ///     container fails with its reason.
    /// </summary>
    [Fact]
    public async Task ConverterFiles_WriteTheDds()
    {
        using var folder = new TempFolder();
        var (dds, container) = Chalk();
        var input = folder.Write("in/chalk.ddx", container);
        var broken = folder.Write("in/broken.ddx", container[..^1]);
        var converter = new DdxConverter();
        var reports = new List<(string Path, string Status, string? Error)>();

        var single = converter.ConvertFile(input, folder.Path("single.dds"));
        var failed = converter.ConvertFile(broken, folder.Path("broken.dds"));
        var selected = await new DdxConverter().ConvertSelectedFilesAsync(folder.Path("in"), folder.Path("out"),
            [input, broken], true, false, (path, status, error) => reports.Add((path, status, error)),
            TestContext.Current.CancellationToken);

        Assert.True(single);
        Assert.Equal(dds,
            await File.ReadAllBytesAsync(folder.Path("single.dds"), TestContext.Current.CancellationToken));
        Assert.False(failed);
        Assert.Equal((2, 1, 1), (converter.Processed, converter.Succeeded, converter.Failed));
        Assert.Equal((1, 1), (selected.Converted, selected.Failed));
        Assert.Equal(dds,
            await File.ReadAllBytesAsync(folder.Path("out/chalk.dds"), TestContext.Current.CancellationToken));
        Assert.Contains(reports,
            report => report.Status == "FAIL" && report.Error?.Contains("3PZO", StringComparison.Ordinal) == true);
    }

    /// <summary>
    ///     The convert-ddx command's directory route with its default PC-friendly merge writes a PS3 normal map and its
    ///     <c>_s</c> map as their rebuilt DDS files: the merge (which re-encodes the normal and deletes the <c>_s</c>
    ///     output) never touches them.
    /// </summary>
    [Fact]
    public async Task ConverterBatch_LeavesRebuiltNormalsUnmerged()
    {
        using var folder = new TempFolder();
        var (normal, normalContainer) = Chalk(seed: 21);
        var (specular, specularContainer) = Chalk(seed: 22);
        folder.Write("in/wall_n.ddx", normalContainer);
        folder.Write("in/wall_s.ddx", specularContainer);

        var result = await new DdxConverter().ConvertBatchAsync(folder.Path("in"), folder.Path("out"), null,
            TestContext.Current.CancellationToken, pcFriendly: true);

        Assert.Equal((2, 0), (result.Converted, result.Failed));
        Assert.Equal(normal,
            await File.ReadAllBytesAsync(folder.Path("out/wall_n.dds"), TestContext.Current.CancellationToken));
        Assert.Equal(specular,
            await File.ReadAllBytesAsync(folder.Path("out/wall_s.dds"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The batch <c>archive extract --convert</c> runs publishes a PS3 normal map and its <c>_s</c> map as their
    ///     rebuilt DDS files, unmerged and unpaired, and retires both sources.
    /// </summary>
    [Fact]
    public async Task ExtractBatch_PublishesRebuiltPairUnmerged()
    {
        using var folder = new TempFolder();
        var (normal, normalContainer) = Chalk(seed: 31);
        var (specular, specularContainer) = Chalk(seed: 32);
        var normalPath = folder.Write("wall_n.ddx", normalContainer);
        var specularPath = folder.Write("wall_s.ddx", specularContainer);

        var result = await DdxBatchHelper.ConvertExtractedAsync([normalPath, specularPath], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((2, 0), (result.Converted, result.Failed));
        Assert.Equal(normal,
            await File.ReadAllBytesAsync(folder.Path("wall_n.dds"), TestContext.Current.CancellationToken));
        Assert.Equal(specular,
            await File.ReadAllBytesAsync(folder.Path("wall_s.dds"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(normalPath));
        Assert.False(File.Exists(specularPath));
    }

    /// <summary>
    ///     A PS3 3PZO <c>.ddx</c> whose <c>.dds</c> twin is among the same extraction's outputs is kept, not converted
    ///     (the New Vegas PS3 archive's <c>pipboyarm01</c> and <c>_n</c>); a 3PZO without one is converted. The twin
    ///     is found whatever the spelling of the paths (a "." step is normalized away).
    /// </summary>
    [Fact]
    public void ArchiveTwins_AreKeptOutOfTheBatch()
    {
        using var folder = new TempFolder();
        var twin = folder.Write("pipboyarm01.ddx", Chalk(seed: 43).Container);
        var alone = folder.Write("pipboyarm02.ddx", Chalk(seed: 44).Container);
        string[] extracted =
            [twin, alone, folder.Path(Path.Combine(".", "pipboyarm01.dds")), folder.Path("other.dds")];

        var convert = DdxBatchHelper.WithoutArchiveTwins([twin, alone], extracted, out var kept);

        Assert.Equal(new[] { alone }, convert);
        var pair = Assert.Single(kept);
        Assert.Equal(twin, pair.Ddx);
        Assert.Equal(Path.ChangeExtension(twin, ".dds"), pair.Dds);
        Assert.Equal(new[] { twin, alone },
            DdxBatchHelper.WithoutArchiveTwins([twin, alone], [twin, alone], out var none));
        Assert.Empty(none);
    }

    /// <summary>
    ///     An Xbox 360 <c>.ddx</c> (3XDO) with a <c>.dds</c> twin, as the April 2010 Xbox 360 prototype's textures
    ///     archive holds eight, is still handed to the converter and nothing is reported kept: the twin rule is the PS3
    ///     container's only, and the converter keeps its behavior there (the converted <c>.ddx</c> replaces the
    ///     <c>.dds</c> when the mode overwrites). So is a <c>.ddx</c> whose mark cannot be read (a missing file). Near
    ///     miss: the rule as first staged, which kept every twin whatever its mark.
    /// </summary>
    [Fact]
    public void XboxDdxTwin_IsStillConverted()
    {
        using var folder = new TempFolder();
        var xbox = folder.Write("spacesuit.ddx", SyntheticDdxFiles.Build("3XDO", 8, 8, SyntheticDdxFiles.Dxt1,
            SyntheticDdxFiles.IndexStampedBlocks(4, 8)));
        var missing = folder.Path("outfit21f.ddx");
        string[] extracted = [xbox, folder.Path("spacesuit.dds"), missing, folder.Path("outfit21f.dds")];

        var convert = DdxBatchHelper.WithoutArchiveTwins([xbox, missing], extracted, out var kept);

        Assert.Equal(new[] { xbox, missing }, convert);
        Assert.Empty(kept);
    }

    /// <summary>
    ///     The near miss the twin rule exists for: the batch alone, with the overwrite the bsa convert command and the
    ///     GUI pass, replaces the archive's own <c>.dds</c> (a different picture) with the rebuilt <c>.ddx</c>; after
    ///     the rule the archive's <c>.dds</c> and the <c>.ddx</c> are both kept as they were.
    /// </summary>
    [Fact]
    public async Task ArchiveTwin_IsNotOverwritten()
    {
        using var folder = new TempFolder();
        var (rebuilt, container) = Chalk(seed: 41);
        var archiveDds = SyntheticPs3Texture.FourCc("DXT3", 8, 8, 0, SyntheticPs3Texture.Stamped(64, 42));
        var ddx = folder.Write("pipboyarm01.ddx", container);
        var dds = folder.Write("pipboyarm01.dds", archiveDds);

        var convert = DdxBatchHelper.WithoutArchiveTwins([ddx], [ddx, dds], out _);
        var kept = await DdxBatchHelper.ConvertExtractedAsync(convert, true,
            cancellationToken: TestContext.Current.CancellationToken);
        var keptDds = await File.ReadAllBytesAsync(dds, TestContext.Current.CancellationToken);
        var nearMiss = await DdxBatchHelper.ConvertExtractedAsync([ddx], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, kept.TotalFiles);
        Assert.Equal(archiveDds, keptDds);
        Assert.Equal(1, nearMiss.Converted);
        Assert.Equal(rebuilt, await File.ReadAllBytesAsync(dds, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(ddx));
    }

    /// <summary>
    ///     The GPU resolver's persistent key gains <see cref="NifGpuTextureResolver.DdxSpellingCacheRevision" /> for a
    ///     request that can resolve through a <c>.ddx</c> entry, so a negative an earlier build stored for a PS3
    ///     texture is never served again; a request with no <c>.ddx</c> spelling keeps its key. The keys before this
    ///     package are pinned from the clone's BuildPersistentCacheKey: the source-set identity, "|" and the request
    ///     path, with "|x360-normal-spec-v1" after it for a paired Xbox 360 normal map.
    /// </summary>
    [Fact]
    public void GpuPersistentKey_ChangesOnlyForADdxSpelling()
    {
        const string identity = "decoder=7\nFALLOUT - TEXTURES.BSA|1|2\n";
        var chalk = identity + "|" + @"textures\clutter\chalk.dds";
        var paired = identity + "|" + @"textures\t\wall_n.dds" + "|x360-normal-spec-v1";
        var plain = identity + "|" + @"textures\clutter\plain.dds";
        Func<string, bool> holdsDdx = path => path is @"textures\clutter\chalk.ddx" or @"textures\t\wall_n.ddx"
            or @"textures\clutter\plain.ddx" or @"textures\clutter\icon.ddx";

        Assert.Equal(chalk + "|ddx-3pzo-v1",
            NifGpuTextureResolver.ScopeDdxSpellingRevision(chalk, @"textures\clutter\chalk.dds", holdsDdx));
        Assert.Equal(paired + "|ddx-3pzo-v1",
            NifGpuTextureResolver.ScopeDdxSpellingRevision(paired, @"textures\t\wall_n.dds", holdsDdx));
        Assert.Equal(identity + "|icon|ddx-3pzo-v1",
            NifGpuTextureResolver.ScopeDdxSpellingRevision(identity + "|icon", @"textures\clutter\icon.ddx", holdsDdx));
        Assert.Equal(plain, NifGpuTextureResolver.ScopeDdxSpellingRevision(plain, @"textures\clutter\plain.dds",
            _ => false));
        Assert.Equal(identity + "|t", NifGpuTextureResolver.ScopeDdxSpellingRevision(identity + "|t",
            @"textures\clutter\plain.tga", holdsDdx));
    }

    /// <summary>The gallery and extraction strings exist, are plain, and take exactly their arguments.</summary>
    [Theory]
    [InlineData(AssetTextureDecoding.Ps3RefusedKey, 1)]
    [InlineData(AssetTextureDecoding.Ps3UndecodedKey, 0)]
    [InlineData("Cli_DdxBatch_ArchiveTwinKept", 2)]
    [InlineData("BsaExtractor_ArchiveTwinKept", 2)]
    public void Strings_ExistAndTakeTheirArguments(string key, int arguments)
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        var values = Enumerable.Range(1, arguments).Select(value => (object?)value).ToArray();

        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        Assert.DoesNotContain("{", string.Format(culture, text, values), StringComparison.Ordinal);
        if (arguments > 0)
        {
            Assert.Throws<FormatException>(() => string.Format(culture, text, values[..^1]));
        }
    }

    /// <summary>A persistent key for the given recipe over a fixed read.</summary>
    private static ThumbnailCacheKey Key(string recipe, GameFileReadResult read)
    {
        var key = PersistentThumbnailKey.TryCreate(recipe, FixtureRoot, read.Entry.Path, read, 16, 1);
        Assert.NotNull(key);
        return key;
    }

    /// <summary>An 8 x 8 DXT1 of four levels (chalk's shape) and its one-stream container.</summary>
    private static (byte[] Dds, byte[] Container) Chalk(int seed = 1)
    {
        var dds = SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, seed));
        return (dds, SyntheticPs3Texture.Container(dds));
    }

    /// <summary>A temporary folder this test owns.</summary>
    private sealed class TempFolder : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("bmt-ps3-convert-").FullName;

        internal string Path(string relative) => System.IO.Path.Combine(_root, relative);

        internal string Write(string relative, byte[] bytes)
        {
            var path = Path(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        public void Dispose() => Directory.Delete(_root, true);
    }

    /// <summary>
    ///     A loose source and a dedicated cache directory, both in one temporary directory this test owns.
    /// </summary>
    private sealed class TileFixture : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("bmt-ps3-tiles-").FullName;

        private string SourcePath => Path.Combine(_root, "source");

        private string CachePath => Path.Combine(_root, "cache");

        internal void Write(string name, byte[] bytes)
        {
            Directory.CreateDirectory(SourcePath);
            File.WriteAllBytes(Path.Combine(SourcePath, name), bytes);
        }

        internal ApplicationThumbnailCache CacheOwner() => new("BmtPs3TileTests", CachePath);

        internal DdsThumbnailProducer Producer() => new(CacheOwner());

        internal AssetBrowseSession Open()
        {
#pragma warning disable CA2000 // ownership passes to the returned session, which disposes it; the catch below
            var fileSystem = new LooseFileSystem(SourcePath);
#pragma warning restore CA2000
            try
            {
                var root = AssetTreeBuilder.Build(fileSystem, "source");
                return new AssetBrowseSession(fileSystem, "source", SourcePath, root);
            }
            catch
            {
                fileSystem.Dispose();
                throw;
            }
        }

        internal string[] StoredTiles() => Directory.Exists(CachePath)
            ? Directory.GetFiles(CachePath, "*.thumb", SearchOption.AllDirectories)
            : [];

        public void Dispose() => Directory.Delete(_root, true);
    }

    /// <summary>Resolves a message to its key and its arguments in invariant form, so a test can read both.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key) => key;

        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|",
                arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
