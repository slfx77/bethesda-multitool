using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Retail verification of the actor pipeline on the INSTALLED Fallout 3 master, which had none until this class:
///     every other retail NPC test loads New Vegas or Oblivion, and Fallout 3 shared the Fallout family path only by
///     construction. One NPC is pinned by EditorId, LucasSimms (the Megaton sheriff), chosen over MoiraBrown because
///     his record carries two PNAM head parts (eyebrow and beard) and so exercises HDPT resolution as well as the
///     race, hair and eyes lookups.
///     <para>
///         Every identity below was MEASURED on 2026-10-09 by streaming
///         <c>E:\SteamLibrary\SteamApps\common\Fallout 3 goty\Data\Fallout3.esm</c> read-only (length, SHA-256, and
///         MD5 <c>ba4a85f81a71f61d4c2c9ee9e4c1081b</c>) and walking its NPC_, RACE, HDPT, HAIR and EYES groups with an
///         independent Python parser; <c>TestOutput/fo3-actor-baseline-20261009/NOTES.md</c> records the method and
///         the raw subrecords. Nothing here was read back out of the code under test.
///     </para>
///     <para>
///         Archives are found the way the browser finds them, through <see cref="BsaDiscovery" />'s content-flag
///         classification of the master's own Data directory, so no archive path is pinned. On the installed GOTY
///         build that yields six mesh sources (<c>Fallout - Meshes.bsa</c>, file flags 0x41, plus the five DLC
///         <c>- Main.bsa</c>, 0x113) and six texture sources (<c>Fallout - Textures.bsa</c>, 0x302E0002, plus the
///         same five).
///     </para>
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout3NpcCompositionRetailTests
{
    /// <summary>Length of the installed master. A different depot build must re-measure every pin, not drift past them.</summary>
    private const long PinnedMasterLength = 288_771_262;

    /// <summary>SHA-256 of the installed master, lower-case hex, streamed in 8 MiB chunks.</summary>
    private const string PinnedMasterSha256 = "d9fb0a33af495ddb43992b96ea74f2741b123fefdb1fcdcea28096f7649b0d06";

    private const string LucasSimmsEditorId = "LucasSimms";

    /// <summary>NPC_ 0x00000A60 "Lucas Simms": a zlib-compressed record at file offset 7,163,940, ACBS flags 0x90 (male).</summary>
    private const uint LucasSimmsFormId = 0x00000A60;

    /// <summary>RACE "AfricanAmerican", the record's RNAM; playable.</summary>
    private const uint AfricanAmericanRaceFormId = 0x0000424A;

    /// <summary>RACE "Caucasian": a second PLAYABLE human race that shares the head mesh and head texture with the first.</summary>
    private const uint CaucasianRaceFormId = 0x00000019;

    /// <summary>RACE "AfricanAmericanOldAged": the aged human variant, whose male head mesh is HeadOld.NIF.</summary>
    private const uint AfricanAmericanOldAgedRaceFormId = 0x000987DE;

    /// <summary>HAIR "HairAfricanAmericanBase", the record's HNAM: MODL Characters\Hair\HairBase.NIF.</summary>
    private const uint HairAfricanAmericanBaseFormId = 0x000306BE;

    /// <summary>EYES "EyeDarkBrown", the record's ENAM: ICON Characters\Eyes\EyeDarkBrown.dds.</summary>
    private const uint EyeDarkBrownFormId = 0x00004256;

    /// <summary>HDPT "EyebrowM", the first PNAM: MODL Characters\Hair\EyebrowM.NIF.</summary>
    private const uint EyebrowMHeadPartFormId = 0x000B5BEA;

    /// <summary>HDPT "BeardFull" ("Survivalist"), the second PNAM: MODL Characters\Hair\BeardFull.NIF.</summary>
    private const uint BeardFullHeadPartFormId = 0x0002E379;

    // Paths as the pipeline states them: the record's own spelling under the meshes\ and textures\ roots.
    private const string HeadHumanNifPath = @"meshes\Characters\Head\HeadHuman.NIF";
    private const string HeadHumanTriPath = @"meshes\Characters\Head\HeadHuman.tri";
    // The head diffuse override is the RACE record field verbatim, with no textures\ root: NpcAppearance keeps the record
    // spelling and every consumer prefixes the root (NpcCompositionPlanner, NpcExportHeadAssembler), as on New Vegas.
    private const string MaleHeadHumanTexturePath = @"Characters\Male\HeadHuman.dds";
    private const string HeadOldNifPath = @"meshes\Characters\Head\HeadOld.NIF";
    private const string HeadOldTriPath = @"meshes\Characters\Head\HeadOld.tri";
    private const string OldHeadHumanTexturePath = @"Characters\Old\HeadHuman.dds";
    private const string OldBodyEgtPath = @"meshes\characters\_male\upperbodyhumanold.egt";
    private const string HairBaseNifPath = @"meshes\Characters\Hair\HairBase.NIF";
    private const string HairBaseNoHatEgmPath = @"meshes\Characters\Hair\HairBasenohat.egm";
    private const string EyebrowMNifPath = @"meshes\Characters\Hair\EyebrowM.NIF";
    private const string BeardFullNifPath = @"meshes\Characters\Hair\BeardFull.NIF";
    private const string EyeDarkBrownTexturePath = @"textures\Characters\Eyes\EyeDarkBrown.dds";
    private const string HumanoidSkeletonNifPath = @"meshes\characters\_Male\skeleton.nif";

    /// <summary>Head-only sprite edge, the size the New Vegas smoke renders use.</summary>
    private const int SpriteSize = 128;

    /// <summary>The two PNAM references in record order.</summary>
    private static readonly uint[] LucasSimmsHeadPartFormIds = [EyebrowMHeadPartFormId, BeardFullHeadPartFormId];

    /// <summary>
    ///     The master is the measured build, both game probes call it Fallout 3, and the pinned EditorId resolves to
    ///     the pinned FormID carrying the race, hair, eyes and head-part references the record stores.
    /// </summary>
    [Fact]
    public async Task InstalledMaster_IsFallout3_AndLucasSimmsResolvesToThePinnedFormId()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        Assert.Equal(PinnedMasterLength, new FileInfo(master).Length);
        var head = new byte[64];
        await using (var stream = File.OpenRead(master))
        {
            await stream.ReadExactlyAsync(head, token);
            stream.Position = 0;
            var digest = await SHA256.HashDataAsync(stream, token);
            Assert.Equal(PinnedMasterSha256, Convert.ToHexStringLower(digest));
        }

        // The structural probe reads HEDR 0.94; the detector adds the master-name refinement. Both must agree.
        Assert.Equal(BethesdaGame.Fallout3, PluginFormat.Detect(head).Game);
        Assert.Equal(BethesdaGame.Fallout3, GameDetector.DetectFromFile(master).Game);

        var fixture = await LoadFixtureAsync(master, token);
        Assert.Equal(BethesdaGame.Fallout3, fixture.Scan.Game);
        Assert.Equal(BethesdaGame.Fallout3, fixture.Index.Game);

        var found = Assert.Single(
            fixture.Index.Npcs,
            pair => string.Equals(pair.Value.EditorId, LucasSimmsEditorId, StringComparison.Ordinal));
        Assert.Equal(LucasSimmsFormId, found.Key);
        var npc = found.Value;
        Assert.Equal("Lucas Simms", npc.FullName);
        Assert.False(npc.IsFemale);
        Assert.Equal(AfricanAmericanRaceFormId, npc.RaceFormId);
        Assert.Equal(HairAfricanAmericanBaseFormId, npc.HairFormId);
        Assert.Equal(EyeDarkBrownFormId, npc.EyesFormId);
        Assert.Equal(LucasSimmsHeadPartFormIds, npc.HeadPartFormIds);
        // FGGS 200 B, FGGA 120 B, FGTS 200 B: the authored FaceGen coefficients a human head is built from.
        Assert.Equal(50, npc.FaceGenSymmetric?.Length);
        Assert.Equal(30, npc.FaceGenAsymmetric?.Length);
        Assert.Equal(50, npc.FaceGenTexture?.Length);
    }

    /// <summary>
    ///     The appearance the factory builds names the race head mesh and its TRI, both HDPT head parts, the hair mesh
    ///     and its no-hat EGM, the eye texture and the humanoid skeleton, and every one of them is present in the
    ///     archives discovery classified beside the master.
    /// </summary>
    [Fact]
    public async Task LucasSimms_ResolvesHeadPartsHairEgmEyeTextureAndSkeleton_AllPresentInDiscoveredArchives()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed Fallout 3 meshes archive"));
        Assert.SkipWhen(
            archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage("Installed Fallout 3 textures archive"));

        var fixture = await LoadFixtureAsync(master, token);
        var npc = Assert.Contains(LucasSimmsFormId, fixture.Index.Npcs);
        var appearance = new NpcAppearanceFactory(fixture.Index).Build(
            LucasSimmsFormId,
            npc,
            Path.GetFileName(master));

        Assert.Equal(BethesdaGame.Fallout3, appearance.Game);
        Assert.Equal(LucasSimmsEditorId, appearance.EditorId);
        Assert.False(appearance.IsFemale);
        Assert.Equal(HeadHumanNifPath, appearance.BaseHeadNifPath, true);
        Assert.Equal(HeadHumanTriPath, appearance.BaseHeadTriPath, true);
        Assert.Equal(MaleHeadHumanTexturePath, appearance.HeadDiffuseOverride, true);
        var headParts = Assert.IsType<List<string>>(appearance.HeadPartNifPaths);
        Assert.Equal(2, headParts.Count);
        Assert.Equal(EyebrowMNifPath, headParts[0], true);
        Assert.Equal(BeardFullNifPath, headParts[1], true);
        Assert.Equal(HairBaseNifPath, appearance.HairNifPath, true);
        // The derivation the head assemblers use for a bare (no hat) head.
        var hairEgmPath = FaceGenHairEgmPathResolver.Build(appearance.Game, appearance.HairNifPath!, false);
        Assert.Equal(HairBaseNoHatEgmPath, hairEgmPath, true);
        Assert.Equal(EyeDarkBrownTexturePath, appearance.EyeTexturePath, true);
        Assert.Equal(HumanoidSkeletonNifPath, appearance.SkeletonNifPath, true);
        Assert.NotNull(appearance.FaceGenSymmetricCoeffs);
        Assert.NotNull(appearance.FaceGenTextureCoeffs);

        using var meshArchives = MeshArchiveSet.Open(
            archives.MeshesBsaPaths[0],
            archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null);
        string[] meshPaths =
        [
            appearance.BaseHeadNifPath!,
            appearance.BaseHeadTriPath!,
            headParts[0],
            headParts[1],
            appearance.HairNifPath!,
            hairEgmPath,
            appearance.SkeletonNifPath!
        ];
        Assert.All(
            meshPaths,
            path => Assert.True(
                meshArchives.TryResolvePath(path, out _, out _),
                $"{path} is not in any discovered mesh archive."));

        using var textures = new NifTextureResolver(archives.TexturesBsaPaths);
        var eye = textures.GetTexture(appearance.EyeTexturePath!);
        Assert.NotNull(eye);
        Assert.True(eye.Width > 0 && eye.Height > 0);
        // Resolved as the consumers resolve it: the textures\ root prefixed to the record field.
        var headDiffuse = textures.GetTexture(@"textures\" + appearance.HeadDiffuseOverride);
        Assert.NotNull(headDiffuse);
        Assert.True(headDiffuse.Width > 0 && headDiffuse.Height > 0);
    }

    /// <summary>
    ///     The browser's own render route (analyzed-session index, discovered archives, the CPU rasterizer, PNG
    ///     encode) draws a head-only sprite that is neither empty nor flat: visible alpha and more than four distinct
    ///     colors.
    /// </summary>
    [Fact]
    public async Task LucasSimms_HeadOnlyCpuSpriteThroughTheBrowserService_HasVisibleAlphaAndMoreThanFourColors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed Fallout 3 meshes archive"));
        Assert.SkipWhen(
            archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage("Installed Fallout 3 textures archive"));

        var fixture = await LoadFixtureAsync(master, token);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(
            fixture.Accessor,
            fixture.FileSize,
            fixture.Scan,
            fixture.BigEndian,
            master,
            archives,
            cancellationToken: token);
        Assert.NotNull(service);
        Assert.Contains(
            service.GetNpcList(),
            item => item.FormId == LucasSimmsFormId &&
                    string.Equals(item.EditorId, LucasSimmsEditorId, StringComparison.Ordinal));

        // RenderPng rasterizes through NifSpriteRenderer, the CPU path; no GPU device is created.
        var png = service.RenderPng(
            LucasSimmsFormId,
            headOnly: true,
            noEquip: true,
            noWeapon: true,
            spriteSize: SpriteSize,
            azimuth: 90f,
            elevation: 0f);
        Assert.NotNull(png);
        Assert.True(PngImageDecoder.HasPngSignature(png));
        var sprite = PngImageDecoder.Decode(png);
        Assert.True(sprite.Width > 0 && sprite.Height > 0);
        Assert.Equal(sprite.Width * sprite.Height * 4, sprite.Pixels.Length);

        var visible = 0;
        var colors = new HashSet<uint>();
        var pixels = sprite.Pixels;
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 0)
            {
                continue;
            }

            visible++;
            colors.Add(BitConverter.ToUInt32(pixels, offset));
        }

        Assert.True(visible > 0, "The head-only sprite has no visible pixel.");
        Assert.True(colors.Count > 4, $"The head-only sprite has only {colors.Count} distinct visible colors.");
    }

    /// <summary>
    ///     Wrong-race control. The race FormID is the only field swapped; what the race owns must move and what the
    ///     NPC owns must not.
    ///     <para>
    ///         Measured on the master: the four PLAYABLE human races (Caucasian, Hispanic, Asian, AfricanAmerican)
    ///         all name <c>Characters\Head\HeadHuman.NIF</c> and <c>Characters\Male\HeadHuman.dds</c>, so a swap
    ///         among them cannot change the head path. Fallout 3 expresses those races through their RACE FaceGen
    ///         coefficient blocks, which the pipeline adds to the NPC's own (every male FGGS and FGTS block is
    ///         distinct across the four), so that is what the playable-race swap is checked against. The aged human
    ///         variant <c>AfricanAmericanOldAged</c> is the nearest human race that does own a different head mesh,
    ///         so it is the control for the head path itself.
    ///     </para>
    /// </summary>
    [Fact]
    public async Task LucasSimms_RaceSwappedToAnotherHumanRace_MovesOnlyWhatTheRaceOwns()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        var fixture = await LoadFixtureAsync(master, token);
        var npc = Assert.Contains(LucasSimmsFormId, fixture.Index.Npcs);
        Assert.Contains(CaucasianRaceFormId, fixture.Index.Races);
        Assert.Contains(AfricanAmericanOldAgedRaceFormId, fixture.Index.Races);
        var factory = new NpcAppearanceFactory(fixture.Index);
        var plugin = Path.GetFileName(master);
        var authored = factory.Build(LucasSimmsFormId, npc, plugin);
        Assert.Equal(HeadHumanNifPath, authored.BaseHeadNifPath, true);
        Assert.Equal(MaleHeadHumanTexturePath, authored.HeadDiffuseOverride, true);

        // A second playable human race: the same head mesh and texture, different race coefficients.
        var caucasian = factory.Build(LucasSimmsFormId, WithRace(npc, CaucasianRaceFormId), plugin);
        Assert.Equal(authored.BaseHeadNifPath, caucasian.BaseHeadNifPath);
        Assert.Equal(authored.BaseHeadTriPath, caucasian.BaseHeadTriPath);
        Assert.Equal(authored.HeadDiffuseOverride, caucasian.HeadDiffuseOverride);
        Assert.NotNull(authored.RaceFaceGenTextureCoeffs);
        Assert.NotNull(caucasian.RaceFaceGenTextureCoeffs);
        Assert.NotEqual(authored.RaceFaceGenTextureCoeffs, caucasian.RaceFaceGenTextureCoeffs);
        Assert.NotEqual(authored.FaceGenSymmetricCoeffs, caucasian.FaceGenSymmetricCoeffs);
        Assert.NotEqual(authored.FaceGenTextureCoeffs, caucasian.FaceGenTextureCoeffs);
        AssertNpcOwnedFieldsUnchanged(authored, caucasian);

        // The aged human variant: the head mesh, its TRI, the head texture and the body EGT all move.
        var aged = factory.Build(LucasSimmsFormId, WithRace(npc, AfricanAmericanOldAgedRaceFormId), plugin);
        Assert.Equal(HeadOldNifPath, aged.BaseHeadNifPath, true);
        Assert.Equal(HeadOldTriPath, aged.BaseHeadTriPath, true);
        Assert.Equal(OldHeadHumanTexturePath, aged.HeadDiffuseOverride, true);
        Assert.Equal(OldBodyEgtPath, aged.BodyEgtPath, true);
        Assert.False(
            string.Equals(authored.BaseHeadNifPath, aged.BaseHeadNifPath, StringComparison.OrdinalIgnoreCase),
            "The aged race swap left the head path where the authored race put it.");
        AssertNpcOwnedFieldsUnchanged(authored, aged);
    }

    /// <summary>Everything the NPC_ record itself supplies survives a race swap untouched.</summary>
    private static void AssertNpcOwnedFieldsUnchanged(NpcAppearance authored, NpcAppearance swapped)
    {
        Assert.Equal(authored.EditorId, swapped.EditorId);
        Assert.Equal(authored.IsFemale, swapped.IsFemale);
        Assert.Equal(authored.HairNifPath, swapped.HairNifPath);
        Assert.Equal(authored.HairTexturePath, swapped.HairTexturePath);
        Assert.Equal(authored.HairColor, swapped.HairColor);
        Assert.Equal(authored.EyeTexturePath, swapped.EyeTexturePath);
        Assert.Equal(authored.HeadPartNifPaths, swapped.HeadPartNifPaths);
        Assert.Equal(authored.NpcFaceGenTextureCoeffs, swapped.NpcFaceGenTextureCoeffs);
        Assert.Equal(authored.SkeletonNifPath, swapped.SkeletonNifPath);
    }

    /// <summary>Copies a scanned NPC record with only its race reference replaced.</summary>
    private static NpcScanEntry WithRace(NpcScanEntry npc, uint raceFormId)
    {
        return new NpcScanEntry
        {
            EditorId = npc.EditorId,
            FullName = npc.FullName,
            RaceFormId = raceFormId,
            IsFemale = npc.IsFemale,
            HairFormId = npc.HairFormId,
            EyesFormId = npc.EyesFormId,
            HeadPartFormIds = npc.HeadPartFormIds,
            HairColor = npc.HairColor,
            HairLength = npc.HairLength,
            FaceGenSymmetric = npc.FaceGenSymmetric,
            FaceGenAsymmetric = npc.FaceGenAsymmetric,
            FaceGenTexture = npc.FaceGenTexture,
            SpecialStats = npc.SpecialStats,
            Skills = npc.Skills,
            InventoryItems = npc.InventoryItems,
            PackageFormIds = npc.PackageFormIds,
            TemplateFormId = npc.TemplateFormId,
            TemplateFlags = npc.TemplateFlags,
            CombatStyleFormId = npc.CombatStyleFormId
        };
    }

    /// <summary>
    ///     The analyzed master as the browser consumes it: the cache's memory mapping, the retained record
    ///     descriptors and the appearance index decoded through them. The sequential collection protects the shared
    ///     cache's eviction-owned mapping, so the cache result is never disposed and the master is never copied whole.
    /// </summary>
    private static async Task<Fallout3Fixture> LoadFixtureAsync(string master, CancellationToken token)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        var accessor = loaded.Accessor
                       ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.NotEmpty(scan.MainRecords);
        var bigEndian = scan.BigEndianRecords > 0;
        var memory = new MmfMemoryAccessor(accessor);
        var index = NpcAppearanceIndexBuilder.Build(
            memory,
            loaded.RawResult.FileSize,
            scan.MainRecords,
            bigEndian,
            scan.Game,
            cancellationToken: token);
        return new Fallout3Fixture(memory, loaded.RawResult.FileSize, scan, bigEndian, index);
    }

    /// <summary>What one test needs from the shared analysis: the mapping, its length, the scan and the decoded index.</summary>
    private sealed record Fallout3Fixture(
        MmfMemoryAccessor Accessor,
        long FileSize,
        EsmRecordScanResult Scan,
        bool BigEndian,
        NpcAppearanceIndex Index);
}
