using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     OB-FIRE2 retail flipbook pins over the 2022-6-18 Steam build's Oblivion - Meshes.bsa. Expected values: the
///     verifier's flip scan (verify/flips.json, s11_flips.py: 54 NiFlipController blocks in 28 NIFs, the 20 flame flips
///     with their key sets), its unicorn frames (verify/uc_clock.json, phase 0 rows), the design review's base-map
///     measurement (review/design/base_vs_src0.py: base == source 0 on 20 of 20), and FIRE-1's card list (every
///     flip-driven card is a billboard, so attached flames take the per-draw route). Each flame NIF is checked against
///     its SHA-256 first.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifFlipbookRetailTests
{
    private static readonly string? OblivionMeshes =
        RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");

    private static readonly double[] SampleTimes = [0.0, 0.05, 0.1, 0.25, 1.0 / 3.0, 0.5, 0.75, 1.0, 1.15, 1.5, 2.0, 3.7];

    // uc_clock.json at phase 0, by (sources, stop).
    private static readonly Dictionary<(int Sources, float Stop), int[]> GameFrames = new()
    {
        [(16, 1.0666667f)] = [0, 0, 1, 3, 5, 7, 11, 15, 1, 6, 13, 7],
        [(20, 1.0f)] = [0, 1, 2, 5, 6, 10, 15, 0, 2, 10, 0, 14],
        [(23, 1.15f)] = [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5],
        [(10, 0.5f)] = [0, 1, 2, 5, 6, 0, 5, 0, 2, 0, 0, 4],
        [(23, 0.7666667f)] = [0, 1, 2, 7, 10, 15, 22, 6, 11, 21, 13, 18],
        [(10, 0.33333334f)] = [0, 1, 2, 7, 0, 4, 2, 9, 4, 4, 9, 0]
    };

    // The ten flame STAT NIFs (SHA-256 as OblivionFireBillboardRetailTests pins them), each card block with a flip
    // and its (sources, stop). Twenty controllers drive 22 cards: each medium flame has a second card sharing
    // its ground-glow texturing property. The earlier FIRE-1 card list independently pins both extra shapes.
    private static readonly FlameNif[] FlameNifs =
    [
        new(@"meshes\fire\firecandleflame.nif", "B48AC885CC1C4427D5E7FB00912719034465248D07551293DFBD299674DFDD4D",
            [(28, 16, 1.0666667f)]),
        new(@"meshes\fire\firetorchsmall.nif", "C7661274A37EC8B34F7B70DDFDAE57CD651A3D83A0580244830210122B16B1EC",
            [(67, 20, 1.0f)]),
        new(@"meshes\fire\firetorchlarge.nif", "04CA6B1B95CE1E0AB39909BB752DB7D0E8BDC57511DC046F25942686E1492A32",
            [(64, 20, 1.0f)]),
        new(@"meshes\fire\firetorchlargesmoke.nif", "71B5E250F6145E9B4E6D9B27DEBD6F9068E1606EAC157952D31478BF6AEF59B1",
            [(85, 20, 1.0f)]),
        new(@"meshes\fire\fireopensmall.nif", "11D04958C82216E0486066CA100A4451D7BDA04CDAE7665890CE9BC42B73F07F",
            [(81, 23, 1.15f), (112, 10, 0.5f)]),
        new(@"meshes\fire\fireopensmallsmoke.nif", "F3BE5FEE9047BAA669A660D887D7F8DAB98127A22B3DE3185D7313B617CC40F9",
            [(102, 23, 1.15f), (133, 10, 0.5f)]),
        new(@"meshes\fire\fireopenmedium.nif", "C9269935DA6029754C622E3EE04D3DB9FCED0A93B1E07D00DFF573EEF76D96E4",
            [(81, 23, 1.15f), (112, 23, 1.15f), (119, 10, 0.5f), (136, 10, 0.5f)]),
        new(@"meshes\fire\fireopenmediumsmoke.nif", "872E9F53CB2DDC03B81412D612F2C810015C73BB68DB1F0A55D2C4E0D4E1FDB7",
            [(103, 23, 1.15f), (133, 23, 1.15f), (140, 10, 0.5f), (158, 10, 0.5f)]),
        new(@"meshes\fire\fireopenlarge.nif", "977CE811D8D868A68CA86A3C09A5EB56D4C79DDAAF8A4A1C36F47BB6CD6ACF57",
            [(97, 23, 0.7666667f), (127, 23, 0.7666667f), (134, 10, 0.33333334f)]),
        new(@"meshes\fire\fireopenlargesmoke.nif", "F2D40CF905CB849DBF6912426FCA73C9753C9B2E56C8A940B0F8C390083DA4BA",
            [(139, 23, 0.7666667f), (169, 23, 0.7666667f), (176, 10, 0.33333334f)])
    ];

    public NifFlipbookRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    // C4 (verifier): 54 NiFlipController blocks in 28 NIFs, 51 in 25 at 20.0.0.4 and 3 in 3 at 10.1.0.106; every one
    // at 10.1.0.104 or later, so every retail flip has an interpolator (the unread delta form never ships). The three
    // 10.1.0.106 ones also store NiInterpController's Manager Controlled bool (TenOneZeroOneZeroSixFlips below).
    [Fact]
    public void Census_EveryFlipOfTheMeshesArchive()
    {
        Assert.SkipWhen(OblivionMeshes is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        using var archive = ArchiveReader.Open(OblivionMeshes);
        var needle = Encoding.ASCII.GetBytes("NiFlipController");
        var blocksByVersion = new SortedDictionary<uint, int>();
        var filesByVersion = new SortedDictionary<uint, int>();
        foreach (var path in archive.EnumerateFilePaths())
        {
            if (!path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) || archive.ReadFile(path) is not { } data ||
                data.AsSpan().IndexOf(needle) < 0)
            {
                continue;
            }

            var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
            var flips = nif.Blocks.Count(static block => block.TypeName == "NiFlipController");
            if (flips == 0)
            {
                continue;
            }

            blocksByVersion[nif.BinaryVersion] = blocksByVersion.GetValueOrDefault(nif.BinaryVersion) + flips;
            filesByVersion[nif.BinaryVersion] = filesByVersion.GetValueOrDefault(nif.BinaryVersion) + 1;
        }

        Assert.Equal(new SortedDictionary<uint, int> { [0x0A01006A] = 3, [0x14000004] = 51 }, blocksByVersion);
        Assert.Equal(new SortedDictionary<uint, int> { [0x0A01006A] = 3, [0x14000004] = 25 }, filesByVersion);
        Assert.All(blocksByVersion.Keys,
            static version => Assert.True(version >= NifPropertyControllerReader.FlipInterpolatorVersion));
    }

    // C1/C2 Emulated: the 20 flame flips drive all 22 bound cards with the game's frames, on billboard cards whose
    // stored base map is source 0 (design review DR-10b, 20 of 20).
    [Fact]
    public void FlameFlips_PlayTheGamesFramesOnBillboardCardsWhoseBaseIsSourceZero()
    {
        var flips = 0;
        var bindings = 0;
        foreach (var flame in FlameNifs)
        {
            var (data, nif) = ReadNif(flame.Path, flame.Sha256);
            var flipbooks = NifFlipbookReader.ReadAll(data, nif, out var refusals);
            Assert.Empty(refusals);
            Assert.Equal(flame.Cards.Select(static card => card.Block).Order(), flipbooks.Keys.Order());
            var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
                data, nif, skipSkinning: true, treatRootsAsIdentity: true, collectBillboards: true,
                dropBoneAttachedShapes: true));
            var properties = new Dictionary<int, List<int>>();
            NifSceneGraphWalker.ClassifyBlocks(data, nif, new Dictionary<int, List<int>>(), new Dictionary<int, int>(),
                properties);
            var animatedProperties = new HashSet<int>();
            foreach (var (block, sources, stop) in flame.Cards)
            {
                var flipbook = flipbooks[block];
                Assert.Equal(sources, flipbook.Playback.SourceCount);
                Assert.Equal(stop, flipbook.Playback.StopTime);
                Assert.Equal((ushort)0x8, flipbook.Playback.Flags);
                Assert.Equal(NifKeyInterpolation.Constant, flipbook.Playback.KeyType);
                Assert.Equal(sources + 1, flipbook.Playback.Keys.Length);
                Assert.Equal(GameFrames[(sources, stop)],
                    SampleTimes.Select(t => flipbook.Playback.FrameIndex(t, null)));
                var texturingProperty = Assert.Single(properties[block],
                    property => nif.Blocks[property].TypeName == "NiTexturingProperty");
                // Raw original AVObject refs: medium shapes 119/136 share property120; smoke shapes140/158
                // share property141. Every other listed card owns the property immediately after its block.
                Assert.Equal(block switch { 136 => 120, 158 => 141, _ => block + 1 }, texturingProperty);
                animatedProperties.Add(texturingProperty);
                var basePath = NifTexturingPropertyReader.ResolveBaseTexturePath(data, nif, properties[block]);
                Assert.Equal(flipbook.FramePaths[0], basePath, ignoreCase: true);
                Assert.True(Assert.Single(model.Submeshes, sub => sub.SourceBlockIndex == block).IsBillboard);
                bindings++;
            }

            Assert.Equal(nif.Blocks.Count(static block => block.TypeName == "NiFlipController"), animatedProperties.Count);
            flips += animatedProperties.Count;
        }

        Assert.Equal(20, flips);
        Assert.Equal(22, bindings);
    }

    // PB-01: the three 10.1.0.106 flips, in menu meshes no world places, store NiInterpController's Manager Controlled
    // bool set between the NiTimeController header and the Interpolator (measured 2026-10-29 with the verifier's BSA
    // reader: block 9, flags 0x28, the bool 1, NiBlendFloatInterpolator 10, slot 0, 81 NiSourceTexture refs 11..91, so
    // 31 + 8 + 4 x 81 bytes). The view reads past the bool; the flipbook read refuses them as manager-controlled (their
    // NiControllerManager sequence drives them) and the stored base map stays.
    [Theory]
    [InlineData(@"meshes\menus\enemy health bar\health_bar01_old.nif",
        "576EFDE4DAB761925F4554B877D4724E590ECF2782B309671B64F7CBB684ECCD")]
    [InlineData(@"meshes\menus\enemy health bar\health_bar_old.nif",
        "E0259D6E02665BEA6FFF29F8030DD83611E4664873296A4D715F36A50A035460")]
    [InlineData(@"meshes\menus\spell effect timer\timer.nif",
        "4BE07808C2E3387C4DA130EA3C8BFBAD0FBD62FA244EEAF9AD4BA710AFEFFA53")]
    public void TenOneZeroOneZeroSixFlips_ReadPastTheBoolAndAreRefusedAsManagerControlled(string meshPath, string sha256)
    {
        var (data, nif) = ReadNif(meshPath, sha256);
        Assert.Equal(0x0A01006Au, nif.BinaryVersion);
        var block = nif.Blocks[9];
        Assert.Equal("NiFlipController", block.TypeName);
        Assert.Equal(31 + 8 + 4 * 81, block.Size);

        Assert.True(NifPropertyControllerReader.TryReadFlipView(data, nif, block, out var view));
        Assert.True(view.ManagerControlled);
        Assert.Equal(10, view.InterpolatorRef);
        Assert.Equal("NiBlendFloatInterpolator", nif.Blocks[view.InterpolatorRef].TypeName);
        Assert.Equal(0u, view.TextureSlot);
        Assert.Equal(Enumerable.Range(11, 81), view.SourceRefs);
        Assert.True(NifTimeControllerReader.TryRead(data, block, nif.IsBigEndian, out var header));
        Assert.Equal((ushort)0x28, header.Flags);

        var texturingProperty = Assert.Single(nif.Blocks, static b => b.TypeName == "NiTexturingProperty").Index;
        Assert.False(NifFlipbookReader.TryRead(data, nif, [texturingProperty], out var flipbook, out var refusal));
        Assert.Null(flipbook);
        Assert.Contains("NiFlipController 9: manager-controlled", refusal, StringComparison.Ordinal);
    }

    /// <summary>The original card reaches native preview with its mode-5 frame and live texture controller.</summary>
    [Fact]
    public void FireTorchSmallNativePreviewRetainsBillboardFacingAndFlipbook()
    {
        const string path = @"meshes\fire\firetorchsmall.nif";
        var (data, _) = ReadNif(path, "C7661274A37EC8B34F7B70DDFDAE57CD651A3D83A0580244830210122B16B1EC");
        BethesdaViewerScene scene;
        using (var service = NifBrowserService.CreateFromBsa(OblivionMeshes!))
        {
            scene = Assert.IsType<BethesdaViewerScene>(
                service.BuildViewerSceneWithDiagnostics(data, "firetorchsmall.nif", path).Scene);
        }
        var part = Assert.Single(scene.MeshParts, candidate => candidate.Submesh.SourceBlockIndex == 67);
        Assert.True(part.Submesh.IsBillboard);
        Assert.Equal(NifBillboardMode.BsRotateAboutUp, part.Submesh.BillboardMode);
        Assert.False(part.Submesh.IsDoubleSided);
        MatrixAssert.Equal(Matrix4x4.Identity, part.Submesh.BillboardNodeFrame!.Value);
        var flipbook = Assert.IsType<NifFlipbook>(part.Submesh.Flipbook);
        Assert.Equal(20, flipbook.Playback.SourceCount);
        Assert.Equal(flipbook.FramePaths[0], part.Submesh.DiffuseTexturePath, ignoreCase: true);
        Assert.Equal(GameFrames[(20, 1f)], SampleTimes.Select(time => flipbook.ResolveFrame(time, true, -1, 0)));

        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.Empty(posed.UnsupportedMeshParts);
        var native = posed.Mesh.Submeshes[scene.MeshParts.IndexOf(part)];
        Assert.True(native.IsBillboard);
        Assert.False(native.DoubleSided);
        Assert.Equal(NifBillboardMode.BsRotateAboutUp, native.BillboardMode);
        MatrixAssert.Equal(Matrix4x4.Identity, native.BillboardNodeFrame!.Value);
        var world = NifBillboardFacing.ResolveNodeFrameWorld(native.BillboardMode,
            native.BillboardNodeFrame.Value, Matrix4x4.Identity, new Vector3(300f, 300f, 0f), Vector3.Zero);
        MatrixAssert.Equal(new Matrix4x4(
            -0.707107f, 0.707107f, 0, 0, 0, 0, 1, 0,
            0.707107f, 0.707107f, 0, 0, 0, 0, 0, 1), world, 1e-5f);
    }

    private static (byte[] Data, NifInfo Nif) ReadNif(string meshPath, string sha256)
    {
        Assert.SkipWhen(OblivionMeshes is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        using var archive = ArchiveReader.Open(OblivionMeshes);
        var data = Assert.IsType<byte[]>(archive.ReadFile(meshPath));
        Assert.SkipUnless(
            string.Equals(Convert.ToHexString(SHA256.HashData(data)), sha256, StringComparison.Ordinal),
            $"{meshPath} is not the pinned retail file; another build is installed.");
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }

    private sealed record FlameNif(string Path, string Sha256, (int Block, int Sources, float Stop)[] Cards);
}
