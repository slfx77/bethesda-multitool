using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     Opt-in checks of the Arena scene readers against the retail install (<c>RUN_BUCKET_B=1</c>): START.MIF (loose only)
///     and MAGE6.MIF (GLOBAL.BSA only) read textured with their start points where A.EXE puts them, and every retail map
///     and wilderness chunk is claimed by its own reader and reads.
/// </summary>
/// <remarks>
///     <para>
///         The pinned figures were measured on 2026-10-07 by an independent Python walk of GLOBAL.BSA and the data folder
///         (loose files shadowing archived ones, the game's precedence): 550 distinct maps (533 archived, 21 loose, 4 in
///         both) holding 726 levels, 140 set start points, 512 LOCK and 1,436 TRIG entries; 70 distinct RMD chunks; every
///         INFO-named .INF, TCN.INF and TWN.INF present; every voxel texture the 98 .INF files name present, 64 x 64, and
///         every .SET holding the tiles its line declares. START.MIF: 50 x 50, one level (START.INF), its start point
///         (192, 3392) on voxel (1, 26), MAP1 0. MAGE6.MIF: 25 x 25, two levels (MAGE.INF, INT.INF), its start point
///         (1472, 2880) on voxel (11, 22), MAP1 0.
///     </para>
///     <para>
///         The Arena install is not moddable the way the Fallout ones are, so these counts are pinned deliberately: a change
///         means the data changed (the convention <c>ArenaRetailInstallTests</c> states).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaSceneRetailTests
{
    private const int RetailMaps = 550;
    private const int RetailLevels = 726;
    private const int RetailChunks = 70;
    private const int RetailStarts = 140;
    private const int RetailLocks = 512;
    private const int RetailTriggers = 1436;

    /// <summary>START.MIF's start point in the document frame: (128 x 50 - 192, 0, 3392).</summary>
    private static readonly float[] StartMifStartPosition = [6208f, 0f, 3392f];

    /// <summary>MAGE6.MIF's two level scenes, the first the default.</summary>
    private static readonly string[] Mage6SceneNames = ["MAGE6_L00", "MAGE6_L01"];

    /// <summary>The .INF each MAGE6.MIF level names, in level order.</summary>
    private static readonly string[] Mage6InfNames = ["MAGE.INF", "INT.INF"];

    /// <summary>
    ///     START.MIF reads as one textured scene (every slot of START.INF resolved through GLOBAL.BSA and PAL.COL, every
    ///     image decoded) whose start point sits at (128 x 50 - 192, 0, 3392) = (6208, 0, 3392), column 1 and row 26, an
    ///     open voxel.
    /// </summary>
    [Fact]
    public async Task StartMif_ReadsTexturedWithItsStartPointWhereTheGameDrawsIt()
    {
        var root = RequireArenaRoot();
        var path = Path.Combine(root, "START.MIF");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("START.MIF"));
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        var document = ArenaSceneTestData.Read(bytes, "START.MIF", purpose: ModelReadPurpose.Conversion,
            resolver: companions.ResolveAsync).Document;

        Assert.Equal("START", Assert.Single(document.Scenes).Name);
        AssertTextured(document);
        var start = Assert.Single(Markers(document), static marker => marker["kind"]!.GetValue<string>() == "start");
        Assert.Equal(1, start["column"]!.GetValue<int>());
        Assert.Equal(26, start["row"]!.GetValue<int>());
        Assert.Equal(StartMifStartPosition,
            start["documentPosition"]!.AsArray().Select(static value => value!.GetValue<float>()));
        var map = ArenaMifFile.Parse(bytes, "START.MIF");
        Assert.Equal(ArenaVoxelKind.Air, ArenaSceneAssembler.Classify(map.Levels[0].Map1[1 + 26 * map.Width]));
    }

    /// <summary>
    ///     MAGE6.MIF, read out of GLOBAL.BSA, is two scenes (MAGE6_L00 the default, MAGE6_L01), each level textured through
    ///     its own enciphered .INF (MAGE.INF, INT.INF), with its start point on voxel (11, 22).
    /// </summary>
    [Fact]
    public async Task Mage6Mif_FromGlobalBsa_ReadsEveryLevelTextured()
    {
        var root = RequireArenaRoot();
        var archivePath = Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName);
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        using var archive = ArchiveReader.Open(archivePath);
        var entry = Assert.Single(archive.ListFiles(),
            static candidate => string.Equals(candidate.Name, "MAGE6.MIF", StringComparison.OrdinalIgnoreCase));
        var bytes = archive.ExtractBounded(entry, ArenaSceneFormat.MaximumSourceBytes);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);

        var document = ArenaSceneTestData.Read(bytes, "MAGE6.MIF", purpose: ModelReadPurpose.Conversion,
            resolver: companions.ResolveAsync).Document;

        Assert.Equal(Mage6SceneNames, document.Scenes.Select(static scene => scene.Name));
        Assert.Equal(0, document.DefaultSceneIndex);
        AssertTextured(document);
        var infs = document.NativeStates.Where(static state => state.Kind == ArenaSceneNativeState.InfKind)
            .Select(static state => System.Text.Json.Nodes.JsonNode.Parse(state.PayloadJson)!.AsObject()).ToList();
        Assert.Equal(Mage6InfNames, infs.Select(static inf => inf["requested"]!.GetValue<string>()));
        Assert.All(infs, static inf => Assert.True(inf["encrypted"]!.GetValue<bool>()));
        var start = Assert.Single(Markers(document), static marker => marker["kind"]!.GetValue<string>() == "start");
        Assert.Equal(11, start["column"]!.GetValue<int>());
        Assert.Equal(22, start["row"]!.GetValue<int>());
    }

    /// <summary>
    ///     Every retail map (loose shadowing archived) and wilderness chunk is claimed by its own reader alone and reads:
    ///     550 maps of 726 levels with 140 start points, 512 locks and 1,436 triggers in their markers rows, and 70 chunks;
    ///     no read fails, no .INF, palette or image is unresolved, and the inspection reads decode no pixel.
    /// </summary>
    [Fact]
    public async Task Census_EveryRetailMapAndChunkIsClaimedAndReads()
    {
        var root = RequireArenaRoot();
        var archivePath = Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName);
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        var cancellationToken = TestContext.Current.CancellationToken;
        var files = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var archive = ArchiveReader.Open(archivePath))
        {
            foreach (var entry in archive.ListFiles())
            {
                if (IsScene(entry.Name))
                {
                    files.TryAdd(entry.Name, archive.ExtractBounded(entry, ArenaSceneFormat.MaximumSourceBytes));
                }
            }
        }

        foreach (var loose in Directory.EnumerateFiles(root))
        {
            if (IsScene(Path.GetFileName(loose)))
            {
                files[Path.GetFileName(loose)] = await File.ReadAllBytesAsync(loose, cancellationToken);
            }
        }

        var registry = BethesdaSceneRegistration.CreateReaders();
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        var spy = new ArenaSceneTestData.SpyCodec();
        var failures = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var maps = 0;
        var chunks = 0;
        var levels = 0;
        foreach (var (name, bytes) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var expected = name.EndsWith(".MIF", StringComparison.OrdinalIgnoreCase)
                ? ArenaSceneFormat.MifFormatId
                : ArenaSceneFormat.RmdFormatId;
            var selection = registry.Probe(new ModelSourceCandidate(
                new AssetEntry(new AssetReference("retail", name), bytes.Length), bytes, true), cancellationToken);
            if (selection.Kind != ModelSourceSelectionKind.Supported || selection.Matches.Count != 1 ||
                selection.Matches[0].FormatId != expected)
            {
                failures.Add(name + ": selection " + selection.Kind);
                continue;
            }

            ModelDocument document;
            try
            {
                document = ArenaSceneTestData.Read(bytes, name, codec: spy, resolver: companions.ResolveAsync).Document;
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                failures.Add(name + ": " + error.Message);
                continue;
            }

            var unresolved = document.Diagnostics.Where(static d => d.Code is ArenaSceneDiagnostics.InfUnavailable
                or ArenaSceneDiagnostics.PaletteUnavailable or ArenaSceneDiagnostics.TextureUnresolved).ToList();
            if (unresolved.Count > 0)
            {
                failures.Add(name + ": " + string.Join(", ", unresolved.Select(static d => d.Code)));
            }

            levels += document.Scenes.Count;
            if (expected == ArenaSceneFormat.MifFormatId)
            {
                maps++;
                foreach (var marker in Markers(document))
                {
                    var kind = marker["kind"]!.GetValue<string>();
                    counts[kind] = counts.GetValueOrDefault(kind) + 1;
                }
            }
            else
            {
                chunks++;
            }
        }

        Assert.Empty(failures);
        Assert.Equal(RetailMaps, maps);
        Assert.Equal(RetailChunks, chunks);
        Assert.Equal(RetailLevels + RetailChunks, levels);
        Assert.Equal(RetailStarts, counts.GetValueOrDefault("start"));
        Assert.Equal(RetailLocks, counts.GetValueOrDefault("lock"));
        Assert.Equal(RetailTriggers, counts.GetValueOrDefault("trigger"));
        Assert.Equal(0, spy.Decodes);
    }

    /// <summary>
    ///     The chasm surfaces against the retail data (the chasm RE's measurements, 2026-10-09): START.MIF's water binds rows
    ///     36 to 72 of frame 0 of the loose WATERANI.RCI (bytes 11,520 to 23,359) and lies 27.6875 below the floor, the water
    ///     line of its WCAS-family wall texture (first index 0 in row 19), where its wet walls end; IMPPAL.MIF's lava binds
    ///     the same rows of LAVAANI.RCI and lies 32.375 below, the line every retail lava texture measures (row 22).
    /// </summary>
    [Fact]
    public async Task ChasmSurfaces_BindTheRetailFrames_AtTheWallTexturesWaterLines()
    {
        var root = RequireArenaRoot();
        var waterPath = Path.Combine(root, ArenaChasmSurfaces.WaterFileName);
        var lavaPath = Path.Combine(root, ArenaChasmSurfaces.LavaFileName);
        Assert.SkipWhen(!File.Exists(waterPath) || !File.Exists(lavaPath), RealAssetPaths.SkipMessage("WATERANI.RCI"));
        await using var companions = ClassicModelCompanions.OpenDataRoots([root], Bs6SceneMemory.MeshCompanionAllowance);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var token = TestContext.Current.CancellationToken;

        var start = ArenaSceneTestData.Read(library.ReadFile("START.MIF", out _)!, "START.MIF",
            purpose: ModelReadPurpose.Conversion, resolver: companions.ResolveAsync).Document;
        var imppal = ArenaSceneTestData.Read(library.ReadFile("IMPPAL.MIF", out _)!, "IMPPAL.MIF",
            resolver: companions.ResolveAsync).Document;

        AssertSurface(start, ArenaSceneTextures.WaterMaterialName, await File.ReadAllBytesAsync(waterPath, token),
            -27.6875f);
        var startInf = ArenaInfVoxelTextures.FromInf(Assert.IsType<ArenaInfFile>(library.ResolveInf("START.INF")));
        var wetLabel = startInf.Slots[Assert.NotNull(startInf.WetChasmIndex)].Label;
        var wetWalls = start.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(primitive => start.Materials[primitive.MaterialIndex!.Value].Name == wetLabel)
            .SelectMany(static primitive => primitive.Vertices).ToList();
        Assert.NotEmpty(wetWalls);
        Assert.Equal(-27.6875f, wetWalls.Min(static vertex => vertex.Position.Y));
        AssertSurface(imppal, ArenaSceneTextures.LavaMaterialName, await File.ReadAllBytesAsync(lavaPath, token),
            -32.375f);
        AssertTextured(start);
    }

    private static void AssertSurface(ModelDocument document, string materialName, byte[] rci, float y)
    {
        var index = document.Materials.ToList().FindIndex(material => material.Name == materialName);
        Assert.True(index >= 0, materialName);
        var binding = Assert.NotNull(document.Materials[index].Texture);
        Assert.Equal(rci.AsSpan(11520, 11840).ToArray(), document.Images[binding.ImageIndex].Source!.Original!.Content.ToArray());
        var vertices = document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(primitive => primitive.MaterialIndex == index).SelectMany(static primitive => primitive.Vertices).ToList();
        Assert.NotEmpty(vertices);
        Assert.All(vertices, vertex => Assert.Equal(y, vertex.Position.Y));
    }

    private static string RequireArenaRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return root;
    }

    private static bool IsScene(string name)
    {
        return name.EndsWith(".MIF", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Every slot and flat material but the shared missing one and the dry chasm fill (a color) binds an image, and every
    ///     image carries its PNG: a standard payload, or a .DFA flat's frame-0 derivation (slice B11).
    /// </summary>
    private static void AssertTextured(ModelDocument document)
    {
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code is ArenaSceneDiagnostics.InfUnavailable
            or ArenaSceneDiagnostics.PaletteUnavailable or ArenaSceneDiagnostics.TextureUnresolved
            or ArenaSceneDiagnostics.FlatsUntextured);
        Assert.NotEmpty(document.Images);
        Assert.All(document.Images, static image =>
            Assert.True(image.Source!.StandardPayload is not null || image.Source.Derivation?.Payload is not null,
                image.Name));
        Assert.All(document.Materials.Where(static m => m.Name is not (ArenaSceneTextures.MissingMaterialName
                or ArenaSceneTextures.DryFillMaterialName)),
            static material => Assert.NotNull(material.Texture));
        Assert.All(document.Scenes, scene => Assert.NotNull(document.Nodes[Assert.Single(scene.RootNodeIndices)].MeshIndex));
    }

    private static List<System.Text.Json.Nodes.JsonObject> Markers(ModelDocument document)
    {
        return ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.MarkersKind)["markers"]!.AsArray()
            .Select(static node => node!.AsObject()).ToList();
    }
}
