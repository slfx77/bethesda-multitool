using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Retail census of Fallout 3 / New Vegas worn-armor alternate textures (ARMO and ARMA MODS / MO3S) and of OUR
///     matching rule (<see cref="FalloutArmorAlternateTexturePolicy" />; the engine's TESModelTextureSwap::
///     SwapTexturesRecurse is not read).
///     <para>
///         Which file each pinned number belongs to (measured 2026-11-16 by the design's read-only Python scripts,
///         TestOutput/matrix-plan-20261116/ACTOR-ALT-TEXTURES/design/scripts): the New Vegas PC and Fallout 3 PC
///         numbers on the INSTALLED masters (<see cref="RealAssetPaths.Masters" />, E:\SteamLibrary); the console
///         numbers on the build masters (<see cref="RealAssetPaths.NewVegasBuilds.X360Final2010" />,
///         <see cref="RealAssetPaths.Consoles.Fallout3X360Master" />,
///         <see cref="RealAssetPaths.NewVegasBuilds.Ps3Final2010" />).
///         No number measured on a build master is asserted against an installed master, nor the reverse.
///     </para>
///     <para>
///         The NPC counts read <c>index.Npcs</c>; they assume NpcRecordScanner keeps every NPC_ (3,816 New Vegas,
///         1,647 Fallout 3). They count NPCs whose OWN CNTO holds such an armor. Some of them (49 / 56 / 32) carry the
///         Use Inventory template flag: the game takes their inventory from the template (GECK semantics, not read in
///         the engine), while BMT draws their own CNTO when it is non-empty (NpcInventoryResolver), so BMT shows these
///         armors and their swap on them, a difference from the game that predates this package. Every test writes
///         its totals to the test output first.
///     </para>
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutArmorAlternateTextureRetailTests
{
    /// <summary>
    ///     OutfitPrewarCasualwear2Dirty's female list on Armor\1950StyleCasual01\F\Outfit.NIF (installed New Vegas
    ///     master), all TXST 0x0005BB6D.
    /// </summary>
    private static readonly AlternateTextureEntry[] CasualwearFemaleList =
    [
        new("pipboyon", 0x0005BB6Du, 8),
        new("pipboyoff", 0x0005BB6Du, 7),
        new("arms", 0x0005BB6Du, 2),
        new("pipboyoff", 0x0005BB6Du, 9)
    ];

    /// <summary>Index and name agree for the first three entries; the fourth's index 9 is "UpperBody".</summary>
    private static readonly FalloutAlternateTextureMatch[] CasualwearMatches =
    [
        FalloutAlternateTextureMatch.IndexAndName,
        FalloutAlternateTextureMatch.IndexAndName,
        FalloutAlternateTextureMatch.IndexAndName,
        FalloutAlternateTextureMatch.UniqueName
    ];

    /// <summary>The re-textured blocks; block 92 (ordinal 9, "UpperBody") must not be one.</summary>
    private static readonly int[] CasualwearBlocks = [37, 78, 85];

    /// <summary>
    ///     Lists per master: ARMO with a non-empty MODS / MO3S list, ARMA with a non-empty MODS / MO3S list, no issue,
    ///     every non-zero TXST loaded, and the NPCs holding such armor in their own CNTO (any list; the D4-selected
    ///     list for the NPC's own sex).
    /// </summary>
    [Theory]
    [InlineData("FalloutNv", 51, 47, 3, 4, 171, 143)]
    [InlineData("Fallout3", 51, 35, 5, 2, 145, 142)]
    [InlineData("FalloutNvX360", 51, 47, 3, 4, 177, 149)]
    [InlineData("Fallout3X360", 51, 35, 5, 2, 145, 142)]
    [InlineData("FalloutNvPs3", 51, 47, 3, 4, 177, 149)]
    public async Task ArmorListCensus(string masterKey, int armoMale, int armoFemale, int armaMale, int armaFemale,
        int npcsHolding, int npcsOwnSex)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = MasterPath(masterKey);
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(masterKey + " master"));
        var index = await LoadIndexAsync(master, TestContext.Current.CancellationToken);

        var counts = new
        {
            ArmoMale = index.Armors.Values.Count(armor => armor.MaleBipedAlternateTextures.Count > 0),
            ArmoFemale = index.Armors.Values.Count(armor => armor.FemaleBipedAlternateTextures.Count > 0),
            ArmaMale = index.ArmorAddons.Values.Count(addon => addon.MaleAlternateTextures.Count > 0),
            ArmaFemale = index.ArmorAddons.Values.Count(addon => addon.FemaleAlternateTextures.Count > 0),
            NpcsHolding = index.Npcs.Values.Count(npc => HoldsListedArmor(index, npc.InventoryItems, null)),
            NpcsOwnSex = index.Npcs.Values.Count(npc => HoldsListedArmor(index, npc.InventoryItems, npc.IsFemale))
        };
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{masterKey}: NPC_ {index.Npcs.Count}, ARMO MODS {counts.ArmoMale}, ARMO MO3S {counts.ArmoFemale}, " +
            $"ARMA MODS {counts.ArmaMale}, ARMA MO3S {counts.ArmaFemale}, NPCs holding {counts.NpcsHolding}, " +
            $"own-sex list {counts.NpcsOwnSex}, TXST {index.TextureSets.Count}");

        Assert.True(index.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas, index.Game.ToString());
        Assert.Equal(armoMale, counts.ArmoMale);
        Assert.Equal(armoFemale, counts.ArmoFemale);
        Assert.Equal(armaMale, counts.ArmaMale);
        Assert.Equal(armaFemale, counts.ArmaFemale);
        Assert.All(index.Armors.Values, armor =>
        {
            Assert.Empty(armor.MaleBipedAlternateTextureIssues);
            Assert.Empty(armor.FemaleBipedAlternateTextureIssues);
        });
        Assert.All(index.ArmorAddons.Values, addon =>
        {
            Assert.Empty(addon.MaleAlternateTextureIssues);
            Assert.Empty(addon.FemaleAlternateTextureIssues);
        });
        Assert.All(BipedLists(index).SelectMany(list => list.Entries).Where(entry => entry.TextureSetFormId != 0),
            entry => Assert.True(index.TextureSets.ContainsKey(entry.TextureSetFormId),
                $"TXST 0x{entry.TextureSetFormId:X8} of '{entry.ShapeName}' is not loaded."));
        Assert.Equal(npcsHolding, counts.NpcsHolding);
        Assert.Equal(npcsOwnSex, counts.NpcsOwnSex);
    }

    /// <summary>
    ///     Every biped list of the installed PC masters resolved against its own model in the meshes archives: no
    ///     model is missing, every model is walked, and the classes are the design's measured ones (index and name,
    ///     unique name, ambiguous, ":0" suffix only, no such name). Any other order or rule moves these numbers.
    /// </summary>
    [Theory]
    [InlineData("FalloutNv", 105, 318, 18, 13, 41, 3)]
    [InlineData("Fallout3", 93, 249, 45, 16, 6, 5)]
    public async Task PcMastersResolveEveryListAgainstItsModel(string masterKey, int lists, int indexAndName,
        int uniqueName, int ambiguous, int splitSuffix, int noName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = MasterPath(masterKey);
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(masterKey + " master"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0, RealAssetPaths.SkipMessage(masterKey + " meshes archive"));
        var index = await LoadIndexAsync(master, TestContext.Current.CancellationToken);
        using var meshArchives = OpenMeshes(archives);

        var walk = Walk(index, meshArchives);
        TestContext.Current.TestOutputHelper?.WriteLine(walk.Describe(masterKey));

        Assert.Equal(lists, walk.Lists);
        Assert.Equal(0, walk.MissingModels);
        Assert.Equal(0, walk.LoadFailures);
        Assert.Equal(0, walk.Count(FalloutAlternateTextureMatch.GeometryOrderUnavailable));
        Assert.Equal(indexAndName, walk.Count(FalloutAlternateTextureMatch.IndexAndName));
        Assert.Equal(uniqueName, walk.Count(FalloutAlternateTextureMatch.UniqueName));
        Assert.Equal(ambiguous, walk.Count(FalloutAlternateTextureMatch.AmbiguousName));
        Assert.Equal(splitSuffix, walk.Count(FalloutAlternateTextureMatch.NameOnlyWithSplitSuffix));
        Assert.Equal(noName, walk.Count(FalloutAlternateTextureMatch.NoGeometryWithName));
    }

    /// <summary>
    ///     The Xbox 360 models are converted to little-endian on load; every one of them must still be walkable (a
    ///     conversion that breaks the footer or a child list fails this). The class counts are written to the output,
    ///     not pinned: they were not measured.
    /// </summary>
    [Theory]
    [InlineData("FalloutNvX360")]
    [InlineData("Fallout3X360")]
    public async Task ConsoleMastersWalkEveryModel(string masterKey)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = MasterPath(masterKey);
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(masterKey + " master"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0, RealAssetPaths.SkipMessage(masterKey + " meshes archive"));
        var index = await LoadIndexAsync(master, TestContext.Current.CancellationToken);
        using var meshArchives = OpenMeshes(archives);

        var walk = Walk(index, meshArchives);
        TestContext.Current.TestOutputHelper?.WriteLine(walk.Describe(masterKey));

        Assert.True(walk.Walked > 0, "No console model was walked.");
        Assert.Equal(0, walk.Count(FalloutAlternateTextureMatch.GeometryOrderUnavailable));
    }

    /// <summary>
    ///     Where index and name disagree our rule falls back to the unique name: JeannieMayCrawford's
    ///     OutfitPrewarCasualwear2Dirty (0x0005BB6F) female list re-textures blocks 37, 78 and 85, never block 92
    ///     ("UpperBody", the fourth entry's index). Near miss: index only (92 present).
    /// </summary>
    [Fact]
    public async Task NewVegasFemaleCasualwear_DisagreeingIndexFallsBackToTheUniqueName()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0, RealAssetPaths.SkipMessage("New Vegas meshes archive"));
        Assert.SkipWhen(archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage("New Vegas textures archive"));
        var index = await LoadIndexAsync(master, TestContext.Current.CancellationToken);
        using var meshArchives = OpenMeshes(archives);
        using var textures = new NifTextureResolver(archives.TexturesBsaPaths);

        var armor = Assert.Contains(0x0005BB6Fu, index.Armors);
        Assert.Equal(@"Armor\1950StyleCasual01\F\Outfit.NIF", armor.FemaleBipedModelPath, true);
        Assert.Equal(CasualwearFemaleList, armor.FemaleBipedAlternateTextures);
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(
            NpcAppearancePathDeriver.AsMeshPath(armor.FemaleBipedModelPath)!, meshArchives);
        Assert.NotNull(raw);

        var swap = FalloutArmorAlternateTexturePolicy.Resolve(raw.Value.Data, raw.Value.Info,
            Pair(index, armor.FemaleBipedAlternateTextures));

        Assert.Equal(CasualwearMatches, swap.Outcomes.Select(outcome => outcome.Match));
        Assert.Equal(CasualwearBlocks, swap.OverridesByBlock.Keys.Order());
        Assert.DoesNotContain(92, swap.OverridesByBlock.Keys);
        Assert.All(swap.OverridesByBlock.Values, textureOverride =>
        {
            Assert.Equal(@"textures\armor\1950stylecasual01\outfit02fold.dds", textureOverride.Diffuse);
            Assert.Equal(@"textures\armor\1950stylecasual01\outfit01fold_n.dds", textureOverride.Normal);
        });
        Assert.NotNull(textures.GetTexture(@"textures\armor\1950stylecasual01\outfit02fold.dds"));
        Assert.NotNull(textures.GetTexture(@"textures\armor\1950stylecasual01\outfit01fold_n.dds"));
    }

    /// <summary>
    ///     The same actor through both live routes: the export scene (GLB export, render npc --gpu, the GUI viewer and
    ///     native tiles) and the CPU model (render npc, CPU tiles) each carry the re-textured diffuse. The first
    ///     assert checks that the NPC's own CNTO puts the armor on (Inferred from the design's pick_npcs.py). Near
    ///     miss: patching only one adapter.
    /// </summary>
    [Theory]
    [InlineData("FalloutNv", 0x000810E7u, 0x00081792u, @"Armor\BoSScribe\outfitm.NIF",
        @"textures\armor\bosscribe\outfitm03.dds", 8)]
    [InlineData("Fallout3", 0x000156B9u, 0x000B1056u, @"Armor\1950StyleSuit\M\Outfit.NIF",
        @"textures\armor\1950stylesuit\outfitdarkm.dds", 4)]
    [InlineData("Fallout3", 0x000156ADu, 0x000239CCu, @"Armor\CombatArmor\F\OutfitF.nif",
        @"textures\armor\rivetcitysecurity\uniformf.dds", 3)]
    public async Task ExportAndCpuPathsBothApplyTheSwap(string masterKey, uint npcFormId, uint armorFormId,
        string model, string expectedDiffuse, int entries)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = MasterPath(masterKey);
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
        var item = Assert.Single(appearance.EquippedItems ?? [], equipped =>
            equipped.AssetOwners.Any(owner => owner.ArmorFormId == armorFormId && owner.AddonFormId is null));
        Assert.Equal(entries, item.FalloutAlternateTextures.Count);
        Assert.EndsWith(model, item.MeshPath, StringComparison.OrdinalIgnoreCase);

        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshArchives, textures, caches,
            new NpcCompositionOptions());
        var scene = NpcCompositionExportAdapter.BuildNpc(plan, meshArchives, textures, caches);
        var cpu = NpcCompositionRenderAdapter.BuildNpc(plan, meshArchives, textures, caches,
            new NpcRenderModelCache());

        Assert.NotNull(scene);
        Assert.Contains(scene.MeshParts, part =>
            string.Equals(part.Submesh.DiffuseTexturePath, expectedDiffuse, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(cpu);
        Assert.Contains(cpu.Submeshes, submesh =>
            string.Equals(submesh.DiffuseTexturePath, expectedDiffuse, StringComparison.OrdinalIgnoreCase));
    }

    private static string? MasterPath(string masterKey) => masterKey switch
    {
        "FalloutNv" => RealAssetPaths.Masters.FalloutNv(),
        "Fallout3" => RealAssetPaths.Masters.Fallout3(),
        "FalloutNvX360" => RealAssetPaths.NewVegasBuilds.X360Final2010(),
        "Fallout3X360" => RealAssetPaths.Consoles.Fallout3X360Master(),
        "FalloutNvPs3" => RealAssetPaths.NewVegasBuilds.Ps3Final2010(),
        _ => throw new ArgumentOutOfRangeException(nameof(masterKey), masterKey, "Unknown master key.")
    };

    /// <summary>
    ///     The appearance index exactly as <see cref="Fallout3NpcCompositionRetailTests" /> builds it: the cache's
    ///     mapping (never disposed: the cache owns it) and the retained record descriptors.
    /// </summary>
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

    /// <summary>
    ///     Whether the CNTO holds an armor with a biped list: any list when <paramref name="isFemale" /> is null, else
    ///     the list D4 selects for that sex (MO3S when the armor has a female model, else MODS).
    /// </summary>
    private static bool HoldsListedArmor(NpcAppearanceIndex index, IEnumerable<InventoryItem>? items, bool? isFemale)
    {
        foreach (var item in items ?? [])
        {
            if (!index.Armors.TryGetValue(item.ItemFormId, out var armor))
            {
                continue;
            }

            var listed = isFemale switch
            {
                null => armor.MaleBipedAlternateTextures.Count > 0 || armor.FemaleBipedAlternateTextures.Count > 0,
                true when armor.FemaleBipedModelPath is not null => armor.FemaleBipedAlternateTextures.Count > 0,
                _ => armor.MaleBipedAlternateTextures.Count > 0
            };
            if (listed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Every non-empty biped list of every armor and addon, with the model it was authored for.</summary>
    private static IEnumerable<(string Owner, string? Model, IReadOnlyList<AlternateTextureEntry> Entries)> BipedLists(
        NpcAppearanceIndex index)
    {
        foreach (var (id, armor) in index.Armors)
        {
            yield return ($"ARMO {id:X8} MODS", armor.MaleBipedModelPath, armor.MaleBipedAlternateTextures);
            yield return ($"ARMO {id:X8} MO3S", armor.FemaleBipedModelPath, armor.FemaleBipedAlternateTextures);
        }

        foreach (var (id, addon) in index.ArmorAddons)
        {
            yield return ($"ARMA {id:X8} MODS", addon.MaleModelPath, addon.MaleAlternateTextures);
            yield return ($"ARMA {id:X8} MO3S", addon.FemaleModelPath, addon.FemaleAlternateTextures);
        }
    }

    private static KeyValuePair<AlternateTextureEntry, TextureSetRecord?>[] Pair(NpcAppearanceIndex index,
        IReadOnlyList<AlternateTextureEntry> entries) =>
        entries
            .Select(entry => new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(entry,
                entry.TextureSetFormId != 0 && index.TextureSets.TryGetValue(entry.TextureSetFormId, out var set)
                    ? set
                    : null))
            .ToArray();

    /// <summary>Resolves every non-empty biped list against its own model and counts the outcomes.</summary>
    private static WalkResult Walk(NpcAppearanceIndex index, MeshArchiveSet meshArchives)
    {
        var result = new WalkResult();
        foreach (var (owner, model, entries) in BipedLists(index))
        {
            if (entries.Count == 0)
            {
                continue;
            }

            result.Lists++;
            if (model is null)
            {
                result.MissingModels++;
                result.Notes.Add(owner + ": no model");
                continue;
            }

            var raw = NpcMeshHelpers.LoadNifRawFromBsa(NpcAppearancePathDeriver.AsMeshPath(model)!, meshArchives);
            if (raw is null)
            {
                result.LoadFailures++;
                result.Notes.Add(owner + ": " + model + " did not load");
                continue;
            }

            result.Walked++;
            var swap = FalloutArmorAlternateTexturePolicy.Resolve(raw.Value.Data, raw.Value.Info, Pair(index, entries));
            foreach (var outcome in swap.Outcomes)
            {
                result.Matches[outcome.Match] = result.Count(outcome.Match) + 1;
            }
        }

        return result;
    }

    /// <summary>The counts of one walk.</summary>
    private sealed class WalkResult
    {
        public int Lists { get; set; }

        public int Walked { get; set; }

        public int MissingModels { get; set; }

        public int LoadFailures { get; set; }

        public Dictionary<FalloutAlternateTextureMatch, int> Matches { get; } = [];

        public List<string> Notes { get; } = [];

        public int Count(FalloutAlternateTextureMatch match) => Matches.GetValueOrDefault(match);

        public string Describe(string masterKey) =>
            $"{masterKey}: lists {Lists}, walked {Walked}, missing models {MissingModels}, load failures " +
            $"{LoadFailures}; " + string.Join(", ", Enum.GetValues<FalloutAlternateTextureMatch>()
                .Select(match => $"{match} {Count(match)}")) +
            (Notes.Count == 0 ? "" : Environment.NewLine + string.Join(Environment.NewLine, Notes));
    }
}
