using BethesdaMultitool.Core.Analysis;
using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class AssetSelectionExtractionTests : IDisposable
{
    private static readonly AssetExtractionOptions Original = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-checked-export-");
    private string Input => _root.CreateSubdirectory("source").FullName;
    private string Output => Path.Combine(_root.FullName, "out");

    public void Dispose() => _root.Delete(true);

    [Fact]
    public async Task OriginalRefusesInputReplacementAndStaleProvenance()
    {
        var path = Path.Combine(Input, "one.bin");
        File.WriteAllBytes(path, [1, 2, 3]);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var node = Assert.Single(session.Root.Children);
        var protectedResult = await Extract(session, node, Original, Input);
        Assert.False(protectedResult.Success);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        var stale = new AssetNode(node.Name, node.VirtualPath, node.Kind, node.Size, "retired-source");
        var rejected = await Extract(session, stale, Original);
        Assert.False(rejected.Success);
        Assert.False(Directory.Exists(Output));
        var original = await Extract(session, node, Original);
        Assert.True(original.Success, original.Error);
        Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(original.OutputPath!));
    }

    [Fact]
    public async Task WritesOnlyStoredMipLevelsPreservesDdsAndLaysOutDebugAtlas()
    {
        var dds = TwoLevelDds();
        File.WriteAllBytes(Path.Combine(Input, "test.dds"), dds);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var node = Assert.Single(session.Root.Children);
        var texture = await Extract(session, node, Original with { Texture = "dds", SeparateMips = true });
        Assert.True(texture.Success, texture.Error);
        Assert.Equal(dds, File.ReadAllBytes(Path.Combine(Output, "test.dds")));
        var storedMip = File.ReadAllBytes(Path.Combine(Output, "test_mip01.dds"));
        Assert.Equal(dds[^4..], storedMip[128..]);
        Assert.Equal(dds[76..108], storedMip[76..108]);
        var png = await Extract(session, node, Original with { Texture = "png", SeparateMips = true, Atlas = true });
        Assert.True(png.Success, png.Error);
        var top = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "test.png")));
        var lower = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "test_mip01.png")));
        var atlas = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "test_atlas.png")));
        Assert.Equal((2, 2), (top.Width, top.Height));
        Assert.Equal((1, 1), (lower.Width, lower.Height));
        Assert.Equal(new byte[] { 6, 42, 253, 190 }, lower.Pixels);
        Assert.Equal((3, 2), (atlas.Width, atlas.Height));
        Assert.Equal(lower.Pixels, atlas.Pixels[8..12]);
        Assert.Equal(2, Directory.GetFiles(Output, "*_mip*.png").Length);
    }

    [Fact]
    public async Task SeparateSignedNormalMapMipsKeepTheirSignedBlocks()
    {
        var header = TwoLevelDds()[..128];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 0xA1007);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), 16);
        header.AsSpan(80, 28).Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(80), 4);
        "BC5S"u8.CopyTo(header.AsSpan(84));
        byte[] lowerBlock = [0x80, 0x7f, 1, 2, 3, 4, 5, 6, 0xaa, 0x11, 1, 2, 3, 4, 5, 6];
        File.WriteAllBytes(Path.Combine(Input, "normal.dds"), [.. header, .. new byte[16], .. lowerBlock]);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var output = await Extract(session, Assert.Single(session.Root.Children), Original with { Texture = "dds", SeparateMips = true });
        Assert.True(output.Success, output.Error);
        var mip = File.ReadAllBytes(Path.Combine(Output, "normal_mip01.dds"));
        Assert.Equal("BC5S"u8.ToArray(), mip[84..88]);
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(mip.AsSpan(16)));
        Assert.Equal(lowerBlock, mip[128..]);
    }

    [Fact]
    public async Task TopLevelPngSkipsDdsRowPaddingAndDoesNotRequireLowerMipBytes()
    {
        var header = TwoLevelDds()[..128];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), 12);
        byte[] pixels = [12, 24, 36, 255, 48, 60, 72, 255, 84, 96, 108, 255, 120, 132, 144, 255];
        byte[] stored = [.. header, .. pixels[..8], 15, 15, 15, 15, .. pixels[8..], 27, 27, 27, 27];
        File.WriteAllBytes(Path.Combine(Input, "padded.dds"), stored);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var exported = await Extract(session, Assert.Single(session.Root.Children), Original with { Texture = "png" });
        Assert.True(exported.Success, exported.Error);
        Assert.Equal(pixels, PngImageDecoder.Decode(File.ReadAllBytes(exported.OutputPath!)).Pixels);
        Assert.Single(Directory.GetFiles(Output));
    }

    [Fact]
    public async Task ExistingMipPreventsPublishingAnIncompleteSet()
    {
        File.WriteAllBytes(Path.Combine(Input, "test.dds"), TwoLevelDds());
        using var session = AssetBrowseSession.OpenFolder(Input);
        var node = Assert.Single(session.Root.Children);
        Directory.CreateDirectory(Output);
        var occupied = Path.Combine(Output, "test_mip01.png");
        File.WriteAllText(occupied, "keep");
        var results = new Results();
        await AssetSelectionExtraction.RunAsync(session, [node], Original with { Texture = "png", SeparateMips = true },
            Output, false, results, _ => { }, TestContext.Current.CancellationToken);
        Assert.False(Assert.Single(results).Success);
        Assert.Equal(occupied, Assert.Single(Directory.GetFiles(Output)));
        Assert.Equal("keep", File.ReadAllText(occupied));
    }

    [Fact]
    public async Task ArenaSheetAndSelectedPaletteUseTheGamesFramesAndColors()
    {
        File.WriteAllBytes(Path.Combine(Input, "STAFDUNG.CIF"), ArenaPaletteFixture.Cif(8));
        File.WriteAllBytes(Path.Combine(Input, "PAL.COL"), ArenaPaletteFixture.Col(255));
        File.WriteAllBytes(Path.Combine(Input, "HIGHROCK.IMG"), ArenaPaletteFixture.Image(blue6: 63, embedded: true));
        File.WriteAllBytes(Path.Combine(Input, "LOGBOOK.IMG"), ArenaPaletteFixture.Image(green6: 63, embedded: true));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var node = Assert.Single(session.Root.Children, n => n.Name == "STAFDUNG.CIF");
        var green = await Extract(session, node, Original with { Bitmap = "dds", Palette = "LOGBOOK.IMG" });
        Assert.True(green.Success, green.Error);
        Assert.Equal(8, Directory.GetFiles(Output, "*.dds").Length);
        var pixels = DdsTextureDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "STAFDUNG_frame007.dds")))!.Pixels;
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, pixels[4..8]);
        // Each staff-map frame already takes its own province's palette, so all applicable palettes writes the
        // sheet once, not once per screen palette the folder holds (PAL.COL, HIGHROCK.IMG, LOGBOOK.IMG).
        var sheets = await Extract(session, node, Original with { Bitmap = "png", SpriteSheet = true, AllPalettes = true });
        Assert.True(sheets.Success, sheets.Error);
        Assert.Equal("STAFDUNG_sheet.png", Path.GetFileName(Assert.Single(Directory.GetFiles(Output, "*_sheet.png"))));
        var blue = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "STAFDUNG_sheet.png")));
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, blue.Pixels[4..8]);
    }

    /// <summary>
    ///     All applicable palettes writes a province map once per province palette the source has and a world sprite
    ///     once (owner, December 7). Near miss: every screen palette present, which gave BARREL.IMG 23 pictures.
    /// </summary>
    [Fact]
    public async Task AllApplicablePalettesWritesOnlyTheGamesPalettes()
    {
        // TOWN.IMG is one of the headerless province maps (ArenaImgDecoder.RawImgOverride): 9 x 10 raw pixels here.
        File.WriteAllBytes(Path.Combine(Input, "TOWN.IMG"), ArenaPaletteFixture.Raw(90));
        File.WriteAllBytes(Path.Combine(Input, "BARREL.IMG"), ArenaPaletteFixture.Image());
        File.WriteAllBytes(Path.Combine(Input, "PAL.COL"), ArenaPaletteFixture.Col(255));
        File.WriteAllBytes(Path.Combine(Input, "HIGHROCK.IMG"), ArenaPaletteFixture.Image(blue6: 63, embedded: true));
        File.WriteAllBytes(Path.Combine(Input, "HAMERFEL.IMG"), ArenaPaletteFixture.Image(green6: 63, embedded: true));
        File.WriteAllBytes(Path.Combine(Input, "LOGBOOK.IMG"), ArenaPaletteFixture.Image(red6: 63, green6: 63, embedded: true));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var options = Original with { Bitmap = "png", AllPalettes = true };
        var town = await Extract(session, Assert.Single(session.Root.Children, n => n.Name == "TOWN.IMG"), options);
        Assert.True(town.Success, town.Error);
        Assert.Equal(["TOWN_HAMERFEL.png", "TOWN_HIGHROCK.png"],
            Directory.GetFiles(Output, "TOWN*.png").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        var green = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "TOWN_HAMERFEL.png")));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, green.Pixels[4..8]);
        var barrel = await Extract(session, Assert.Single(session.Root.Children, n => n.Name == "BARREL.IMG"), options);
        Assert.True(barrel.Success, barrel.Error);
        Assert.Equal("BARREL.png", Path.GetFileName(Assert.Single(Directory.GetFiles(Output, "BARREL*"))));
        var red = PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(Output, "BARREL.png")));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, red.Pixels[4..8]);
    }

    [Fact]
    public async Task ConsoleNifExportsLittleEndianAndGlb()
    {
        File.WriteAllBytes(Path.Combine(Input, "object.nif"), AssetNifPreviewSourceTests.Triangle(bigEndian: true, null));
        using var session = AssetBrowseSession.OpenFolder(Input);
        var node = Assert.Single(session.Root.Children);
        var pc = await Extract(session, node, Original with { PcMeshes = true });
        Assert.True(pc.Success, pc.Error);
        Assert.False(NifParser.Parse(File.ReadAllBytes(pc.OutputPath!))!.IsBigEndian);
        var glb = await Extract(session, node, Original with { Mesh = "glb" });
        Assert.True(glb.Success, glb.Error);
        Assert.True(File.ReadAllBytes(glb.OutputPath!).AsSpan().StartsWith("glTF"u8));
    }

    [Fact]
    public async Task MountedDonorArchiveUsesMemberPathAndPreservesExportFolder()
    {
        var dump = Path.Combine(Input, "capture.dmp");
        File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60]]);
        var data = _root.CreateSubdirectory("Retail").CreateSubdirectory("Data").FullName;
        var plugin = Path.Combine(data, "FalloutNV.esm");
        File.WriteAllBytes(plugin, []);
        using (var bsa = new BsaWriter())
        {
            bsa.AddFile(@"meshes\clutter\object.nif", AssetNifPreviewSourceTests.Triangle(false));
            bsa.Write(Path.Combine(data, "Meshes.bsa"));
        }
        var analysis = new AnalysisResult { FilePath = dump, FileSize = 64 };
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(dump), dumpLoadOrder: [plugin],
            dumpAnalysis: analysis);
        var tree = await source.Session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        var mesh = Assert.Single(DumpAssetBrowseTests.Leaves(tree), n => n.Name == "object.nif");
        var glb = await Extract(source.Session, mesh, Original with { Mesh = "glb" });
        Assert.True(glb.Success, glb.Error);
        Assert.Equal(Path.Combine(Output, "Load Order", "01 - Retail", "meshes", "clutter", "object.glb"), glb.OutputPath,
            ignoreCase: true);
        Assert.True(File.ReadAllBytes(glb.OutputPath!).AsSpan().StartsWith("glTF"u8));
    }

    [Fact]
    public async Task RecoveredRuntimeMeshWritesItsBlenderFileFromTheCapturedMesh()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new ModelConvertOptions("blend");
        var env = await BethesdaModelWorkflow.CreateWriters().PreflightAsync(options, token);
        Assert.SkipWhen(env.ExecutablePath is null, "Blender is not installed.");
        var captured = new ExtractedMesh { VertexCount = 3, Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0], TriangleIndices = [0, 1, 2] };
        await using var source = OpenCapture(captured);
        var tree = await source.Session.EnsureTreeAsync(token);
        var node = Assert.Single(DumpAssetBrowseTests.Leaves(tree), n => n.IsRecoveredRuntimeMesh);
        var blend = await Extract(source.Session, node, Original with { Mesh = "blend" });
        Assert.True(blend.Success, blend.Error);
        Assert.True(new FileInfo(blend.OutputPath!).Length > 1000);
    }

    /// <summary>
    ///     The Blender file of a recovered runtime mesh is built from the captured mesh and not from the file the list
    ///     shows for it: once the list is built, the captured triangle is made to name a vertex the mesh does not have,
    ///     and the request is refused with the captured mesh's own message while the listed file is still whole. Needs
    ///     no Blender: the document is built before any writer runs.
    /// </summary>
    [Fact]
    public async Task RecoveredRuntimeMeshIsReadFromTheCaptureNotFromItsListedFile()
    {
        var token = TestContext.Current.CancellationToken;
        var captured = new ExtractedMesh { VertexCount = 3, Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0], TriangleIndices = [0, 1, 2] };
        await using var source = OpenCapture(captured);
        var tree = await source.Session.EnsureTreeAsync(token);
        var node = Assert.Single(DumpAssetBrowseTests.Leaves(tree), n => n.IsRecoveredRuntimeMesh);
        var listed = await Extract(source.Session, node, Original with { Mesh = "glb" });
        Assert.True(listed.Success, listed.Error);
        Assert.True(File.ReadAllBytes(listed.OutputPath!).AsSpan().StartsWith("glTF"u8));
        captured.TriangleIndices![2] = 7;
        var blend = await Extract(source.Session, node, Original with { Mesh = "blend" }, Path.Combine(_root.FullName, "second"));
        Assert.False(blend.Success);
        Assert.Equal("A captured triangle names a vertex the mesh does not have.", blend.Error);
    }

    /// <summary>
    ///     Put every file in the destination folder itself: files from two folders land in the root, and nothing
    ///     else is made there. Near miss: the stored folders kept.
    /// </summary>
    [Fact]
    public async Task OneFolderWritesEveryFileInTheRoot()
    {
        Directory.CreateDirectory(Path.Combine(Input, "meshes", "a"));
        Directory.CreateDirectory(Path.Combine(Input, "textures", "b"));
        File.WriteAllBytes(Path.Combine(Input, "meshes", "a", "x.nif"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(Input, "textures", "b", "y.dds"), [4, 5]);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var nodes = AssetTreeWalk.Leaves(session.Root).ToArray();
        var results = new Results();

        await AssetSelectionExtraction.RunAsync(session, nodes, Original with { OneFolder = true }, Output, false,
            results, _ => { }, TestContext.Current.CancellationToken);

        Assert.Equal(2, results.Count);
        Assert.All(results, result => Assert.True(result.Success, result.Error));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(Output, "x.nif")));
        Assert.Equal(new byte[] { 4, 5 }, File.ReadAllBytes(Path.Combine(Output, "y.dds")));
        Assert.Empty(Directory.GetDirectories(Output));
    }

    /// <summary>
    ///     With one folder, a second file of the same name fails through the existing rule and never replaces the
    ///     first, even with Replace existing outputs on. Near miss: the second silently overwriting the first.
    /// </summary>
    [Fact]
    public async Task OneFolderFailsTheSecondFileOfAName()
    {
        Directory.CreateDirectory(Path.Combine(Input, "meshes", "a"));
        Directory.CreateDirectory(Path.Combine(Input, "meshes", "b"));
        File.WriteAllBytes(Path.Combine(Input, "meshes", "a", "x.nif"), [1]);
        File.WriteAllBytes(Path.Combine(Input, "meshes", "b", "x.nif"), [2]);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var leaves = AssetTreeWalk.Leaves(session.Root).ToArray();
        var first = Assert.Single(leaves, node => node.VirtualPath.Replace('\\', '/').EndsWith("a/x.nif", StringComparison.Ordinal));
        var second = Assert.Single(leaves, node => node.VirtualPath.Replace('\\', '/').EndsWith("b/x.nif", StringComparison.Ordinal));
        var results = new Results();

        await AssetSelectionExtraction.RunAsync(session, [first, second], Original with { OneFolder = true }, Output,
            true, results, _ => { }, TestContext.Current.CancellationToken);

        Assert.Equal(2, results.Count);
        Assert.True(results[0].Success, results[0].Error);
        Assert.False(results[1].Success);
        Assert.StartsWith("Another checked asset already wrote", results[1].Error, StringComparison.Ordinal);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(Output, "x.nif")));
        Assert.Single(Directory.GetFiles(Output, "*", SearchOption.AllDirectories));
    }

    /// <summary>Each selection's index is reported before any of its results, in the selection's order.</summary>
    [Fact]
    public async Task StartedComesBeforeEachSelectionsResult()
    {
        File.WriteAllBytes(Path.Combine(Input, "one.bin"), [1]);
        File.WriteAllBytes(Path.Combine(Input, "two.bin"), [2]);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var one = Assert.Single(session.Root.Children, node => node.Name == "one.bin");
        var two = Assert.Single(session.Root.Children, node => node.Name == "two.bin");
        var events = new Events();

        await AssetSelectionExtraction.RunAsync(session, [two, one], Original, Output, false, events, _ => { },
            TestContext.Current.CancellationToken, events);

        Assert.Equal(["start 0", two.VirtualPath, "start 1", one.VirtualPath], events);
    }

    /// <summary>
    ///     A PC NIF written from a console NIF that lost something carries the converter's notes (Model Tools' batch
    ///     showed "Converted (partial). notes"); a whole conversion carries none. Near miss: the notes dropped.
    /// </summary>
    [Fact]
    public async Task APartialNifConversionCarriesItsNotes()
    {
        var payload = NifSkyrimXboxGeometryProfilesTests.Payload(0x276, "PncUt", 3);
        var firstRow = payload.Length - 8 - 3 * 24;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(firstRow + 16), 0x7e00); // NaN in U
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(firstRow + 24 + 18), 0xfc00); // -infinity in V
        File.WriteAllBytes(Path.Combine(Input, "partial.nif"),
            NifSkyrimXboxGeometryProfilesTests.StaticFile("NiTriShape", payload: payload));
        File.WriteAllBytes(Path.Combine(Input, "whole.nif"), AssetNifPreviewSourceTests.Triangle(bigEndian: true, null));
        using var session = AssetBrowseSession.OpenFolder(Input);

        var partial = await Extract(session, Assert.Single(session.Root.Children, node => node.Name == "partial.nif"),
            Original with { PcMeshes = true });
        var whole = await Extract(session, Assert.Single(session.Root.Children, node => node.Name == "whole.nif"),
            Original with { PcMeshes = true });

        Assert.True(partial.Success, partial.Error);
        var note = Assert.IsType<DocumentText>(partial.Note).Resolve(English);
        Assert.Contains("block 2", note, StringComparison.Ordinal);
        Assert.Contains("2 nonfinite UV component(s) replaced with zero", note, StringComparison.Ordinal);
        Assert.True(whole.Success, whole.Error);
        Assert.Null(whole.Note);
    }

    /// <summary>
    ///     With Convert textures on, a PS3 .ddx (3PZO) whose .dds twin is checked too is written as stored with a note
    ///     naming both, and the .dds is written as well. Near miss: the converted .ddx and the .dds both writing
    ///     pipboyarm01.dds, so one fails.
    /// </summary>
    [Fact]
    public async Task APs3ArchiveTwinIsKeptAsStored()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Input, "textures", "pipboy3000")).FullName;
        byte[] container = [.. "3PZO"u8, 9, 8, 7, 6];
        var dds = TwoLevelDds();
        File.WriteAllBytes(Path.Combine(folder, "pipboyarm01.ddx"), container);
        File.WriteAllBytes(Path.Combine(folder, "pipboyarm01.dds"), dds);
        using var session = AssetBrowseSession.OpenFolder(Input);
        var leaves = AssetTreeWalk.Leaves(session.Root).ToArray();
        var ddxNode = Assert.Single(leaves, node => node.Name == "pipboyarm01.ddx");
        var ddsNode = Assert.Single(leaves, node => node.Name == "pipboyarm01.dds");
        var results = new Results();

        await AssetSelectionExtraction.RunAsync(session, [ddxNode, ddsNode], Original with { Texture = "dds" }, Output,
            false, results, _ => { }, TestContext.Current.CancellationToken);

        var kept = Assert.Single(results, result => result.VirtualPath == ddxNode.VirtualPath);
        Assert.True(kept.Success, kept.Error);
        Assert.Equal(container, File.ReadAllBytes(kept.OutputPath!));
        Assert.Equal(English.Format(AssetArchiveTwins.NoteKey, ddxNode.VirtualPath, ddsNode.VirtualPath),
            Assert.IsType<DocumentText>(kept.Note).Resolve(English));
        var twin = Assert.Single(results, result => result.VirtualPath == ddsNode.VirtualPath);
        Assert.True(twin.Success, twin.Error);
        Assert.Equal(dds, File.ReadAllBytes(twin.OutputPath!));
        Assert.Null(twin.Note);
    }

    private BethesdaBrowseSource OpenCapture(ExtractedMesh captured)
    {
        var dump = Path.Combine(Input, "capture.dmp");
        File.WriteAllBytes(dump, [.. "MDMP"u8, .. new byte[60]]);
        var analysis = new AnalysisResult { FilePath = dump, FileSize = 64, RuntimeMeshes = [captured] };
        return BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(dump), dumpAnalysis: analysis);
    }

    private async Task<AssetExportResult> Extract(AssetBrowseSession session, AssetNode node, AssetExtractionOptions options,
        string? destination = null)
    {
        var progress = new Results();
        await AssetSelectionExtraction.RunAsync(session, [node], options, destination ?? Output, true, progress,
            _ => { }, TestContext.Current.CancellationToken);
        return Assert.Single(progress);
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult result) => Add(result);
    }

    /// <summary>The starts ("start" and the index) and the results' paths, in the order they were reported.</summary>
    private sealed class Events : List<string>, IProgress<AssetExportResult>, IProgress<int>
    {
        public void Report(AssetExportResult value) => Add(value.VirtualPath);

        public void Report(int value) => Add("start " + value.ToString(CultureInfo.InvariantCulture));
    }

    private static byte[] TwoLevelDds()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("DDS "u8);
        foreach (var word in new uint[] {124, 0x2100f, 2, 2, 8, 0, 2}) writer.Write(word);
        writer.Write(new byte[44]);
        foreach (var word in new uint[] {32, 0x41, 0, 32, 255, 65280, 16711680, 4278190080,
            0x401008, 0, 0, 0, 0}) writer.Write(word);
        writer.Write(new byte[16]);
        writer.Write(new byte[] { 6, 42, 253, 190 });
        return stream.ToArray();
    }
}
