using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     DESIGN-2 test (n): FalloutHair comes from the NIF's own shader block, so every assembly route carries it with no
///     edit in the assemblers. The export route (NpcCompositionExportAdapter, whose head parts go through
///     NpcExportHeadAssembler: GLB export, render npc --gpu, the GUI viewer and native tiles) and the CPU route
///     (NpcCompositionRenderAdapter, whose head parts go through CLI NpcHeadPartAttacher: render npc and CPU tiles) are
///     both checked. A TES4 actor's hair stays on its own classic material.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutHairAssemblyRetailTests
{
    private const uint HairShaderFlag = 0x40000u;

    /// <summary>
    ///     Nova (Fallout3.esm NPC_ 0x00000A63) and Red Lucy (FalloutNV.esm NPC_ 0x001347D9): each lists the EyebrowF head
    ///     part in PNAM and has a hair (HNAM). Many actors list no eyebrow part at all (Paul Hannon, Boone, Crocker).
    /// </summary>
    [Theory]
    [InlineData("Fallout3", 0x00000A63u)]
    [InlineData("FalloutNv", 0x001347D9u)]
    public async Task FalloutActors_EveryHairAndEyebrowPartCarriesFalloutHair(string masterKey, uint npcFormId)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = masterKey == "Fallout3" ? RealAssetPaths.Masters.Fallout3() : RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(masterKey + " master"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0, RealAssetPaths.SkipMessage(masterKey + " meshes archive"));
        Assert.SkipWhen(archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage(masterKey + " textures archive"));
        var index = await LoadIndexAsync(master, token);
        using var meshArchives = OpenMeshes(archives);
        using var textures = new NifTextureResolver(archives.TexturesBsaPaths);

        var npc = Assert.Contains(npcFormId, index.Npcs);
        var appearance = new NpcAppearanceFactory(index).Build(npcFormId, npc, Path.GetFileName(master));
        Assert.Contains(appearance.HeadPartNifPaths ?? [],
            path => path.Contains("eyebrow", StringComparison.OrdinalIgnoreCase));

        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshArchives, textures, caches,
            new NpcCompositionOptions { HeadOnly = true });
        var scene = NpcCompositionExportAdapter.BuildNpc(plan, meshArchives, textures, caches);
        var cpu = NpcCompositionRenderAdapter.BuildNpc(plan, meshArchives, textures, caches,
            new NpcRenderModelCache());
        Assert.NotNull(scene);
        Assert.NotNull(cpu);

        AssertFalloutHairParts(scene.MeshParts.Select(static part => part.Submesh).ToArray(), masterKey + " export");
        AssertFalloutHairParts(cpu.Submeshes.ToArray(), masterKey + " CPU");
    }

    /// <summary>
    ///     The first Oblivion.esm NPC_ (by FormID) whose HAIR resolves to a model: its hair takes the classic TES4 hair
    ///     material on both routes and no part of the actor resolves FalloutHair (BsVersion 11, outside 27 to 34).
    /// </summary>
    [Fact]
    public async Task OblivionActor_HairStaysClassicWithoutFalloutHair()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Oblivion();
        var meshes = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");
        var texturesBsa = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Textures - Compressed.bsa");
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipWhen(meshes is null, RealAssetPaths.SkipMessage("Oblivion - Meshes.bsa"));
        Assert.SkipWhen(texturesBsa is null, RealAssetPaths.SkipMessage("Oblivion - Textures - Compressed.bsa"));
        var index = await LoadIndexAsync(master, token);
        using var meshArchives = MeshArchiveSet.Open(meshes, null);
        using var textures = new NifTextureResolver(texturesBsa);

        var factory = new NpcAppearanceFactory(index);
        var appearance = index.Npcs
            .Where(static pair => pair.Value.HairFormId is not null)
            .OrderBy(static pair => pair.Key)
            .Select(pair => factory.Build(pair.Key, pair.Value, "Oblivion.esm"))
            .First(candidate => !string.IsNullOrWhiteSpace(candidate.HairNifPath));

        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshArchives, textures, caches,
            new NpcCompositionOptions { HeadOnly = true });
        var scene = NpcCompositionExportAdapter.BuildNpc(plan, meshArchives, textures, caches);
        var cpu = NpcCompositionRenderAdapter.BuildNpc(plan, meshArchives, textures, caches,
            new NpcRenderModelCache());
        Assert.NotNull(scene);
        Assert.NotNull(cpu);

        var routes = new[] { scene.MeshParts.Select(static part => part.Submesh).ToArray(), cpu.Submeshes.ToArray() };
        foreach (var parts in routes)
        {
            Assert.All(parts, part => Assert.Null(part.FalloutHair));
            var hair = parts.Where(static part => part.UsesClassicHairMaterial ||
                                                  IsUnder(part.DiffuseTexturePath, @"\hair\")).ToArray();
            Assert.NotEmpty(hair);
            Assert.All(hair, part => Assert.True(part.UsesClassicHairMaterial, part.ShapeName));
        }
    }

    /// <summary>
    ///     Every part whose shader block carries Hair, and every eyebrow part, has FalloutHair; at least one eyebrow is
    ///     present. The counts are written to the test output.
    /// </summary>
    private static void AssertFalloutHairParts(IReadOnlyList<RenderableSubmesh> parts, string route)
    {
        var eyebrows = parts.Where(static part => IsUnder(part.DiffuseTexturePath, "eyebrow")).ToArray();
        var hairFlagged = parts
            .Where(static part => part.ShaderMetadata?.ShaderFlags is { } flags && (flags & HairShaderFlag) != 0)
            .ToArray();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{route}: {parts.Count} parts, {eyebrows.Length} eyebrow, {hairFlagged.Length} Hair-flagged.");

        Assert.NotEmpty(eyebrows);
        Assert.All(eyebrows.Concat(hairFlagged), part => Assert.True(part.FalloutHair is not null,
            $"{route}: '{part.ShapeName}' ({part.DiffuseTexturePath}) has no FalloutHair."));
    }

    private static bool IsUnder(string? path, string fragment) =>
        path is not null && path.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds the appearance index as FalloutArmorAlternateTextureRetailTests does.</summary>
    private static async Task<NpcAppearanceIndex> LoadIndexAsync(string master, CancellationToken token)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        var accessor = loaded.Accessor
                       ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.NotEmpty(scan.MainRecords);
        return NpcAppearanceIndexBuilder.Build(
            new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize,
            scan.MainRecords,
            scan.BigEndianRecords > 0,
            scan.Game,
            cancellationToken: token);
    }

    private static MeshArchiveSet OpenMeshes(BsaDiscoveryResult archives) => MeshArchiveSet.Open(
        archives.MeshesBsaPaths[0],
        archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null);
}
